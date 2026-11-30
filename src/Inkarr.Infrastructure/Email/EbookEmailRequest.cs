namespace Inkarr.Infrastructure.Email;

public sealed record EbookEmailRequest(
    string RecipientAddress,
    string Title,
    string PrimaryAuthor,
    string FilePath,
    string FileName,
    string ContentType);
