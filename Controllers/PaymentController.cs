using System.Globalization;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;
using WebBanSach.Services;

namespace WebBanSach.Controllers
{
    public class PaymentController(ApplicationDbContext db, UserManager<ApplicationUser> users, Vnpay vnpay, Lang lang, ILogger<PaymentController> log) : Controller
    {
        /// <summary>Trả tiền cho đơn đang chờ, kể cả khi lần trước không thành công.</summary>
        [Authorize, HttpPost]
        public ActionResult Pay(int id)
        {
            var customer = db.GetCustomerId(users.GetUserId(User));
            var order = db.Orders.AsNoTracking().Include(o => o.OrderDetails).FirstOrDefault(o => o.Id == id && o.UserId == customer);
            if (order == null) return NotFound();
            if (vnpay.IsEnabled && order.Status == "0" && order.State() == Payments.Waiting && DateTime.Now < order.OrderDate + Payments.HoldTime)
                return Redirect(vnpay.CreateUrl(order, Url.Action("VnpayReturn", "Payment", null, Request.Scheme), HttpContext.Connection.RemoteIpAddress, lang.IsVi));
            TempData["OrderMessage"] = lang["Đơn này không còn chờ thanh toán."];
            return RedirectToAction("Detail", "Order", new { id });
        }

        /// <summary>
        /// VNPAY đưa khách quay về đây. Dữ liệu có chữ ký giống như IPN nên cũng ghi nhận luôn,
        /// phòng khi IPN chưa được khai báo hoặc tới chậm. Ghi hai lần không sao vì Record chỉ nhận lần đầu.
        /// </summary>
        [HttpGet]
        public ActionResult VnpayReturn()
        {
            var (code, _) = Record();
            var id = Vnpay.OrderId(Request.Query);
            if (code is not ("00" or "02"))
            {
                TempData["OrderMessage"] = lang["Không xác nhận được kết quả thanh toán. Bạn xem lại đơn hàng, nếu đã bị trừ tiền thì liên hệ cửa hàng."];
                return RedirectToAction("History", "Order");
            }
            if (Succeeded) return RedirectToAction("ThankYou", "Order", new { id });
            TempData["OrderMessage"] = lang["Thanh toán chưa thành công:"] + " " + lang[Reason(Request.Query["vnp_ResponseCode"])];
            return RedirectToAction("Detail", "Order", new { id });
        }

        /// <summary>Máy chủ VNPAY gọi vào để báo kết quả, không phụ thuộc trình duyệt của khách.</summary>
        [HttpGet]
        public ActionResult VnpayIpn()
        {
            try
            {
                var (code, message) = Record();
                return Json(new { RspCode = code, Message = message });
            }
            catch (Exception e)
            {
                log.LogError(e, "Lỗi khi nhận kết quả VNPAY");
                return Json(new { RspCode = "99", Message = "Unknown error" }); // VNPAY sẽ gọi lại sau
            }
        }

        private bool Succeeded => Request.Query["vnp_ResponseCode"] == "00" && Request.Query["vnp_TransactionStatus"] == "00";

        /// <summary>Kiểm tra và ghi nhận kết quả. Mã trả về theo tài liệu IPN của VNPAY.</summary>
        private (string Code, string Message) Record()
        {
            if (!vnpay.IsValid(Request.Query)) return ("97", "Invalid signature");
            var id = Vnpay.OrderId(Request.Query);
            var order = db.Orders.AsNoTracking().Include(o => o.OrderDetails).FirstOrDefault(o => o.Id == id);
            if (order == null) return ("01", "Order not found");
            if (Request.Query["vnp_Amount"] != ((long)(order.Total() * 100)).ToString(CultureInfo.InvariantCulture)) return ("04", "Invalid amount");
            var number = Request.Query["vnp_TransactionNo"].ToString();
            if (!Succeeded) return order.PaidAt != null ? ("02", "Order already confirmed") : ("00", "Confirm Success");
            // Đơn đã huỷ mà tiền vẫn tới thì vẫn ghi nhận, trang quản lý sẽ hiện "Cần hoàn tiền"
            var saved = db.Orders.Where(o => o.Id == id && o.PaidAt == null).ExecuteUpdate(s => s
                .SetProperty(o => o.PaidAt, DateTime.Now).SetProperty(o => o.PaymentRef, number).SetProperty(o => o.PaymentMethod, Payments.Vnpay));
            if (saved == 1) return ("00", "Confirm Success");
            if (order.PaidAt != null && order.PaymentRef != number)
                log.LogWarning("Đơn {Id} được trả tiền hai lần, giao dịch VNPAY thứ hai là {Number}", id, number);
            return ("02", "Order already confirmed");
        }

        private static string Reason(string code) => code switch
        {
            "24" => "bạn đã huỷ giao dịch.",
            "11" => "đã hết thời gian chờ thanh toán.",
            "51" => "tài khoản không đủ số dư.",
            "12" => "thẻ hoặc tài khoản đang bị khoá.",
            "13" => "nhập sai mã OTP.",
            "65" => "tài khoản đã vượt hạn mức giao dịch trong ngày.",
            "75" => "ngân hàng đang bảo trì.",
            _ => "ngân hàng từ chối giao dịch."
        };
    }
}
