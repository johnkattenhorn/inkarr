using Inkarr.Domain.Books;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;
using Vogen;

namespace Inkarr.Infrastructure.Persistence;

[EfCoreConverter<UserId>]
[EfCoreConverter<SessionId>]
[EfCoreConverter<InviteId>]
[EfCoreConverter<RequestId>]
[EfCoreConverter<BookRef>]
internal sealed partial class VogenEfCoreConverters;
