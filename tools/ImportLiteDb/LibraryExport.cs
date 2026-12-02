using System.Globalization;
using System.Security.Cryptography;
using LiteDB;
using UniLibrary.Api.Models;

namespace UniLibrary.Import;

internal sealed class LibraryExport(LiteDatabase legacy, TextWriter sql)
{
    private readonly Dictionary<(int?,string,string?,string?),int> snapshots = new();
    private readonly HashSet<int> userIds = new();

    private static string Literal(object? value) => value switch
    {
        null => "NULL",
        bool flag => flag ? "TRUE" : "FALSE",
        int number => number.ToString(CultureInfo.InvariantCulture),
        long number => number.ToString(CultureInfo.InvariantCulture),
        DateTime time => Literal(time.ToUniversalTime().ToString("O",CultureInfo.InvariantCulture)),
        string s when !s.Contains('\0') => "'" + s.Replace("'","''") + "'",
        _ => throw new InvalidDataException("Unsupported value in LiteDB.")
    };

    private void Insert(string tableAndColumns, params object?[] values) =>
        sql.WriteLine($"INSERT INTO {tableAndColumns} VALUES ({string.Join(",",values.Select(Literal))});");

    private int Snapshot(int? id, string name, string? email = null, string? group = null)
    {
        int? user = id.HasValue && userIds.Contains(id.Value) ? id : null;
        var key = (user,name,email,group);
        if (snapshots.TryGetValue(key,out int existing)) return existing;
        int next = snapshots.Count + 1;
        snapshots.Add(key,next);
        Insert("person_snapshots(id,user_id,full_name,email,reader_group)",next,user,name,email,group);
        return next;
    }

    private int? Staff(int? id, string? name) =>
        id.HasValue || name is not null ? Snapshot(id,name ?? "") : null;

    public void Write()
    {
        sql.WriteLine("""
            BEGIN;
            SET LOCAL standard_conforming_strings = on;
            LOCK TABLE users,books,person_snapshots,file_contents IN ACCESS EXCLUSIVE MODE;
            CREATE TEMP TABLE unilib_import_checks(passed boolean NOT NULL CHECK(passed)) ON COMMIT DROP;
            DO $check$ BEGIN
              IF EXISTS (SELECT FROM users UNION ALL SELECT FROM books UNION ALL SELECT FROM file_contents
                         UNION ALL SELECT FROM person_snapshots) THEN
                RAISE EXCEPTION 'UniLib import requires an empty target database';
              END IF;
            END $check$;
            """);
        var accounts = legacy.GetCollection<AppUser>("users").FindAll().ToList();
        foreach (var u in accounts)
        {
            userIds.Add(u.Id);
            Insert("users(id,full_name,email,password_hash,role,created_at)",u.Id,u.FullName,u.Email,u.PasswordHash,u.Role,u.CreatedAt);
        }
        foreach (var u in accounts.Where(u => u.IsApproved))
            Insert("user_approvals(user_id,approved_by_snapshot_id,approved_at)",u.Id,Staff(u.ApprovedByUserId,u.ApprovedByFullName),u.ApprovedAt);

        int fileCount = 0, bookCount = 0, rentalCount = 0;
        foreach (var file in legacy.FileStorage.FindAll())
        {
            using var buffer = new MemoryStream();
            legacy.FileStorage.Download(file.Id,buffer);
            byte[] bytes = buffer.ToArray();
            if (bytes.LongLength != file.Length) throw new InvalidDataException("Incomplete file: " + file.Id);
            string hash = Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
            sql.WriteLine($"INSERT INTO file_contents(file_id,stored_name,content) VALUES ({Literal(file.Id)},{Literal(file.Filename)},decode('{Convert.ToBase64String(bytes)}','base64'));");
            // Abort the transaction if PostgreSQL received different bytes.
            sql.WriteLine($"INSERT INTO unilib_import_checks SELECT EXISTS (SELECT FROM file_contents WHERE file_id={Literal(file.Id)} AND file_size_bytes={bytes.LongLength} AND encode(sha256(content),'hex')='{hash}');");
            fileCount++;
        }
        foreach (var document in legacy.GetCollection("books").FindAll())
        {
            Book b = LegacyBook.FromDocument(document);
            WriteBook(b);
            bookCount++;
            rentalCount += b.Rentals.Count;
        }

        foreach (var (table,column) in new[] { ("users","id"),("books","id"),("person_snapshots","id"),("book_rentals","rental_id") })
            sql.WriteLine($"SELECT setval(pg_get_serial_sequence('{table}','{column}'),coalesce(max({column}),1),count(*)>0) FROM {table};");
        sql.WriteLine("COMMIT;");
        Console.WriteLine($"Read {accounts.Count} users, {bookCount} books, {rentalCount} loans and {fileCount} files.");
    }

    private void WriteBook(Book b)
    {
        string? isbn = string.IsNullOrWhiteSpace(b.Isbn) || b.Isbn.Trim() == "-" ? null : b.Isbn.Trim();
        Insert("books(id,title,author,description,category,language,publisher,publication_year,page_count,isbn,cover_image_url,is_digital,total_copies,created_at,updated_at)",
            b.Id,b.Title,b.Author,b.Description,b.Category,b.Language,b.Publisher,b.PublicationYear,b.PageCount,isbn,b.CoverImageUrl,b.IsDigital,b.TotalCopies,b.CreatedAt,b.UpdatedAt);
        foreach (string tag in b.Tags.Distinct()) Insert("book_tags(book_id,tag)",b.Id,tag);
        if (b.File is { } f)
            Insert("book_files(book_id,file_id,original_file_name,stored_file_name,content_type,uploaded_at)",b.Id,f.FileId,f.OriginalFileName,f.StoredFileName,f.ContentType,f.UploadedAt);
        if (b.Preview is { } p)
            Insert("book_previews(book_id,file_id,file_name,content_type,generated_at,status,error)",b.Id,p.FileId,p.FileName,p.ContentType,p.GeneratedAt,p.Status,p.Error);
        foreach (var loan in b.Rentals)
            Insert("book_rentals(book_id,rental_id,reader_snapshot_id,issued_by_snapshot_id,returned_by_snapshot_id,rented_at,due_at,return_confirmed_at,status,note,return_note)",
                b.Id,loan.RentalId,Snapshot(loan.UserId,loan.FullName,loan.Email,loan.ReaderGroup),Staff(loan.IssuedByUserId,loan.IssuedByFullName),
                Staff(loan.ReturnedByUserId,loan.ReturnedByFullName),loan.RentedAt,loan.DueAt,loan.ReturnConfirmedAt,loan.Status,loan.Note,loan.ReturnNote);
        sql.WriteLine($"DO $check$ BEGIN IF (SELECT available_copies FROM book_catalog WHERE id={b.Id}) IS DISTINCT FROM {b.AvailableCopies} THEN RAISE EXCEPTION 'Inventory mismatch for book {b.Id}'; END IF; END $check$;");
    }
}
