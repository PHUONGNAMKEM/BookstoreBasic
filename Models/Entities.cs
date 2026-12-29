using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace WebBanSach.Models
{
    public class ApplicationUser : IdentityUser
    {
        [Required] public string FullName { get; set; }
        public string Address { get; set; }
        public DateTime? DateOfBirth { get; set; }
        public string Role { get; set; }
    }

    public class Book
    {
        public int Id { get; set; }
        public string ISBN { get; set; }
        public string Title { get; set; }
        public string Author { get; set; }
        [Column(TypeName = "decimal(18,2)")] public decimal Price { get; set; }
        public string Description { get; set; }
        public string ImageUrl { get; set; }
        public int Stock { get; set; }
        public int CategoryId { get; set; }
        public Category Category { get; set; }
    }

    public class Category
    {
        public int Id { get; set; }
        public string Name { get; set; }
    }

    public class Order
    {
        public int Id { get; set; }
        /// <summary>Mã khách dạng số (UserMap.CSVUserId), không phải Id của AspNetUsers.</summary>
        public int UserId { get; set; }
        public DateTime OrderDate { get; set; }
        /// <summary>"0" đang xử lý, "1" đã xử lý, "2" đã huỷ</summary>
        public string Status { get; set; }
        [StringLength(100)] public string ReceiverName { get; set; }
        [StringLength(20)] public string Phone { get; set; }
        [StringLength(300)] public string Address { get; set; }
        [StringLength(50)] public string City { get; set; }
        [StringLength(300)] public string Note { get; set; }
        /// <summary>Payments.Cod hoặc Payments.Vnpay</summary>
        [StringLength(10)] public string PaymentMethod { get; set; } = Payments.Cod;
        /// <summary>Lúc nhận được tiền, null là chưa nhận. Tình trạng tiền tính từ các cột này, xem Payments.State.</summary>
        public DateTime? PaidAt { get; set; }
        public DateTime? RefundedAt { get; set; }
        /// <summary>Mã giao dịch VNPAY, dùng khi đối soát hoặc hoàn tiền.</summary>
        [StringLength(50)] public string PaymentRef { get; set; }
        public List<OrderDetail> OrderDetails { get; set; } = new();
    }

    public class OrderDetail
    {
        public int Id { get; set; }
        public int OrderId { get; set; }
        public int BookId { get; set; }
        public int Quantity { get; set; }
        [Column(TypeName = "decimal(18,2)")] public decimal UnitPrice { get; set; }
        public Order Order { get; set; }
        public Book Book { get; set; }
    }

    /// <summary>Nối tài khoản (GUID) với mã khách dạng số dùng trong đơn hàng và đánh giá.</summary>
    public class UserMap
    {
        public int Id { get; set; }
        [ForeignKey("User")] public string AppUserId { get; set; }
        public string CSVUserId { get; set; }
        public ApplicationUser User { get; set; }
    }

    public class RatingRow
    {
        public int Id { get; set; }
        public string UserID { get; set; }
        [StringLength(20)] public string ISBN { get; set; }
        public int BookRating { get; set; }
        public string Comment { get; set; }
        public DateTime DateCreated { get; set; }
    }

    public class NhaCungCap
    {
        public int Id { get; set; }
        public string TenNhaCungCap { get; set; }
        public string DiaChi { get; set; }
        public string SoDienThoai { get; set; }
    }

    public class PhieuNhap
    {
        public int Id { get; set; }
        public DateTime NgayNhap { get; set; }
        public int NhaCungCapId { get; set; }
        public NhaCungCap NhaCungCap { get; set; }
        public List<ChiTietPhieuNhap> ChiTietPhieuNhaps { get; set; } = new();
    }

    public class ChiTietPhieuNhap
    {
        public int Id { get; set; }
        public int PhieuNhapId { get; set; }
        public PhieuNhap PhieuNhap { get; set; }
        public int BookId { get; set; }
        public Book Book { get; set; }
        public int SoLuong { get; set; }
        [Column(TypeName = "decimal(18,2)")] public decimal DonGiaNhap { get; set; }
    }

    public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : IdentityDbContext<ApplicationUser>(options)
    {
        public DbSet<Book> Books { get; set; }
        /// <summary>Cách so chữ bỏ qua dấu và hoa thường: gõ "dac nhan tam" vẫn ra "Đắc Nhân Tâm".</summary>
        public const string NoAccent = "Latin1_General_100_CI_AI";

        public DbSet<Category> Categories { get; set; }
        public DbSet<Order> Orders { get; set; }
        public DbSet<OrderDetail> OrderDetails { get; set; }
        public DbSet<UserMap> UserMaps { get; set; }
        public DbSet<RatingRow> Ratings { get; set; }
        public DbSet<PhieuNhap> PhieuNhaps { get; set; }
        public DbSet<ChiTietPhieuNhap> ChiTietPhieuNhaps { get; set; }
        public DbSet<NhaCungCap> NhaCungCaps { get; set; }

        protected override void OnModelCreating(ModelBuilder b)
        {
            base.OnModelCreating(b);
            b.Entity<Book>(e =>
            {
                e.Property(x => x.ISBN).HasMaxLength(20);
                e.Property(x => x.Title).HasMaxLength(400);
                e.Property(x => x.Author).HasMaxLength(200);
                e.Property(x => x.ImageUrl).HasMaxLength(400);
                e.HasIndex(x => x.ISBN);
                e.HasIndex(x => x.Stock);
                e.HasIndex(x => x.Author);
            });
            b.Entity<RatingRow>().ToTable("RatingRows").HasIndex(x => x.ISBN);
            // Xoá sách đang có trong đơn hàng thì database chặn lại
            b.Entity<OrderDetail>().HasOne(x => x.Book).WithMany().OnDelete(DeleteBehavior.Restrict);
        }
    }
}
