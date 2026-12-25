-- Chỉnh dữ liệu cho database đang chạy. deploy/install.sh chạy file này mỗi lần cập nhật.
-- Chạy lại nhiều lần vẫn cho cùng một kết quả.
SET NOCOUNT ON; SET XACT_ABORT ON; SET QUOTED_IDENTIFIER ON;
BEGIN TRAN;
-- 15 sách mẫu ban đầu ghi giá theo nghìn đồng (29.99 là 29.990đ), các sách khác ghi đủ đồng
UPDATE d SET UnitPrice = d.UnitPrice * 1000 FROM OrderDetails d JOIN Books b ON b.Id = d.BookId WHERE b.ISBN LIKE 'BASIC-%' AND d.UnitPrice < 1000;
UPDATE Books SET Price = Price * 1000 WHERE ISBN LIKE 'BASIC-%' AND Price < 1000;
-- Tiền đồng không có số lẻ
UPDATE Books SET Price = ROUND(Price, 0) WHERE Price <> ROUND(Price, 0);
UPDATE OrderDetails SET UnitPrice = ROUND(UnitPrice, 0) WHERE UnitPrice <> ROUND(UnitPrice, 0);
COMMIT;
GO
