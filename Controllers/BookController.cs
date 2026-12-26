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
        /// <summary>Danh sách sách, lọc theo tên sách, tác giả (query) và thể loại (category).</summary>
        public ActionResult Index(string query, int? category, int page = 1)
        {
            const int size = 40; // bản gốc in cả bảng sách ra một trang
            page = Math.Clamp(page, 1, 100_000);
            query = string.IsNullOrWhiteSpace(query) ? null : query.Trim();
            var books = db.Books.AsNoTracking();
            if (query != null) books = books.Where(b => EF.Functions.Collate(b.Title, ApplicationDbContext.NoAccent).Contains(query) || EF.Functions.Collate(b.Author, ApplicationDbContext.NoAccent).Contains(query));
            if (category != null) books = books.Where(b => b.CategoryId == category);
            // Lấy dư một cuốn để biết còn trang sau hay không
            var list = books.OrderBy(b => b.Id).Skip((page - 1) * size).Take(size + 1).ToList();
            ViewBag.Query = query;
            ViewBag.Category = category;
            ViewBag.Categories = db.Categories.AsNoTracking().OrderBy(c => c.Id).ToList();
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

            var related = db.Books.AsNoTracking().Where(b => relatedIds.Contains(b.Id)).Take(4).ToList();
            // Chưa đủ thì thêm sách cùng tác giả, rồi cùng thể loại (trừ Other, vì đủ thứ sách nằm trong đó)
            void Them(IQueryable<Book> more)
            {
                var have = related.Select(b => b.Id).Append(id).ToList();
                if (related.Count < 4) related.AddRange(more.AsNoTracking().Where(b => !have.Contains(b.Id)).OrderBy(b => b.Id).Take(4 - related.Count).ToList());
            }
            // Đang xem sách tiếng Việt thì gợi ý sách tiếng Việt trước
            if (book.ISBN?.StartsWith("VN-") == true)
            {
                var viet = db.Books.Where(b => b.ISBN.StartsWith("VN-"));
                Them(viet.Where(b => b.Author == book.Author));
                Them(viet.Where(b => b.CategoryId == book.CategoryId));
            }
            if (!string.IsNullOrWhiteSpace(book.Author)) Them(db.Books.Where(b => b.Author == book.Author));
            if (book.Category.Name != "Other") Them(db.Books.Where(b => b.CategoryId == book.CategoryId));
            var isRelated = related.Count > 0;
            if (!isRelated) related = db.GetBestSellers(5).Where(b => b.Id != id).Take(4).ToList();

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
                RelatedBooks = related,
                IsRelated = isRelated,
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
                BookRating = Math.Clamp(bookRating, 1, 10),
                Comment = comment.Length > 1000 ? comment[..1000] : comment,
                DateCreated = DateTime.Now
            });
            db.SaveChanges();
            return RedirectToAction("Detail", "Book", new { id = book.Id });
        }
    }
}
