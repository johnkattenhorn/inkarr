using Inkarr.Domain.Users;
using Inkarr.Features.System;
using Inkarr.Infrastructure.Persistence;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace Inkarr.Features.Tests;

internal sealed class GetSystemStatusTests : IAsyncDisposable
{
    private readonly string _dbPath = Path.Combine(Path.GetTempPath(), $"inkarr-test-{Guid.NewGuid():N}.db");
    private InkarrDbContext? _db;

    private async Task<InkarrDbContext> CreateContextAsync()
    {
        var conn = new SqliteConnectionStringBuilder { DataSource = _dbPath }.ToString();
        var options = new DbContextOptionsBuilder<InkarrDbContext>().UseSqlite(conn).Options;
        var db = new InkarrDbContext(options);
        await db.Database.EnsureCreatedAsync();
        _db = db;
        return db;
    }

    [Test]
    public async Task Empty_database_reports_setup_required()
    {
        var db = await CreateContextAsync();
        var handler = new GetSystemStatus.Handler(db);

        var result = await handler.HandleAsync(new GetSystemStatus.Request(), CancellationToken.None);

        await Assert.That(result.IsError).IsFalse();
        await Assert.That(result.Value.SetupRequired).IsTrue();
        await Assert.That(result.Value.RequestCount).IsEqualTo(0);
    }

    [Test]
    public async Task Database_with_owner_reports_setup_complete()
    {
        var db = await CreateContextAsync();
        var owner = User.CreateOwner("admin", "admin@example.com", "hashed", DateTimeOffset.UtcNow).Value;
        db.Users.Add(owner);
        await db.SaveChangesAsync();

        var handler = new GetSystemStatus.Handler(db);
        var result = await handler.HandleAsync(new GetSystemStatus.Request(), CancellationToken.None);

        await Assert.That(result.IsError).IsFalse();
        await Assert.That(result.Value.SetupRequired).IsFalse();
    }

    public async ValueTask DisposeAsync()
    {
        if (_db is not null)
        {
            await _db.DisposeAsync();
        }

        SqliteConnection.ClearAllPools();
        if (File.Exists(_dbPath))
        {
            File.Delete(_dbPath);
        }
    }
}
