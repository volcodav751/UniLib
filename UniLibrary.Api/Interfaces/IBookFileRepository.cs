using UniLibrary.Api.Models;
using UniLibrary.Api.Models.Responses;

namespace UniLibrary.Api.Interfaces;

public interface IBookFileRepository
{
    void Replace(Book book, byte[] original, byte[]? convertedPreview);
    BookFileDownloadResult? Download(int bookId, bool preview);
    void Clear(int bookId);
}
