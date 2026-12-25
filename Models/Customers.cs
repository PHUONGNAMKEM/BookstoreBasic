using Microsoft.EntityFrameworkCore;

namespace WebBanSach.Models
{
    public static class Customers
    {
        /// <summary>
        /// Lấy mã khách dạng số của tài khoản, chưa có thì tạo.
        /// Bản gốc không tạo mã này khi đăng ký nên tài khoản mới đặt hàng là bị lỗi.
        /// </summary>
        public static int GetCustomerId(this ApplicationDbContext db, string userId)
        {
            var map = db.UserMaps.FirstOrDefault(x => x.AppUserId == userId);
            if (map == null)
            {
                map = new UserMap { AppUserId = userId };
                db.UserMaps.Add(map);
                db.SaveChanges();
            }
            if (map.CSVUserId == null)
            {
                map.CSVUserId = (1_000_000 + map.Id).ToString(); // không trùng mã trong Ratings.csv
                db.SaveChanges();
            }
            return int.Parse(map.CSVUserId);
        }
    }
}
