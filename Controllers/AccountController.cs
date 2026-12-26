using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;

namespace WebBanSach.Controllers
{
    public class AccountController(UserManager<ApplicationUser> users, SignInManager<ApplicationUser> signIn, Lang lang) : Controller
    {
        public ActionResult Register() => View();

        [HttpPost, ValidateAntiForgeryToken]
        public async Task<ActionResult> Register(RegisterViewModel model)
        {
            string loi = null;
            if (string.IsNullOrEmpty(model.Username)) loi = lang["Vui lòng nhập tên đăng nhập."];
            else if (string.IsNullOrWhiteSpace(model.Fullname)) loi = lang["Vui lòng nhập họ tên."];
            else if (string.IsNullOrEmpty(model.Email)) loi = lang["Vui lòng nhập email."];
            else if (!new System.ComponentModel.DataAnnotations.EmailAddressAttribute().IsValid(model.Email)) loi = lang["Email không đúng định dạng."];
            else if (model.Username.Length > 50 || model.Fullname.Length > 100 || model.Email.Length > 100) loi = lang["Thông tin nhập quá dài."];
            else if (string.IsNullOrEmpty(model.Password)) loi = lang["Vui lòng nhập mật khẩu."];
            else if (model.Password.Length < 6) loi = lang["Mật khẩu phải từ 6 ký tự trở lên."];
            if (loi == null)
            {
                var user = new ApplicationUser { UserName = model.Username, FullName = model.Fullname, Email = model.Email, Role = "User" };
                var result = await users.CreateAsync(user, model.Password);
                if (result.Succeeded)
                {
                    await signIn.SignInAsync(user, isPersistent: false);
                    return RedirectToAction("Index", "Home");
                }
                loi = result.Errors.FirstOrDefault()?.Description ?? lang["Đã có lỗi xảy ra khi đăng ký."];
            }
            TempData["RegisterMessage"] = loi;
            return View(model);
        }

        public ActionResult Login(string returnUrl) => View(new LoginViewModel { ReturnUrl = returnUrl });

        [HttpPost]
        public async Task<ActionResult> Login(LoginViewModel model)
        {
            if (string.IsNullOrEmpty(model.Username) || string.IsNullOrEmpty(model.Password))
            {
                TempData["LoginMessage"] = lang["Vui lòng nhập đầy đủ thông tin."];
                return View(model);
            }
            var user = await users.FindByNameAsync(model.Username);
            var ok = user != null && (await signIn.PasswordSignInAsync(user, model.Password, false, lockoutOnFailure: true)).Succeeded;
            if (!ok)
            {
                TempData["LoginMessage"] = lang["Tên đăng nhập hoặc mật khẩu không đúng."];
                return View(model);
            }
            // Quay lại trang khách đang mở dở trước khi bị yêu cầu đăng nhập
            if (Url.IsLocalUrl(model.ReturnUrl)) return Redirect(model.ReturnUrl);
            return user.Role == "Admin" ? RedirectToAction("Index", "Admin") : RedirectToAction("Index", "Cart");
        }

        public async Task<ActionResult> Logout()
        {
            await signIn.SignOutAsync();
            return RedirectToAction("Index", "Home");
        }
    }
}
