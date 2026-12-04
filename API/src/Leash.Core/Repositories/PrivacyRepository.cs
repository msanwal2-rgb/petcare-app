using System.Data.Common;
using Dapper;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Entities;
using Leash.Core.Models.Enums;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories.Interfaces;
using Npgsql;

namespace Leash.Core.Repositories;

/// <summary>See <see cref="IPrivacyRepository"/>.</summary>
public sealed class PrivacyRepository(NpgsqlDataSource db) : IPrivacyRepository
{
    private const string RequestColumns = """
        r.id AS "Id", r."userId" AS "UserId", r."contactEmail" AS "ContactEmail", r.type AS "Type", r.channel AS "Channel",
        r.details AS "Details", r."receivedAt" AS "ReceivedAt", r."identityStatus" AS "IdentityStatus", r."dueAt" AS "DueAt",
        r."extendedAt" AS "ExtendedAt", r."extensionReason" AS "ExtensionReason", r."assignedTo" AS "AssignedTo",
        r.status AS "Status", r."respondedAt" AS "RespondedAt", r.outcome AS "Outcome", r."availableUntil" AS "AvailableUntil",
        r."downloadedAt" AS "DownloadedAt", r."createdBy" AS "CreatedBy", r."createdAt" AS "CreatedAt",
        u.name AS "UserName", u.email AS "UserEmail", a.name AS "AssignedName",
        u."restrictedAt" AS "UserRestrictedAt", u."objectedTo" AS "UserObjectedTo"
        """;

    private const string RequestFrom = """
        FROM privacy_requests r
        LEFT JOIN users u ON u.id = r."userId"
        LEFT JOIN users a ON a.id = r."assignedTo"
        """;

    // ── The account ──────────────────────────────────────────────────────

    public async Task<PrivacySubjectEntity?> GetSubjectAsync(
        string userId, ITransactionScope? scope = null, bool forUpdate = false, CancellationToken ct = default)
    {
        var sql = $"""
            SELECT id AS "Id", name AS "Name", email AS "Email", status AS "Status", "passwordHash" AS "PasswordHash",
                   "lastLoginAt" AS "LastLoginAt", "pendingEmail" AS "PendingEmail", "restrictedAt" AS "RestrictedAt",
                   "objectedTo" AS "ObjectedTo"
            FROM users WHERE id = @userId {(forUpdate ? "FOR UPDATE" : "")}
            """;
        if (scope is not null)
            return await scope.Connection.QuerySingleOrDefaultAsync<PrivacySubjectEntity>(
                new CommandDefinition(sql, new { userId }, scope.Transaction, cancellationToken: ct));
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<PrivacySubjectEntity>(new CommandDefinition(sql, new { userId }, cancellationToken: ct));
    }

    public async Task<bool> EmailTakenAsync(string email, string exceptUserId, ITransactionScope scope, CancellationToken ct = default)
        => await scope.Connection.ExecuteScalarAsync<bool>(new CommandDefinition(
            """SELECT EXISTS (SELECT 1 FROM users WHERE email = @email AND id <> @exceptUserId)""",
            new { email, exceptUserId }, scope.Transaction, cancellationToken: ct));

    public Task SetPendingEmailAsync(string userId, string? email, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope, """UPDATE users SET "pendingEmail" = @email WHERE id = @userId""", new { userId, email }, ct);

    public Task ApplyPendingEmailAsync(string userId, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope,
            """
            UPDATE users SET email = "pendingEmail", verified = true, "pendingEmail" = NULL
            WHERE id = @userId AND "pendingEmail" IS NOT NULL
            """, new { userId }, ct);

    public Task SetRestrictedAsync(string userId, DateTimeOffset? at, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope, """UPDATE users SET "restrictedAt" = @at WHERE id = @userId""", new { userId, at }, ct);

    public Task AddObjectionAsync(string userId, string purpose, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope,
            """
            UPDATE users SET "objectedTo" = array_append("objectedTo", @purpose)
            WHERE id = @userId AND NOT (@purpose = ANY("objectedTo"))
            """, new { userId, purpose }, ct);

    // ── Requests ─────────────────────────────────────────────────────────

    public Task InsertAsync(PrivacyRequestEntity r, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope,
            """
            INSERT INTO privacy_requests (id, "userId", "contactEmail", type, channel, details, "receivedAt", "identityStatus",
                "dueAt", "extendedAt", "extensionReason", "assignedTo", status, "respondedAt", outcome, "availableUntil",
                "downloadedAt", "createdBy", "createdAt")
            VALUES (@Id, @UserId, @ContactEmail, @Type, @Channel, @Details, @ReceivedAt, @IdentityStatus,
                @DueAt, @ExtendedAt, @ExtensionReason, @AssignedTo, @Status, @RespondedAt, @Outcome, @AvailableUntil,
                @DownloadedAt, @CreatedBy, @CreatedAt)
            """, r, ct);

    public Task UpdateAsync(PrivacyRequestEntity r, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope,
            """
            UPDATE privacy_requests SET "userId" = @UserId, "contactEmail" = @ContactEmail, "identityStatus" = @IdentityStatus,
                "dueAt" = @DueAt, "extendedAt" = @ExtendedAt, "extensionReason" = @ExtensionReason, "assignedTo" = @AssignedTo,
                status = @Status, "respondedAt" = @RespondedAt, outcome = @Outcome, "availableUntil" = @AvailableUntil,
                "downloadedAt" = @DownloadedAt
            WHERE id = @Id
            """, r, ct);

    public async Task<PrivacyRequestEntity?> GetAsync(
        string id, ITransactionScope? scope = null, bool forUpdate = false, CancellationToken ct = default)
    {
        var sql = $"SELECT {RequestColumns} {RequestFrom} WHERE r.id = @id {(forUpdate ? "FOR UPDATE OF r" : "")}";
        if (scope is not null)
            return await scope.Connection.QuerySingleOrDefaultAsync<PrivacyRequestEntity>(
                new CommandDefinition(sql, new { id }, scope.Transaction, cancellationToken: ct));
        await using var conn = await db.OpenConnectionAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<PrivacyRequestEntity>(new CommandDefinition(sql, new { id }, cancellationToken: ct));
    }

    public async Task<IReadOnlyList<PrivacyRequestEntity>> ListForUserAsync(string userId, CancellationToken ct = default)
    {
        await using var conn = await db.OpenConnectionAsync(ct);
        return [.. await conn.QueryAsync<PrivacyRequestEntity>(new CommandDefinition(
            $"""SELECT {RequestColumns} {RequestFrom} WHERE r."userId" = @userId ORDER BY r."receivedAt" DESC, r.id LIMIT 100""",
            new { userId }, cancellationToken: ct))];
    }

    public Task CloseDownloadsAsync(string userId, string type, DateTimeOffset now, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope,
            """
            UPDATE privacy_requests SET "availableUntil" = @now
            WHERE "userId" = @userId AND type = @type AND "availableUntil" > @now
            """, new { userId, type, now }, ct);

    public Task MarkDownloadedAsync(string id, DateTimeOffset at, ITransactionScope scope, CancellationToken ct = default)
        => Exec(scope, """UPDATE privacy_requests SET "downloadedAt" = @at WHERE id = @id""", new { id, at }, ct);

    public async Task<AdminPrivacyPage> SearchAsync(AdminPrivacyQuery query, DateTimeOffset now, CancellationToken ct = default)
    {
        var where = new List<string> { "true" };
        if (!string.IsNullOrEmpty(query.Status)) where.Add("r.status = @Status");
        if (!string.IsNullOrEmpty(query.Type)) where.Add("r.type = @Type");
        if (!string.IsNullOrEmpty(query.UserId)) where.Add("r.\"userId\" = @UserId");
        var filter = string.Join(" AND ", where);
        var limit = Math.Clamp(query.Limit, 1, 100);
        var offset = (Math.Max(1, query.Page) - 1) * limit;

        await using var conn = await db.OpenConnectionAsync(ct);
        var args = new { query.Status, query.Type, query.UserId, limit, offset, now };
        var rows = await conn.QueryAsync<PrivacyRequestEntity>(new CommandDefinition(
            $"""
            SELECT {RequestColumns} {RequestFrom}
            WHERE {filter}
            ORDER BY (r.status = 'open') DESC,
                     CASE WHEN r.status = 'open' THEN r."dueAt" END ASC,
                     r."receivedAt" DESC, r.id
            LIMIT @limit OFFSET @offset
            """, args, cancellationToken: ct));
        var counts = await conn.QuerySingleAsync<(int Total, int Open, int Overdue)>(new CommandDefinition(
            $"""
            SELECT count(*)::int,
                   count(*) FILTER (WHERE r.status = 'open')::int,
                   count(*) FILTER (WHERE r.status = 'open' AND r."dueAt" < @now)::int
            FROM privacy_requests r WHERE {filter}
            """, args, cancellationToken: ct));
        return new AdminPrivacyPage([.. rows.Select(r => r.ToAdminDto(now))], counts.Total, counts.Open, counts.Overdue);
    }

    // ── Exports ──────────────────────────────────────────────────────────

    public async Task<IReadOnlyList<ExportedSection>> ReadExportAsync(string userId, ExportKind kind, CancellationToken ct = default)
    {
        var result = new List<ExportedSection>();
        await using var conn = await db.OpenConnectionAsync(ct);

        // One snapshot for the whole file: a booking moving while it is read
        // must not appear in one section and not in the next.
        await using var tx = await conn.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);

        foreach (var section in ExportPlan.Sections)
        {
            var columns = ExportPlan.Columns(section, kind);
            if (columns.Count == 0) continue;

            var select = string.Join(", ", columns.Select(c => Select(section, c)));
            await using var cmd = new NpgsqlCommand(
                $"SELECT {select} FROM {section.Table} t WHERE {section.Where} ORDER BY {section.OrderBy}", conn, tx);
            cmd.Parameters.AddWithValue("userId", userId);

            var rows = new List<object?[]>();
            await using (var reader = await cmd.ExecuteReaderAsync(ct))
            {
                while (await reader.ReadAsync(ct))
                {
                    var row = new object?[columns.Count];
                    for (var i = 0; i < columns.Count; i++) row[i] = Value(reader, i, columns[i]);
                    rows.Add(row);
                }
            }
            if (rows.Count > 0) result.Add(new ExportedSection(section, columns, rows));
        }

        await tx.CommitAsync(ct);
        return result;
    }

    /// <summary>
    /// Text-like columns are read as text, so an <c>inet</c> reads as the
    /// address and a <c>jsonb</c> as its document.
    /// </summary>
    private static string Select(ExportSection section, PersonalDataRule column)
    {
        var name = column.Location.Column;
        if (section.Expressions?.TryGetValue(name, out var expression) == true) return $"({expression})";
        return column.Shape is Shape.Value or Shape.Json or Shape.FreeText or Shape.Url or Shape.Id
            ? $"t.\"{name}\"::text"
            : $"t.\"{name}\"";
    }

    private static object? Value(DbDataReader reader, int i, PersonalDataRule column)
    {
        if (reader.IsDBNull(i)) return null;
        var value = reader.GetValue(i);
        if (column.Shape == Shape.Json && value is string json) return new ExportDocument.JsonText(json);
        return value switch
        {
            DateTime d when reader.GetDataTypeName(i) == "date" => ExportDocument.Date(d),
            DateTime d => ExportDocument.Time(d),
            DateTimeOffset o => ExportDocument.Time(o.UtcDateTime),
            DateOnly d => d.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture),
            _ => value,
        };
    }

    private static Task Exec(ITransactionScope scope, string sql, object args, CancellationToken ct)
        => scope.Connection.ExecuteAsync(new CommandDefinition(sql, args, scope.Transaction, cancellationToken: ct));
}
