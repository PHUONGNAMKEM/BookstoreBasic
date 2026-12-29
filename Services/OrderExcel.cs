using ClosedXML.Excel;
using WebBanSach.Models;

namespace WebBanSach.Services
{
    /// <summary>File Excel ở trang quản lý đơn hàng, dùng để tổng hợp và lên kế hoạch giao.</summary>
    public static class OrderExcel
    {
        public static byte[] Create(List<Order> orders, Lang lang)
        {
            using var book = new XLWorkbook();
            var status = new Dictionary<string, string> { ["0"] = "Đang xử lý", ["1"] = "Đã xử lý", ["2"] = "Đã hủy" };
            Sheet(book, lang, "Đơn hàng",
                [("Mã đơn", 10), ("Ngày đặt", 17), ("Người nhận", 24), ("Số điện thoại", 15), ("Tỉnh/Thành phố", 18), ("Địa chỉ", 42), ("Ghi chú", 28),
                 ("Sách", 60), ("Số cuốn", 10), ("Tổng tiền", 14), ("Cách thanh toán", 24), ("Tình trạng tiền", 18), ("Thu khi giao", 14), ("Trạng thái", 14), ("Mã giao dịch VNPAY", 20)],
                orders.Select(o => new object[]
                {
                    o.Id, o.OrderDate, o.ReceiverName, o.Phone, o.City, o.Address, o.Note,
                    string.Join("; ", o.OrderDetails.Select(d => $"{d.Book.Title} x{d.Quantity}")), o.OrderDetails.Sum(d => d.Quantity), o.Total(),
                    lang[Payments.MethodText(o.PaymentMethod)], lang[Payments.Text(o.State())], ToCollect(o), lang[status.GetValueOrDefault(o.Status ?? "", o.Status)], o.PaymentRef
                }));

            // Hai trang sau chỉ tính đơn cần giao: đang xử lý và không còn chờ khách trả tiền
            var deliver = orders.AsQueryable().ToDeliver().ToList();
            Sheet(book, lang, "Sách cần chuẩn bị",
                [("Mã sách", 10), ("Tên sách", 60), ("Tác giả", 28), ("Số cuốn", 10), ("Số đơn", 10)],
                deliver.SelectMany(o => o.OrderDetails).GroupBy(d => d.BookId).OrderByDescending(g => g.Sum(d => d.Quantity)).ThenBy(g => g.Key)
                    .Select(g => new object[] { g.Key, g.First().Book.Title, g.First().Book.Author, g.Sum(d => d.Quantity), g.Select(d => d.OrderId).Distinct().Count() }));
            Sheet(book, lang, "Cần giao theo tỉnh thành",
                [("Tỉnh/Thành phố", 24), ("Số đơn", 10), ("Số cuốn", 10), ("Tổng tiền", 16), ("Thu khi giao", 16)],
                deliver.GroupBy(o => o.City ?? lang["Chưa có địa chỉ"]).OrderByDescending(g => g.Count()).ThenBy(g => g.Key)
                    .Select(g => new object[] { g.Key, g.Count(), g.Sum(o => o.OrderDetails.Sum(d => d.Quantity)), g.Sum(o => o.Total()), g.Sum(ToCollect) }));

            using var stream = new MemoryStream();
            book.SaveAs(stream);
            return stream.ToArray();
        }

        /// <summary>Số tiền người giao cần thu của khách.</summary>
        private static decimal ToCollect(Order o) => o.State() == Payments.Collect ? o.Total() : 0;

        private static void Sheet(XLWorkbook book, Lang lang, string name, (string Title, double Width)[] columns, IEnumerable<object[]> rows)
        {
            var sheet = book.AddWorksheet(lang[name]);
            for (var c = 0; c < columns.Length; c++)
            {
                sheet.Cell(1, c + 1).Value = lang[columns[c].Title];
                sheet.Column(c + 1).Width = columns[c].Width;
            }
            var r = 1;
            foreach (var row in rows)
            {
                r++;
                for (var c = 0; c < row.Length; c++)
                {
                    var cell = sheet.Cell(r, c + 1);
                    // Chữ luôn được ghi là chữ, nên số điện thoại không mất số 0 và nội dung khách gõ không thành công thức
                    cell.Value = row[c] switch
                    {
                        null => Blank.Value,
                        int n => n,
                        decimal m => m,
                        DateTime d => d,
                        string { Length: > 32_000 } text => text[..32_000] + "…", // Excel chỉ chứa được 32.767 ký tự một ô
                        var text => text.ToString()
                    };
                    if (row[c] is decimal) cell.Style.NumberFormat.Format = "#,##0";
                    if (row[c] is DateTime) cell.Style.DateFormat.Format = "dd/mm/yyyy hh:mm";
                }
            }
            var head = sheet.Range(1, 1, 1, columns.Length);
            head.Style.Font.Bold = true;
            head.Style.Fill.BackgroundColor = XLColor.FromHtml("#F3F2EC");
            sheet.SheetView.FreezeRows(1);
            sheet.Range(1, 1, r, columns.Length).SetAutoFilter();
        }
    }
}
