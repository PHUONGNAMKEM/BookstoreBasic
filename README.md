# BookstoreBasic (bản .NET 9)

Website bán sách. Nhánh `main` là bản gốc ASP.NET MVC 5, chỉ chạy trên Windows. Nhánh `net9` giữ nguyên giao diện, đường dẫn và chức năng, đổi nền sang ASP.NET Core 9 để chạy trên Ubuntu.

Bản gốc của nhóm: https://github.com/Hoctapjs/WebBanSach

## Chạy trên máy

1. Tạo database `BookStoreDb` trên SQL Server rồi chạy file trong thư mục `database` (giải nén .gz trước).
2. Đặt biến môi trường `ConnectionStrings__Default`. Muốn có tài khoản quản lý thì đặt thêm `Admin__Username`, `Admin__Password`.
3. `dotnet run`

## Đưa lên VPS

Xem phần đầu file `deploy/install.sh`. Mật khẩu được tạo ngẫu nhiên trên VPS, nằm ở `/etc/booksaw/booksaw.env`.
