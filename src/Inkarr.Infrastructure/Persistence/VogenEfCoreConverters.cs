using Inkarr.Domain.Books;
using Inkarr.Domain.Follows;
using Inkarr.Domain.ReadingLists;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;
using Vogen;

namespace Inkarr.Infrastructure.Persistence;

[EfCoreConverter<UserId>]
[EfCoreConverter<SessionId>]
[EfCoreConverter<InviteId>]
[EfCoreConverter<RequestId>]
[EfCoreConverter<FollowId>]
[EfCoreConverter<ReadingListEntryId>]
[EfCoreConverter<BookRef>]
internal sealed partial class VogenEfCoreConverters;
