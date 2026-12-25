using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;

namespace WebBanSach.Controllers
{
    [Authorize]
    public class OrderController(ApplicationDbContext db, UserManager<ApplicationUser> users, Lang lang) : Controller
    {
        public ActionResult Checkout()
        {
            var cart = HttpContext.Session.GetCart();
            return cart.Count == 0 ? RedirectToAction("Index", "Cart") : View(cart);
        }

        [HttpPost]
        public ActionResult CheckoutConfirm()
        {
            var cart = HttpContext.Session.GetCart();
            if (cart.Count == 0) return RedirectToAction("Index", "Cart");
            db.Orders.Add(new Order
            {
                UserId = db.GetCustomerId(users.GetUserId(User)),
                OrderDate = DateTime.Now,
                Status = "0",
                OrderDetails = cart.Select(x => new OrderDetail { BookId = x.BookId, Quantity = x.Quantity, UnitPrice = x.Price }).ToList()
            });
            db.SaveChanges();
            HttpContext.Session.SaveCart(null);
            return RedirectToAction("ThankYou");
        }

        public ActionResult ThankYou() => View();

        public ActionResult History()
        {
            var id = db.GetCustomerId(users.GetUserId(User));
            return View(db.Orders.AsNoTracking().Where(x => x.UserId == id).OrderByDescending(x => x.Id).ToList());
        }

        [HttpPost]
        public ActionResult CancelOrder(int id)
        {
            var customer = db.GetCustomerId(users.GetUserId(User));
            // Chỉ huỷ được đơn của chính mình
            var order = db.Orders.FirstOrDefault(x => x.Id == id && x.UserId == customer);
            if (order == null) return Json(new { success = false, message = lang["Đơn hàng không tồn tại."] });
            if (order.Status == "1") return Json(new { success = false, message = lang["Đơn hàng đã được xử lý, không thể hủy."] });
            order.Status = "2";
            db.SaveChanges();
            return Json(new { success = true, message = lang["Đã hủy đơn hàng thành công."] });
        }
    }
}
