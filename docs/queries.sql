-- Каталог та фактична кількість доступних примірників
SELECT id, title, author, total_copies, available_copies
FROM book_catalog ORDER BY title;

-- Історія видач із назвою книги, ім'ям читача та строком повернення
SELECT b.title, r."FullName" AS reader, r."RentedAt" AS issued,
       r."DueAt" AS due, r."Status" AS status
FROM rental_details r JOIN books b ON b.id = r.book_id
ORDER BY issued DESC;

-- Прострочені активні видачі
SELECT b.title, r."FullName" AS reader, r."DueAt" AS due
FROM rental_details r JOIN books b ON b.id = r.book_id
WHERE r."Status" = 'Active' AND r."DueAt" < now()
ORDER BY due;

-- Розмір і контрольна сума реальних файлів у PostgreSQL
SELECT b.title, f.original_file_name, octet_length(c.content) AS bytes,
       encode(sha256(c.content), 'hex') AS sha256,
       p.file_id = f.file_id AS preview_uses_original
FROM books b JOIN book_files f ON f.book_id = b.id
JOIN file_contents c ON c.file_id = f.file_id
LEFT JOIN book_previews p ON p.book_id = b.id
ORDER BY b.id;
