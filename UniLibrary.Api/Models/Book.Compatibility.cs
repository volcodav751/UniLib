
namespace UniLibrary.Api.Models;

public partial class Book
{

    public string Title
    {
        get => EnsureInfo().Title;
        set => EnsureInfo().Title = value ?? string.Empty;
    }

    public string Author
    {
        get => EnsureInfo().Author;
        set => EnsureInfo().Author = value ?? string.Empty;
    }

    public string Description
    {
        get => EnsureInfo().Description;
        set => EnsureInfo().Description = value ?? string.Empty;
    }

    public string Category
    {
        get => EnsureInfo().Category;
        set => EnsureInfo().Category = value ?? string.Empty;
    }

    public string Language
    {
        get => EnsureInfo().Language;
        set => EnsureInfo().Language = value ?? string.Empty;
    }

    public string Publisher
    {
        get => EnsureInfo().Publisher;
        set => EnsureInfo().Publisher = value ?? string.Empty;
    }

    public int PublicationYear
    {
        get => EnsureInfo().PublicationYear;
        set => EnsureInfo().PublicationYear = value;
    }

    public int PageCount
    {
        get => EnsureInfo().PageCount;
        set => EnsureInfo().PageCount = value;
    }

    public string Isbn
    {
        get => EnsureInfo().Isbn;
        set => EnsureInfo().Isbn = value ?? string.Empty;
    }

    public bool IsDigital
    {
        get => EnsureInventory().IsDigital;
        set => EnsureInventory().IsDigital = value;
    }

    public bool IsAvailable
    {
        get => EnsureInventory().IsAvailable;
        set
        {
            BookInventory inventory = EnsureInventory();

            if (inventory.IsDigital)
            {
                return;
            }

            if (!value)
            {
                inventory.AvailableCopies = 0;
            }
            else if (inventory.AvailableCopies <= 0)
            {
                inventory.AvailableCopies = Math.Max(1, inventory.TotalCopies);
            }
        }
    }

    public int TotalCopies
    {
        get => EnsureInventory().TotalCopies;
        set => EnsureInventory().TotalCopies = value;
    }

    public int AvailableCopies
    {
        get => EnsureInventory().AvailableCopies;
        set => EnsureInventory().AvailableCopies = value;
    }

    public string? FileId
    {
        get => File?.FileId;
        set => EnsureFile().FileId = value ?? string.Empty;
    }

    public string? OriginalFileName
    {
        get => File?.OriginalFileName;
        set => EnsureFile().OriginalFileName = value ?? string.Empty;
    }

    public string? StoredFileName
    {
        get => File?.StoredFileName;
        set => EnsureFile().StoredFileName = value ?? string.Empty;
    }

    public string? ContentType
    {
        get => File?.ContentType;
        set => EnsureFile().ContentType = value ?? string.Empty;
    }

    public long? FileSizeBytes
    {
        get => File?.FileSizeBytes;
        set
        {
            if (value.HasValue)
            {
                EnsureFile().FileSizeBytes = value.Value;
            }
        }
    }

    public DateTime? FileUploadedAt
    {
        get => File?.UploadedAt;
        set
        {
            if (value.HasValue)
            {
                EnsureFile().UploadedAt = value.Value;
            }
        }
    }

    public string? PreviewFileId
    {
        get => Preview?.FileId;
        set => EnsurePreview().FileId = value;
    }

    public string? PreviewFileName
    {
        get => Preview?.FileName;
        set => EnsurePreview().FileName = value;
    }

    public string? PreviewContentType
    {
        get => Preview?.ContentType;
        set => EnsurePreview().ContentType = value;
    }

    public DateTime? PreviewGeneratedAt
    {
        get => Preview?.GeneratedAt;
        set => EnsurePreview().GeneratedAt = value;
    }

    public string? PreviewStatus
    {
        get => Preview?.Status;
        set => EnsurePreview().Status = value;
    }

    public string? PreviewError
    {
        get => Preview?.Error;
        set => EnsurePreview().Error = value;
    }

    public void ClearFileInfo()
    {
        File = null;
        Preview = null;
    }

    private BookInfo EnsureInfo()
    {
        Info ??= new BookInfo();
        return Info;
    }

    private BookInventory EnsureInventory()
    {
        Inventory ??= new BookInventory();
        return Inventory;
    }

    private BookFileAttachment EnsureFile()
    {
        File ??= new BookFileAttachment();
        return File;
    }

    private BookPreviewAttachment EnsurePreview()
    {
        Preview ??= new BookPreviewAttachment();
        return Preview;
    }
}
