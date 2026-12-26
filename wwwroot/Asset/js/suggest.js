// Gợi ý sách dưới ô tìm kiếm (mọi ô có data-suggest).
// Chỉ gọi máy chủ khi ngừng gõ, bỏ yêu cầu cũ khi gõ tiếp, và không hỏi lại từ khoá đã có kết quả.
(function () {
  const WAIT = 300; // mili giây ngừng gõ
  const MIN = 2;    // số ký tự ít nhất
  const cache = new Map(); // dùng chung cho các ô trên trang

  // Bỏ dấu từng ký tự, giữ nguyên độ dài để còn biết chỗ nào trong tên cần tô đậm
  const plain = (text) => text.normalize('NFC').split('')
    .map((c) => (/[đĐ]/.test(c) ? 'd' : c.normalize('NFD')[0].toLowerCase()[0])).join('');

  const el = (tag, cls, text) => {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    if (text != null) e.textContent = text;
    return e;
  };

  function marked(tag, cls, text, key) {
    const e = el(tag, cls);
    text = (text || '').normalize('NFC');
    const at = plain(text).indexOf(key);
    if (at < 0) e.textContent = text;
    else e.append(text.slice(0, at), el('strong', '', text.slice(at, at + key.length)), text.slice(at + key.length));
    return e;
  }

  document.querySelectorAll('input[data-suggest]').forEach((input, index) => {
    const form = input.form;
    const box = el('div', 'suggest');
    box.id = 'suggest-' + index;
    box.hidden = true;
    box.setAttribute('role', 'listbox');
    box.setAttribute('aria-label', input.placeholder);
    // Ô ở đầu trang bị cắt phần tràn ra ngoài nên danh sách nằm ở khung bao bên ngoài nó
    (input.closest('.action-menu') || form).append(box);
    for (const [k, v] of Object.entries({ role: 'combobox', 'aria-autocomplete': 'list', 'aria-controls': box.id, 'aria-expanded': 'false' })) input.setAttribute(k, v);
    input.autocomplete = 'off';

    let timer, request, active = -1, shown = null;

    const key = () => plain(input.value.trim());
    const category = () => form.elements.category?.value || '';
    const cacheKey = () => category() + '|' + key();
    const options = () => [...box.querySelectorAll('a')];

    function stop() {
      clearTimeout(timer);
      request?.abort();
      request = null;
    }

    function toggle(open) {
      box.hidden = !open;
      input.setAttribute('aria-expanded', open);
      if (!open) select(-1);
    }

    function select(i) {
      active = i;
      options().forEach((a, n) => {
        a.classList.toggle('active', n === i);
        a.setAttribute('aria-selected', n === i);
        if (n === i) a.scrollIntoView({ block: 'nearest' });
      });
      if (i < 0) input.removeAttribute('aria-activedescendant');
      else input.setAttribute('aria-activedescendant', box.id + '-' + i);
    }

    function render(data) {
      const k = key();
      const rows = data.Books.map((b) => {
        const a = el('a', 'suggest-book');
        a.href = '/Book/Detail/' + b.Id;
        const img = el('img');
        const noImage = () => { img.onerror = img.onload = null; img.src = '/Asset/images/DefaultBook.png'; };
        img.alt = '';
        img.onerror = noImage;
        img.onload = () => { if (img.naturalWidth < 50 || img.naturalHeight < 50) noImage(); };
        img.src = b.ImageUrl || '/Asset/images/DefaultBook.png';
        const info = el('span', 'suggest-info');
        info.append(marked('span', 'suggest-title', b.Title, k), marked('span', 'suggest-author', b.Author, k));
        a.append(img, info, el('span', 'suggest-price', b.Price));
        return a;
      });
      if (rows.length) {
        const all = el('a', 'suggest-all', `${input.dataset.all} (${data.Total.toLocaleString(document.documentElement.lang)})`);
        all.href = form.getAttribute('action') + '?' + new URLSearchParams(new FormData(form));
        rows.push(all);
      } else {
        rows.push(el('p', 'suggest-none', `${input.dataset.none} “${input.value.trim()}”.`));
      }
      rows.forEach((a, i) => { if (a.href) { a.id = box.id + '-' + i; a.setAttribute('role', 'option'); a.tabIndex = -1; } });
      box.replaceChildren(...rows);
      box.scrollTop = 0;
      shown = cacheKey();
      select(-1);
      toggle(true);
    }

    // Đã gõ "xyz" mà không có cuốn nào thì "xyza" cũng không có, khỏi hỏi máy chủ
    function known(k) {
      if (cache.has(k)) return cache.get(k);
      for (const [old, data] of cache) if (!data.Total && k.startsWith(old)) return data;
    }

    async function load() {
      const k = cacheKey();
      const mine = request = new AbortController();
      try {
        const url = '/api/book/suggest?' + new URLSearchParams({ query: input.value.trim(), category: category() });
        const response = await fetch(url, { signal: mine.signal });
        if (!response.ok) throw new Error(response.status);
        const data = await response.json();
        cache.set(k, data);
        if (request === mine && k === cacheKey()) render(data);
      } catch {
        // Gõ tiếp nên bị huỷ, hoặc mất mạng: vẫn bấm Enter để tìm như thường
        if (request === mine) toggle(false);
      }
    }

    input.addEventListener('input', () => {
      const k = cacheKey();
      if (k === shown && !box.hidden) { stop(); return; }
      stop();
      if (key().length < MIN) { shown = null; toggle(false); return; }
      const data = known(k);
      if (data) render(data);
      else timer = setTimeout(load, WAIT);
    });

    input.addEventListener('focus', () => { if (shown && shown === cacheKey()) toggle(true); });

    input.addEventListener('keydown', (e) => {
      if (e.isComposing || box.hidden) return;
      const count = options().length;
      if (e.key === 'Escape') { e.preventDefault(); toggle(false); }
      else if (e.key === 'Enter' && active >= 0) { e.preventDefault(); options()[active].click(); }
      else if (count && (e.key === 'ArrowDown' || e.key === 'ArrowUp')) {
        e.preventDefault();
        const next = active + (e.key === 'ArrowDown' ? 1 : -1);
        select(next >= count ? -1 : next < -1 ? count - 1 : next);
      }
    });

    form.addEventListener('submit', stop);
    // Bấm ra ngoài hoặc chuyển sang chỗ khác thì đóng; bấm vào danh sách thì giữ con trỏ ở ô tìm kiếm
    box.addEventListener('mousedown', (e) => e.preventDefault());
    input.addEventListener('blur', () => { stop(); toggle(false); });
  });
})();
