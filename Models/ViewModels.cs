using System.ComponentModel.DataAnnotations;
using System.Text.Json;

namespace WebBanSach.Models
{
    public class CartItem
    {
        public int BookId { get; set; }
        public string Title { get; set; }
        public string ImageUrl { get; set; }
        public decimal Price { get; set; }
        public int Quantity { get; set; }
    }

    public class LoginViewModel
    {
        public string Username { get; set; }
        [DataType(DataType.Password)] public string Password { get; set; }
        public string ReturnUrl { get; set; }
    }

    public class RegisterViewModel
    {
        public string Username { get; set; }
        public string Fullname { get; set; }
        public string Email { get; set; }
        [DataType(DataType.Password)] public string Password { get; set; }
    }

    public class CheckoutViewModel
    {
        public string ReceiverName { get; set; }
        public string Phone { get; set; }
        public string City { get; set; }
        public string Address { get; set; }
        public string Note { get; set; }
        public string PaymentMethod { get; set; } = Payments.Cod;
    }

    /// <summary>Bộ lọc ở trang quản lý đơn hàng, dùng chung cho danh sách và file Excel.</summary>
    public class OrderFilter
    {
        public string Q { get; set; }
        public DateTime? From { get; set; }
        public DateTime? To { get; set; }
        public string Status { get; set; }
        public string Payment { get; set; }
        public string City { get; set; }
    }

    public class HomeViewModel
    {
        public List<Book> FeaturedBooks { get; set; }
        public List<Book> PopularBooks { get; set; }
        public List<Book> SpecialOfferBooks { get; set; }
        public List<Category> Categories { get; set; }
        /// <summary>Vài cuốn đầu của từng thể loại, khoá là Id thể loại.</summary>
        public Dictionary<int, List<Book>> BooksByCategory { get; set; }
    }

    public class BookDetailViewModel
    {
        public Book Book { get; set; }
        public List<Book> RelatedBooks { get; set; }
        /// <summary>false: không tìm được sách liên quan, danh sách trên chỉ là sách bán chạy.</summary>
        public bool IsRelated { get; set; }
        public List<RatingRow> Ratings { get; set; }
    }

    public static class CartSession
    {
        private const string Key = "Cart";

        public static List<CartItem> GetCart(this ISession session)
        {
            var json = session.GetString(Key);
            return json == null ? new List<CartItem>() : JsonSerializer.Deserialize<List<CartItem>>(json);
        }

        public static void SaveCart(this ISession session, List<CartItem> cart)
        {
            if (cart == null || cart.Count == 0) session.Remove(Key);
            else session.SetString(Key, JsonSerializer.Serialize(cart));
        }
    }
}
