using System.Net;
using System.Security.Cryptography;
using System.Text;
using WebBanSach.Models;

namespace WebBanSach.Services
{
    /// <summary>
    /// Cổng thanh toán VNPAY (https://sandbox.vnpayment.vn/apis/docs/thanh-toan-pay/pay.html).
    /// Mã website và khoá đọc từ biến môi trường Vnpay__TmnCode, Vnpay__HashSecret. Chưa có thì web chỉ nhận trả tiền khi nhận hàng.
    /// </summary>
    public class Vnpay(IConfiguration config)
    {
        // Giới hạn số tiền của một giao dịch
        public const decimal Min = 5_000, Max = 999_999_999;

        private string TmnCode => config["Vnpay:TmnCode"]?.Trim();
        private string Secret => config["Vnpay:HashSecret"]?.Trim();
        private string PayUrl => config["Vnpay:PayUrl"] ?? "https://sandbox.vnpayment.vn/paymentv2/vpcpay.html";

        public bool IsEnabled => !string.IsNullOrEmpty(TmnCode) && !string.IsNullOrEmpty(Secret);

        /// <summary>Môi trường thử nghiệm: trả bằng thẻ test, không mất tiền thật.</summary>
        public bool IsTest => PayUrl.Contains("sandbox");

        public string CreateUrl(Order order, string returnUrl, IPAddress ip, bool vietnamese)
        {
            var now = DateTime.UtcNow.AddHours(7); // VNPAY tính theo giờ Việt Nam
            var data = new Dictionary<string, string>
            {
                ["vnp_Version"] = "2.1.0",
                ["vnp_Command"] = "pay",
                ["vnp_TmnCode"] = TmnCode,
                ["vnp_Amount"] = ((long)(order.Total() * 100)).ToString(),
                ["vnp_CurrCode"] = "VND",
                // Mỗi lần trả tiền cần một mã khác nhau, nên thêm thời điểm vào sau mã đơn
                ["vnp_TxnRef"] = $"{order.Id}T{DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()}",
                ["vnp_OrderInfo"] = $"Thanh toan don hang {order.Id}",
                ["vnp_OrderType"] = "other",
                ["vnp_Locale"] = vietnamese ? "vn" : "en",
                ["vnp_ReturnUrl"] = returnUrl,
                ["vnp_IpAddr"] = (ip == null || ip.IsIPv4MappedToIPv6 ? ip?.MapToIPv4() : ip)?.ToString() ?? "127.0.0.1",
                ["vnp_CreateDate"] = now.ToString("yyyyMMddHHmmss"),
                ["vnp_ExpireDate"] = now.AddMinutes(15).ToString("yyyyMMddHHmmss")
            };
            var query = Join(data);
            return $"{PayUrl}?{query}&vnp_SecureHash={Sign(query)}";
        }

        /// <summary>Kiểm tra dữ liệu trả về đúng là do VNPAY gửi cho website này.</summary>
        public bool IsValid(IQueryCollection query)
        {
            if (!IsEnabled || query["vnp_TmnCode"] != TmnCode) return false;
            var data = query.Where(x => x.Key.StartsWith("vnp_") && x.Key is not ("vnp_SecureHash" or "vnp_SecureHashType"))
                .ToDictionary(x => x.Key, x => x.Value.ToString());
            return CryptographicOperations.FixedTimeEquals(
                Encoding.ASCII.GetBytes(Sign(Join(data))), Encoding.ASCII.GetBytes(query["vnp_SecureHash"].ToString().ToLowerInvariant()));
        }

        /// <summary>Mã đơn hàng nằm trước chữ T trong vnp_TxnRef.</summary>
        public static int OrderId(IQueryCollection query) =>
            int.TryParse(query["vnp_TxnRef"].ToString().Split('T')[0], out var id) ? id : 0;

        private static string Join(Dictionary<string, string> data) => string.Join('&', data.Where(x => x.Value != "")
            .OrderBy(x => x.Key, StringComparer.Ordinal).Select(x => WebUtility.UrlEncode(x.Key) + "=" + WebUtility.UrlEncode(x.Value)));

        private string Sign(string text) =>
            Convert.ToHexString(HMACSHA512.HashData(Encoding.UTF8.GetBytes(Secret), Encoding.UTF8.GetBytes(text))).ToLowerInvariant();
    }

    /// <summary>Mười phút một lần, huỷ những đơn VNPAY quá hạn trả tiền để sách quay lại kho.</summary>
    public class UnpaidOrderCleaner(IServiceScopeFactory scopes, ILogger<UnpaidOrderCleaner> log) : BackgroundService
    {
        protected override async Task ExecuteAsync(CancellationToken stop)
        {
            using var timer = new PeriodicTimer(TimeSpan.FromMinutes(10));
            do
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    var count = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().CancelUnpaid();
                    if (count > 0) log.LogInformation("Đã huỷ {Count} đơn quá hạn thanh toán", count);
                }
                catch (Exception e) { log.LogError(e, "Không huỷ được đơn quá hạn thanh toán"); }
            } while (await timer.WaitForNextTickAsync(stop));
        }
    }
}
