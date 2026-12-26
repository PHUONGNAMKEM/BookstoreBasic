using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;

namespace WebBanSach.Controllers
{
    public class HomeController(ApplicationDbContext db) : Controller
    {
        public ActionResult Index()
        {
            var books = db.Books.AsNoTracking();
            var categories = db.Categories.AsNoTracking().ToList();
            // Mục Nổi bật giới thiệu sách tiếng Việt (mã VN-...), không có thì lấy những cuốn đầu tiên
            var featured = books.Where(b => b.ISBN.StartsWith("VN-")).OrderBy(b => b.Id).Take(8).ToList();
            if (featured.Count < 4) featured = books.OrderBy(b => b.Id).Take(4).ToList();
            return View(new HomeViewModel
            {
                FeaturedBooks = featured,
                PopularBooks = db.GetBestSellers(8),
                SpecialOfferBooks = books.Where(b => b.Price < 200000).OrderBy(b => b.Id).Take(8).ToList(),
                Categories = categories,
                BooksByCategory = categories.ToDictionary(c => c.Id, c => books.Where(b => b.CategoryId == c.Id).OrderBy(b => b.Id).Take(8).ToList()),
            });
        }

        /// <summary>Trang báo lỗi 404, 400... (Program.cs chuyển tới đây, giữ nguyên mã lỗi).</summary>
        public ActionResult Loi()
        {
            if (Response.StatusCode == 200) Response.StatusCode = 404;
            return View(Response.StatusCode);
        }
    }
}
