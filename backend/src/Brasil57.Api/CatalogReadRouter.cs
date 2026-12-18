using Brasil57.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Brasil57.Api;

// Only catalog queries explicitly routed here may use an asynchronously replicated standby.
internal sealed class CatalogReplicaBackoff
{
    private long _retryAfter;

    internal bool CanAttempt() => Environment.TickCount64 >= Interlocked.Read(ref _retryAfter);
    internal void MarkUnavailable() => Interlocked.Exchange(ref _retryAfter, Environment.TickCount64 + 5000);
}

internal sealed class CatalogReadRouter(StoreDbContext primary, IConfiguration configuration, CatalogReplicaBackoff backoff, ILogger<CatalogReadRouter> logger)
{
    private readonly string? _replicaConnection = configuration.GetConnectionString("CatalogReplica");
    private readonly int _maxLagSeconds = Math.Clamp(configuration.GetValue("Catalog:ReplicaMaxLagSeconds", 30), 1, 300);

    internal async Task<T> ReadAsync<T>(Func<StoreDbContext, Task<T>> read, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_replicaConnection) || !backoff.CanAttempt()) return await read(primary);
        var options = new DbContextOptionsBuilder<StoreDbContext>().UseNpgsql(_replicaConnection).Options;
        await using (var replica = new StoreDbContext(options))
        {
            try
            {
                await replica.Database.OpenConnectionAsync(ct);
                await using var command = replica.Database.GetDbConnection().CreateCommand();
                // An idle, caught-up standby can have an old or null replay timestamp.
                // Its receiver must be streaming, recently heard from the primary,
                // and replayed through the latest WAL position reported by it.
                command.CommandText = """
                    SELECT pg_is_in_recovery() AND (
                        COALESCE(EXTRACT(EPOCH FROM now() - pg_last_xact_replay_timestamp()) <= @max_lag, false)
                        OR EXISTS (
                            SELECT 1 FROM pg_stat_wal_receiver
                            WHERE status = 'streaming'
                              AND last_msg_receipt_time >= now() - make_interval(secs => @max_lag)
                              AND latest_end_lsn IS NOT NULL
                              AND pg_last_wal_replay_lsn() >= latest_end_lsn
                        )
                    )
                    """;
                var parameter = command.CreateParameter();
                parameter.ParameterName = "max_lag";
                parameter.Value = _maxLagSeconds;
                command.Parameters.Add(parameter);
                if (await command.ExecuteScalarAsync(ct) is true) return await read(replica);
                logger.LogWarning("Réplica do catálogo fora do limite de lag; leitura no primary.");
            }
            catch (PostgresException exception) when (exception.SqlState is "40001" or "57014" or "57P01" or "57P02" or "57P03")
            {
                backoff.MarkUnavailable();
                logger.LogWarning(exception, "Consulta da r?plica interrompida; leitura no primary.");
            }
            catch (NpgsqlException exception) when (exception is not PostgresException)
            {
                backoff.MarkUnavailable();
                logger.LogWarning(exception, "Réplica do catálogo indisponível; leitura no primary.");
            }
            catch (InvalidOperationException exception) when (exception.InnerException is NpgsqlException and not PostgresException)
            {
                backoff.MarkUnavailable();
                logger.LogWarning(exception, "Réplica do catálogo indisponível; leitura no primary.");
            }
            catch (TimeoutException exception)
            {
                backoff.MarkUnavailable();
                logger.LogWarning(exception, "Timeout da réplica do catálogo; leitura no primary.");
            }
            catch (TaskCanceledException exception) when (!ct.IsCancellationRequested)
            {
                backoff.MarkUnavailable();
                logger.LogWarning(exception, "Timeout da réplica do catálogo; leitura no primary.");
            }
        }
        return await read(primary);
    }
}
