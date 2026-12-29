# BookstoreBasic (bản .NET 9)

Website bán sách. Nhánh `main` là bản gốc ASP.NET MVC 5, chỉ chạy trên Windows. Nhánh `net9` giữ nguyên giao diện, đường dẫn và chức năng, đổi nền sang ASP.NET Core 9 để chạy trên Ubuntu.

Bản gốc của nhóm: https://github.com/Hoctapjs/WebBanSach

## Chạy trên máy

1. Tạo database `BookStoreDb` trên SQL Server rồi chạy file trong thư mục `database` (giải nén .gz trước).
2. Đặt biến môi trường `ConnectionStrings__Default`. Muốn có tài khoản quản lý thì đặt thêm `Admin__Username`, `Admin__Password`.
3. `dotnet run`

## Đưa lên VPS

Xem phần đầu file `deploy/install.sh`. Mật khẩu được tạo ngẫu nhiên trên VPS, nằm ở `/etc/booksaw/booksaw.env`.

## Hai ngôn ngữ

Giao diện có tiếng Việt và tiếng Anh, bấm VI | EN trên thanh menu để đổi. Lần đầu vào web lấy theo ngôn ngữ của trình duyệt.

Trong view viết `@L["Giỏ hàng"]`, trong controller viết `lang["..."]`. Khoá là câu gốc, bản dịch nằm ở `i18n/vi.json` và `i18n/en.json`. Giá tiền dùng `@L.Money(...)`, ngày dùng `@L.Date(...)`.

`database/updates.sql` chỉnh lại giá sách cho database đang chạy. Script cài đặt tự chạy file này mỗi lần, chạy lại nhiều lần không đổi kết quả. Chạy trên máy thì tự chạy file này sau khi nạp dữ liệu.

## Khung chat tư vấn sách

Khách hỏi bằng tiếng Việt hoặc tiếng Anh, trợ lý tra kho sách trong database rồi trả lời, kèm ảnh, giá và nút thêm vào giỏ. Dùng Google Gemini, có gói miễn phí.

| File | Việc |
|---|---|
| `prompts/chatbot.md` | Lời nhắc cho AI. Muốn đổi cách trả lời thì sửa file này |
| `Services/ChatBot.cs` | Gọi Gemini và tra kho sách |
| `Controllers/ChatController.cs` | Nhận câu hỏi từ trình duyệt |
| `Views/Shared/_ChatWidget.cshtml`, `wwwroot/Asset/js/chat.js`, `wwwroot/Asset/css/chat.css` | Giao diện khung chat |

Lấy khoá ở https://aistudio.google.com/apikey rồi chạy `bash deploy/set-gemini-key.sh` trên VPS. Chạy trên máy thì đặt biến môi trường `Gemini__ApiKey`. Chưa có khoá thì khung chat tự ẩn. Không ghi khoá vào code hay đưa lên GitHub.

## Thanh toán và giao hàng

Trang đặt hàng hỏi người nhận, số điện thoại, địa chỉ và cách thanh toán: trả tiền khi nhận hàng, hoặc qua cổng VNPAY.

| File | Việc |
|---|---|
| `Services/Vnpay.cs` | Tạo link thanh toán, kiểm tra chữ ký, tự huỷ đơn quá 24 giờ chưa trả tiền |
| `Controllers/PaymentController.cs` | Nhận kết quả từ VNPAY (`/Payment/VnpayReturn` cho khách, `/Payment/VnpayIpn` cho máy chủ VNPAY) |
| `Models/Payments.cs` | Tình trạng tiền của đơn |
| `Services/OrderExcel.cs` | File Excel tải ở trang quản lý đơn hàng |

Đang dùng môi trường thử nghiệm của VNPAY, không trừ tiền thật. Đăng ký ở https://sandbox.vnpayment.vn/devreg/ để nhận mã website và khoá, rồi chạy `bash deploy/set-vnpay-key.sh` trên VPS. Chạy trên máy thì đặt biến môi trường `Vnpay__TmnCode`, `Vnpay__HashSecret`. Chưa có khoá thì web chỉ hiện trả tiền khi nhận hàng. Không ghi khoá vào code hay đưa lên GitHub.
