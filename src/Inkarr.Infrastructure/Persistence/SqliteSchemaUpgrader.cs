using Microsoft.EntityFrameworkCore;

namespace Inkarr.Infrastructure.Persistence;

internal static class SqliteSchemaUpgrader
{
    public static async Task ApplyIncrementalSchemaAsync(InkarrDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "indexer_settings" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_indexer_settings" PRIMARY KEY AUTOINCREMENT,
                "ProwlarrEnabled" INTEGER NOT NULL,
                "ProwlarrAddress" TEXT NOT NULL,
                "ProwlarrApiKeyProtected" TEXT NOT NULL,
                "ProwlarrCategories" TEXT NOT NULL,
                "NewznabEnabled" INTEGER NOT NULL,
                "NewznabAddress" TEXT NOT NULL,
                "NewznabApiKeyProtected" TEXT NOT NULL,
                "NewznabCategories" TEXT NOT NULL,
                "AutoPickEnabled" INTEGER NOT NULL,
                "RequireAuthor" INTEGER NOT NULL,
                "MinAutoScore" INTEGER NOT NULL,
                "UpdatedAt" TEXT NOT NULL
            );
            """,
            cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "download_client_settings" (
                "ClientKind" TEXT NOT NULL CONSTRAINT "PK_download_client_settings" PRIMARY KEY,
                "Protocol" TEXT NOT NULL,
                "Enabled" INTEGER NOT NULL,
                "Priority" INTEGER NOT NULL,
                "ServerAddress" TEXT NOT NULL,
                "Username" TEXT NOT NULL,
                "SecretProtected" TEXT NOT NULL,
                "Category" TEXT NOT NULL,
                "PathFrom" TEXT NOT NULL,
                "PathTo" TEXT NOT NULL,
                "UpdatedAt" TEXT NOT NULL
            );
            """,
            cancellationToken);

        await EnsureColumnAsync(db, "RetryCount", """ALTER TABLE "requests" ADD COLUMN "RetryCount" INTEGER NOT NULL DEFAULT 0;""", cancellationToken);
        await EnsureColumnAsync(db, "NextRetryAt", """ALTER TABLE "requests" ADD COLUMN "NextRetryAt" TEXT NULL;""", cancellationToken);
    }

    private static async Task EnsureColumnAsync(
        InkarrDbContext db,
        string columnName,
        string alterSql,
        CancellationToken cancellationToken)
    {
        var conn = db.Database.GetDbConnection();
        if (conn.State != System.Data.ConnectionState.Open)
        {
            await conn.OpenAsync(cancellationToken);
        }

        await using var checkCmd = conn.CreateCommand();
        checkCmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info('requests') WHERE name = $name;";
        var param = checkCmd.CreateParameter();
        param.ParameterName = "$name";
        param.Value = columnName;
        checkCmd.Parameters.Add(param);

        var count = Convert.ToInt64(await checkCmd.ExecuteScalarAsync(cancellationToken), System.Globalization.CultureInfo.InvariantCulture);
        if (count > 0)
        {
            return;
        }

        await db.Database.ExecuteSqlRawAsync(alterSql, cancellationToken);
    }
}
