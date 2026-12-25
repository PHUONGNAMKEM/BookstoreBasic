using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;

using WebBanSach.Utils;

namespace WebBanSach.Controllers
{
    public class BookController(ApplicationDbContext db, UserManager<ApplicationUser> users) : Controller
    {
        /// <summary>Danh sách sách. Có query thì tìm theo tên sách hoặc tác giả.</summary>
        public ActionResult Index(string query, int page = 1)
        {
            const int size = 40; // bản gốc in cả bảng sách ra một trang
            page = Math.Clamp(page, 1, 100_000);
            query = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
            var books = db.Books.AsNoTracking();
            if (query != null) books = books.Where(b => b.Title.Contains(query) || b.Author.Contains(query));
            // Lấy dư một cuốn để biết còn trang sau hay không
            var list = books.OrderBy(b => b.Id).Skip((page - 1) * size).Take(size + 1).ToList();
            ViewBag.Query = query;
            ViewBag.Page = page;
            ViewBag.HasNext = list.Count > size;
            return View(list.Take(size).ToList());
        }

        public ActionResult Detail(int id)
        {
            var book = db.Books.AsNoTracking().Include(b => b.Category).FirstOrDefault(b => b.Id == id);
            if (book == null) return NotFound();

            // Mỗi đơn hàng là một giao dịch của thuật toán Apriori (lấy 500 đơn mới nhất)
            var recent = db.Orders.OrderByDescending(o => o.Id).Take(500).Select(o => o.Id);
            var transactions = db.OrderDetails.Where(d => recent.Contains(d.OrderId))
                .Select(d => new { d.OrderId, d.BookId }).ToList()
                .GroupBy(d => d.OrderId).Select(g => g.Select(d => d.BookId).Distinct().ToList()).ToList();
            var relatedIds = Apriori.GetRelatedBookIds(id, Apriori.FindFrequentItemsets(transactions, 0.2, maxSize: 2));

            var ratings = db.Ratings.AsNoTracking().Where(x => x.ISBN == book.ISBN && x.ISBN != null)
                .OrderByDescending(x => x.Id).Take(100).ToList();
            var raters = ratings.Select(r => r.UserID).Distinct().ToList();
            var maps = db.UserMaps.AsNoTracking().Include(u => u.User).Where(u => raters.Contains(u.CSVUserId)).ToList();

            ViewBag.usermap = maps;
            // Tài khoản đã bị xoá thì ẩn đánh giá
            ViewBag.ratinglist = ratings.Where(r => maps.Any(m => m.CSVUserId == r.UserID && m.User != null)).ToList();
            return View(new BookDetailViewModel
            {
                Book = book,
                RelatedBooks = db.Books.AsNoTracking().Where(b => relatedIds.Contains(b.Id)).Take(5).ToList(),
                Ratings = ratings
            });
        }

        [Authorize, HttpPost]
        public ActionResult CommentBook(string isbn, int bookRating, string comment)
        {
            var book = db.Books.FirstOrDefault(x => x.ISBN == isbn && x.ISBN != null);
            if (book == null || string.IsNullOrWhiteSpace(comment)) return RedirectToAction("Index", "Home");
            db.Ratings.Add(new RatingRow
            {
                // Lấy người đánh giá từ phiên đăng nhập, không tin mã gửi lên từ form
                UserID = db.GetCustomerId(users.GetUserId(User)).ToString(),
                ISBN = isbn,
                BookRating = Math.Clamp(bookRating, 0, 10),
                Comment = comment.Length > 1000 ? comment[..1000] : comment,
                DateCreated = DateTime.Now
            });
            db.SaveChanges();
            return RedirectToAction("Detail", "Book", new { id = book.Id });
        }
    }
}
