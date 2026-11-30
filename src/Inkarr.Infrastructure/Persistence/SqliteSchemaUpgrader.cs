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

        await EnsureColumnAsync(db, "requests", "RetryCount", """ALTER TABLE "requests" ADD COLUMN "RetryCount" INTEGER NOT NULL DEFAULT 0;""", cancellationToken);
        await EnsureColumnAsync(db, "requests", "NextRetryAt", """ALTER TABLE "requests" ADD COLUMN "NextRetryAt" TEXT NULL;""", cancellationToken);
        await EnsureColumnAsync(db, "library_settings", "Username", """ALTER TABLE "library_settings" ADD COLUMN "Username" TEXT NOT NULL DEFAULT '';""", cancellationToken);
        await EnsureMilestone5TablesAsync(db, cancellationToken);
        await EnsureSpokarrTableAsync(db, cancellationToken);
        await EnsureReaderProfileTableAsync(db, cancellationToken);
        await EnsureSmtpTableAsync(db, cancellationToken);
        await EnsureReadingProgressTableAsync(db, cancellationToken);
    }

    private static Task<int> EnsureReadingProgressTableAsync(InkarrDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "reading_progress" (
                "UserId" TEXT NOT NULL,
                "BookKey" TEXT NOT NULL,
                "BookRef" TEXT NOT NULL,
                "Title" TEXT NOT NULL,
                "PrimaryAuthor" TEXT NOT NULL,
                "CoverImage" TEXT NULL,
                "Cfi" TEXT NOT NULL DEFAULT '',
                "Fraction" REAL NOT NULL DEFAULT 0,
                "ChapterLabel" TEXT NULL,
                "UpdatedAt" TEXT NOT NULL,
                CONSTRAINT "PK_reading_progress" PRIMARY KEY ("UserId", "BookKey")
            );
            CREATE INDEX IF NOT EXISTS "IX_reading_progress_UserId" ON "reading_progress" ("UserId");
            """,
            cancellationToken);

    private static Task<int> EnsureSmtpTableAsync(InkarrDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "smtp_settings" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_smtp_settings" PRIMARY KEY AUTOINCREMENT,
                "Enabled" INTEGER NOT NULL DEFAULT 0,
                "Host" TEXT NOT NULL DEFAULT '',
                "Port" INTEGER NOT NULL DEFAULT 587,
                "SecurityMode" TEXT NOT NULL DEFAULT 'StartTls',
                "Username" TEXT NOT NULL DEFAULT '',
                "PasswordProtected" TEXT NOT NULL DEFAULT '',
                "FromAddress" TEXT NOT NULL DEFAULT '',
                "FromName" TEXT NOT NULL DEFAULT 'Inkarr',
                "MaxAttachmentMb" INTEGER NOT NULL DEFAULT 45,
                "UpdatedAt" TEXT NOT NULL
            );
            """,
            cancellationToken);

    private static Task<int> EnsureReaderProfileTableAsync(InkarrDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "user_reader_profiles" (
                "UserId" TEXT NOT NULL CONSTRAINT "PK_user_reader_profiles" PRIMARY KEY,
                "OpdsTokenHash" TEXT NULL,
                "OpdsTokenCreatedAt" TEXT NULL,
                "KindleEmail" TEXT NULL,
                "AutoSendToKindle" INTEGER NOT NULL DEFAULT 0,
                "UpdatedAt" TEXT NOT NULL
            );
            """,
            cancellationToken);

    private static Task<int> EnsureSpokarrTableAsync(InkarrDbContext db, CancellationToken cancellationToken) =>
        db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "spokarr_settings" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_spokarr_settings" PRIMARY KEY AUTOINCREMENT,
                "Enabled" INTEGER NOT NULL,
                "ServerAddress" TEXT NOT NULL,
                "PublicAddress" TEXT NOT NULL,
                "Username" TEXT NOT NULL,
                "PasswordProtected" TEXT NOT NULL,
                "AllowMemberRequests" INTEGER NOT NULL,
                "UpdatedAt" TEXT NOT NULL
            );
            """,
            cancellationToken);

    private static async Task EnsureMilestone5TablesAsync(InkarrDbContext db, CancellationToken cancellationToken)
    {
        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "notification_settings" (
                "Id" INTEGER NOT NULL CONSTRAINT "PK_notification_settings" PRIMARY KEY AUTOINCREMENT,
                "DiscordEnabled" INTEGER NOT NULL,
                "DiscordWebhookProtected" TEXT NOT NULL,
                "NtfyEnabled" INTEGER NOT NULL,
                "NtfyAddress" TEXT NOT NULL,
                "NtfyTopic" TEXT NOT NULL,
                "NtfyTokenProtected" TEXT NOT NULL,
                "NotifyOnRequest" INTEGER NOT NULL,
                "NotifyOnAvailable" INTEGER NOT NULL,
                "NotifyOnFailed" INTEGER NOT NULL,
                "UpdatedAt" TEXT NOT NULL
            );
            """,
            cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "follows" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_follows" PRIMARY KEY,
                "UserId" TEXT NOT NULL,
                "Kind" TEXT NOT NULL,
                "TargetKey" TEXT NOT NULL,
                "TargetName" TEXT NOT NULL,
                "AutoRequest" INTEGER NOT NULL,
                "SeenBookRefsCsv" TEXT NOT NULL,
                "LastCheckedAt" TEXT NULL,
                "CreatedAt" TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_follows_UserId_TargetKey" ON "follows" ("UserId", "TargetKey");
            """,
            cancellationToken);

        await db.Database.ExecuteSqlRawAsync(
            """
            CREATE TABLE IF NOT EXISTS "reading_list_entries" (
                "Id" TEXT NOT NULL CONSTRAINT "PK_reading_list_entries" PRIMARY KEY,
                "UserId" TEXT NOT NULL,
                "Source" TEXT NOT NULL,
                "ExternalId" TEXT NOT NULL,
                "Title" TEXT NOT NULL,
                "PrimaryAuthor" TEXT NOT NULL,
                "Isbn13" TEXT NULL,
                "MatchedBookRef" TEXT NULL,
                "RequestId" TEXT NULL,
                "LastSyncedAt" TEXT NOT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS "IX_reading_list_entries_UserId_Source_ExternalId" ON "reading_list_entries" ("UserId", "Source", "ExternalId");
            """,
            cancellationToken);
    }

    private static async Task EnsureColumnAsync(
        InkarrDbContext db,
        string tableName,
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
        checkCmd.CommandText = "SELECT COUNT(*) FROM pragma_table_info($table) WHERE name = $name;";
        var tableParam = checkCmd.CreateParameter();
        tableParam.ParameterName = "$table";
        tableParam.Value = tableName;
        checkCmd.Parameters.Add(tableParam);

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
