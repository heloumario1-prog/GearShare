using Microsoft.Data.SqlClient;

namespace GearShare.Admin.Services;

internal static class SqlServerErrors
{
    // The SQL Server execution strategy can wrap a deadlock from SaveChanges
    // in InvalidOperationException, with DbUpdateException between it and SQL.
    public static bool IsDeadlock(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            if (current is SqlException { Number: 1205 }) return true;
        }
        return false;
    }
}
