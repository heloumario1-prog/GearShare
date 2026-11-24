using System.Data;
using System.Globalization;
using GearShare.Client.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;

namespace GearShare.Client.Services.Messaging;

/// <summary>
/// Serializes all Inbox processing for one booking across SQL Server sessions,
/// including multiple application instances. The lock is held until the
/// surrounding EF Core transaction commits or rolls back.
/// </summary>
public static class BookingInboxLock
{
    public static string ResourceName(Guid bookingId)
    {
        if (bookingId == Guid.Empty)
            throw new ArgumentException("BookingId cannot be empty.", nameof(bookingId));

        return "GearShare:BookingInbox:" + bookingId.ToString("N");
    }

    public static async Task AcquireAsync(
        ApplicationDbContext db,
        Guid bookingId,
        CancellationToken ct)
    {
        string resource = ResourceName(bookingId);

        var transaction = db.Database.CurrentTransaction?.GetDbTransaction()
            ?? throw new InvalidOperationException(
                "Booking Inbox locks require an active SQL transaction.");

        await using var command = db.Database.GetDbConnection().CreateCommand();
        command.Transaction = transaction;
        command.CommandTimeout = 20;
        command.CommandText = """
            DECLARE @lockResult int;
            EXEC @lockResult = sys.sp_getapplock
                @Resource = @resource,
                @LockMode = 'Exclusive',
                @LockOwner = 'Transaction',
                @LockTimeout = 15000;
            SELECT @lockResult;
            """;

        var parameter = command.CreateParameter();
        parameter.ParameterName = "@resource";
        parameter.DbType = DbType.String;
        parameter.Size = 255;
        parameter.Value = resource;
        command.Parameters.Add(parameter);

        object? rawResult = await command.ExecuteScalarAsync(ct);
        int result = rawResult is null or DBNull
            ? -999
            : Convert.ToInt32(rawResult, CultureInfo.InvariantCulture);

        // sp_getapplock returns 0 or 1 on success, negative on failure.
        // Throwing rolls back the EF transaction; RabbitMQ can retry.
        if (result < 0)
        {
            throw new InvalidOperationException(
                $"Failed to acquire booking Inbox lock for {bookingId} " +
                $"(sp_getapplock result {result}).");
        }
    }
}
