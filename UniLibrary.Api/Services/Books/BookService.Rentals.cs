using UniLibrary.Api.Models;
using UniLibrary.Api.Models.Requests;
using UniLibrary.Api.Services.Results;

namespace UniLibrary.Api.Services.Books;

public partial class BookService
{
    public ServiceResult<Book> StaffRentBook(int id, StaffCreateRentalRequest request) => db.Atomic(() =>
    {
        if (currentUser.UserId is not int staffId || users.GetById(staffId) is not { } staff || !staff.IsApproved
            || staff.Role is not (UserRoles.Teacher or UserRoles.Admin)) return ServiceResult<Book>.Forbidden();
        string name = request.FullName.Trim();
        string email = request.Email?.Trim() ?? "";
        if (name.Length == 0) return ServiceResult<Book>.BadRequest("Вкажіть ім’я читача.");
        var now = DateTime.UtcNow;
        var due = request.DueAt?.ToUniversalTime() ?? now.AddDays(14);
        if (due <= now) return ServiceResult<Book>.BadRequest("Термін повернення повинен бути в майбутньому.");

        if (!db.LockBook(id)) return ServiceResult<Book>.NotFound("Книгу не знайдено.");
        var book = books.GetById(id)!;
        if (book.IsDigital || book.AvailableCopies <= 0) return ServiceResult<Book>.BadRequest("Немає доступного фізичного примірника.");
        int? readerId = email.Length == 0 ? null : db.Scalar(
            "SELECT id FROM users WHERE lower(email)=lower(@email) FOR KEY SHARE", ("email",email)) as int?;
        if (readerId.HasValue && book.Rentals.Any(r => r.Status==RentalStatuses.Active && r.UserId==readerId))
            return ServiceResult<Book>.BadRequest("У цього читача вже є активна видача цієї книги.");

        var loan = new BookRental { UserId=readerId, FullName=name, Email=email, ReaderGroup=request.ReaderGroup?.Trim(),
            Note=request.Note?.Trim(), RentedAt=now, DueAt=due, IssuedByUserId=staff.Id, IssuedByFullName=staff.FullName };
        books.Issue(id,loan);
        return ServiceResult<Book>.Ok(books.GetById(id)!);
    });

    public ServiceResult<Book> StaffReturnBook(int id, int rentalId, StaffReturnRentalRequest? request = null) => db.Atomic(() =>
    {
        if (currentUser.UserId is not int staffId || users.GetById(staffId) is not { } staff || !staff.IsApproved
            || staff.Role is not (UserRoles.Teacher or UserRoles.Admin)) return ServiceResult<Book>.Forbidden();
        if (!db.LockBook(id)) return ServiceResult<Book>.NotFound("Книгу не знайдено.");
        var loan = books.GetById(id)!.Rentals.Find(r => r.RentalId==rentalId);
        if (loan is null) return ServiceResult<Book>.NotFound("Видачу не знайдено.");
        if (loan.Status!=RentalStatuses.Active) return ServiceResult<Book>.BadRequest("Цю книгу вже повернули.");
        loan.ReturnConfirmedAt=DateTime.UtcNow;
        loan.ReturnedByUserId=staff.Id;
        loan.ReturnedByFullName=staff.FullName;
        loan.ReturnNote=request?.ReturnNote?.Trim();
        books.Return(id,loan);
        return ServiceResult<Book>.Ok(books.GetById(id)!);
    });
}
