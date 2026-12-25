// Khung chat tư vấn sách. Trình duyệt chỉ gọi /Chat/Send, khoá API nằm ở máy chủ.
(function () {
  const root = document.getElementById('chat');
  const $ = (s) => root.querySelector(s);
  const [openBtn, panel, log, hints, form, input] = ['.chat-open', '.chat-panel', '.chat-log', '.chat-hints', '.chat-form', '.chat-form input'].map($);
  const send = $('.chat-form button');
  const text = root.dataset;
  const storeKey = 'chat-' + text.lang;
  let items = [];
  let busy = false;
  try { items = JSON.parse(sessionStorage.getItem(storeKey)) || []; } catch { /* trình duyệt chặn lưu trữ */ }

  const save = (key, value) => { try { sessionStorage.setItem(key, value); } catch { /* bỏ qua */ } };
  const el = (tag, cls, content) => {
    const e = document.createElement(tag);
    if (cls) e.className = cls;
    if (content != null) e.textContent = content;
    return e;
  };

  // Câu trả lời chỉ được có chữ đậm và link trong web. Mọi thứ khác hiện thành chữ thường, không chèn HTML.
  function inline(parent, line) {
    const rule = /\*\*(.+?)\*\*|\[([^\[\]]+)\]\((\/(?!\/)[^)\s\\]*)\)/g;
    let last = 0;
    for (const m of line.matchAll(rule)) {
      parent.append(line.slice(last, m.index));
      if (m[1]) inline(parent.appendChild(el('strong')), m[1]);
      else { const a = el('a', '', m[2]); a.href = m[3]; parent.append(a); }
      last = m.index + m[0].length;
    }
    parent.append(line.slice(last));
  }

  function format(box, message) {
    let list = null;
    for (const line of message.split('\n')) {
      const bullet = line.match(/^\s*(?:[-*•]|\d+\.)\s+(.*)/);
      if (bullet) {
        list = list || box.appendChild(el('ul'));
        inline(list.appendChild(el('li')), bullet[1]);
      } else if (line.trim()) {
        list = null;
        inline(box.appendChild(el('p')), line);
      }
    }
  }

  function card(book) {
    const c = el('div', 'chat-book');
    const link = c.appendChild(el('a'));
    link.href = '/Book/Detail/' + book.id;
    const img = link.appendChild(el('img'));
    img.alt = '';
    const fallback = '/Asset/images/DefaultBook.png';
    img.onload = () => { if (img.naturalWidth < 50) img.src = fallback; };
    img.onerror = () => { img.onerror = null; img.src = fallback; };
    img.src = book.image || fallback;
    const info = c.appendChild(el('div'));
    const title = info.appendChild(el('a', 'chat-book-title', book.title));
    title.href = link.href;
    info.append(el('small', '', book.author || ''), el('b', '', book.price));
    // Lớp add-to-cart-btn dùng chung đoạn xử lý thêm vào giỏ trong _Layout
    const add = info.appendChild(el('button', 'add-to-cart-btn', text.add));
    add.type = 'button';
    add.dataset.id = book.id;
    return c;
  }

  function show(item) {
    const box = log.appendChild(el('div', 'chat-msg ' + item.who));
    if (item.who === 'bot') format(box, item.text); else box.textContent = item.text;
    if (item.books?.length) {
      const row = log.appendChild(el('div', 'chat-books'));
      item.books.forEach((b) => row.append(card(b)));
    }
    return box;
  }

  function render() {
    log.replaceChildren();
    show({ who: 'bot', text: text.hello });
    items.forEach(show);
    hints.hidden = items.length > 0;
    log.scrollTop = log.scrollHeight;
  }

  function add(item) {
    items.push(item);
    items = items.slice(-30);
    save(storeKey, JSON.stringify(items));
    const box = show(item);
    // Câu trả lời dài thì cuộn tới đầu câu, để đọc từ trên xuống
    log.scrollTop = item.who === 'bot' ? box.offsetTop - log.offsetTop - 12 : log.scrollHeight;
  }

  function toggle(open) {
    panel.hidden = !open;
    openBtn.hidden = open;
    openBtn.setAttribute('aria-expanded', open);
    save('chat-open', open ? '1' : '');
    if (open) { log.scrollTop = log.scrollHeight; if (matchMedia('(min-width: 600px)').matches) input.focus(); }
  }

  async function ask(message) {
    message = message.trim();
    if (!message || busy) return;
    busy = send.disabled = true;
    hints.hidden = true;
    input.value = '';
    add({ who: 'user', text: message });
    const typing = log.appendChild(el('div', 'chat-msg bot typing'));
    typing.append(el('i'), el('i'), el('i'));
    log.scrollTop = log.scrollHeight;
    let answer;
    try {
      const res = await fetch('/Chat/Send', {
        method: 'POST',
        headers: { 'Content-Type': 'application/json' },
        body: JSON.stringify({ Message: message, BookId: text.book ? Number(text.book) : null }),
      });
      const data = await res.json().catch(() => ({}));
      if (res.ok) answer = { who: 'bot', text: data.text, books: data.books };
      else answer = { who: 'error', text: data.error || (res.status === 429 ? text.slow : text.error) };
    } catch {
      answer = { who: 'error', text: text.error };
    }
    typing.remove();
    if (answer.who === 'error') {
      // Câu chưa được trả lời thì không lưu, trả lại vào ô nhập để gửi lại
      items.pop();
      save(storeKey, JSON.stringify(items));
      show(answer); log.scrollTop = log.scrollHeight; input.value = message;
    } else add(answer);
    busy = send.disabled = false;
  }

  openBtn.addEventListener('click', () => toggle(true));
  $('.chat-close').addEventListener('click', () => { toggle(false); openBtn.focus(); });
  panel.addEventListener('keydown', (e) => { if (e.key === 'Escape') { toggle(false); openBtn.focus(); } });
  form.addEventListener('submit', (e) => { e.preventDefault(); ask(input.value); });
  hints.addEventListener('click', (e) => { if (e.target.matches('button')) ask(e.target.textContent); });
  $('.chat-clear').addEventListener('click', () => {
    if (busy) return;
    items = [];
    save(storeKey, '[]');
    fetch('/Chat/Clear', { method: 'POST' }).catch(() => {});
    render();
  });

  render();
  try { if (sessionStorage.getItem('chat-open')) toggle(true); } catch { /* bỏ qua */ }
})();
