using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;

namespace WebBanSach.Controllers
{
    public class CartController(ApplicationDbContext db, Lang lang) : Controller
    {
        public ActionResult Index() => View(HttpContext.Session.GetCart());

        public ActionResult MuaNgay(int id) => Them(id) == null ? NotFound() : RedirectToAction("Index");

        public ActionResult AddToCart(int id)
        {
            var book = Them(id);
            if (book == null) return Json(new { success = false, message = lang["Sách không tồn tại."] });
            var cart = HttpContext.Session.GetCart();
            return Json(new
            {
                success = true,
                message = lang["Sản phẩm đã được thêm vào giỏ hàng."],
                totalQuantity = cart.Sum(c => c.Quantity),
                totalPrice = cart.Sum(c => c.Price * c.Quantity),
                soldCount = book.Stock
            });
        }

        public ActionResult Remove(int id)
        {
            var cart = HttpContext.Session.GetCart();
            cart.RemoveAll(c => c.BookId == id);
            HttpContext.Session.SaveCart(cart);
            return RedirectToAction("Index");
        }

        public ActionResult UpdateQuantity(int id, int quantity)
        {
            var cart = HttpContext.Session.GetCart();
            var item = cart.FirstOrDefault(x => x.BookId == id);
            if (item != null && quantity is >= 1 and <= 999)
            {
                item.Quantity = quantity;
                HttpContext.Session.SaveCart(cart);
            }
            return RedirectToAction("Index");
        }

        public ActionResult Clear()
        {
            HttpContext.Session.SaveCart(null);
            return RedirectToAction("Index");
        }

        private Book Them(int id)
        {
            var book = db.Books.Find(id);
            if (book == null) return null;
            var cart = HttpContext.Session.GetCart();
            var item = cart.FirstOrDefault(c => c.BookId == id);
            if (item != null) item.Quantity++;
            else cart.Add(new CartItem { BookId = book.Id, Title = book.Title, Price = book.Price, Quantity = 1, ImageUrl = book.ImageUrl });
            HttpContext.Session.SaveCart(cart);
            return book;
        }
    }
}
