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
-- Dọn dữ liệu sách nhập từ file CSV. Chỉ chạy một lần, để không ghi đè những gì quản lý đã sửa sau này.
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'don_du_lieu_sach')
BEGIN
-- Phần tính toán mất một hai phút nên làm trước trong bảng tạm, chỉ khoá bảng Books lúc ghi ở cuối.

-- 1. Tên sách và tác giả bị vỡ dấu (BÃ¼cher, bÃ?Â¶sen), lẫn &amp; hoặc \"
CREATE TABLE #f (Id INT PRIMARY KEY, Title NVARCHAR(400) COLLATE Latin1_General_BIN2, Author NVARCHAR(200) COLLATE Latin1_General_BIN2);
INSERT #f SELECT Id, Title, Author FROM Books
WHERE Title COLLATE Latin1_General_BIN2 LIKE N'%[ÃÂ&\]%' OR Author COLLATE Latin1_General_BIN2 LIKE N'%[ÃÂ&\]%';

DECLARE @i INT = 160, @c NCHAR(1), @d NCHAR(1);
WHILE @i < 192
BEGIN
    SELECT @c = NCHAR(@i), @d = NCHAR(@i + 64);
    UPDATE #f SET Title = REPLACE(REPLACE(Title, N'Ã?Â' + @c, @d), N'Ã' + @c, @d), Author = REPLACE(REPLACE(Author, N'Ã?Â' + @c, @d), N'Ã' + @c, @d);
    SET @i += 1;
END

-- Chữ đã mất hẳn trong file gốc thì đoán theo từ, đổi lần lượt từ trên xuống
DECLARE @w TABLE (N INT IDENTITY PRIMARY KEY, A NVARCHAR(30) COLLATE Latin1_General_BIN2, B NVARCHAR(30));
INSERT @w (A, B) VALUES
(N'Ã?Â?rztin', N'Ärztin'),
(N'Ã?Â?rger', N'Ärger'),
(N'Ã?Â?gypt', N'Ägypt'),
(N'Ã?Â?ffchen', N'Äffchen'),
(N'Ã?Â?ngste', N'Ängste'),
(N'Ã?Â?pfel', N'Äpfel'),
(N'Ã?Â?ch bin', N'Äch bin'),
(N'Ã?Â?dön', N'Ödön'),
(N'Ã?Â?zcan', N'Özcan'),
(N'Ã?Â?dipus', N'Ödipus'),
(N'Ã?Â?sterlich', N'Österlich'),
(N'Ã?Â?lprinz', N'Ölprinz'),
(N'Ã?Â?l-', N'Öl-'),
(N'Ã?Â?ber', N'Über'),
(N'Ã?Â?bungen', N'Übungen'),
(N'Ã?Â?bel', N'Übel'),
(N'cÃ?Â?ur', N'cœur'),
(N'L''Ã?Â?le', N'L''Île'),
(N'plaintÃ?Â?', N'plaint…'),
(N'toiÃ?Â?', N'toi…'),
(N'personneÃ?Â?', N'personne…'),
(N'noirÃ?Â?', N'noir…'),
(N'douteuxÃ?Â?', N'douteux…'),
(N'Ã?Â?', N'ß'),
(N'Ã?ber', N'Über'),
(N'Ã?bungs', N'Übungs'),
(N'Ã?bungen', N'Übungen'),
(N'Ã?zden', N'Özden'),
(N'Ã?sterreich', N'Österreich'),
(N'Ã?ko-', N'Öko-'),
(N'Ã?tude', N'Étude'),
(N'Ã?gypp', N'Ägypp'),
(N'Ã?rsringen', N'Årsringen'),
(N'lÂ¨l', N'l·l'),
(N'L''Â¦uvre', N'L''Œuvre'),
(N'âÂ?Â?', N''''),
(N'Â¿t ', N'''t '),
(N'Â¿s ', N'''s '),
(N' Â¿N ', N' ''N '),
(N' Â¿ ', N' - '),
(N'Â¿', N''),
(N'Â¨', N''),
(N'Â?2', N'-2'),
(N'Â?', N' '),
(N'Â®', N'®'),
(N'Â©', N'©'),
(N'Â£', N'£'),
(N'Â¹', N'¹'),
(N'&amp;', N'&'),
(N'&lt;', N'<'),
(N'&gt;', N'>'),
(N'&quot;', N'"');
DECLARE @n INT = 1, @a NVARCHAR(30), @b NVARCHAR(30);
WHILE @n <= (SELECT MAX(N) FROM @w)
BEGIN
    SELECT @a = A, @b = B FROM @w WHERE N = @n;
    UPDATE #f SET Title = REPLACE(Title, @a, @b), Author = REPLACE(Author, @a, @b);
    SET @n += 1;
END

-- \Friends\" ... " trong file CSV nghĩa là "Friends" ...
UPDATE #f SET Title = LEFT(Title, LEN(Title) - 1) WHERE Title LIKE N'%\%' AND Title LIKE N'%"';
UPDATE #f SET Author = LEFT(Author, LEN(Author) - 1) WHERE Author LIKE N'%\%' AND Author LIKE N'%"';
UPDATE #f SET Title = REPLACE(REPLACE(REPLACE(Title, N'\"', N'"'), N'\', N'"'), N'""', N'"') WHERE Title LIKE N'%\%';
UPDATE #f SET Author = REPLACE(REPLACE(REPLACE(Author, N'\"', N'"'), N'\', N'"'), N'""', N'"') WHERE Author LIKE N'%\%';
UPDATE #f SET Title = LTRIM(RTRIM(REPLACE(REPLACE(REPLACE(Title, N'  ', N' '), N'  ', N' '), N'  ', N' '))),
              Author = LTRIM(RTRIM(REPLACE(REPLACE(REPLACE(Author, N'  ', N' '), N'  ', N' '), N'  ', N' ')));

-- 2. Xếp thể loại cho sách đang nằm trong Other, dựa vào nhà xuất bản (đầu ISBN) và chữ trong tên sách.
--    Không chắc thì để nguyên Other.
DECLARE @k TABLE (N INT IDENTITY PRIMARY KEY, Name NVARCHAR(50), Isbn NVARCHAR(20), Word NVARCHAR(60));
INSERT @k (Name, Isbn, Word) VALUES
(N'Fiction', NULL, N'a novel'),
(N'Manga', N'156931', NULL),
(N'Manga', N'159116', NULL),
(N'Manga', N'189221', NULL),
(N'Manga', N'193151', NULL),
(N'Manga', N'159182', NULL),
(N'Manga', N'159532', NULL),
(N'Manga', NULL, N'manga'),
(N'Manga', NULL, N'inu-yasha'),
(N'Manga', NULL, N'ranma 1/2'),
(N'Manga', NULL, N'sailor moon'),
(N'Manga', NULL, N'dragon ball'),
(N'Manga', NULL, N'dragonball'),
(N'Manga', NULL, N'love hina'),
(N'Manga', NULL, N'chobits'),
(N'Manga', NULL, N'oh my goddess'),
(N'Romance', N'0373', NULL),
(N'Romance', NULL, N'harlequin'),
(N'Romance', NULL, N'silhouette'),
(N'Romance', NULL, N'loveswept'),
(N'Romance', NULL, N'love story'),
(N'Romance', NULL, N'love stories'),
(N'Romance', NULL, N'romance'),
(N'Romance', NULL, N'bride'),
(N'Romance', NULL, N'brides'),
(N'Romance', NULL, N'historical romance'),
(N'Romance', NULL, N'zebra historical romance'),
(N'Technology', N'156592', NULL),
(N'Technology', N'0596', NULL),
(N'Technology', N'0672', NULL),
(N'Technology', N'155615', NULL),
(N'Technology', N'073561', NULL),
(N'Technology', N'157231', NULL),
(N'Technology', N'186100', NULL),
(N'Technology', NULL, N'windows 95'),
(N'Technology', NULL, N'windows 98'),
(N'Technology', NULL, N'windows nt'),
(N'Technology', NULL, N'windows xp'),
(N'Technology', NULL, N'windows 2000'),
(N'Technology', NULL, N'linux'),
(N'Technology', NULL, N'unix'),
(N'Technology', NULL, N'html'),
(N'Technology', NULL, N'javascript'),
(N'Technology', NULL, N'java 2'),
(N'Technology', NULL, N'java programming'),
(N'Technology', NULL, N'programming'),
(N'Technology', NULL, N'programmer'),
(N'Technology', NULL, N'computer'),
(N'Technology', NULL, N'computers'),
(N'Technology', NULL, N'internet'),
(N'Technology', NULL, N'software'),
(N'Technology', NULL, N'photoshop'),
(N'Technology', NULL, N'microsoft'),
(N'Technology', NULL, N'visual basic'),
(N'Technology', NULL, N'c++'),
(N'Technology', NULL, N'sql'),
(N'Technology', NULL, N'database'),
(N'Technology', NULL, N'web design'),
(N'Technology', NULL, N'web site'),
(N'Technology', NULL, N'web sites'),
(N'Technology', NULL, N'world wide web'),
(N'Technology', NULL, N'excel'),
(N'Technology', NULL, N'macintosh'),
(N'Technology', NULL, N'networking'),
(N'Business', N'0875842', NULL),
(N'Business', N'157851', NULL),
(N'Business', NULL, N'business'),
(N'Business', NULL, N'businesses'),
(N'Business', NULL, N'marketing'),
(N'Business', NULL, N'management'),
(N'Business', NULL, N'manager'),
(N'Business', NULL, N'managers'),
(N'Business', NULL, N'investing'),
(N'Business', NULL, N'investor'),
(N'Business', NULL, N'investors'),
(N'Business', NULL, N'investment'),
(N'Business', NULL, N'leadership'),
(N'Business', NULL, N'entrepreneur'),
(N'Business', NULL, N'entrepreneurs'),
(N'Business', NULL, N'stock market'),
(N'Business', NULL, N'mutual funds'),
(N'Business', NULL, N'salespeople'),
(N'Business', NULL, N'wall street'),
(N'Business', NULL, N'economics'),
(N'Business', NULL, N'economy'),
(N'Business', NULL, N'corporate'),
(N'Business', NULL, N'accounting'),
(N'Science', N'0716', NULL),
(N'Science', NULL, N'physics'),
(N'Science', NULL, N'biology'),
(N'Science', NULL, N'astronomy'),
(N'Science', NULL, N'chemistry'),
(N'Science', NULL, N'mathematics'),
(N'Science', NULL, N'mathematical'),
(N'Science', NULL, N'calculus'),
(N'Science', NULL, N'geology'),
(N'Science', NULL, N'genetics'),
(N'Science', NULL, N'quantum'),
(N'Science', NULL, N'relativity'),
(N'Science', NULL, N'evolution'),
(N'Science', NULL, N'scientific'),
(N'Science', NULL, N'scientist'),
(N'Science', NULL, N'scientists'),
(N'Science', NULL, N'dinosaur'),
(N'Science', NULL, N'dinosaurs'),
(N'Science', NULL, N'cosmos'),
(N'Science', NULL, N'ecology'),
(N'Science', NULL, N'neuroscience'),
(N'Science', NULL, N'science of'),
(N'Science', NULL, N'natural history'),
(N'Science', NULL, N'field guide'),
(N'Fiction', NULL, N'a novel'),
(N'Fiction', NULL, N'novel'),
(N'Fiction', NULL, N'novels'),
(N'Fiction', NULL, N'mystery'),
(N'Fiction', NULL, N'mysteries'),
(N'Fiction', NULL, N'thriller'),
(N'Fiction', NULL, N'science fiction'),
(N'Fiction', NULL, N'fantasy'),
(N'Fiction', NULL, N'fiction'),
(N'Fiction', NULL, N'short stories'),
(N'Fiction', NULL, N'a story'),
(N'Fiction', NULL, N'roman'),
(N'Fiction', NULL, N'nancy drew'),
(N'Fiction', NULL, N'hardy boys'),
(N'Fiction', NULL, N'star trek'),
(N'Fiction', NULL, N'star wars'),
(N'Fiction', NULL, N'goosebumps'),
(N'Fiction', NULL, N'discworld'),
(N'Fiction', NULL, N'suspense'),
(N'Fiction', NULL, N'penguin classics'),
(N'Fiction', NULL, N'signet classics'),
(N'Fiction', NULL, N'oprahs book club'),
(N'Fiction', NULL, N'bantam classics'),
(N'Fiction', NULL, N'wordsworth classics');
DECLARE @other INT = (SELECT MIN(Id) FROM Categories WHERE Name = N'Other');
WITH x AS (
    SELECT b.Id, c.Id AS CategoryId, ROW_NUMBER() OVER (PARTITION BY b.Id ORDER BY k.N) AS r
    FROM Books b JOIN @k k ON (k.Isbn IS NULL OR b.ISBN LIKE k.Isbn + N'%') AND (k.Word IS NULL OR N' ' + b.Title + N' ' LIKE N'%[^a-z]' + k.Word + N'[^a-z]%')
    JOIN Categories c ON c.Name = k.Name
    WHERE b.CategoryId = @other)
SELECT Id, CategoryId INTO #x FROM x WHERE r = 1;

BEGIN TRAN;
UPDATE b SET Title = f.Title, Author = f.Author FROM Books b JOIN #f f ON f.Id = b.Id
WHERE b.Title COLLATE Latin1_General_BIN2 <> f.Title OR b.Author COLLATE Latin1_General_BIN2 <> f.Author;
UPDATE b SET CategoryId = x.CategoryId FROM Books b JOIN #x x ON x.Id = b.Id;

EXEC sp_addextendedproperty @name = N'don_du_lieu_sach', @value = N'1';
COMMIT;
DROP TABLE #f, #x;
END
GO
-- Sách thêm từ trang quản lý trước đây không có mã, nên khách không đánh giá được
UPDATE Books SET ISBN = N'BOOK-' + CAST(Id AS NVARCHAR(12)) WHERE ISBN IS NULL OR ISBN = '';
UPDATE Books SET ImageUrl = N'/Asset/images/DefaultBook.png' WHERE ImageUrl IS NULL OR ImageUrl = '';
GO
-- Trang chi tiết tìm sách cùng tác giả
IF NOT EXISTS (SELECT 1 FROM sys.indexes WHERE name = 'IX_Books_Author') CREATE INDEX IX_Books_Author ON Books (Author);
GO
-- Thêm sách tiếng Việt: kinh điển và bán chạy. Chỉ chạy một lần, để quản lý xoá hay sửa sách sau này không bị ghi đè.
-- Giá bìa và ảnh lấy từ trang của Nhã Nam, Kim Đồng, Alpha Books, Omega Plus (12/2026). Mô tả tự viết, bản tiếng Anh ở i18n/en.json.
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties WHERE class = 0 AND name = N'sach_tieng_viet')
BEGIN
BEGIN TRAN;
INSERT Categories (Name) SELECT v.Name FROM (VALUES (1, N'Self-help'), (2, N'History'), (3, N'Children')) v(N, Name)
WHERE NOT EXISTS (SELECT 1 FROM Categories c WHERE c.Name = v.Name) ORDER BY v.N;

-- Id 101 trở đi còn trống, dùng để sách mới nằm ở trang đầu của danh sách
SET IDENTITY_INSERT Books ON;
INSERT Books (Id, ISBN, Title, Author, Price, ImageUrl, Stock, CategoryId, Description)
SELECT v.Id, v.ISBN, v.Title, v.Author, v.Price, v.ImageUrl, v.Stock, (SELECT MIN(c.Id) FROM Categories c WHERE c.Name = v.Category), v.Description
FROM (VALUES
(101, N'VN-001', N'Đắc Nhân Tâm', N'Dale Carnegie', 139000, N'https://bizweb.dktcdn.net/100/625/048/products/8935235238206.webp?v=1791857816517', 37, N'Self-help',
 N'Cuốn sách về nghệ thuật ứng xử được đọc nhiều nhất thế giới, ra mắt lần đầu năm 1936. Dale Carnegie chỉ ra những nguyên tắc đơn giản mà ta hay quên: đừng vội chỉ trích, hãy khen thật lòng, nhớ tên người khác, lắng nghe nhiều hơn nói. Mỗi nguyên tắc đi kèm chuyện thật của những người đã áp dụng trong công việc và gia đình. Sách hợp với người mới đi làm, người hay ngại giao tiếp và cả những ai muốn giữ hoà khí với người thân.'),
(102, N'VN-002', N'Nhà Giả Kim', N'Paulo Coelho', 95000, N'https://bizweb.dktcdn.net/100/625/048/products/nhagiakimnew03-e44cc6d6-6dad-4377-9d4d-744142f4f4ca.jpg?v=1769398212630', 54, N'Fiction',
 N'Santiago, chàng chăn cừu trẻ ở vùng Andalusia, nhiều lần mơ thấy một kho báu gần kim tự tháp Ai Cập. Cậu bán đàn cừu, vượt biển và băng qua sa mạc để đi tìm. Trên đường, cậu gặp một ông vua già, người bán pha lê, một cô gái bên ốc đảo và nhà giả kim bí ẩn. Câu chuyện ngắn, giọng kể như ngụ ngôn, nói về việc dám theo đuổi điều mình thật sự mong muốn.'),
(103, N'VN-003', N'Sapiens: Lược Sử Loài Người', N'Yuval Noah Harari', 299000, N'https://bizweb.dktcdn.net/100/545/202/products/sapiens-luoc-su-loai-nguoi.png?v=1738563242690', 30, N'History',
 N'Vì sao một loài linh trưởng bình thường ở châu Phi lại trở thành kẻ thống trị hành tinh? Yuval Noah Harari kể lại hành trình đó qua ba cuộc cách mạng: nhận thức, nông nghiệp và khoa học. Ông cho rằng sức mạnh của con người nằm ở khả năng cùng tin vào những câu chuyện chung như tiền bạc, quốc gia, luật pháp. Sách viết dễ hiểu, nhiều ví dụ bất ngờ, khiến ta nhìn lại những điều tưởng như hiển nhiên.'),
(104, N'VN-004', N'Trí Tuệ Do Thái', N'Eran Katz', 189000, N'https://bizweb.dktcdn.net/100/197/269/products/tri-tue-do-thai.jpg?v=1510634413673', 47, N'Self-help',
 N'Jerome, một người đàn ông tưởng như chẳng có gì nổi bật, cùng bạn bè tìm hiểu vì sao người Do Thái nổi tiếng về học hỏi và ghi nhớ. Qua các cuộc trò chuyện hài hước, sách giới thiệu nhiều cách rèn trí nhớ, tập trung và học nhanh hơn. Eran Katz là người Israel từng lập kỷ lục Guinness về trí nhớ, nên phần hướng dẫn rất cụ thể. Đọc như truyện mà vẫn có thứ để thử ngay.'),
(105, N'VN-005', N'Atomic Habits - Thay Đổi Tí Hon, Hiệu Quả Bất Ngờ', N'James Clear', 189000, N'https://bizweb.dktcdn.net/100/197/269/products/1thay-doi-ti-hon-hieu-qua-bat-ngo-4.jpg?v=1704690423900', 23, N'Self-help',
 N'Mỗi ngày tốt hơn một phần trăm, sau một năm bạn sẽ đi rất xa. Từ ý đó, James Clear đưa ra bốn quy luật để tạo thói quen tốt: làm cho nó rõ ràng, hấp dẫn, dễ dàng và thoả mãn. Muốn bỏ thói quen xấu thì làm ngược lại. Sách ít lý thuyết, nhiều mẹo nhỏ áp dụng được ngay, như gắn thói quen mới vào một việc đã quen hay bắt đầu chỉ với hai phút.'),
(106, N'VN-006', N'Cây Cam Ngọt Của Tôi', N'José Mauro de Vasconcelos', 125000, N'https://bizweb.dktcdn.net/100/625/048/products/caycamngotcuatoi01-14fd3eed-6636-42a3-a857-ba39dad801c8.webp?v=1791711578237', 40, N'Fiction',
 N'Zezé năm tuổi, thông minh, nghịch ngợm và sống trong một gia đình nghèo ở Brazil. Cậu hay bị đòn, nên tìm bạn ở một cây cam nhỏ sau vườn, nơi cậu kể mọi bí mật. Rồi cậu gặp ông Bồ Đào Nha tốt bụng, người đầu tiên cho cậu biết thế nào là được yêu thương. Câu chuyện dựa trên tuổi thơ của chính tác giả, vừa buồn cười vừa rất dễ khóc.'),
(107, N'VN-007', N'Một Thoáng Ta Rực Rỡ Ở Nhân Gian', N'Ocean Vuong', 160000, N'https://bizweb.dktcdn.net/100/625/048/products/motthoangtarucroonhangian01-0ebfd648-924b-4068-905c-8ad0450844f3.webp?v=1791713600457', 57, N'Fiction',
 N'Tiểu thuyết đầu tay của nhà thơ Mỹ gốc Việt Ocean Vuong, viết dưới dạng lá thư của người con gửi cho người mẹ không biết đọc. Anh kể về bà ngoại, về chiến tranh còn in dấu trong gia đình, về những ngày lớn lên ở Mỹ và mối tình đầu với Trevor. Câu văn đẹp như thơ, chuyển qua lại giữa ký ức và hiện tại. Sách có nội dung dành cho người đọc trưởng thành.'),
(108, N'VN-008', N'Búp Sen Xanh', N'Sơn Tùng', 72000, N'https://bizweb.dktcdn.net/100/576/749/products/2022-a6e962d1ceec452d8efaed8162fa0928-e40c26cb340a439185360675cff58ffa-29fb2374fd4d4ba896efbad85f1cf1af-89ab3e76-c8b2-4837-9106-61f239760bb1.jpg?v=1778744390093', 33, N'Fiction',
 N'Tiểu thuyết của nhà văn Sơn Tùng về thời niên thiếu của Chủ tịch Hồ Chí Minh, từ mái nhà ở làng Sen, những năm theo cha vào Huế cho tới ngày rời bến Nhà Rồng. Tác giả dựa trên nhiều năm gặp gỡ nhân chứng và tìm tư liệu để dựng lại không khí gia đình, làng quê và thời cuộc. Lời văn mộc mạc, giàu tình cảm, được nhiều thế hệ bạn đọc trẻ yêu thích.'),
(109, N'VN-009', N'Điều Kỳ Diệu Của Tiệm Tạp Hóa Namiya', N'Higashino Keigo', 139000, N'https://bizweb.dktcdn.net/100/625/048/products/4-d5a8a23e-1390-456c-a497-da9c488fff6a-a337c822-b752-4f19-9b92-f80bd2202172.png?v=1769398069653', 50, N'Fiction',
 N'Ba tên trộm trẻ trốn vào một tiệm tạp hoá bỏ hoang qua đêm. Bỗng một lá thư xin lời khuyên được bỏ qua khe cửa, và nó đến từ nhiều chục năm trước. Họ viết thư trả lời, rồi dần nhận ra những câu chuyện tưởng rời rạc lại nối với nhau. Higashino Keigo vốn nổi tiếng về trinh thám, nhưng cuốn này lại ấm áp và đầy hy vọng.'),
(110, N'VN-010', N'Bạch Dạ Hành', N'Higashino Keigo', 280000, N'https://bizweb.dktcdn.net/100/625/048/products/3-fea00954-afff-4e03-b78b-87b16af5974e.webp?v=1791627122467', 26, N'Fiction',
 N'Năm 1973, một ông chủ tiệm cầm đồ bị giết trong toà nhà bỏ hoang ở Osaka. Vụ án đi vào ngõ cụt. Con trai nạn nhân và con gái của nghi phạm lớn lên, mỗi người một ngả, nhưng những chuyện kỳ lạ cứ xảy ra quanh họ suốt gần hai mươi năm. Tiểu thuyết trinh thám u ám và lôi cuốn, để người đọc tự ghép lại mối liên hệ giữa hai con người ấy.'),
(111, N'VN-011', N'Giết Con Chim Nhại', N'Harper Lee', 180000, N'https://bizweb.dktcdn.net/100/625/048/products/giet-con-chim-nhai-new3.webp?v=1791570341607', 43, N'Fiction',
 N'Ở một thị trấn miền Nam nước Mỹ những năm 1930, luật sư Atticus Finch nhận bào chữa cho Tom Robinson, một người da đen bị vu oan. Mọi chuyện được kể qua mắt cô bé Scout, con gái ông, vừa hồn nhiên vừa tinh ý. Tác phẩm đoạt giải Pulitzer năm 1961, nói về công bằng, định kiến và lòng can đảm làm điều đúng dù biết mình khó thắng.'),
(112, N'VN-012', N'Trăm Năm Cô Đơn', N'Gabriel García Márquez', 235000, N'https://bizweb.dktcdn.net/100/625/048/products/tramnamcodon01.webp?v=1791713280707', 60, N'Fiction',
 N'Bảy thế hệ dòng họ Buendía sống, yêu và lụi tàn ở ngôi làng Macondo, nơi chuyện thần kỳ xảy ra tự nhiên như chuyện ăn cơm uống nước. Đây là kiệt tác của nhà văn Colombia đoạt giải Nobel Văn học năm 1982 và là tác phẩm tiêu biểu của chủ nghĩa hiện thực huyền ảo. Tên nhân vật lặp lại khá nhiều, nên bạn cứ đọc chậm và để sẵn sơ đồ gia phả bên cạnh.'),
(113, N'VN-013', N'Kafka Bên Bờ Biển', N'Haruki Murakami', 230000, N'https://bizweb.dktcdn.net/100/625/048/products/kafkabenbobien001-73adce38-6050-4a4e-bc94-7d8708ee69c5.webp?v=1791570737530', 36, N'Fiction',
 N'Kafka Tamura, mười lăm tuổi, bỏ nhà đi để trốn một lời nguyền. Ông Nakata, người mất trí nhớ từ nhỏ nhưng nói chuyện được với mèo, cũng lên đường mà không rõ vì sao. Hai hành trình tiến lại gần nhau giữa thư viện, khu rừng và những cơn mưa cá. Murakami không giải thích hết mọi thứ, và chính điều đó khiến nhiều người đọc lại nhiều lần.'),
(114, N'VN-014', N'Bắt Trẻ Đồng Xanh', N'J.D. Salinger', 128000, N'https://bizweb.dktcdn.net/100/625/048/products/163.png?v=1797330959837', 53, N'Fiction',
 N'Bị đuổi học ngay trước Giáng sinh, Holden Caulfield mười sáu tuổi không về nhà mà lang thang ở New York mấy ngày. Cậu chán ghét sự giả tạo của người lớn, cô đơn, và chỉ thấy yên lòng khi nghĩ tới em gái Phoebe. Giọng kể bất cần, hài hước mà đau. Từ khi ra mắt năm 1951, cuốn sách là tiếng nói của nhiều thế hệ tuổi mới lớn.'),
(115, N'VN-015', N'Đại Gia Gatsby', N'F. Scott Fitzgerald', 105000, N'https://bizweb.dktcdn.net/100/625/048/products/dai-gia-gatsby-new-bia-mem-01.webp?v=1791568093840', 29, N'Fiction',
 N'New York mùa hè 1922. Jay Gatsby giàu có, bí ẩn, đêm nào cũng mở tiệc linh đình, chỉ mong một lần gặp lại Daisy, người anh yêu năm xưa. Qua lời kể của Nick, người hàng xóm, vẻ hào nhoáng dần lộ ra sự trống rỗng. Tiểu thuyết ngắn mà sắc sảo về tình yêu, tiền bạc và giấc mơ Mỹ.'),
(116, N'VN-016', N'Sự Im Lặng Của Bầy Cừu', N'Thomas Harris', 150000, N'https://bizweb.dktcdn.net/100/625/048/products/suimlangcuabaycuu-7c5b377e-acc8-43ad-9c69-3cd372bee50b-f81eaf7a-85b8-4d6c-a6dc-92272a1bbdd9.jpg?v=1769398206787', 46, N'Fiction',
 N'Để bắt một kẻ giết người hàng loạt, học viên FBI Clarice Starling phải tìm sự giúp đỡ của bác sĩ Hannibal Lecter, thiên tài tâm thần học và cũng là một tên sát nhân đang bị giam. Hắn chỉ đổi thông tin lấy ký ức riêng của cô. Những cuộc đối thoại giữa hai người căng thẳng không kém màn truy đuổi. Sách có nhiều chi tiết bạo lực, dành cho người đọc trưởng thành.'),
(117, N'VN-017', N'Người Đua Diều', N'Khaled Hosseini', 155000, N'https://bizweb.dktcdn.net/100/625/048/products/nguoiduadieunew01-f4855e17-1f37-4de7-8e50-2e78ffb7d55d.webp?v=1791709673310', 22, N'Fiction',
 N'Amir và Hassan lớn lên bên nhau ở Kabul, một người là con ông chủ, một người là con người giúp việc. Trong ngày hội đua diều mùa đông năm 1975, Amir đã im lặng khi bạn mình cần cậu nhất. Nhiều năm sau, từ nước Mỹ, anh trở lại Afghanistan để chuộc lỗi. Một câu chuyện ám ảnh về tình bạn, sự phản bội và cơ hội làm lại điều đúng.'),
(118, N'VN-018', N'Ông Già Và Biển Cả', N'Ernest Hemingway', 62000, N'https://bizweb.dktcdn.net/100/625/048/products/onggiavabiencae1708260387922.webp?v=1791711643347', 39, N'Fiction',
 N'Tám mươi tư ngày liền không câu được con cá nào, ông lão Santiago một mình chèo thuyền ra thật xa. Ông gặp con cá kiếm lớn nhất đời mình và giằng co với nó suốt nhiều ngày đêm. Cuốn truyện mỏng, câu văn giản dị, nhưng nói rất nhiều về phẩm giá và sức chịu đựng của con người. Tác phẩm đoạt giải Pulitzer năm 1953.'),
(119, N'VN-019', N'Tam Thể', N'Lưu Từ Hân', 185000, N'https://bizweb.dktcdn.net/100/625/048/products/tamthe01.jpg?v=1769398166333', 56, N'Fiction',
 N'Nhiều nhà khoa học tự sát không rõ lý do. Để tìm hiểu, chuyên gia vật liệu nano Uông Diểu bước vào một trò chơi thực tế ảo kỳ lạ về thế giới có ba mặt trời. Manh mối dẫn về một căn cứ bí mật thời Cách mạng Văn hoá, nơi có người đã gửi tín hiệu vào vũ trụ. Tập đầu của bộ ba khoa học viễn tưởng Trung Quốc từng đoạt giải Hugo.'),
(120, N'VN-020', N'Hoàng Đế Xứ Gladness', N'Ocean Vuong', 250000, N'https://bizweb.dktcdn.net/100/625/048/products/z6929655785592-eeda88fc39f4d07184479912c80e08a9-83e00c16-87de-4de0-85d5-b84f0ac48e57.jpg?v=1769398128327', 32, N'Fiction',
 N'Hai, chàng trai mười chín tuổi gốc Việt, đứng trên cầu và muốn kết thúc tất cả. Grazina, một bà cụ đang mất dần trí nhớ, gọi anh lại. Anh ở lại chăm bà, rồi đi làm ở một quán ăn nhanh, nơi những người lao động nghèo trở thành gia đình của nhau. Tiểu thuyết thứ hai của Ocean Vuong viết về tình thân do mình lựa chọn, vừa buồn vừa hóm hỉnh. Sách dành cho người đọc trưởng thành.'),
(121, N'VN-021', N'Số Đỏ', N'Vũ Trọng Phụng', 60000, N'https://bizweb.dktcdn.net/100/576/749/products/tu-sach-van-hoc-trong-nha-truong-so-do-tb-2023-f08641b0b2ab495aa70d997b1d518f00-a831cf66-45c2-44c4-8be3-07eb6bcf3b3f.jpg?v=1784695702003', 49, N'Fiction',
 N'Xuân Tóc Đỏ, một kẻ nhặt bóng ở sân quần vợt, nhờ may mắn và sự lố bịch của giới thượng lưu Hà Nội mà leo lên thành bác sĩ, nhà cải cách, rồi anh hùng cứu quốc. Vũ Trọng Phụng viết tác phẩm này năm 1936, châm biếm phong trào Âu hoá nửa vời bằng những cảnh cười ra nước mắt. Đoạn đám tang cụ cố tổ đến nay vẫn được nhắc tới nhiều.'),
(122, N'VN-022', N'Đất Rừng Phương Nam', N'Đoàn Giỏi', 81000, N'https://bizweb.dktcdn.net/100/576/749/products/dat-rung-ph-ng-nam-tb-2025-3c4cec52bdcf4b3f96b723473c58c7f6-e90f5c5f-3ba7-42de-b556-6a36d03e7e1f.png?v=1787024727440', 25, N'Children',
 N'Cậu bé An lạc gia đình trong những ngày đầu kháng chiến chống Pháp ở Nam Bộ. Lưu lạc qua chợ, sông và rừng U Minh, cậu được ông bán rắn nhận làm con nuôi và kết thân với thằng Cò. Trang sách đầy mùi vị của miền Tây: lấy mật ong rừng, câu rắn, săn cá sấu, gặp chú Võ Tòng gan dạ. Một tác phẩm kinh điển của văn học thiếu nhi Việt Nam.'),
(123, N'VN-023', N'Dế Mèn Phiêu Lưu Ký', N'Tô Hoài', 50000, N'https://bizweb.dktcdn.net/100/576/749/products/de-men-phieu-luu-ky-tb-2019-bbc57af7b12d49ff9feb3b49b7b96ce4-7ea8beeb-0769-4c09-8508-81ed7c9c76b5.jpg?v=1782789667120', 42, N'Children',
 N'Dế Mèn khoẻ mạnh, kiêu căng, và một trò đùa dại của chú đã khiến Dế Choắt phải chết. Ân hận, chú lên đường đi khắp nơi, kết bạn với Dế Trũi, gặp Xiến Tóc, Châu Chấu Voi và học cách sống có ích. Tác phẩm của Tô Hoài ra đời từ năm 1941, đã được dịch ra nhiều thứ tiếng và gắn với tuổi thơ của nhiều thế hệ người Việt.'),
(124, N'VN-024', N'Hoàng Tử Bé', N'Antoine de Saint-Exupéry', 86000, N'https://bizweb.dktcdn.net/100/625/048/products/hoangtube-34670c44-b2fa-4313-99fc-a2ad3da6b303-1d8257f8-7c37-470f-9589-d890f14eb163.jpg?v=1769398190357', 59, N'Children',
 N'Một phi công gặp nạn giữa sa mạc Sahara và gặp một cậu bé đến từ tiểu hành tinh rất nhỏ, nơi có ba ngọn núi lửa và một bông hồng. Cậu kể về những người lớn kỳ quặc mình từng gặp và về con cáo đã dạy cậu thế nào là cảm hoá. Truyện viết cho trẻ em, nhưng người lớn đọc lại thường thấm hơn. Sách in kèm tranh màu nước của chính tác giả.'),
(125, N'VN-025', N'Tuổi Thơ Dữ Dội - Tập 1', N'Phùng Quán', 80000, N'https://bizweb.dktcdn.net/100/576/749/products/tuoi-tho-du-doi-t1-ad11ae5e364d4fd1a3e563754f8df81d-42b5d030cfdd4f06bd7c68650fd113cb-619938aa-e58c-43f7-a6c8-c327c491457f.jpg?v=1782732791020', 35, N'Children',
 N'Những cậu bé mười ba, mười bốn tuổi trong Đội thiếu niên trinh sát của Trung đoàn Trần Cao Vân tham gia kháng chiến ở Huế. Các em vẫn mê chơi, giận hờn, nhớ mẹ, nhưng khi làm nhiệm vụ thì gan dạ lạ thường. Phùng Quán viết từ chính những gì ông đã trải qua, nên Mừng, Lượm, Quỳnh sơn ca hiện lên rất thật. Đây là tập đầu của bộ hai tập.'),
(126, N'VN-026', N'Kính Vạn Hoa - Tập 1', N'Nguyễn Nhật Ánh', 86000, N'https://bizweb.dktcdn.net/100/576/749/products/kvh-18tap-1-966a0a7b45a54a78a20417ce35d23111-4cddf0b6-0ab4-4019-b735-23ff2022b69c.jpg?v=1765100622863', 52, N'Children',
 N'Quý ròm học giỏi toán, Tiểu Long giỏi võ, Hạnh là cô bạn đọc nhiều biết rộng. Bộ ba thân thiết này gặp đủ chuyện dở khóc dở cười ở trường, ở nhà và trong những chuyến đi xa. Nguyễn Nhật Ánh kể chuyện học trò dí dỏm, gần gũi, và luôn cài vào đó một điều tử tế. Đây là tập đầu của ấn bản mới gồm 18 tập.'),
(127, N'VN-027', N'Không Gia Đình', N'Hector Malot', 150000, N'https://bizweb.dktcdn.net/100/576/749/products/khong-gia-dinh-tb-2022-4779893e7a6f45d8bb315e69f90c5033-dd6d3626-d5bc-48f5-9fc1-a69984855ffe.jpg?v=1779962382617', 28, N'Children',
 N'Rémi là đứa trẻ bị bỏ rơi, rồi bị bán cho cụ Vitalis, người dẫn một gánh xiếc rong với mấy chú chó và một con khỉ. Theo cụ đi khắp nước Pháp, cậu học đàn, học chữ và học cách sống tử tế giữa đói rét. Cậu vẫn không ngừng đi tìm gia đình thật của mình. Cuốn truyện cảm động về nghị lực và tình bạn, được trẻ em nhiều nước yêu thích từ năm 1878.'),
(128, N'VN-028', N'Chuyện Con Mèo Dạy Hải Âu Bay', N'Luis Sepúlveda', 70000, N'https://bizweb.dktcdn.net/100/625/048/products/chuyenmeodayhaiaubayscaled-2e922468-7fa6-461a-8a6c-df2a90f49dc8.webp?v=1791659994530', 45, N'Children',
 N'Trước khi chết vì dính dầu loang, một cô hải âu gửi lại quả trứng cho chú mèo mun Zorba và bắt chú hứa ba điều: không ăn trứng, chăm sóc chim non và dạy nó bay. Zorba chưa từng làm mẹ, càng chưa từng bay. Cùng những người bạn mèo ở bến cảng Hamburg, chú giữ lời hứa theo cách không ai ngờ. Truyện ngắn, ấm áp, đọc cùng con rất hợp.'),
(129, N'VN-029', N'Đồi Gió Hú', N'Emily Brontë', 148000, N'https://bizweb.dktcdn.net/100/625/048/products/doigiohunew-a4012b76-331d-4659-a944-95e367f95e73.webp?v=1791568790563', 21, N'Romance',
 N'Heathcliff, cậu bé mồ côi được nhận về trang trại Đồi Gió Hú, lớn lên cùng Catherine và yêu cô tha thiết. Khi Catherine chọn lấy người khác, tình yêu ấy biến thành cơn hận thù kéo sang cả thế hệ sau. Đây là tiểu thuyết duy nhất của Emily Brontë, dữ dội và u ám như chính vùng đồng hoang nước Anh nơi câu chuyện diễn ra.'),
(130, N'VN-030', N'Kiêu Hãnh Và Định Kiến', N'Jane Austen', 150000, N'https://bizweb.dktcdn.net/100/625/048/products/kieuhanhvadinhkien02-90544f39-5876-4e99-b699-889a59b47a85.webp?v=1791794589380', 38, N'Romance',
 N'Elizabeth Bennet thông minh, thẳng tính, còn ngài Darcy giàu có thì lạnh lùng và kiêu ngạo. Lần đầu gặp nhau, cả hai đều không ưa người kia. Phải qua nhiều hiểu lầm, họ mới nhận ra mình đã vội phán xét. Jane Austen viết về chuyện cưới gả ở nước Anh đầu thế kỷ 19 bằng giọng văn dí dỏm, và cặp đôi này vẫn là hình mẫu cho rất nhiều chuyện tình sau đó.'),
(131, N'VN-031', N'Truyện Kiều (Bản Minh Họa)', N'Nguyễn Du', 235000, N'https://bizweb.dktcdn.net/100/576/749/products/truyen-kieu-sach-tranh-bia.jpg?v=1765424399550', 55, N'Fiction',
 N'Thuý Kiều tài sắc vẹn toàn, phải bán mình chuộc cha rồi trải qua mười lăm năm lưu lạc trước khi gặp lại Kim Trọng. Với 3.254 câu thơ lục bát, Nguyễn Du viết nên tác phẩm lớn nhất của văn học cổ điển Việt Nam, nhiều câu đã đi vào lời nói hằng ngày. Bản này in khổ lớn, bìa cứng, có tranh minh hoạ của hoạ sĩ Nguyễn Công Hoan.'),
(132, N'VN-032', N'Tuổi Trẻ Đáng Giá Bao Nhiêu?', N'Rosie Nguyễn', 145000, N'https://bizweb.dktcdn.net/100/625/048/products/tuoitredanggiabaonhieu01-dce1acf4-c4ca-4986-9241-e5270998adb0-223f6531-0929-44a5-b05a-90e3da5c3e77-87c3531e-dcf1-4467-bd05-5cd1c6fe3f3a.webp?v=1791706382517', 31, N'Self-help',
 N'Rosie Nguyễn viết cho những người trẻ còn loay hoay không biết mình muốn gì. Sách chia thành ba phần học, làm, đi, kể lại những gì tác giả đã thử, đã sai và rút ra được: cách tự học, chọn việc, đọc sách, đi xa một mình. Giọng văn như một người chị nói chuyện, không lên lớp. Hợp với sinh viên và người mới ra trường.'),
(133, N'VN-033', N'Dám Bị Ghét', N'Kishimi Ichiro, Koga Fumitake', 142000, N'https://bizweb.dktcdn.net/100/625/048/products/dambighet01-68b619c2-a743-4679-bb9e-ca635a47ec73.webp?v=1791652547590', 48, N'Self-help',
 N'Một chàng trai đầy bất mãn tìm đến một triết gia, người cho rằng ai cũng có thể thay đổi và hạnh phúc ngay từ bây giờ. Qua năm đêm tranh luận, họ bàn về tâm lý học của Alfred Adler: đừng để quá khứ quyết định mình, phân biệt đâu là việc của mình và đâu là việc của người khác, đừng sống để được công nhận. Sách viết dạng đối thoại nên đọc nhanh mà vẫn phải nghĩ nhiều.'),
(134, N'VN-034', N'Ikigai - Bí Mật Sống Trường Thọ Và Hạnh Phúc Của Người Nhật', N'Ken Mogi', 105000, N'https://bizweb.dktcdn.net/100/625/048/products/ikigaibimatsongtruongthovahanh.webp?v=1791713518453', 24, N'Self-help',
 N'Ikigai là lý do khiến bạn muốn thức dậy mỗi sáng, và nó không nhất thiết phải to tát. Nhà khoa học thần kinh Ken Mogi giải thích khái niệm này qua năm trụ cột: bắt đầu từ việc nhỏ, giải phóng bản thân, hài hoà và bền vững, niềm vui từ điều nhỏ, sống trong hiện tại. Ví dụ trong sách đi từ đầu bếp sushi, thợ gốm tới đô vật sumo.'),
(135, N'VN-035', N'Tư Duy Nhanh Và Chậm', N'Daniel Kahneman', 269000, N'https://bizweb.dktcdn.net/100/197/269/products/462558750-1083111936819329-1957541486232979466-n.png?v=1730363480047', 41, N'Science',
 N'Bộ não có hai cách nghĩ: hệ thống 1 nhanh, theo trực giác; hệ thống 2 chậm, tốn sức và cẩn thận hơn. Daniel Kahneman, nhà tâm lý học đoạt giải Nobel Kinh tế năm 2002, chỉ ra khi nào trực giác đáng tin và khi nào nó đánh lừa ta. Sách khá dày, có nhiều thí nghiệm và câu đố để bạn tự thấy mình mắc lỗi ra sao.'),
(136, N'VN-036', N'Phi Lý Trí', N'Dan Ariely', 169000, N'https://bizweb.dktcdn.net/100/197/269/products/11.png?v=1676087122193', 58, N'Science',
 N'Vì sao ta mua thêm món không cần chỉ để được miễn phí giao hàng? Vì sao thuốc đắt tiền hơn lại có vẻ hiệu quả hơn? Dan Ariely, nhà kinh tế học hành vi, dùng nhiều thí nghiệm vui để cho thấy con người phi lý một cách có quy luật, nên có thể đoán trước. Đọc xong, bạn sẽ nhìn bảng giá và các chương trình khuyến mãi bằng con mắt khác.'),
(137, N'VN-037', N'Quốc Gia Khởi Nghiệp', N'Dan Senor, Saul Singer', 209000, N'https://bizweb.dktcdn.net/100/197/269/products/quoc-gia-khoi-nghiep-bia.png?v=1761556393673', 34, N'Business',
 N'Israel dân số ít, tài nguyên nghèo, nhưng lại có rất nhiều công ty công nghệ khởi nghiệp. Hai tác giả tìm câu trả lời trong văn hoá tranh luận thẳng thắn, kinh nghiệm quân ngũ, chính sách nhập cư và cách nhà nước đầu tư mạo hiểm. Mỗi chương là một câu chuyện về doanh nghiệp và con người cụ thể. Sách được giới khởi nghiệp Việt Nam nhắc tới nhiều.'),
(138, N'VN-038', N'Nhà Đầu Tư Thông Minh', N'Benjamin Graham, Jason Zweig', 280000, N'https://bizweb.dktcdn.net/100/625/048/products/nhadaututhongminh-3-4cm-b-01.jpg?v=1769398203657', 51, N'Business',
 N'Cuốn sách kinh điển về đầu tư giá trị của Benjamin Graham, thầy của Warren Buffett, xuất bản lần đầu năm 1949. Graham phân biệt đầu tư với đầu cơ, giới thiệu hình ảnh Ngài Thị Trường thất thường và khái niệm biên độ an toàn. Phần bình luận của Jason Zweig nối các ý đó với những ví dụ gần đây hơn. Sách nói về kỷ luật và tâm lý, không hứa làm giàu nhanh.'),
(139, N'VN-039', N'Chiến Lược Đại Dương Xanh', N'W. Chan Kim, Renée Mauborgne', 239000, N'https://bizweb.dktcdn.net/100/197/269/products/bia-chien-luoc-dai-duong-xanh-jpeg.jpg?v=1676113816667', 27, N'Business',
 N'Thay vì giành giật khách trong một thị trường đã chật, hãy tạo ra khoảng thị trường mới nơi chưa ai cạnh tranh. Hai giáo sư của trường INSEAD phân tích nhiều trường hợp, trong đó có đoàn xiếc Cirque du Soleil, rồi đưa ra công cụ như sơ đồ chiến lược và khung bốn hành động. Sách hợp với người kinh doanh, làm sản phẩm và sinh viên quản trị.'),
(140, N'VN-040', N'Tiểu Sử Steve Jobs', N'Walter Isaacson', 449000, N'https://bizweb.dktcdn.net/100/197/269/products/sach-tieu-su-steve-jobs-tai-ban-alphabooks.jpg?v=1587629624130', 44, N'Business',
 N'Walter Isaacson viết cuốn tiểu sử này từ hơn bốn mươi cuộc phỏng vấn với Steve Jobs cùng hơn một trăm cuộc trò chuyện với người thân, bạn bè và đối thủ. Sách kể từ gara ở California, lúc bị đẩy khỏi Apple, những năm ở Pixar, cho tới iPhone. Jobs hiện ra với cả hai mặt: tầm nhìn khác thường và tính cách khắc nghiệt với người chung quanh.'),
(141, N'VN-041', N'21 Bài Học Cho Thế Kỷ 21', N'Yuval Noah Harari', 236000, N'https://bizweb.dktcdn.net/100/625/048/products/thiet-ke-chua-co-ten-1768b4e8-d06a-488a-8c48-b6a45cb85132.png?v=1769398165803', 20, N'History',
 N'Nếu Sapiens nói về quá khứ thì cuốn này nói về hiện tại. Harari bàn về việc làm thời trí tuệ nhân tạo, tin giả, khủng bố, nhập cư, tôn giáo và chuyện nên dạy trẻ em điều gì khi không ai biết thế giới sẽ ra sao. Mỗi bài khá ngắn, có thể đọc riêng. Tác giả đặt câu hỏi nhiều hơn là đưa ra đáp án.'),
(142, N'VN-042', N'Nexus: Lược Sử Của Những Mạng Lưới Thông Tin', N'Yuval Noah Harari', 189000, N'https://bizweb.dktcdn.net/100/545/202/products/nexus-luoc-su-cua-nhung-mang-luoi-thong-tin-tu-thoi-dai-do-da-den-tri-tue-nhan-tao-ban-bo-tui.png?v=1796718860710', 37, N'History',
 N'Từ thần thoại, kinh sách, báo in tới mạng xã hội và trí tuệ nhân tạo, Harari kể lịch sử loài người qua cách ta tạo ra và truyền thông tin. Ông cho rằng nhiều thông tin hơn không tự nhiên dẫn tới sự thật hay sự khôn ngoan. Phần cuối bàn về điều khác biệt của AI: nó có thể tự ra quyết định và tạo ra ý tưởng mới. Cuốn sách nên đọc sau Sapiens.'),
(143, N'VN-043', N'Súng, Vi Trùng Và Thép', N'Jared Diamond', 339000, N'https://bizweb.dktcdn.net/100/545/202/products/sung-vi-trung-va-thep.png?v=1739954940257', 54, N'History',
 N'Vì sao người châu Âu đi chinh phục châu Mỹ mà không phải ngược lại? Jared Diamond cho rằng câu trả lời không nằm ở chủng tộc mà ở địa lý: nơi nào có sẵn cây trồng, vật nuôi thuận lợi thì sớm có lương thực dư, chữ viết, vũ khí và cả vi trùng. Tác phẩm đoạt giải Pulitzer năm 1998, nối lịch sử với sinh học, địa lý và ngôn ngữ học.'),
(144, N'VN-044', N'Tại Sao Phương Tây Vượt Trội?', N'Ian Morris', 468000, N'https://bizweb.dktcdn.net/100/545/202/products/tai-sao-phuong-tay-vuot-troi.png?v=1743821185907', 30, N'History',
 N'Ian Morris so sánh phương Đông và phương Tây suốt hơn mười nghìn năm, từ cuối kỷ băng hà tới nay. Ông dùng một chỉ số phát triển xã hội để đo năng lượng, tổ chức, thông tin và sức mạnh quân sự, rồi cho thấy địa lý đã đổi vai hai bên nhiều lần. Phần cuối bàn xem ưu thế ấy còn kéo dài bao lâu. Sách dày, hợp với người mê lịch sử thế giới.'),
(145, N'VN-045', N'Việt Nam Sử Lược (Bản Đặc Biệt)', N'Trần Trọng Kim', 250000, N'https://bizweb.dktcdn.net/100/576/749/products/viet-nam-su-luoc-ban-dac-biet-tb2019-665b9b244c724bd9b23d12d2f1876101-656f66b7-52a2-460d-acb4-484760423d52.jpg?v=1784695272590', 47, N'History',
 N'Bộ thông sử Việt Nam viết bằng chữ quốc ngữ được đọc rộng rãi nhất, do Trần Trọng Kim soạn đầu thế kỷ 20. Sách đi từ thời thượng cổ, qua thời Bắc thuộc, các triều đại tự chủ cho tới thời Pháp thuộc. Cách kể gọn, rõ theo từng triều vua nên dễ tra cứu. Người đọc ngày nay nên nhớ sách mang góc nhìn của thời nó ra đời. Bản này in bìa cứng.'),
(146, N'VN-046', N'Gen Vị Kỷ', N'Richard Dawkins', 246000, N'https://bizweb.dktcdn.net/100/545/202/products/gen-vi-ky.png?v=1744288313743', 23, N'Science',
 N'Richard Dawkins nhìn tiến hoá từ phía của gen: sinh vật là những cỗ máy mà gen dùng để tự nhân lên. Từ đó ông giải thích vì sao động vật vẫn giúp đỡ nhau, vì sao cha mẹ hy sinh cho con và vì sao có gian lận trong tự nhiên. Cuốn sách ra mắt năm 1976 cũng là nơi từ meme xuất hiện lần đầu. Không cần nền tảng sinh học vẫn theo được.'),
(147, N'VN-047', N'Vũ Trụ: Những Thế Giới Khả Hữu', N'Ann Druyan', 360000, N'https://bizweb.dktcdn.net/100/625/048/products/vutrunhungthegioikhahuuin01.webp?v=1791689023700', 40, N'Science',
 N'Cuốn sách nối tiếp Cosmos của Carl Sagan, do chính Ann Druyan, người vợ và cộng sự lâu năm của ông, viết. Bà kể những câu chuyện khoa học từ lúc sự sống bắt đầu tới các thế giới con người có thể đặt chân đến, xen kẽ chuyện về những nhà khoa học đã trả giá để bảo vệ sự thật. Sách của National Geographic nên có nhiều hình ảnh đẹp.'),
(148, N'VN-048', N'Bá Chủ AI', N'Parmy Olson', 269000, N'https://bizweb.dktcdn.net/100/625/048/products/ba-chu-ai-02-09d358ef-a6a0-470d-b35e-c88565166a5a.jpg?v=1769398058463', 57, N'Technology',
 N'Nhà báo Parmy Olson theo dõi hai con người đứng sau cuộc đua trí tuệ nhân tạo: Sam Altman của OpenAI và Demis Hassabis của DeepMind. Cả hai khởi đầu với mong muốn dùng AI để giúp ích cho nhân loại, rồi dần bị cuốn vào cuộc cạnh tranh giữa Microsoft và Google. Sách đọc như một câu chuyện dài và giúp hiểu ChatGPT đã ra đời trong bối cảnh nào.'),
(149, N'VN-049', N'45 Chương Mở Đầu Bộ Truyện Ngắn Doraemon - Tập 1', N'Fujiko F. Fujio', 55000, N'https://bizweb.dktcdn.net/100/576/749/products/doraemon-45-chuong-mo-dau-bo-truyen-ngan-1-91943fe5acb54a588fe98b44e6a4fe07-71dcaa31-4f8c-4199-9647-da24ba2f1884.jpg?v=1777117131313', 33, N'Manga',
 N'Doraemon, chú mèo máy đến từ thế kỷ 22, được gửi về quá khứ để giúp Nobita hậu đậu có tương lai tốt hơn. Tập này chọn các chương mở đầu của bộ truyện ngắn, với những bảo bối quen thuộc và các trò nghịch luôn kết thúc theo cách không ai ngờ. Hợp để bắt đầu làm quen với Doraemon hoặc ôn lại tuổi thơ.'),
(150, N'VN-050', N'Thám Tử Lừng Danh Conan - Combo Tập 1 Đến 5', N'Gosho Aoyama', 125000, N'https://bizweb.dktcdn.net/100/576/749/products/combo-1-5.jpg?v=1783508946423', 50, N'Manga',
 N'Thám tử trung học Kudo Shinichi bị ép uống một loại thuốc lạ và bị teo nhỏ thành cậu bé lớp một. Lấy tên Edogawa Conan, cậu sống ở nhà Ran, âm thầm giúp ông Mori phá án và lần theo tổ chức Áo Đen. Combo gồm năm tập đầu, đủ để làm quen các nhân vật chính và những vụ án đầu tiên.'),
(151, N'VN-051', N'Thanh Gươm Diệt Quỷ - Combo Tập 1 Đến 3', N'Koyoharu Gotouge', 90000, N'https://bizweb.dktcdn.net/100/576/749/products/combo-1-3.jpg?v=1788858105030', 26, N'Manga',
 N'Tanjiro đi bán than về thì thấy gia đình đã bị quỷ sát hại, chỉ còn em gái Nezuko sống sót nhưng hoá thành quỷ. Cậu quyết trở thành kiếm sĩ diệt quỷ để tìm cách đưa em trở lại làm người. Combo ba tập đầu kể về quá trình khổ luyện, kỳ tuyển chọn và những nhiệm vụ đầu tiên. Truyện có cảnh bạo lực.'),
(152, N'VN-052', N'Frieren - Pháp Sư Tiễn Táng - Tập 1', N'Yamada Kanehito, Abe Tsukasa', 45000, N'https://bizweb.dktcdn.net/100/576/749/products/frieren-phap-su-tien-tang-bia-tap-1.jpg?v=1775624589373', 43, N'Manga',
 N'Câu chuyện bắt đầu ở nơi các truyện khác kết thúc: nhóm anh hùng đã đánh bại Ma Vương. Với Frieren, một elf sống hàng nghìn năm, mười năm đồng hành chỉ như chớp mắt. Đến khi người anh hùng Himmel qua đời, cô mới tiếc vì chưa thật sự hiểu bạn mình, và lên đường lần nữa. Truyện giả tưởng nhẹ nhàng về thời gian, ký ức và lời tạm biệt.')
) v(Id, ISBN, Title, Author, Price, ImageUrl, Stock, Category, Description)
WHERE NOT EXISTS (SELECT 1 FROM Books b WHERE b.Id = v.Id OR b.ISBN = v.ISBN);
SET IDENTITY_INSERT Books OFF;

EXEC sp_addextendedproperty @name = N'sach_tieng_viet', @value = N'1';
COMMIT;
END
GO
-- Thông tin giao hàng và thanh toán của đơn. Đơn cũ được coi là trả tiền khi nhận hàng.
IF COL_LENGTH('Orders', 'PaymentMethod') IS NULL
    ALTER TABLE Orders ADD ReceiverName NVARCHAR(100) NULL, Phone NVARCHAR(20) NULL, Address NVARCHAR(300) NULL, City NVARCHAR(50) NULL,
        Note NVARCHAR(300) NULL, PaymentMethod NVARCHAR(10) NOT NULL CONSTRAINT DF_Orders_PaymentMethod DEFAULT N'COD',
        PaidAt DATETIME2 NULL, RefundedAt DATETIME2 NULL, PaymentRef NVARCHAR(50) NULL;
GO
