using System.Globalization;
using System.Text;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;

namespace WebBanSach.Services
{
    /// <summary>
    /// Gợi ý dưới ô tìm kiếm. Quét hơn 80 nghìn cuốn trong SQL mất gần một giây, quá chậm để gợi ý khi đang gõ,
    /// nên tên sách và tác giả (đã bỏ dấu) được giữ sẵn trong bộ nhớ và tìm ở đó.
    /// </summary>
    public class BookSuggest(IServiceScopeFactory scopes)
    {
        public const int MinLength = 2;
        private const int Max = 6, MaxQuery = 100;

        public record Entry(int Id, int CategoryId, string Title, string Author);
        private readonly object gate = new();
        private volatile Entry[] entries;

        /// <summary>Gọi sau khi thêm, sửa, xoá sách. Lần gợi ý kế tiếp sẽ nạp lại.</summary>
        public void Clear() { lock (gate) entries = null; }

        public (List<int> Ids, int Total) Find(string query, int? category)
        {
            query = Plain(query?.Trim());
            if (query.Length is < MinLength or > MaxQuery) return ([], 0);

            // Hạng 0: tên bắt đầu bằng từ khoá, 1: đầu một chữ trong tên, 2: giữa chữ trong tên, 3: tên tác giả
            var ranks = new List<int>[] { [], [], [], [] };
            var total = 0;
            foreach (var e in Load())
            {
                if (category != null && e.CategoryId != category) continue;
                var rank = Rank(e, query);
                if (rank < 0) continue;
                total++;
                if (ranks[rank].Count < Max) ranks[rank].Add(e.Id);
            }
            return (ranks.SelectMany(r => r).Take(Max).ToList(), total);
        }

        private static int Rank(Entry e, string query)
        {
            var at = e.Title.IndexOf(query, StringComparison.Ordinal);
            if (at == 0) return 0;
            if (at < 0) return e.Author.Contains(query, StringComparison.Ordinal) ? 3 : -1;
            for (; at > 0; at = e.Title.IndexOf(query, at + 1, StringComparison.Ordinal))
                if (!char.IsLetterOrDigit(e.Title[at - 1])) return 1;
            return 2;
        }

        public Entry[] Load()
        {
            if (entries is { } ready) return ready;
            lock (gate)
            {
                if (entries != null) return entries;
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
                // Id nhỏ đứng trước, giống thứ tự ở trang Tất cả sách
                return entries = db.Books.AsNoTracking().OrderBy(b => b.Id)
                    .Select(b => new { b.Id, b.CategoryId, b.Title, b.Author }).AsEnumerable()
                    .Select(b => new Entry(b.Id, b.CategoryId, Plain(b.Title), Plain(b.Author))).ToArray();
            }
        }

        /// <summary>Bỏ dấu, đổi thành chữ thường: "Đắc Nhân Tâm" thành "dac nhan tam".</summary>
        private static string Plain(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            var result = new StringBuilder(text.Length);
            foreach (var c in text.Normalize(NormalizationForm.FormD))
                if (CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark)
                    result.Append(c is 'đ' or 'Đ' ? 'd' : char.ToLowerInvariant(c));
            return result.ToString();
        }
    }
}
