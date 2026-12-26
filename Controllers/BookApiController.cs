using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;
using WebBanSach.Services;

namespace WebBanSach.Controllers
{
    [ApiController, Route("api/book")]
    public class BookApiController(ApplicationDbContext db, Lang lang, BookSuggest suggest) : ControllerBase
    {
        private const int Size = 100; // mỗi lần trả tối đa 100 cuốn, dùng ?page= để lấy tiếp

        [HttpGet("all")]
        public IActionResult GetAllBooks(int page = 1) => Ok(Page(db.Books, page));

        [HttpGet("{id:int}")]
        public IActionResult GetBookById(int id)
        {
            var book = Page(db.Books.Where(b => b.Id == id), 1).FirstOrDefault();
            return book == null ? NotFound() : Ok(book);
        }

        [HttpGet("search")]
        public IActionResult SearchBooks(string query, int page = 1)
        {
            if (string.IsNullOrWhiteSpace(query)) return BadRequest(lang["Vui lòng nhập từ khóa tìm kiếm."]);
            return Ok(Page(db.Books.Where(b => EF.Functions.Collate(b.Title, ApplicationDbContext.NoAccent).Contains(query) || EF.Functions.Collate(b.Author, ApplicationDbContext.NoAccent).Contains(query)), page));
        }

        /// <summary>Vài cuốn khớp nhất để hiện ngay dưới ô tìm kiếm, kèm tổng số cuốn khớp.</summary>
        [HttpGet("suggest")]
        public IActionResult Suggest(string query, int? category)
        {
            var (ids, total) = suggest.Find(query, category);
            if (ids.Count == 0) return Ok(new { Total = 0, Books = Array.Empty<object>() });
            var books = db.Books.AsNoTracking().Where(b => ids.Contains(b.Id))
                .Select(b => new { b.Id, b.Title, b.Author, b.Price, b.ImageUrl }).ToList();
            return Ok(new
            {
                Total = total,
                Books = books.OrderBy(b => ids.IndexOf(b.Id))
                    .Select(b => new { b.Id, b.Title, b.Author, Price = lang.Money(b.Price), b.ImageUrl })
            });
        }

        [HttpGet("category/{categoryId:int}")]
        public IActionResult GetBooksByCategory(int categoryId, int page = 1)
        {
            var books = Page(db.Books.Where(b => b.CategoryId == categoryId), page);
            return books.Count == 0 ? NotFound() : Ok(books);
        }

        private static List<Book> Page(IQueryable<Book> books, int page) =>
            books.AsNoTracking().OrderBy(b => b.Id).Skip((Math.Clamp(page, 1, 100_000) - 1) * Size).Take(Size).ToList();
    }
}
