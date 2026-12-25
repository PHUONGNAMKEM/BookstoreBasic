using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;

using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace WebBanSach.Controllers
{
    /// <summary>
    /// Mọi trang trong khu quản trị đều kiểm tra quyền Admin tại một chỗ (OnActionExecutionAsync).
    /// Bản gốc kiểm tra riêng từng hàm và bỏ sót duyệt đơn, nhà cung cấp, chi tiết phiếu nhập.
    /// </summary>
    [Authorize]
    public class AdminController(ApplicationDbContext db, UserManager<ApplicationUser> users, IConfiguration config, IWebHostEnvironment env, Lang lang) : Controller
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
            if (ModelState.IsValid && LuuAnh(imageFile, out var url))
            {
                book.ImageUrl = url;
                db.Books.Add(book);
                db.SaveChanges();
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
            if (ModelState.IsValid && LuuAnh(imageFile, out var url))
            {
                existing.Title = book.Title;
                existing.Description = book.Description;
                existing.Author = book.Author;
                existing.Price = book.Price;
                existing.CategoryId = book.CategoryId;
                var old = existing.ImageUrl;
                if (url != null) existing.ImageUrl = url;
                db.SaveChanges();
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
            existing.UserId = order.UserId;
            existing.OrderDate = order.OrderDate;
            existing.Status = order.Status;
            db.SaveChanges();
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
            db.Orders.Where(o => o.Id == id).ExecuteDelete(); // database tự xoá chi tiết đơn
            return RedirectToAction("Orders");
        }

        public ActionResult ConfirmOrder(int id)
        {
            var order = db.Orders.Find(id);
            if (order == null) return NotFound();
            order.Status = "1";
            db.SaveChanges();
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
            ViewBag.PhieuNhapId = phieuNhapId;
            return View(new ChiTietPhieuNhap { PhieuNhapId = phieuNhapId });
        }

        [HttpPost, ValidateAntiForgeryToken]
        public ActionResult AddChiTietPhieuNhap(ChiTietPhieuNhap ct)
        {
            if (ModelState.IsValid && db.Books.Any(b => b.Id == ct.BookId) && db.PhieuNhaps.Any(p => p.Id == ct.PhieuNhapId))
            {
                db.ChiTietPhieuNhaps.Add(new ChiTietPhieuNhap
                {
                    PhieuNhapId = ct.PhieuNhapId, BookId = ct.BookId, SoLuong = ct.SoLuong, DonGiaNhap = ct.DonGiaNhap
                });
                db.SaveChanges();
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
