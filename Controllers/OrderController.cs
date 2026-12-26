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

            // Trừ kho và tạo đơn cùng lúc. Có cuốn không đủ thì huỷ hết, báo khách sửa giỏ hàng.
            using var tran = db.Database.BeginTransaction();
            foreach (var item in cart.OrderBy(x => x.BookId).ToList())
            {
                if (db.TakeStock(item.BookId, item.Quantity)) continue;
                tran.Rollback();
                var stock = db.Books.Where(b => b.Id == item.BookId).Select(b => b.Stock).FirstOrDefault();
                if (stock > 0) item.Quantity = stock;
                else cart.Remove(item);
                HttpContext.Session.SaveCart(cart);
                TempData["CartMessage"] = stock > 0
                    ? $"{item.Title}: {lang["số sách còn lại trong kho là"]} {stock}. {lang["Giỏ hàng đã được cập nhật."]}"
                    : $"{item.Title}: {lang["đã hết hàng."]} {lang["Giỏ hàng đã được cập nhật."]}";
                return RedirectToAction("Index", "Cart");
            }
            db.Orders.Add(new Order
            {
                UserId = db.GetCustomerId(users.GetUserId(User)),
                OrderDate = DateTime.Now,
                Status = "0",
                OrderDetails = cart.Select(x => new OrderDetail { BookId = x.BookId, Quantity = x.Quantity, UnitPrice = x.Price }).ToList()
            });
            db.SaveChanges();
            tran.Commit();
            HttpContext.Session.SaveCart(null);
            return RedirectToAction("ThankYou");
        }

        public ActionResult ThankYou() => View();

        public ActionResult History()
        {
            var id = db.GetCustomerId(users.GetUserId(User));
            return View(db.Orders.AsNoTracking().Include(x => x.OrderDetails).Where(x => x.UserId == id).OrderByDescending(x => x.Id).ToList());
        }

        /// <summary>Chi tiết một đơn. Khách chỉ xem được đơn của mình, quản lý xem được mọi đơn.</summary>
        public ActionResult Detail(int id)
        {
            var user = db.Users.AsNoTracking().FirstOrDefault(u => u.Id == users.GetUserId(User));
            if (user == null) return NotFound();
            var order = db.Orders.AsNoTracking().Include(x => x.OrderDetails).ThenInclude(d => d.Book).FirstOrDefault(x => x.Id == id);
            var mine = order != null && order.UserId == db.GetCustomerId(user.Id);
            if (order == null || (!mine && user.Role != "Admin")) return NotFound();
            ViewBag.Mine = mine;
            var code = order.UserId.ToString();
            ViewBag.Customer = db.UserMaps.Where(m => m.CSVUserId == code).Select(m => m.User.FullName).FirstOrDefault();
            return View(order);
        }

        [HttpPost]
        public ActionResult CancelOrder(int id)
        {
            var customer = db.GetCustomerId(users.GetUserId(User));
            // Chỉ huỷ được đơn của chính mình
            var mine = db.Orders.Where(x => x.Id == id && x.UserId == customer);
            if (!mine.Any()) return Json(new { success = false, message = lang["Đơn hàng không tồn tại."] });
            using var tran = db.Database.BeginTransaction();
            // Kiểm tra trạng thái ngay trong câu cập nhật, để bấm hai lần không trả kho hai lần
            if (mine.Where(x => x.Status == "0").ExecuteUpdate(s => s.SetProperty(x => x.Status, "2")) == 0)
                return Json(new { success = false, message = lang["Đơn hàng đã được xử lý, không thể hủy."] });
            db.ReturnStock(id);
            tran.Commit();
            return Json(new { success = true, message = lang["Đã hủy đơn hàng thành công."] });
        }
    }
}
