using UniLibrary.Api.Data;
using UniLibrary.Api.Interfaces;
using UniLibrary.Api.Models;
using UniLibrary.Api.Models.Requests;
using UniLibrary.Api.Models.Responses;
using UniLibrary.Api.Services.Results;

namespace UniLibrary.Api.Services.Files;

public sealed class BookFileService(PgSession db, IBookFileRepository files, PdfPreviewService previews) : IBookFileService
{
    public const long MaxFileSize = 100L * 1024 * 1024;

    public async Task<ServiceResult<BookFileUploadResponse>> UploadFileAsync(int bookId, UploadBookFileRequest request)
    {
        var file = request.File;
        if (file is null || file.Length <= 0 || file.Length > MaxFileSize)
            return ServiceResult<BookFileUploadResponse>.BadRequest("Оберіть непорожній файл розміром до 100 МіБ.");
        string name = Path.GetFileName(file.FileName.Replace('\\','/'));
        string ext = Path.GetExtension(name).ToLowerInvariant();
        if (!FileContentTypeResolver.AllowedExtensions.Contains(ext))
            return ServiceResult<BookFileUploadResponse>.BadRequest("Дозволені формати: PDF, DOC, DOCX, TXT, RTF, ODT.");
        if (db.Scalar("SELECT id FROM books WHERE id=@id", ("id",bookId)) is null)
            return ServiceResult<BookFileUploadResponse>.NotFound("Книгу не знайдено.");

        using var stream = new MemoryStream((int)file.Length);
        await file.CopyToAsync(stream);
        byte[] bytes = stream.ToArray();
        var pdf = await previews.CreatePreviewPdfAsync(bytes, name);
        string storedName = Guid.NewGuid() + ext;
        string originalId = $"books/{bookId}/original/{storedName}";
        var book = new Book { Id=bookId,
            File=new() { FileId=originalId, OriginalFileName=name, StoredFileName=storedName,
                ContentType=FileContentTypeResolver.Resolve(ext,file.ContentType), FileSizeBytes=bytes.LongLength,
                UploadedAt=DateTime.UtcNow },
            Preview=new() { Status=pdf.Success ? "Ready" : "Failed", Error=pdf.ErrorMessage } };
        if (pdf.Success)
        {
            book.Preview.FileId = pdf.OriginalIsPdf ? originalId : $"books/{bookId}/preview/{Guid.NewGuid()}.pdf";
            book.Preview.FileName = pdf.OriginalIsPdf ? name : Path.ChangeExtension(name,".pdf");
            book.Preview.ContentType = "application/pdf";
            book.Preview.GeneratedAt = DateTime.UtcNow;
        }
        return db.Atomic(() =>
        {
            if (!db.LockBook(bookId)) return ServiceResult<BookFileUploadResponse>.NotFound("Книгу не знайдено.");
            files.Replace(book,bytes,pdf.OriginalIsPdf ? null : pdf.PdfBytes);
            return ServiceResult<BookFileUploadResponse>.Ok(new() { Id=bookId, FileId=originalId,
                OriginalFileName=name, StoredFileName=storedName, ContentType=book.ContentType,
                FileSizeBytes=bytes.LongLength, PreviewStatus=book.PreviewStatus, PreviewError=book.PreviewError,
                PreviewFileId=book.PreviewFileId, PreviewFileName=book.PreviewFileName, Message="Файл збережено." });
        });
    }

    public ServiceResult<BookFileDownloadResult> DownloadFile(int bookId) => Read(bookId,false);
    public ServiceResult<BookFileDownloadResult> PreviewFile(int bookId) => Read(bookId,true);

    private ServiceResult<BookFileDownloadResult> Read(int id, bool preview) =>
        files.Download(id,preview) is { } file ? ServiceResult<BookFileDownloadResult>.Ok(file)
            : ServiceResult<BookFileDownloadResult>.NotFound(preview ? "PDF-перегляд недоступний." : "Файлу не знайдено.");

    public ServiceResult DeleteFile(int bookId) => db.Atomic(() =>
    {
        if (!db.LockBook(bookId) || db.Scalar("SELECT book_id FROM book_files WHERE book_id=@id", ("id",bookId)) is null)
            return ServiceResult.NotFound("Файл не знайдено.");
        files.Clear(bookId);
        db.Execute("UPDATE books SET updated_at=now() WHERE id=@id", ("id",bookId));
        return ServiceResult.NoContent();
    });
}
