using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;

namespace Inkarr.Domain.Tests;

internal sealed class BookRequestTests
{
    [Test]
    public async Task Auto_approved_request_starts_in_searching_state()
    {
        var userId = UserId.New();
        var now = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

        var created = BookRequest.Create(
            BookRef.From("hc:12345"),
            "The Hobbit",
            "J. R. R. Tolkien",
            EbookFormat.Epub,
            userId,
            autoApprove: true,
            now);

        await Assert.That(created.IsError).IsFalse();
        await Assert.That(created.Value.Status).IsEqualTo(RequestStatus.Searching);
        await Assert.That(created.Value.DecidedBy).IsEqualTo(userId);
    }

    [Test]
    public async Task Pending_request_can_be_approved_by_manager()
    {
        var requester = UserId.New();
        var manager = UserId.New();
        var now = new DateTimeOffset(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

        var request = BookRequest.Create(
            BookRef.From("hc:12345"),
            "The Hobbit",
            "J. R. R. Tolkien",
            EbookFormat.Epub,
            requester,
            autoApprove: false,
            now).Value;

        var approved = request.Approve(manager, now.AddMinutes(5));

        await Assert.That(approved.IsError).IsFalse();
        await Assert.That(request.Status).IsEqualTo(RequestStatus.Searching);
        await Assert.That(request.DecidedBy).IsEqualTo(manager);
    }
}
