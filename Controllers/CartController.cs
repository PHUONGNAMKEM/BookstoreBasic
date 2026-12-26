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

        public ActionResult MuaNgay(int id)
        {
            if (!Them(id, out var loi)) TempData["CartMessage"] = loi;
            return RedirectToAction("Index");
        }

        public ActionResult AddToCart(int id)
        {
            if (!Them(id, out var loi)) return Json(new { success = false, message = loi });
            var cart = HttpContext.Session.GetCart();
            return Json(new
            {
                success = true,
                message = lang["Sản phẩm đã được thêm vào giỏ hàng."],
                totalQuantity = cart.Sum(c => c.Quantity),
                totalPrice = cart.Sum(c => c.Price * c.Quantity)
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
                var stock = db.Books.Where(b => b.Id == id).Select(b => b.Stock).FirstOrDefault();
                if (quantity > stock) TempData["CartMessage"] = HetHang(item.Title, stock);
                item.Quantity = Math.Clamp(quantity, 1, Math.Max(1, stock));
                HttpContext.Session.SaveCart(cart);
            }
            return RedirectToAction("Index");
        }

        public ActionResult Clear()
        {
            HttpContext.Session.SaveCart(null);
            return RedirectToAction("Index");
        }

        private string HetHang(string title, int stock) =>
            stock > 0 ? $"{title}: {lang["số sách còn lại trong kho là"]} {stock}." : $"{title}: {lang["đã hết hàng."]}";

        private bool Them(int id, out string loi)
        {
            loi = null;
            var book = db.Books.Find(id);
            if (book == null) { loi = lang["Sách không tồn tại."]; return false; }
            var cart = HttpContext.Session.GetCart();
            var item = cart.FirstOrDefault(c => c.BookId == id);
            if ((item?.Quantity ?? 0) >= book.Stock) { loi = HetHang(book.Title, book.Stock); return false; }
            if (item != null) item.Quantity++;
            else cart.Add(new CartItem { BookId = book.Id, Title = book.Title, Price = book.Price, Quantity = 1, ImageUrl = book.ImageUrl });
            HttpContext.Session.SaveCart(cart);
            return true;
        }
    }
}
