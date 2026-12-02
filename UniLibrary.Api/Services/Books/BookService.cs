using Npgsql;
using UniLibrary.Api.Data;
using UniLibrary.Api.Interfaces;
using UniLibrary.Api.Models;
using UniLibrary.Api.Models.Requests;
using UniLibrary.Api.Services.Results;

namespace UniLibrary.Api.Services.Books;

public partial class BookService(PgSession db, IBookRepository books, IUserRepository users,
    ICurrentUserService currentUser, IBookFileRepository files) : IBookService
{
    private int? VisibleReader => currentUser.IsInRole(UserRoles.Teacher) || currentUser.IsInRole(UserRoles.Admin)
        ? null : currentUser.UserId ?? -1;

    public List<Book> GetAll(CatalogQuery? filter = null) => books.GetAll(VisibleReader,filter:filter);
    public ServiceResult<Book> GetById(int id) => books.GetById(id, VisibleReader) is { } book
        ? ServiceResult<Book>.Ok(book) : ServiceResult<Book>.NotFound("Книгу не знайдено.");
    public List<Book> GetBooksWithActiveRentals() => books.GetAll(activeOnly:true);

    public ServiceResult<Book> Create(CreateBookRequest request)
    {
        if (BookRequestValidator.Validate(request) is string error) return ServiceResult<Book>.BadRequest(error);
        return Save(() =>
        {
            var book = BookMapper.CreateFromRequest(request,0);
            books.Add(book);
            return ServiceResult<Book>.Created(book);
        });
    }

    public ServiceResult<Book> Update(int id, CreateBookRequest request)
    {
        if (BookRequestValidator.Validate(request) is string error) return ServiceResult<Book>.BadRequest(error);
        return Save(() =>
        {
            if (!db.LockBook(id)) return ServiceResult<Book>.NotFound("Книгу не знайдено.");
            var book = books.GetById(id)!;
            if (book.ActiveRentalCount > 0 && (request.IsDigital || request.TotalCopies < book.ActiveRentalCount))
                return ServiceResult<Book>.BadRequest($"На руках у читачів ще {book.ActiveRentalCount} примірників.");
            BookMapper.UpdateBook(book,request,book.ActiveRentalCount);
            books.Update(book);
            return ServiceResult<Book>.Ok(book);
        });
    }

    private ServiceResult<Book> Save(Func<ServiceResult<Book>> work)
    {
        try { return db.Atomic(work); }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.UniqueViolation && ex.ConstraintName == "books_isbn_key")
        { return ServiceResult<Book>.BadRequest("Книга з таким ISBN уже є в каталозі."); }
    }

    public ServiceResult Delete(int id) => db.Atomic(() =>
    {
        if (!db.LockBook(id)) return ServiceResult.NotFound("Книгу не знайдено.");
        if (db.Scalar("SELECT 1 FROM book_rentals WHERE book_id=@id LIMIT 1", ("id",id)) is not null)
            return ServiceResult.BadRequest("Книга має історію видач. Її видалення заборонено.");
        files.Clear(id);
        books.Delete(id);
        return ServiceResult.NoContent();
    });
}
