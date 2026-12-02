using UniLibrary.Api.Models;

namespace UniLibrary.Api.Interfaces;

public interface IBookRepository
{
    List<Book> GetAll(int? readerId = null, bool activeOnly = false, CatalogQuery? filter = null);
    Book? GetById(int id, int? readerId = null);
    void Add(Book book);
    void Update(Book book);
    bool Delete(int id);
    void Issue(int bookId, BookRental rental);
    void Return(int bookId, BookRental rental);
}
