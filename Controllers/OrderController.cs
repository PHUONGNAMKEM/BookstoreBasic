using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;
using WebBanSach.Services;

namespace WebBanSach.Controllers
{
    [Authorize]
    public partial class OrderController(ApplicationDbContext db, UserManager<ApplicationUser> users, Vnpay vnpay, Lang lang) : Controller
    {
        public ActionResult Checkout()
        {
            if (HttpContext.Session.GetCart().Count == 0) return RedirectToAction("Index", "Cart");
            // Điền sẵn theo đơn gần nhất để khách không phải gõ lại
            var id = users.GetUserId(User);
            var customer = db.GetCustomerId(id);
            var last = db.Orders.AsNoTracking().Where(o => o.UserId == customer && o.ReceiverName != null).OrderByDescending(o => o.Id).FirstOrDefault();
            return View(new CheckoutViewModel
            {
                ReceiverName = last?.ReceiverName ?? db.Users.Where(u => u.Id == id).Select(u => u.FullName).FirstOrDefault(),
                Phone = last?.Phone, City = last?.City, Address = last?.Address
            });
        }

        [HttpPost]
        public ActionResult CheckoutConfirm(CheckoutViewModel form)
        {
            var cart = HttpContext.Session.GetCart();
            if (cart.Count == 0) return RedirectToAction("Index", "Cart");
            KiemTraGiaoHang(form, cart.Sum(x => x.Price * x.Quantity));
            if (!ModelState.IsValid) return View("Checkout", form);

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
            var order = new Order
            {
                UserId = db.GetCustomerId(users.GetUserId(User)),
                OrderDate = DateTime.Now,
                Status = "0",
                ReceiverName = form.ReceiverName, Phone = form.Phone, City = form.City, Address = form.Address, Note = form.Note,
                PaymentMethod = form.PaymentMethod,
                OrderDetails = cart.Select(x => new OrderDetail { BookId = x.BookId, Quantity = x.Quantity, UnitPrice = x.Price }).ToList()
            };
            db.Orders.Add(order);
            db.SaveChanges();
            tran.Commit();
            HttpContext.Session.SaveCart(null);
            return order.PaymentMethod == Payments.Vnpay
                ? Redirect(vnpay.CreateUrl(order, Url.Action("VnpayReturn", "Payment", null, Request.Scheme), HttpContext.Connection.RemoteIpAddress, lang.IsVi))
                : RedirectToAction("ThankYou", new { id = order.Id });
        }

        private void KiemTraGiaoHang(CheckoutViewModel form, decimal total)
        {
            // Bỏ xuống dòng và ký tự điều khiển, gộp khoảng trắng thừa
            static string Gon(string text) => Spaces().Replace(text ?? "", " ").Trim();
            form.ReceiverName = Gon(form.ReceiverName);
            form.Address = Gon(form.Address);
            form.Note = Gon(form.Note) is { Length: > 0 } note ? note : null;
            form.Phone = Separators().Replace(form.Phone ?? "", "");
            if (form.Phone.StartsWith("+84")) form.Phone = "0" + form.Phone[3..];

            ModelState.Clear();
            void Loi(string field, string text) => ModelState.AddModelError(field, lang[text]);
            if (form.ReceiverName.Length is < 2 or > 100) Loi("ReceiverName", "Nhập họ tên người nhận.");
            if (!PhoneNumber().IsMatch(form.Phone)) Loi("Phone", "Nhập số điện thoại 10 số, bắt đầu bằng số 0.");
            if (!Payments.Cities.Contains(form.City)) Loi("City", "Chọn tỉnh hoặc thành phố giao tới.");
            if (form.Address.Length is < 5 or > 300) Loi("Address", "Nhập số nhà, tên đường và phường hoặc xã.");
            if (form.Note?.Length > 300) Loi("Note", "Ghi chú tối đa 300 ký tự.");
            if (form.PaymentMethod == Payments.Vnpay && vnpay.IsEnabled)
            {
                if (total is < Vnpay.Min or > Vnpay.Max) Loi("PaymentMethod", "VNPAY chỉ nhận đơn từ 5.000₫ đến dưới 1 tỷ đồng. Bạn chọn trả tiền khi nhận hàng nhé.");
            }
            else if (form.PaymentMethod != Payments.Cod) Loi("PaymentMethod", "Chọn cách thanh toán.");
        }

        [GeneratedRegex(@"[\s\p{C}]+")] private static partial Regex Spaces();
        [GeneratedRegex(@"[\s.()\-]")] private static partial Regex Separators();
        [GeneratedRegex(@"^0[0-9]{9}$")] private static partial Regex PhoneNumber();

        public ActionResult ThankYou(int id)
        {
            var customer = db.GetCustomerId(users.GetUserId(User));
            var order = db.Orders.AsNoTracking().Include(o => o.OrderDetails).FirstOrDefault(o => o.Id == id && o.UserId == customer);
            return order == null ? RedirectToAction("History") : View(order);
        }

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
            ViewBag.Admin = user.Role == "Admin";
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
            var paid = mine.Any(x => x.PaidAt != null);
            return Json(new { success = true, message = lang["Đã hủy đơn hàng thành công."] + (paid ? " " + lang["Cửa hàng sẽ hoàn lại tiền cho bạn."] : "") });
        }
    }
}
