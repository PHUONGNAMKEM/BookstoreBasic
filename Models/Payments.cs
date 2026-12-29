using Microsoft.EntityFrameworkCore;

namespace WebBanSach.Models
{
    /// <summary>Tình trạng tiền của đơn hàng và nơi giao.</summary>
    public static class Payments
    {
        public const string Cod = "COD", Vnpay = "VNPAY";

        /// <summary>Đơn VNPAY chưa trả tiền được giữ trong khoảng này, sau đó tự huỷ và trả sách về kho.</summary>
        public static readonly TimeSpan HoldTime = TimeSpan.FromHours(24);

        // Tên tình trạng, dùng để lọc ở trang quản lý. Lời hiển thị nằm ở Views/Shared/_PaymentStatus.cshtml và Text bên dưới.
        public const string Waiting = "waiting", Collect = "collect", Paid = "paid", Refund = "refund", Refunded = "refunded", None = "none";
        public static readonly string[] States = [Collect, Waiting, Paid, Refund, Refunded];

        public static string State(this Order o) =>
            o.RefundedAt != null ? Refunded
            : o.PaidAt != null ? (o.Status == "2" ? Refund : Paid)
            : o.Status == "2" ? None
            : o.PaymentMethod == Vnpay ? Waiting : Collect;

        public static string Text(string state) => state switch
        {
            Waiting => "Chờ thanh toán",
            Collect => "Chưa thu tiền",
            Paid => "Đã thanh toán",
            Refund => "Cần hoàn tiền",
            Refunded => "Đã hoàn tiền",
            _ => "Không thu tiền"
        };

        public static string MethodText(string method) => method == Vnpay ? "VNPAY" : "Trả tiền khi nhận hàng";

        /// <summary>Lọc trong database, cùng cách chia với State ở trên.</summary>
        public static IQueryable<Order> InState(this IQueryable<Order> orders, string state) => state switch
        {
            Refunded => orders.Where(o => o.RefundedAt != null),
            Refund => orders.Where(o => o.RefundedAt == null && o.PaidAt != null && o.Status == "2"),
            Paid => orders.Where(o => o.RefundedAt == null && o.PaidAt != null && o.Status != "2"),
            Waiting => orders.Where(o => o.PaidAt == null && o.Status != "2" && o.PaymentMethod == Vnpay),
            Collect => orders.Where(o => o.PaidAt == null && o.Status != "2" && o.PaymentMethod != Vnpay),
            _ => orders
        };

        /// <summary>Đơn cần chuẩn bị và giao: đang xử lý, trừ đơn còn chờ khách trả tiền qua VNPAY.</summary>
        public static IQueryable<Order> ToDeliver(this IQueryable<Order> orders) =>
            orders.Where(o => o.Status == "0" && (o.PaidAt != null || o.PaymentMethod != Vnpay));

        public static decimal Total(this Order o) => o.OrderDetails.Sum(d => d.UnitPrice * d.Quantity);

        public static decimal Total(this IQueryable<Order> orders) =>
            orders.SelectMany(o => o.OrderDetails).Sum(d => (decimal?)(d.UnitPrice * d.Quantity)) ?? 0;

        /// <summary>Huỷ đơn VNPAY quá hạn trả tiền. Chờ thêm nửa tiếng để giao dịch bắt đầu sát giờ kịp báo về.</summary>
        public static int CancelUnpaid(this ApplicationDbContext db)
        {
            var limit = DateTime.Now - HoldTime - TimeSpan.FromMinutes(30);
            var late = db.Orders.InState(Waiting).Where(o => o.Status == "0" && o.OrderDate < limit);
            var count = 0;
            foreach (var id in late.Select(o => o.Id).ToList())
            {
                using var tran = db.Database.BeginTransaction();
                // Kiểm tra lại ngay trong câu cập nhật, phòng khi khách vừa trả tiền
                if (late.Where(o => o.Id == id).ExecuteUpdate(s => s.SetProperty(o => o.Status, "2")) == 0) continue;
                db.ReturnStock(id);
                tran.Commit();
                count++;
            }
            return count;
        }

        /// <summary>34 tỉnh, thành phố (từ 01/07/2025).</summary>
        public static readonly string[] Cities =
        [
            "Hà Nội", "TP. Hồ Chí Minh", "Đà Nẵng", "Hải Phòng", "Cần Thơ", "Huế",
            "An Giang", "Bắc Ninh", "Cà Mau", "Cao Bằng", "Đắk Lắk", "Điện Biên", "Đồng Nai", "Đồng Tháp", "Gia Lai", "Hà Tĩnh",
            "Hưng Yên", "Khánh Hòa", "Lai Châu", "Lạng Sơn", "Lào Cai", "Lâm Đồng", "Nghệ An", "Ninh Bình", "Phú Thọ", "Quảng Ngãi",
            "Quảng Ninh", "Quảng Trị", "Sơn La", "Tây Ninh", "Thái Nguyên", "Thanh Hóa", "Tuyên Quang", "Vĩnh Long"
        ];
    }
}
