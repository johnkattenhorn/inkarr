using Inkarr.Domain.Books;
using Inkarr.Domain.Files;
using Inkarr.Domain.Requests;

namespace Inkarr.Features.Requests;

public sealed record RequestDto(
    RequestId Id,
    BookRef BookRef,
    string Title,
    string PrimaryAuthor,
    string? Isbn13,
    string? CoverImage,
    EbookFormat PreferredFormat,
    string Status,
    double Progress,
    string? Eta,
    bool IsStalled,
    string? MessageCode,
    string? AcquisitionClient,
    string? LibraryLink,
    bool CanDownload,
    string RequestedByUsername,
    string? DecidedByUsername,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt)
{
    public static RequestDto From(
        BookRequest req,
        string requestedByUsername,
        string? decidedByUsername,
        string libraryDirectory)
    {
        var canDownload = !string.IsNullOrEmpty(req.ImportedFilePath)
            && !SafeFilePath.ResolveWithinRoot(libraryDirectory, req.ImportedFilePath).IsError
            && File.Exists(req.ImportedFilePath);

        return new RequestDto(
            req.Id,
            req.BookRef,
            req.Title,
            req.PrimaryAuthor,
            req.Isbn13,
            req.CoverImage,
            req.PreferredFormat,
            req.Status.ToString(),
            req.Progress,
            req.Eta,
            req.IsStalled,
            req.MessageCode,
            req.AcquisitionClient,
            req.LibraryLink,
            canDownload,
            requestedByUsername,
            decidedByUsername,
            req.CreatedAt,
            req.UpdatedAt);
    }
}
