
using RabbitMQ.Client;

namespace GearShare.Client.Services.Messaging;

public sealed class RabbitMqConnectionManager(
    ConnectionFactory factory,
    ILogger<RabbitMqConnectionManager> logger
) : BackgroundService
{
    private IConnection? _connection;

    public IConnection? CurrentConnection
    {
        get
        {
            var connection = Volatile.Read(ref _connection);

            return connection is { IsOpen: true }
                ? connection
                : null;
        }
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            if (_connection == null)
            {
                try
                {
                    if (string.IsNullOrWhiteSpace(factory.UserName)
                        || string.IsNullOrWhiteSpace(factory.Password))
                    {
                        logger.LogError(
                            "RabbitMQ credentials are missing.");

                        return;
                    }

                    var connection =
                        await factory.CreateConnectionAsync(
                            stoppingToken);

                    connection.RecoverySucceededAsync += (_, _) =>
                    {
                        logger.LogInformation(
                            "RabbitMQ connection recovered.");

                        return Task.CompletedTask;
                    };

                    connection.ConnectionShutdownAsync += (_, args) =>
                    {
                        if (!stoppingToken.IsCancellationRequested)
                        {
                            logger.LogWarning(
                                "RabbitMQ connection interrupted: {Reason}",
                                args.ReplyText);
                        }

                        return Task.CompletedTask;
                    };

                    Volatile.Write(ref _connection, connection);

                    logger.LogInformation(
                        "Persistent RabbitMQ connection established.");
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogWarning(
                        ex,
                        "RabbitMQ connection failed. Retrying in 5 seconds.");
                }
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(5),
                    stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }
    }

    public override async Task StopAsync(
        CancellationToken cancellationToken)
    {
        await base.StopAsync(cancellationToken);

        var connection =
            Interlocked.Exchange(ref _connection, null);

        if (connection != null)
        {
            try
            {
                await connection.CloseAsync(cancellationToken);
            }
            catch (Exception ex)
            {
                logger.LogWarning(
                    ex,
                    "RabbitMQ connection could not close cleanly.");
            }
            finally
            {
                await connection.DisposeAsync();
            }
        }
    }
}
