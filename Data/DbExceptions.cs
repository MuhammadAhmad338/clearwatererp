using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace ClearwaterERP.Api.Data;

public static class DbExceptions
{
    /// <summary>
    /// True when Postgres rejected the save because of a unique index. That can happen when two
    /// requests pass the "already exists?" check at the same moment.
    /// </summary>
    public static bool IsUniqueViolation(this DbUpdateException ex) =>
        ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation };
}
