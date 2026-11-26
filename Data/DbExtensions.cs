using System.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace ClearwaterERP.Api.Data;

public static class DbExtensions
{
    /// <summary>
    /// Runs <paramref name="work"/> in a transaction. If one is already open (a bigger operation is
    /// calling in), it joins that one, and the outer operation decides whether to commit.
    /// </summary>
    public static async Task<T> InTransactionAsync<T>(this AppDbContext db, Func<Task<T>> work, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is not null)
            return await work();

        await using var transaction = await db.Database.BeginTransactionAsync(ct);
        var result = await work();
        await transaction.CommitAsync(ct);
        return result;
    }

    /// <summary>
    /// Runs one raw SQL statement and returns the first column of the first row (or null).
    /// It joins the current transaction if there is one.
    /// Raw SQL skips the tenant filter, so ALWAYS pass tenant_id explicitly.
    /// </summary>
    public static async Task<object?> ExecuteScalarAsync(
        this AppDbContext db, string sql, CancellationToken ct, params (string Name, object Value)[] parameters)
    {
        var connection = db.Database.GetDbConnection();
        var openedHere = connection.State != ConnectionState.Open;
        if (openedHere) await db.Database.OpenConnectionAsync(ct);

        try
        {
            await using var command = connection.CreateCommand();
            command.Transaction = db.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = sql;
            foreach (var (name, value) in parameters)
            {
                var parameter = command.CreateParameter();
                parameter.ParameterName = name;
                parameter.Value = value;
                command.Parameters.Add(parameter);
            }

            var result = await command.ExecuteScalarAsync(ct);
            return result is DBNull ? null : result;
        }
        finally
        {
            if (openedHere) await db.Database.CloseConnectionAsync();
        }
    }

    /// <summary>
    /// Locks one row until the current transaction ends, so two requests can't change the same
    /// document at once (e.g. post the same bill twice). <paramref name="table"/> must be a constant.
    /// </summary>
    public static async Task LockRowAsync(this AppDbContext db, string table, Guid id, Guid tenantId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("LockRowAsync needs an open transaction.");
        await db.Database.ExecuteSqlRawAsync(
            $"SELECT id FROM {table} WHERE id = {{0}} AND tenant_id = {{1}} FOR UPDATE", [id, tenantId], ct);
    }

    /// <summary>Locks several rows in id order (a fixed order, so two transactions can't deadlock).</summary>
    public static async Task LockRowsAsync(this AppDbContext db, string table, IEnumerable<Guid> ids, Guid tenantId, CancellationToken ct)
    {
        if (db.Database.CurrentTransaction is null)
            throw new InvalidOperationException("LockRowsAsync needs an open transaction.");
        await db.Database.ExecuteSqlRawAsync(
            $"SELECT id FROM {table} WHERE tenant_id = {{0}} AND id = ANY({{1}}) ORDER BY id FOR UPDATE",
            [tenantId, ids.Distinct().ToArray()], ct);
    }
}
