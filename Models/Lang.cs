using System.Globalization;
using System.Text.Json;

namespace WebBanSach.Models
{
    /// <summary>
    /// Song ngữ Việt - Anh. Trong view: @L["Giỏ hàng"], @L.Money(25000), @L.Date(ngay).
    /// Khoá là câu gốc trong giao diện. Bản dịch nằm ở i18n/vi.json và i18n/en.json, không có thì hiện câu gốc.
    /// Chỉ đổi chữ, không đổi CurrentCulture, để số nhập trong form luôn được đọc giống nhau ở cả hai ngôn ngữ.
    /// </summary>
    public class Lang(IHttpContextAccessor accessor)
    {
        public const string CookieName = "lang";
        private static readonly Dictionary<string, Dictionary<string, string>> Texts = new();
        private static readonly CultureInfo Vi = new("vi-VN"), En = new("en-US");

        public static void Load(string root)
        {
            foreach (var code in new[] { "vi", "en" })
                Texts[code] = JsonSerializer.Deserialize<Dictionary<string, string>>(
                    File.ReadAllText(Path.Combine(root, "i18n", code + ".json")));
        }

        /// <summary>"vi" hoặc "en": theo lựa chọn đã lưu, chưa chọn thì theo ngôn ngữ của trình duyệt.</summary>
        public string Code { get; } = Detect(accessor.HttpContext?.Request);

        public bool IsVi => Code == "vi";

        public string this[string key] => key != null && Texts[Code].TryGetValue(key, out var text) ? text : key;

        public string Money(double? value) => Money((decimal)(value ?? 0));

        public string Money(decimal value) =>
            IsVi ? value.ToString("N0", Vi) + "₫" : value.ToString("N0", En) + "\u00A0VND";

        public string Date(DateTime? value) =>
            value?.ToString(IsVi ? "dd/MM/yyyy" : "MMM d, yyyy", IsVi ? Vi : En);

        private static string Detect(HttpRequest request)
        {
            var saved = request?.Cookies[CookieName];
            if (saved is "vi" or "en") return saved;
            var first = request?.GetTypedHeaders().AcceptLanguage.OrderByDescending(x => x.Quality ?? 1).FirstOrDefault();
            return first == null || first.Value.StartsWith("vi", StringComparison.OrdinalIgnoreCase) ? "vi" : "en";
        }

        /// <summary>/lang/en?returnUrl=/Home/menu: lưu lựa chọn rồi quay lại trang đang xem.</summary>
        public static IResult Switch(string code, string returnUrl, HttpContext context)
        {
            if (code is "vi" or "en")
                context.Response.Cookies.Append(CookieName, code, new CookieOptions
                {
                    MaxAge = TimeSpan.FromDays(365), IsEssential = true, HttpOnly = true,
                    SameSite = SameSiteMode.Lax, Secure = context.Request.IsHttps
                });
            // Chỉ quay về trang trong web, không nhận địa chỉ ngoài
            var local = returnUrl != null && returnUrl.StartsWith('/') && !returnUrl.StartsWith("//") && !returnUrl.StartsWith("/\\");
            return Results.LocalRedirect(local ? returnUrl : "/");
        }
    }
}
