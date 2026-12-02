using UniLibrary.Api.Data;
using UniLibrary.Api.Interfaces;
using UniLibrary.Api.Models;
using UniLibrary.Api.Models.Responses;

namespace UniLibrary.Api.Repos;

public sealed class BookFileRepository(PgSession db) : IBookFileRepository
{
    public void Store(string id, string name, byte[] bytes) => db.Execute("""
        INSERT INTO file_contents(file_id,stored_name,content) VALUES(@id,@name,@data)
        """, ("id",id), ("name",name), ("data",bytes));

    public void Replace(Book book, byte[] original, byte[]? convertedPreview)
    {
        Clear(book.Id);
        Store(book.FileId!,book.StoredFileName!,original);
        if (convertedPreview is not null) Store(book.PreviewFileId!,book.PreviewFileName!,convertedPreview);
        Attach(book);
        db.Execute("UPDATE books SET updated_at=now() WHERE id=@id", ("id",book.Id));
    }

    public void Attach(Book book)
    {
        if (book.File is { } f)
            db.Execute("""
                INSERT INTO book_files(book_id,file_id,original_file_name,stored_file_name,content_type,uploaded_at)
                VALUES(@id,@file,@name,@stored,@type,@time)
                """, ("id",book.Id), ("file",f.FileId), ("name",f.OriginalFileName), ("stored",f.StoredFileName),
                    ("type",f.ContentType), ("time",f.UploadedAt.ToUniversalTime()));
        if (book.Preview is { } p)
            db.Execute("""
                INSERT INTO book_previews(book_id,file_id,file_name,content_type,generated_at,status,error)
                VALUES(@id,@file,@name,@type,@time,@status,@error)
                """, ("id",book.Id), ("file",p.FileId), ("name",p.FileName), ("type",p.ContentType),
                    ("time",p.GeneratedAt?.ToUniversalTime()), ("status",p.Status), ("error",p.Error));
    }

    public void Clear(int id)
    {
        string[] old = (string[])db.Scalar("""
            SELECT ARRAY(SELECT file_id FROM book_files WHERE book_id=@id UNION
                         SELECT file_id FROM book_previews WHERE book_id=@id AND file_id IS NOT NULL)
            """, ("id",id))!;
        db.Execute("DELETE FROM book_previews WHERE book_id=@id", ("id",id));
        db.Execute("DELETE FROM book_files WHERE book_id=@id", ("id",id));
        db.Execute("""
            DELETE FROM file_contents c WHERE c.file_id=ANY(@ids)
              AND NOT EXISTS (SELECT 1 FROM book_files f WHERE f.file_id=c.file_id)
              AND NOT EXISTS (SELECT 1 FROM book_previews p WHERE p.file_id=c.file_id)
            """, ("ids",old));
    }

    public BookFileDownloadResult? Download(int id, bool preview)
    {
        const string originalSql = """
            SELECT f.original_file_name, f.content_type, c.content
            FROM book_files f JOIN file_contents c ON c.file_id=f.file_id WHERE f.book_id=@id
            """;
        const string previewSql = """
            SELECT coalesce(p.file_name,f.original_file_name), 'application/pdf', c.content
            FROM book_files f LEFT JOIN book_previews p USING(book_id)
            JOIN file_contents c ON c.file_id=coalesce(p.file_id,
                CASE WHEN lower(f.content_type)='application/pdf' OR lower(f.original_file_name) LIKE '%.pdf' THEN f.file_id END)
            WHERE f.book_id=@id
            """;
        using var cmd = db.Command(preview ? previewSql : originalSql, ("id",id));
        using var row = cmd.ExecuteReader();
        if (!row.Read()) return null;
        return new BookFileDownloadResult { FileName=row.GetString(0), ContentType=row.GetString(1),
            Stream=new MemoryStream(row.GetFieldValue<byte[]>(2), false), Inline=preview };
    }
}
