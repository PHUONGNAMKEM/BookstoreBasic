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
