using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;
using WebBanSach.Services;

using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace WebBanSach.Controllers
{
    /// <summary>
    /// Mọi trang trong khu quản trị đều kiểm tra quyền Admin tại một chỗ (OnActionExecutionAsync).
    /// Bản gốc kiểm tra riêng từng hàm và bỏ sót duyệt đơn, nhà cung cấp, chi tiết phiếu nhập.
    /// </summary>
    [Authorize]
    public class AdminController(ApplicationDbContext db, UserManager<ApplicationUser> users, IConfiguration config, IWebHostEnvironment env, Lang lang, BookSuggest suggest) : Controller
    {
        public override async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
        {
            var user = await users.GetUserAsync(User);
            if (user?.Role != "Admin") context.Result = RedirectToAction("Index", "Home");
            else await next();
        }

        public ActionResult Index()
        {
            ViewBag.TotalBooks = db.Books.Count();
            ViewBag.TotalUsers = db.Users.Count();
            ViewBag.TotalOrders = db.Orders.Count();
            return View();
        }

        // ===== Sách =====
        public ActionResult Books(int page = 1)
        {
            const int pageSize = 100;
            ViewBag.TotalPages = Math.Max(1, (int)Math.Ceiling(db.Books.Count() / (double)pageSize));
            ViewBag.CurrentPage = page = Math.Clamp(page, 1, (int)ViewBag.TotalPages);
            return View(db.Books.AsNoTracking().Include(b => b.Category).OrderBy(b => b.Id)
                .Skip((page - 1) * pageSize).Take(pageSize).ToList());
        }

        public ActionResult Create_book()
        {
            DanhSachTheLoai();
            return View();
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Create_book(Book book, IFormFile imageFile)
        {
            KiemTraSach(book);
            if (ModelState.IsValid && LuuAnh(imageFile, out var url))
            {
                var moi = new Book
                {
                    Title = book.Title, Author = book.Author, Description = book.Description, Price = book.Price,
                    Stock = book.Stock, CategoryId = book.CategoryId,
                    ImageUrl = url ?? "/Asset/images/DefaultBook.png"
                };
                db.Books.Add(moi);
                db.SaveChanges();
                moi.ISBN = "BOOK-" + moi.Id; // đánh giá của khách nối với sách qua mã này
                db.SaveChanges();
                suggest.Clear();
                return RedirectToAction("Books");
            }
            DanhSachTheLoai(book.CategoryId);
            return View(book);
        }

        public ActionResult Edit_book(int id)
        {
            var book = db.Books.Include(b => b.Category).FirstOrDefault(x => x.Id == id);
            if (book == null) return NotFound();
            DanhSachTheLoai(book.CategoryId);
            return View(book);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Edit_book(Book book, IFormFile imageFile)
        {
            var existing = db.Books.Find(book.Id);
            if (existing == null) return RedirectToAction("Books");
            KiemTraSach(book);
            if (ModelState.IsValid && LuuAnh(imageFile, out var url))
            {
                existing.Title = book.Title;
                existing.Description = book.Description;
                existing.Author = book.Author;
                existing.Price = book.Price;
                existing.Stock = book.Stock;
                existing.CategoryId = book.CategoryId;
                var old = existing.ImageUrl;
                if (url != null) existing.ImageUrl = url;
                db.SaveChanges();
                suggest.Clear();
                // Chỉ xoá ảnh do người dùng tải lên, không đụng ảnh có sẵn của giao diện
                if (url != null && old?.StartsWith("/uploads/") == true)
                    System.IO.File.Delete(Path.Combine(ThuMucAnh, Path.GetFileName(old)));
                return RedirectToAction("Books");
            }
            DanhSachTheLoai(book.CategoryId);
            book.ImageUrl = existing.ImageUrl;
            book.Category = db.Categories.Find(book.CategoryId) ?? new Category();
            return View(book);
        }

        public ActionResult Delete_book(int id)
        {
            var book = db.Books.Include(b => b.Category).FirstOrDefault(b => b.Id == id);
            return book == null ? NotFound() : View(book);
        }

        [HttpPost, ActionName("Delete_book"), ValidateAntiForgeryToken]
        public ActionResult Delete_book_confirmed(int id)
        {
            if (db.OrderDetails.Any(o => o.BookId == id))
            {
                TempData["ErrorMessage"] = lang["Không thể xóa sách vì sách đang được sử dụng trong đơn hàng."];
                return RedirectToAction("Delete_book", new { id });
            }
            db.Books.Where(b => b.Id == id).ExecuteDelete();
            suggest.Clear();
            return RedirectToAction("Books");
        }

        // ===== Người dùng =====
        public ActionResult Users() => View(db.Users.AsNoTracking().ToList());

        public ActionResult Create_user() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<ActionResult> Create_user(string userName, string fullName, string email, string password, string role)
        {
            var user = new ApplicationUser { UserName = userName, FullName = fullName, Email = email, Role = role };
            if (string.IsNullOrWhiteSpace(fullName)) ModelState.AddModelError("FullName", lang["Vui lòng nhập họ tên."]);
            else if (string.IsNullOrEmpty(password)) ModelState.AddModelError("PasswordHash", lang["Vui lòng nhập mật khẩu."]);
            else
            {
                var result = await users.CreateAsync(user, password);
                if (result.Succeeded) return RedirectToAction("Users");
                var loi = result.Errors.First();
                ModelState.AddModelError(loi.Code.StartsWith("Password") ? "PasswordHash" : "UserName", loi.Description);
            }
            return View(user);
        }

        public async Task<ActionResult> Edit_user(string id)
        {
            var user = await users.FindByIdAsync(id ?? "");
            return user == null ? NotFound() : View(user);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<ActionResult> Edit_user(string id, string userName, string fullName, string email, string role)
        {
            var user = await users.FindByIdAsync(id ?? "");
            if (user == null) return NotFound();
            if (user.Id == users.GetUserId(User) && role != "Admin")
            {
                ModelState.AddModelError("Role", lang["Không thể tự bỏ quyền quản lý của chính mình."]);
                return View(user);
            }
            user.UserName = userName;
            user.FullName = fullName;
            user.Email = email;
            user.Role = role;
            if (string.IsNullOrWhiteSpace(fullName)) ModelState.AddModelError("FullName", lang["Vui lòng nhập họ tên."]);
            else
            {
                var result = await users.UpdateAsync(user);
                if (result.Succeeded) return RedirectToAction("Users");
                ModelState.AddModelError("UserName", result.Errors.First().Description);
            }
            return View(user);
        }

        public ActionResult Delete_user(string id)
        {
            var user = db.Users.FirstOrDefault(x => x.Id == id);
            return user == null ? NotFound() : View(user);
        }

        [HttpPost, ActionName("Delete"), ValidateAntiForgeryToken]
        public ActionResult Delete_user_confirmed(string id)
        {
            if (id == users.GetUserId(User))
            {
                TempData["ErrorMessage"] = lang["Không thể xoá tài khoản đang đăng nhập."];
                return RedirectToAction("Delete_user", new { id });
            }
            db.UserMaps.Where(m => m.AppUserId == id).ExecuteDelete();
            db.Users.Where(u => u.Id == id).ExecuteDelete();
            return RedirectToAction("Users");
        }

        // ===== Đơn hàng =====
        public ActionResult Orders() => View(db.Orders.AsNoTracking().Include(o => o.OrderDetails).ToList());

        public ActionResult Create_order() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Create_order(Order order)
        {
            if (!ModelState.IsValid) return View(order);
            db.Orders.Add(new Order { UserId = order.UserId, OrderDate = order.OrderDate, Status = order.Status });
            db.SaveChanges();
            return RedirectToAction("Orders");
        }

        public ActionResult Edit_order(int id)
        {
            var order = db.Orders.Find(id);
            return order == null ? NotFound() : View(order);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult Edit_order(Order order)
        {
            if (!ModelState.IsValid) return View(order);
            var existing = db.Orders.Find(order.Id);
            if (existing == null) return NotFound();
            if (existing.Status == "2" && order.Status != "2")
            {
                ModelState.AddModelError("Status", lang["Đơn đã huỷ thì không mở lại được."]);
                return View(order);
            }
            var huy = existing.Status != "2" && order.Status == "2";
            using var tran = db.Database.BeginTransaction();
            existing.UserId = order.UserId;
            existing.OrderDate = order.OrderDate;
            existing.Status = order.Status;
            db.SaveChanges();
            if (huy) db.ReturnStock(existing.Id);
            tran.Commit();
            return RedirectToAction("Orders");
        }

        public ActionResult Delete_order(int id)
        {
            var order = db.Orders.Find(id);
            return order == null ? NotFound() : View(order);
        }

        [HttpPost, ActionName("Delete_order"), ValidateAntiForgeryToken]
        public ActionResult Delete_order_confirned(int id)
        {
            using var tran = db.Database.BeginTransaction();
            if (db.Orders.Any(o => o.Id == id && o.Status == "0")) db.ReturnStock(id); // đơn chưa giao thì trả sách về kho
            db.Orders.Where(o => o.Id == id).ExecuteDelete(); // database tự xoá chi tiết đơn
            tran.Commit();
            return RedirectToAction("Orders");
        }

        public ActionResult ConfirmOrder(int id)
        {
            var order = db.Orders.Find(id);
            if (order == null) return NotFound();
            if (order.Status == "0")
            {
                order.Status = "1";
                db.SaveChanges();
            }
            return RedirectToAction("Orders");
        }

        // ===== Phiếu nhập =====
        public ActionResult PhieuNhaps() => View(db.PhieuNhaps.AsNoTracking().Include(p => p.NhaCungCap).ToList());

        public ActionResult ChiTietPhieuNhap(int id)
        {
            var phieu = db.PhieuNhaps.AsNoTracking().Include(p => p.NhaCungCap)
                .Include(p => p.ChiTietPhieuNhaps).ThenInclude(c => c.Book).FirstOrDefault(p => p.Id == id);
            return phieu == null ? NotFound() : View(phieu);
        }

        public ActionResult CreatePhieuNhap()
        {
            DanhSachNhaCungCap();
            return View(new PhieuNhap { NgayNhap = DateTime.Now });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult CreatePhieuNhap(PhieuNhap phieuNhap)
        {
            KiemTraPhieuNhap(phieuNhap);
            if (ModelState.IsValid)
            {
                var phieu = new PhieuNhap { NgayNhap = phieuNhap.NgayNhap, NhaCungCapId = phieuNhap.NhaCungCapId };
                db.PhieuNhaps.Add(phieu);
                db.SaveChanges();
                return RedirectToAction("AddChiTietPhieuNhap", new { phieuNhapId = phieu.Id });
            }
            DanhSachNhaCungCap(phieuNhap.NhaCungCapId);
            return View(phieuNhap);
        }

        public ActionResult EditPhieuNhap(int id)
        {
            var phieu = db.PhieuNhaps.Find(id);
            if (phieu == null) return NotFound();
            DanhSachNhaCungCap(phieu.NhaCungCapId);
            return View(phieu);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult EditPhieuNhap(PhieuNhap phieuNhap)
        {
            KiemTraPhieuNhap(phieuNhap);
            if (ModelState.IsValid)
            {
                var phieu = db.PhieuNhaps.Find(phieuNhap.Id);
                if (phieu == null) return NotFound();
                phieu.NgayNhap = phieuNhap.NgayNhap;
                phieu.NhaCungCapId = phieuNhap.NhaCungCapId;
                db.SaveChanges();
                return RedirectToAction("PhieuNhaps");
            }
            DanhSachNhaCungCap(phieuNhap.NhaCungCapId);
            return View(phieuNhap);
        }

        public ActionResult DeletePhieuNhap(int id)
        {
            var phieu = db.PhieuNhaps.Include(p => p.NhaCungCap).FirstOrDefault(p => p.Id == id);
            return phieu == null ? NotFound() : View(phieu);
        }

        [HttpPost, ActionName("DeletePhieuNhap"), ValidateAntiForgeryToken]
        public ActionResult DeletePhieuNhapConfirmed(int id)
        {
            db.PhieuNhaps.Where(p => p.Id == id).ExecuteDelete();
            return RedirectToAction("PhieuNhaps");
        }

        public ActionResult SearchBooks(string term) =>
            Json(db.Books.Where(b => b.Title.Contains(term ?? "")).OrderBy(b => b.Id).Take(20).Select(b => new { b.Id, b.Title }).ToList());

        public ActionResult AddChiTietPhieuNhap(int phieuNhapId)
        {
            if (!db.PhieuNhaps.Any(p => p.Id == phieuNhapId)) return NotFound();
            ViewBag.PhieuNhapId = phieuNhapId;
            return View(new ChiTietPhieuNhap { PhieuNhapId = phieuNhapId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult AddChiTietPhieuNhap(ChiTietPhieuNhap ct)
        {
            if (!db.PhieuNhaps.Any(p => p.Id == ct.PhieuNhapId)) return NotFound();
            if (!db.Books.Any(b => b.Id == ct.BookId)) Loi("BookId", lang["Vui lòng chọn sách."]);
            if (ct.SoLuong is < 1 or > 100_000) Loi("SoLuong", lang["Số lượng phải từ 1 trở lên."]);
            if (ct.DonGiaNhap is < 0 or > MaxPrice || CoLoi("DonGiaNhap")) Loi("DonGiaNhap", lang["Giá không hợp lệ."]);
            if (ModelState.IsValid)
            {
                using var tran = db.Database.BeginTransaction();
                db.ChiTietPhieuNhaps.Add(new ChiTietPhieuNhap
                {
                    PhieuNhapId = ct.PhieuNhapId, BookId = ct.BookId, SoLuong = ct.SoLuong, DonGiaNhap = ct.DonGiaNhap
                });
                db.SaveChanges();
                db.AddStock(ct.BookId, ct.SoLuong);
                tran.Commit();
                TempData["SuccessMessage"] = lang["Đã thêm chi tiết cho phiếu nhập."];
                return RedirectToAction("AddChiTietPhieuNhap", new { phieuNhapId = ct.PhieuNhapId });
            }
            ViewBag.PhieuNhapId = ct.PhieuNhapId;
            return View(ct);
        }

        // ===== Nhà cung cấp =====
        public ActionResult NhaCungCaps() => View(db.NhaCungCaps.AsNoTracking().ToList());

        public ActionResult CreateNhaCungCap() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult CreateNhaCungCap(NhaCungCap ncc)
        {
            KiemTraNhaCungCap(ncc);
            if (!ModelState.IsValid) return View(ncc);
            db.NhaCungCaps.Add(new NhaCungCap { TenNhaCungCap = ncc.TenNhaCungCap, DiaChi = ncc.DiaChi, SoDienThoai = ncc.SoDienThoai });
            db.SaveChanges();
            return RedirectToAction("NhaCungCaps");
        }

        public ActionResult EditNhaCungCap(int id)
        {
            var ncc = db.NhaCungCaps.Find(id);
            return ncc == null ? NotFound() : View(ncc);
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult EditNhaCungCap(NhaCungCap ncc)
        {
            KiemTraNhaCungCap(ncc);
            if (!ModelState.IsValid) return View(ncc);
            var existing = db.NhaCungCaps.Find(ncc.Id);
            if (existing == null) return NotFound();
            existing.TenNhaCungCap = ncc.TenNhaCungCap;
            existing.DiaChi = ncc.DiaChi;
            existing.SoDienThoai = ncc.SoDienThoai;
            db.SaveChanges();
            return RedirectToAction("NhaCungCaps");
        }

        public ActionResult DeleteNhaCungCap(int id)
        {
            var ncc = db.NhaCungCaps.Find(id);
            return ncc == null ? NotFound() : View(ncc);
        }

        [HttpPost, ActionName("DeleteNhaCungCap"), ValidateAntiForgeryToken]
        public ActionResult DeleteNhaCungCapConfirmed(int id)
        {
            db.NhaCungCaps.Where(n => n.Id == id).ExecuteDelete(); // như bản gốc: xoá luôn phiếu nhập của họ
            return RedirectToAction("NhaCungCaps");
        }

        // ===== Dùng chung =====
        private const decimal MaxPrice = 1_000_000_000;

        /// <summary>Thay thông báo mặc định (tiếng Anh) của một ô bằng thông báo theo ngôn ngữ đang chọn.</summary>
        private void Loi(string key, string text)
        {
            if (ModelState.TryGetValue(key, out var o)) o.Errors.Clear();
            ModelState.AddModelError(key, text);
        }

        private bool CoLoi(string key) => ModelState.TryGetValue(key, out var o) && o.Errors.Count > 0;

        private void KiemTraSach(Book book)
        {
            if (string.IsNullOrWhiteSpace(book.Title) || book.Title.Length > 400) Loi("Title", lang["Tiêu đề phải có từ 1 đến 400 ký tự."]);
            if (book.Author?.Length > 200) Loi("Author", lang["Tên tác giả tối đa 200 ký tự."]);
            if (book.Price is < 0 or > MaxPrice || CoLoi("Price")) Loi("Price", lang["Giá không hợp lệ."]);
            if (book.Stock < 0 || CoLoi("Stock")) Loi("Stock", lang["Số lượng không hợp lệ."]);
            if (!db.Categories.Any(c => c.Id == book.CategoryId)) Loi("CategoryId", lang["Vui lòng chọn thể loại."]);
        }

        private void KiemTraPhieuNhap(PhieuNhap phieu)
        {
            if (!db.NhaCungCaps.Any(n => n.Id == phieu.NhaCungCapId)) Loi("NhaCungCapId", lang["Vui lòng chọn nhà cung cấp."]);
            if (phieu.NgayNhap.Year < 1900 || CoLoi("NgayNhap")) Loi("NgayNhap", lang["Ngày không hợp lệ."]);
        }

        private void KiemTraNhaCungCap(NhaCungCap ncc)
        {
            if (string.IsNullOrWhiteSpace(ncc.TenNhaCungCap)) Loi("TenNhaCungCap", lang["Vui lòng nhập tên nhà cung cấp."]);
        }

        private void DanhSachTheLoai(int? chon = null) =>
            ViewBag.CategoryId = new SelectList(db.Categories.AsNoTracking().ToList().Select(c => new { c.Id, Name = lang[c.Name] }), "Id", "Name", chon);

        private void DanhSachNhaCungCap(int? chon = null) =>
            ViewBag.NhaCungCapId = new SelectList(db.NhaCungCaps.AsNoTracking().ToList(), "Id", "TenNhaCungCap", chon);

        private string ThuMucAnh => config["Uploads:Path"] ?? Path.Combine(env.WebRootPath, "uploads");

        /// <summary>Lưu ảnh tải lên. Không chọn ảnh thì vẫn trả true và url = null.</summary>
        private bool LuuAnh(IFormFile file, out string url)
        {
            url = null;
            if (file == null || file.Length == 0) return true;
            var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
            if (ext is not (".jpg" or ".jpeg" or ".png" or ".gif"))
            {
                ModelState.AddModelError("imageFile", lang["Vui lòng chọn file ảnh có định dạng .jpg, .jpeg, .png hoặc .gif."]);
                return false;
            }
            Directory.CreateDirectory(ThuMucAnh);
            var name = Guid.NewGuid() + ext;
            using (var stream = System.IO.File.Create(Path.Combine(ThuMucAnh, name))) file.CopyTo(stream);
            url = "/uploads/" + name;
            return true;
        }
    }
}
