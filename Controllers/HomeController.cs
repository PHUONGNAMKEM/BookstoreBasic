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
            return View(new HomeViewModel
            {
                FeaturedBooks = books.OrderBy(b => b.Id).Take(4).ToList(),
                PopularBooks = books.OrderByDescending(b => b.Stock).ThenBy(b => b.Id).Take(8).ToList(),
                SpecialOfferBooks = books.Where(b => b.Price < 200000).OrderBy(b => b.Id).Take(8).ToList(),
                Categories = db.Categories.AsNoTracking().ToList(),
                // Trang chủ chỉ hiện 100 cuốn đầu; bản gốc đọc cả bảng rồi mới cắt
                All_Books = books.OrderBy(b => b.Id).Take(100).ToList(),
            });
        }
    }
}
