using System.Text.Json;
using Npgsql;
using UniLibrary.Api.Data;
using UniLibrary.Api.Interfaces;
using UniLibrary.Api.Models;

namespace UniLibrary.Api.Repos;

public sealed class BookRepository(PgSession db) : IBookRepository
{
    public List<Book> GetAll(int? readerId = null, bool activeOnly = false, CatalogQuery? filter = null)
        => ReadBooks(null, readerId, activeOnly, filter);

    public Book? GetById(int id, int? readerId = null)
        => ReadBooks(id, readerId, false, null).SingleOrDefault();

    private List<Book> ReadBooks(int? id, int? readerId, bool activeOnly, CatalogQuery? filter)
    {
        var conditions = new List<string>();
        var args = new List<(string, object?)>();
        if (id.HasValue) { conditions.Add("b.id=@id"); args.Add(("id", id)); }
        if (activeOnly) conditions.Add("b.active_count>0");
        if (filter is not null) AddFilters(filter, conditions, args);

        string visibleRentals = readerId.HasValue ? """AND r."UserId"=@reader""" : "";
        if (readerId.HasValue) args.Add(("reader", readerId));
        if (activeOnly) visibleRentals += """ AND r."Status"='Active'""";
        string where = conditions.Count == 0 ? "" : " WHERE " + string.Join(" AND ", conditions);
        string sql = $"""
            SELECT b.*, (SELECT coalesce(jsonb_agg(to_jsonb(r) - 'book_id' ORDER BY r."RentalId"), '[]'::jsonb)
                         FROM rental_details r WHERE r.book_id=b.id {visibleRentals})::text AS rentals
            FROM book_catalog b {where} ORDER BY b.title,b.id
            """;
        using var cmd = db.Command(sql, args.ToArray());
        using var rows = cmd.ExecuteReader();
        var books = new List<Book>();
        while (rows.Read())
        {
            string? Str(string column) => rows[column] as string;
            var book = new Book
            {
                Id = (int)rows["id"], Title = (string)rows["title"], Author = (string)rows["author"],
                Description = (string)rows["description"], Category = (string)rows["category"],
                Language = (string)rows["language"], Publisher = (string)rows["publisher"],
                PublicationYear = (int)rows["publication_year"], PageCount = (int)rows["page_count"],
                Isbn = Str("isbn") ?? "", CoverImageUrl = Str("cover_image_url"),
                IsDigital = (bool)rows["is_digital"], TotalCopies = (int)rows["total_copies"],
                AvailableCopies = (int)rows["available_copies"], ActiveRentalCount = (int)rows["active_count"],
                CreatedAt = (DateTime)rows["created_at"], UpdatedAt = (DateTime)rows["updated_at"],
                Tags = [.. (string[])rows["tags"]],
                Rentals = JsonSerializer.Deserialize<List<BookRental>>((string)rows["rentals"])!
            };
            if (Str("file_id") is string fileId)
                book.File = new() { FileId=fileId, OriginalFileName=(string)rows["original_file_name"],
                    StoredFileName=(string)rows["stored_file_name"], ContentType=(string)rows["content_type"],
                    FileSizeBytes=(long)rows["file_size_bytes"], UploadedAt=(DateTime)rows["uploaded_at"] };
            if (Str("preview_status") is not null || Str("preview_file_id") is not null || Str("preview_error") is not null)
                book.Preview = new() { FileId=Str("preview_file_id"), FileName=Str("preview_name"),
                    ContentType=Str("preview_type"), GeneratedAt=rows["generated_at"] as DateTime?,
                    Status=Str("preview_status"), Error=Str("preview_error") };
            books.Add(book);
        }
        return books;
    }

    private static void AddFilters(CatalogQuery f, List<string> clauses, List<(string, object?)> args)
    {
        if (!string.IsNullOrWhiteSpace(f.Search))
        {
            clauses.Add("""
                EXISTS (SELECT 1 FROM unnest(ARRAY[b.title,b.author,b.isbn,b.publisher,b.category,b.language,
                    CASE WHEN b.is_digital THEN 'Цифрова' ELSE 'Фізична' END,
                    CASE WHEN b.is_digital THEN 'Цифрова' WHEN available_copies>0 THEN 'Доступна'
                         WHEN active_count>0 THEN 'Всі копії зайняті' ELSE 'Недоступна' END,
                    CASE WHEN active_count>0 THEN 'Видано: ' || active_count ELSE '—' END] || b.tags) AS item(value)
                    WHERE strpos(lower(item.value),lower(@search))>0)
                """);
            args.Add(("search",f.Search.Trim()));
        }
        void Match(string expr, string parameter, string[] values)
        {
            if (values.Length == 0) return;
            clauses.Add(expr + " = ANY(@" + parameter + ")");
            args.Add((parameter,values));
        }
        Match("b.category","categories",f.Categories);
        Match("b.language","languages",f.Languages);
        Match("b.publication_year::text","years",f.Years);
        Match("CASE WHEN b.file_id IS NULL THEN 'Без файлу' ELSE coalesce(upper(substring(b.original_file_name from '[.]([^.]+)$')),'Файл') END","formats",f.Formats);
        if (f.OnlyAvailable) clauses.Add("(b.is_digital OR b.available_copies>0)");
        if (f.OnlyDigital) clauses.Add("b.is_digital");
        if (f.OnlyPhysical) clauses.Add("NOT b.is_digital");
        if (f.OnlyRented) clauses.Add("b.active_count>0");
        if (f.OnlyWithFile) clauses.Add("b.file_id IS NOT NULL");
    }

    private static (string, object?)[] Fields(Book b) =>
    [
        ("title", b.Title), ("author", b.Author), ("description", b.Description), ("category", b.Category),
        ("language", b.Language), ("publisher", b.Publisher), ("year", b.PublicationYear),
        ("pages", b.PageCount), ("isbn", string.IsNullOrWhiteSpace(b.Isbn) || b.Isbn.Trim()=="-" ? null : b.Isbn.Trim()),
        ("cover", b.CoverImageUrl), ("digital", b.IsDigital), ("total", b.TotalCopies),
        ("created", b.CreatedAt.ToUniversalTime()), ("updated", b.UpdatedAt.ToUniversalTime())
    ];

    public void Add(Book b)
    {
        const string sql = """
            INSERT INTO books(title,author,description,category,language,publisher,
                publication_year,page_count,isbn,cover_image_url,is_digital,total_copies,created_at,updated_at)
            VALUES (@title,@author,@description,@category,@language,@publisher,
                @year,@pages,@isbn,@cover,@digital,@total,@created,@updated) RETURNING id
            """;
        b.Id = (int)db.Scalar(sql, Fields(b))!;
        SaveTags(b);
    }

    public void Update(Book b)
    {
        db.Execute("""
            UPDATE books SET title=@title,author=@author,description=@description,category=@category,
                language=@language,publisher=@publisher,publication_year=@year,page_count=@pages,isbn=@isbn,
                cover_image_url=@cover,is_digital=@digital,total_copies=@total,updated_at=@updated WHERE id=@id
            """, [.. Fields(b), ("id", b.Id)]);
        db.Execute("DELETE FROM book_tags WHERE book_id=@id", ("id", b.Id));
        SaveTags(b);
    }

    private void SaveTags(Book b) => db.Execute("""
        INSERT INTO book_tags(book_id,tag) SELECT @id,tag FROM unnest(@tags::text[]) AS tag
        """, ("id",b.Id), ("tags",b.Tags.ToArray()));

    public bool Delete(int id) => db.Execute("DELETE FROM books WHERE id=@id", ("id",id)) != 0;

    public void Issue(int bookId, BookRental loan)
    {
        int reader = db.Snapshot(loan.UserId,loan.FullName,loan.Email,loan.ReaderGroup);
        int? Staff(int? id, string? name) => id.HasValue || name is not null ? db.Snapshot(id,name ?? "") : null;
        int? issuer = Staff(loan.IssuedByUserId,loan.IssuedByFullName);
        int? receiver = Staff(loan.ReturnedByUserId,loan.ReturnedByFullName);
        const string sql = """
            INSERT INTO book_rentals(book_id,reader_snapshot_id,issued_by_snapshot_id,
                returned_by_snapshot_id,rented_at,due_at,return_confirmed_at,status,note,return_note)
            VALUES (@book,@reader,@issuer,@receiver,@time,@due,@returned,@status,@note,@return_note)
            RETURNING rental_id
            """;
        loan.RentalId = (int)db.Scalar(sql, ("book",bookId), ("reader",reader),
            ("issuer",issuer), ("receiver",receiver), ("time",loan.RentedAt.ToUniversalTime()),
            ("due",loan.DueAt.ToUniversalTime()), ("returned",loan.ReturnConfirmedAt?.ToUniversalTime()),
            ("status",loan.Status), ("note",loan.Note), ("return_note",loan.ReturnNote))!;
        Touch(bookId);
    }

    public void Return(int bookId, BookRental loan)
    {
        int receiver = db.Snapshot(loan.ReturnedByUserId,loan.ReturnedByFullName ?? "");
        db.Execute("""
            UPDATE book_rentals SET returned_by_snapshot_id=@receiver,return_confirmed_at=@time,
                status='Returned',return_note=@note WHERE book_id=@book AND rental_id=@number AND status='Active'
            """, ("receiver",receiver), ("time",loan.ReturnConfirmedAt), ("note",loan.ReturnNote),
                ("book",bookId), ("number",loan.RentalId));
        Touch(bookId);
    }

    private void Touch(int id) => db.Execute("UPDATE books SET updated_at=now() WHERE id=@id", ("id",id));
}
