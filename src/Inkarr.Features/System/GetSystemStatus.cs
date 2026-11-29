using System.Reflection;
using ErrorOr;
using Inkarr.Domain.Users;
using Inkarr.Features.Abstractions;
using Inkarr.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.System;

public static class GetSystemStatus
{
    private static readonly string AppVersion =
        typeof(GetSystemStatus).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?.Split('+', 2)[0]
        ?? "0.1.0";

    public sealed record Request;

    public sealed record Response(
        string Version,
        bool SetupRequired,
        int RequestCount);

    public sealed class Handler(InkarrDbContext db) : IHandler<Request, Response>
    {
        public async Task<ErrorOr<Response>> HandleAsync(Request request, CancellationToken cancellationToken)
        {
            var hasOwner = await db.Users
                .AsNoTracking()
                .AnyAsync(static u => u.Role == UserRole.Owner, cancellationToken);

            var requestCount = await db.Requests
                .AsNoTracking()
                .CountAsync(cancellationToken);

            return new Response(AppVersion, !hasOwner, requestCount);
        }
    }
}
