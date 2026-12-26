using System.Net;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using Microsoft.EntityFrameworkCore;
using WebBanSach.Models;

namespace WebBanSach.Services
{
    public class ChatTurn
    {
        public bool FromUser { get; set; }
        public string Text { get; set; }
    }

    public record ChatReply(string Text, List<Book> Books);

    /// <summary>Gemini đang hết lượt miễn phí hoặc không trả lời được.</summary>
    public class ChatBusyException(string message, Exception inner = null) : Exception(message, inner);

    /// <summary>
    /// Khung chat tư vấn sách, dùng Gemini (Interactions API: https://ai.google.dev/gemini-api/docs/interactions-overview).
    /// Lời nhắc cho AI nằm ở prompts/chatbot.md, sửa file đó là đổi được cách trả lời.
    /// Khoá API đọc từ biến môi trường Gemini__ApiKey, chưa có khoá thì web ẩn khung chat.
    /// </summary>
    public partial class ChatBot(HttpClient http, ApplicationDbContext db, Lang lang, IConfiguration config, IWebHostEnvironment env, ILogger<ChatBot> log)
    {
        private const int MaxRounds = 4;      // số lần tối đa AI được tra kho sách cho một câu hỏi
        private const int MaxResults = 12;
        private static readonly JsonSerializerOptions Plain = new() { Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

        public static bool IsEnabled(IConfiguration config) => !string.IsNullOrWhiteSpace(config["Gemini:ApiKey"]);

        public async Task<ChatReply> AskAsync(List<ChatTurn> history, string message, int? bookId, CancellationToken ct)
        {
            var system = await BuildPromptAsync(bookId, ct);
            // Mỗi model có hạn mức miễn phí riêng: model đầu hết lượt thì dùng model sau
            var models = (config["Gemini:Models"] ?? "gemini-3.5-flash-lite,gemini-3.1-flash-lite")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (var i = 0; ; i++)
            {
                try { return await RunAsync(models[i], system, history, message, ct); }
                catch (ChatBusyException) when (i < models.Length - 1) { }
            }
        }

        private async Task<ChatReply> RunAsync(string model, string system, List<ChatTurn> history, string message, CancellationToken ct)
        {
            var input = new JsonArray();
            foreach (var turn in history)
                input.Add(new JsonObject { ["type"] = turn.FromUser ? "user_input" : "model_output", ["content"] = TextContent(turn.Text) });
            input.Add(new JsonObject { ["type"] = "user_input", ["content"] = TextContent(message) });

            for (var round = 0; round < MaxRounds; round++)
            {
                var steps = await CallAsync(model, system, input, ct);
                var calls = steps.Where(s => (string)s["type"] == "function_call").ToList();
                if (calls.Count == 0)
                {
                    var text = string.Join("\n", steps.Where(s => (string)s["type"] == "model_output")
                        .SelectMany(s => s["content"] as JsonArray ?? [])
                        .Where(c => (string)c["type"] == "text").Select(c => (string)c["text"])).Trim();
                    if (text == "") throw new ChatBusyException("Gemini trả về câu trả lời trống");
                    return await CheckLinksAsync(text, ct);
                }
                // Gemini yêu cầu gửi lại nguyên vẹn các bước nó đã trả về, kèm kết quả tra cứu
                foreach (var step in steps) input.Add(step.DeepClone());
                foreach (var call in calls)
                    input.Add(new JsonObject
                    {
                        ["type"] = "function_result", ["name"] = (string)call["name"], ["call_id"] = (string)call["id"],
                        ["result"] = TextContent((string)call["name"] == "search_books"
                            ? await SearchBooksAsync(call["arguments"] as JsonObject ?? [], message, ct)
                            : "{\"error\":\"unknown function\"}")
                    });
            }
            throw new ChatBusyException("Gemini tra cứu quá nhiều lần mà chưa trả lời");
        }

        private async Task<JsonArray> CallAsync(string model, string system, JsonArray input, CancellationToken ct)
        {
            var body = new JsonObject
            {
                ["model"] = model,
                ["store"] = false, // không lưu hội thoại trên máy chủ Google để dùng lại
                ["system_instruction"] = system,
                ["input"] = input.DeepClone(),
                ["tools"] = new JsonArray(SearchTool()),
                ["generation_config"] = new JsonObject { ["max_output_tokens"] = 2048, ["thinking_level"] = "low" }
            };
            using var request = new HttpRequestMessage(HttpMethod.Post, (config["Gemini:BaseUrl"] ?? "https://generativelanguage.googleapis.com") + "/v1beta/interactions");
            request.Headers.Add("x-goog-api-key", config["Gemini:ApiKey"].Trim());
            request.Content = new StringContent(body.ToJsonString(Plain), System.Text.Encoding.UTF8, "application/json");
            try
            {
                using var response = await http.SendAsync(request, ct);
                var json = await response.Content.ReadAsStringAsync(ct);
                if (response.IsSuccessStatusCode)
                    return JsonNode.Parse(json)?["steps"] as JsonArray ?? throw new ChatBusyException("Gemini trả về dữ liệu lạ");
                log.LogWarning("Gemini {Model} báo lỗi {Status}: {Body}", model, (int)response.StatusCode, json.Length > 600 ? json[..600] : json);
                throw new ChatBusyException("Gemini báo lỗi " + (int)response.StatusCode);
            }
            catch (Exception e) when (e is HttpRequestException or JsonException || e is OperationCanceledException && !ct.IsCancellationRequested)
            {
                log.LogWarning("Không gọi được Gemini {Model}: {Error}", model, e.Message);
                throw new ChatBusyException("Không gọi được Gemini", e);
            }
        }

        private async Task<string> BuildPromptAsync(int? bookId, CancellationToken ct)
        {
            // Đọc lại mỗi lần để sửa file prompt là có tác dụng ngay, không cần khởi động lại
            var prompt = await File.ReadAllTextAsync(Path.Combine(env.ContentRootPath, "prompts", "chatbot.md"), ct);
            var categories = await db.Categories.AsNoTracking().Select(c => c.Name).ToListAsync(ct);
            var book = bookId == null ? null : await db.Books.AsNoTracking().FirstOrDefaultAsync(b => b.Id == bookId, ct);
            return prompt
                .Replace("{{ngay}}", DateTime.Now.ToString("dd/MM/yyyy"))
                .Replace("{{ngon_ngu}}", lang.IsVi ? "tiếng Việt" : "tiếng Anh (English)")
                .Replace("{{so_sach}}", (await db.Books.CountAsync(ct)).ToString("N0"))
                .Replace("{{the_loai}}", string.Join(", ", categories))
                .Replace("{{trang_dang_xem}}", book == null ? "không phải trang chi tiết sách" : $"cuốn \"{book.Title}\" của {book.Author}, ID {book.Id}");
        }

        private static JsonObject SearchTool() => new()
        {
            ["type"] = "function",
            ["name"] = "search_books",
            ["description"] = "Tìm sách đang bán trong kho của BookSaw. Trả về ID, tên, tác giả, giá (đồng), thể loại, số lượng còn, mô tả. "
                + "Mỗi từ khoá được so với tên sách và tên tác giả; sách khớp một từ khoá bất kỳ là được trả về.",
            ["parameters"] = new JsonObject
            {
                ["type"] = "object",
                ["properties"] = new JsonObject
                {
                    ["keywords"] = new JsonObject
                    {
                        ["type"] = "array", ["items"] = new JsonObject { ["type"] = "string" },
                        ["description"] = "1 đến 4 từ khoá ngắn: tên sách, tên tác giả hoặc chủ đề. Sách tiếng Việt thì ghi có dấu, sách khác thì ghi tiếng Anh. Để trống nếu chỉ lọc theo thể loại hoặc giá."
                    },
                    ["category"] = new JsonObject { ["type"] = "string", ["description"] = "Tên thể loại, đúng như danh sách trong hướng dẫn. Bỏ qua nếu khách không hỏi theo thể loại." },
                    ["min_price"] = new JsonObject { ["type"] = "number", ["description"] = "Giá thấp nhất, tính bằng đồng" },
                    ["max_price"] = new JsonObject { ["type"] = "number", ["description"] = "Giá cao nhất, tính bằng đồng" }
                }
            }
        };

        private async Task<string> SearchBooksAsync(JsonObject args, string message, CancellationToken ct)
        {
            var books = db.Books.AsNoTracking().Include(b => b.Category).AsQueryable();
            if (Text(args["category"]) is { Length: > 0 } category) books = books.Where(b => b.Category.Name == category);
            if (Number(args["min_price"]) is { } min) books = books.Where(b => b.Price >= min);
            if (Number(args["max_price"]) is { } max) books = books.Where(b => b.Price <= max);

            var keywords = (args["keywords"] as JsonArray ?? []).Select(Text)
                .Where(k => !string.IsNullOrWhiteSpace(k)).Select(k => k.Trim()).Distinct(StringComparer.OrdinalIgnoreCase).Take(4).ToList();
            var found = new List<Book>();
            if (keywords.Count == 0) found = await books.OrderBy(b => b.Id).Take(MaxResults).ToListAsync(ct);
            foreach (var keyword in keywords)
            {
                // Tên ngắn thường khớp sát hơn, nên xếp trước
                var each = Math.Max(4, MaxResults / keywords.Count);
                var hits = await Match(books, keyword).OrderBy(b => b.Title.Length).ThenBy(b => b.Id).Take(each).ToListAsync(ct);
                var words = keyword.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                if (hits.Count == 0 && words.Length > 1)
                    hits = await words.Take(5).Aggregate(books, Match).OrderBy(b => b.Title.Length).ThenBy(b => b.Id).Take(each).ToListAsync(ct);
                found.AddRange(hits);
            }
            return JsonSerializer.Serialize(new
            {
                books = found.DistinctBy(b => (b.Title?.ToLowerInvariant(), b.Author?.ToLowerInvariant())).Take(MaxResults).Select(b => new
                {
                    id = b.Id, title = b.Title, author = b.Author, price_vnd = (long)b.Price, category = b.Category?.Name, stock = b.Stock,
                    description = b.Description?.Length > 300 ? b.Description[..300] : b.Description
                }),
                // Đọc xong kết quả, AI hay quên ngôn ngữ của khách nên nhắc lại ngay tại đây
                reply_language = "Write the whole reply in the same language as this customer message: " + (message.Length > 200 ? message[..200] : message)
            }, Plain);
        }

        /// <summary>Khớp từ đầu mỗi chữ, để "art" không ra "party".</summary>
        private static IQueryable<Book> Match(IQueryable<Book> books, string keyword)
        {
            var pattern = "%[^a-z0-9]" + keyword.Replace("[", "[[]").Replace("%", "[%]").Replace("_", "[_]") + "%";
            return books.Where(b => EF.Functions.Like(EF.Functions.Collate(" " + b.Title, ApplicationDbContext.NoAccent), pattern)
                || EF.Functions.Like(EF.Functions.Collate(" " + b.Author, ApplicationDbContext.NoAccent), pattern));
        }

        /// <summary>Lấy sách theo link trong câu trả lời. Link tới sách không có thật thì chỉ giữ lại chữ.</summary>
        private async Task<ChatReply> CheckLinksAsync(string text, CancellationToken ct)
        {
            var ids = BookLink().Matches(text).Select(m => int.TryParse(m.Groups[2].Value, out var id) ? id : 0).Where(id => id > 0).Distinct().ToList();
            var books = await db.Books.AsNoTracking().Where(b => ids.Contains(b.Id)).ToListAsync(ct);
            text = BookLink().Replace(text, m => books.Any(b => b.Id.ToString() == m.Groups[2].Value)
                ? $"[{m.Groups[1].Value}](/Book/Detail/{m.Groups[2].Value})" : m.Groups[1].Value);
            return new ChatReply(text, ids.Select(id => books.FirstOrDefault(b => b.Id == id)).Where(b => b != null).Take(6).ToList());
        }

        [GeneratedRegex(@"\[([^\[\]]+)\]\((?:https?://[^/)\s]+)?/Book/Detail/(\d+)[^)]*\)", RegexOptions.IgnoreCase)]
        private static partial Regex BookLink();

        private static JsonArray TextContent(string text) => [new JsonObject { ["type"] = "text", ["text"] = text }];
        private static string Text(JsonNode node) => node is JsonValue v && v.TryGetValue<string>(out var s) ? s : null;
        private static decimal? Number(JsonNode node) => node is JsonValue v && v.TryGetValue<decimal>(out var n) && n is >= 0 and < 1_000_000_000 ? n : null;
    }
}
