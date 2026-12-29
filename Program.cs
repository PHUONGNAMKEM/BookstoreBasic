using System.Globalization;
using System.Text.Encodings.Web;
using System.Text.Unicode;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.WebEncoders;
using Microsoft.Extensions.FileProviders;
using WebBanSach.Models;
using WebBanSach.Services;

// Số và ngày hiển thị giống nhau trên Windows lẫn Linux
CultureInfo.DefaultThreadCurrentCulture = CultureInfo.DefaultThreadCurrentUICulture = new CultureInfo("en-US");

var builder = WebApplication.CreateBuilder(args);
builder.Services.AddControllersWithViews()
    .AddJsonOptions(o => o.JsonSerializerOptions.PropertyNamingPolicy = null);
builder.Services.AddDbContext<ApplicationDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddIdentity<ApplicationUser, IdentityRole>(o =>
{
    o.Password.RequiredLength = 6;
    o.Password.RequireDigit = true;
    o.Password.RequireLowercase = o.Password.RequireUppercase = o.Password.RequireNonAlphanumeric = false;
    o.Lockout.MaxFailedAccessAttempts = 10;
}).AddEntityFrameworkStores<ApplicationDbContext>().AddErrorDescriber<LangIdentityErrors>();
builder.Services.ConfigureApplicationCookie(o =>
{
    o.Cookie.Name = "bookstore.auth";
    o.LoginPath = "/Account/Login";
    o.AccessDeniedPath = "/";
});
builder.Services.AddDistributedMemoryCache();
builder.Services.AddSession(o =>
{
    o.IdleTimeout = TimeSpan.FromMinutes(30);
    o.Cookie.Name = "bookstore.session";
    o.Cookie.IsEssential = true;
    o.Cookie.SameSite = SameSiteMode.Lax;
});
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<Lang>();
builder.Services.AddSingleton<BookSuggest>();
builder.Services.AddSingleton<Vnpay>();
builder.Services.AddHostedService<UnpaidOrderCleaner>();
builder.Services.AddHttpClient<ChatBot>(c => c.Timeout = TimeSpan.FromSeconds(25));
// Mỗi địa chỉ được gửi 10 tin liền nhau, sau đó 3 tin một phút, để một người không dùng hết lượt miễn phí
builder.Services.AddRateLimiter(o =>
{
    o.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    o.AddPolicy("chat", context => RateLimitPartition.GetTokenBucketLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "", _ => new TokenBucketRateLimiterOptions
        {
            TokenLimit = 10, TokensPerPeriod = 1, ReplenishmentPeriod = TimeSpan.FromSeconds(20), QueueLimit = 0
        }));
});
// Giữ nguyên chữ tiếng Việt trong HTML thay vì đổi thành mã &#x...;
builder.Services.Configure<WebEncoderOptions>(o => o.TextEncoderSettings = new TextEncoderSettings(UnicodeRanges.All));
var keys = builder.Configuration["DataProtection:Path"];
if (!string.IsNullOrEmpty(keys))
    builder.Services.AddDataProtection().SetApplicationName("bookstore").PersistKeysToFileSystem(new DirectoryInfo(keys));

var app = builder.Build();
Lang.Load(app.Environment.ContentRootPath);
app.UseForwardedHeaders(new ForwardedHeadersOptions
{
    ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto
});
if (!app.Environment.IsDevelopment()) app.UseExceptionHandler("/loi");
app.UseStaticFiles();
// Trên server, ảnh tải lên nằm ngoài thư mục app để không mất khi deploy
var uploads = app.Configuration["Uploads:Path"];
if (!string.IsNullOrEmpty(uploads))
    app.UseStaticFiles(new StaticFileOptions { FileProvider = new PhysicalFileProvider(uploads), RequestPath = "/uploads" });
// Trang không có, yêu cầu sai: hiện trang báo lỗi có menu thay vì trang trắng. Không áp dụng cho API, ảnh, AJAX.
app.UseWhen(c => c.Request.Headers.Accept.ToString().Contains("text/html") && !c.Request.Path.StartsWithSegments("/api"),
    branch => branch.UseStatusCodePagesWithReExecute("/Home/Loi"));
app.UseRouting();
app.UseAuthentication();
app.UseAuthorization();
app.UseSession();
app.UseRateLimiter();

app.MapGet("/health", async (ApplicationDbContext db) =>
    await db.Database.CanConnectAsync() ? Results.Ok("ok") : Results.StatusCode(503));
app.MapGet("/lang/{code}", Lang.Switch);
app.Map("/loi", (Lang lang) => Results.Content(lang["Có lỗi xảy ra. Vui lòng quay lại sau."], "text/plain; charset=utf-8", statusCode: 500));
app.MapControllerRoute("Default", "{controller=Home}/{action=Index}/{id?}");

// Tạo tài khoản quản lý từ biến môi trường Admin__Username, Admin__Password (chỉ khi chưa có)
string adminName = app.Configuration["Admin:Username"], adminPass = app.Configuration["Admin:Password"];
if (!string.IsNullOrEmpty(adminName) && !string.IsNullOrEmpty(adminPass))
{
    using var scope = app.Services.CreateScope();
    var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
    if (await users.FindByNameAsync(adminName) == null)
    {
        var result = await users.CreateAsync(new ApplicationUser { UserName = adminName, FullName = "Quản lý", Role = "Admin" }, adminPass);
        if (!result.Succeeded) throw new Exception("Không tạo được tài khoản quản lý: " + string.Join(" ", result.Errors.Select(e => e.Description)));
    }
}
// Nạp sẵn danh sách gợi ý để người tìm đầu tiên không phải chờ
app.Lifetime.ApplicationStarted.Register(() => Task.Run(app.Services.GetRequiredService<BookSuggest>().Load));
app.Run();
