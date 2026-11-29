using Inkarr.Domain.Books;
using Inkarr.Domain.Follows;
using Inkarr.Domain.ReadingLists;
using Inkarr.Domain.Requests;
using Inkarr.Domain.Users;
using Vogen;

[assembly: VogenDefaults(openApiSchemaCustomizations: OpenApiSchemaCustomizations.GenerateOpenApiMappingExtensionMethod)]

namespace Inkarr.Api.OpenApi;

[OpenApiMarker<UserId>]
[OpenApiMarker<SessionId>]
[OpenApiMarker<InviteId>]
[OpenApiMarker<RequestId>]
[OpenApiMarker<FollowId>]
[OpenApiMarker<ReadingListEntryId>]
[OpenApiMarker<BookRef>]
internal sealed partial class OpenApiMarkers;
