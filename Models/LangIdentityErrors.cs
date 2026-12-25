using Microsoft.AspNetCore.Identity;

namespace WebBanSach.Models
{
    /// <summary>Thông báo lỗi đăng ký, tạo tài khoản bằng đúng ngôn ngữ đang chọn.</summary>
    public class LangIdentityErrors(Lang lang) : IdentityErrorDescriber
    {
        public override IdentityError DuplicateUserName(string userName) => Loi(nameof(DuplicateUserName), lang["Tên đăng nhập đã có người dùng."]);
        public override IdentityError InvalidUserName(string userName) => Loi(nameof(InvalidUserName), lang["Tên đăng nhập chỉ gồm chữ không dấu, số và các ký tự - . _ @ +"]);
        public override IdentityError PasswordTooShort(int length) => Loi(nameof(PasswordTooShort), lang["Mật khẩu phải từ 6 ký tự trở lên."]);
        public override IdentityError PasswordRequiresDigit() => Loi(nameof(PasswordRequiresDigit), lang["Mật khẩu phải có ít nhất một chữ số."]);
        public override IdentityError DefaultError() => Loi(nameof(DefaultError), lang["Có lỗi xảy ra. Vui lòng quay lại sau."]);

        private static IdentityError Loi(string code, string text) => new() { Code = code, Description = text };
    }
}
