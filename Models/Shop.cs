using Microsoft.EntityFrameworkCore;

namespace WebBanSach.Models
{
    /// <summary>Kho hàng và sách bán chạy.</summary>
    public static class Shop
    {
        /// <summary>Sách bán được nhiều nhất, thiếu thì thêm sách còn nhiều trong kho.</summary>
        public static List<Book> GetBestSellers(this ApplicationDbContext db, int count)
        {
            var ids = db.OrderDetails.Where(d => d.Order.Status != "2").GroupBy(d => d.BookId)
                .Select(g => new { Id = g.Key, Sold = g.Sum(d => d.Quantity) })
                .OrderByDescending(x => x.Sold).ThenBy(x => x.Id).Take(count).Select(x => x.Id).ToList();
            var books = db.Books.AsNoTracking().Where(b => ids.Contains(b.Id)).ToList().OrderBy(b => ids.IndexOf(b.Id)).ToList();
            if (books.Count < count)
                books.AddRange(db.Books.AsNoTracking().Where(b => !ids.Contains(b.Id))
                    .OrderByDescending(b => b.Stock).ThenBy(b => b.Id).Take(count - books.Count).ToList());
            return books;
        }

        /// <summary>Trừ kho. Trả về false nếu không đủ, và không trừ gì cả.</summary>
        public static bool TakeStock(this ApplicationDbContext db, int bookId, int quantity) =>
            db.Books.Where(b => b.Id == bookId && b.Stock >= quantity)
                .ExecuteUpdate(s => s.SetProperty(b => b.Stock, b => b.Stock - quantity)) == 1;

        public static void AddStock(this ApplicationDbContext db, int bookId, int quantity) =>
            db.Books.Where(b => b.Id == bookId).ExecuteUpdate(s => s.SetProperty(b => b.Stock, b => b.Stock + quantity));

        /// <summary>Trả sách của một đơn về kho.</summary>
        public static void ReturnStock(this ApplicationDbContext db, int orderId)
        {
            foreach (var d in db.OrderDetails.AsNoTracking().Where(d => d.OrderId == orderId).ToList()) db.AddStock(d.BookId, d.Quantity);
        }
    }
}
