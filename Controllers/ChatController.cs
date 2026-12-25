using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using WebBanSach.Models;
using WebBanSach.Services;

namespace WebBanSach.Controllers
{
    /// <summary>Khung chat tư vấn sách. Hội thoại chỉ nằm trong session của khách, không lưu vào database.</summary>
    public class ChatController(ChatBot bot, IConfiguration config, Lang lang) : Controller
    {
        private const string Key = "Chat";
        private const int MaxLength = 500, KeepTurns = 8;

        public class ChatRequest
        {
            public string Message { get; set; }
            public int? BookId { get; set; }
        }

        [HttpPost, EnableRateLimiting("chat")]
        public async Task<ActionResult> Send([FromBody] ChatRequest request, CancellationToken ct)
        {
            if (!ChatBot.IsEnabled(config)) return NotFound();
            var message = request?.Message?.Trim();
            if (string.IsNullOrEmpty(message)) return BadRequest();
            if (message.Length > MaxLength) message = message[..MaxLength];

            var saved = HttpContext.Session.GetString(Key);
            var history = saved == null ? new List<ChatTurn>() : JsonSerializer.Deserialize<List<ChatTurn>>(saved);
            try
            {
                var reply = await bot.AskAsync(history, message, request.BookId, ct);
                history.Add(new ChatTurn { FromUser = true, Text = message });
                history.Add(new ChatTurn { Text = reply.Text });
                HttpContext.Session.SetString(Key, JsonSerializer.Serialize(history.TakeLast(KeepTurns)));
                return Json(new
                {
                    text = reply.Text,
                    books = reply.Books.Select(b => new { id = b.Id, title = b.Title, author = b.Author, price = lang.Money(b.Price), image = b.ImageUrl })
                });
            }
            catch (ChatBusyException)
            {
                return StatusCode(503, new { error = lang["Trợ lý đang bận hoặc đã hết lượt miễn phí hôm nay. Bạn thử lại sau ít phút nhé."] });
            }
        }

        [HttpPost]
        public ActionResult Clear()
        {
            HttpContext.Session.Remove(Key);
            return NoContent();
        }
    }
}
