using Brasil57.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace Brasil57.Api;

// Only catalog queries explicitly routed here may use an asynchronously replicated standby.
internal sealed class CatalogReplicaBackoff
{
    private long _retryAfter;
    private long _healthyUntil;
    private int _consecutiveFailures;
    private string? _cachedConnection;
    private volatile DbContextOptions<StoreDbContext>? _cachedOptions;
    private readonly object _optionsLock = new();

    internal bool CanAttempt() => Environment.TickCount64 >= Interlocked.Read(ref _retryAfter);
    internal bool IsRecentlyHealthy() => Environment.TickCount64 < Interlocked.Read(ref _healthyUntil);
    internal void MarkHealthy()
    {
        Interlocked.Exchange(ref _consecutiveFailures, 0);
        Interlocked.Exchange(ref _healthyUntil, Environment.TickCount64 + 5000);
    }
    internal void MarkUnavailable()
    {
        Interlocked.Exchange(ref _healthyUntil, 0);
        var failures = Interlocked.Increment(ref _consecutiveFailures);
        var delayMs = failures switch { 1 => 5000L, 2 => 15000L, 3 => 30000L, _ => 60000L };
        Interlocked.Exchange(ref _retryAfter, Environment.TickCount64 + delayMs);
    }

    internal DbContextOptions<StoreDbContext> GetOptions(string connectionString)
    {
        var current = _cachedOptions;
        if (current is not null && string.Equals(_cachedConnection, connectionString, StringComparison.Ordinal))
            return current;
        lock (_optionsLock)
        {
            if (_cachedOptions is not null && string.Equals(_cachedConnection, connectionString, StringComparison.Ordinal))
                return _cachedOptions;
            _cachedConnection = connectionString;
            _cachedOptions = new DbContextOptionsBuilder<StoreDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.CommandTimeout(5))
                .Options;
            return _cachedOptions;
        }
    }
}

internal sealed class CatalogReadRouter(StoreDbContext primary, IConfiguration configuration, CatalogReplicaBackoff backoff, ILogger<CatalogReadRouter> logger)
{
    private readonly string? _replicaConnection = configuration.GetConnectionString("CatalogReplica");
    private readonly int _maxLagSeconds = Math.Clamp(configuration.GetValue("Catalog:ReplicaMaxLagSeconds", 30), 1, 300);

    internal async Task<T> ReadAsync<T>(Func<StoreDbContext, Task<T>> read, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_replicaConnection) || !backoff.CanAttempt()) return await read(primary);
        var options = backoff.GetOptions(_replicaConnection);
        await using (var replica = new StoreDbContext(options))
        {
            try
            {
                if (!backoff.IsRecentlyHealthy())
                {
                    await replica.Database.OpenConnectionAsync(ct);
                    await using var command = replica.Database.GetDbConnection().CreateCommand();
                    command.CommandTimeout = 5;
                    // An idle, caught-up standby can have an old or null replay timestamp.
                    // When pg_read_all_stats is available, verify streaming receiver status;
                    // otherwise fall back to comparing received vs replayed LSN for non-privileged roles.
                    command.CommandText = """
                        SELECT pg_is_in_recovery() AND (
                            COALESCE(EXTRACT(EPOCH FROM now() - pg_last_xact_replay_timestamp()) <= @max_lag, false)
                            OR CASE
                                WHEN pg_has_role(current_user, 'pg_read_all_stats', 'MEMBER') THEN EXISTS (
                                    SELECT 1 FROM pg_stat_wal_receiver
                                    WHERE status = 'streaming'
                                      AND last_msg_receipt_time >= now() - make_interval(secs => @max_lag)
                                      AND latest_end_lsn IS NOT NULL
                                      AND pg_last_wal_replay_lsn() >= latest_end_lsn
                                )
                                ELSE pg_last_wal_receive_lsn() IS NOT NULL
                                  AND pg_last_wal_replay_lsn() >= pg_last_wal_receive_lsn()
                            END
                        )
                        """;
                    var parameter = command.CreateParameter();
                    parameter.ParameterName = "max_lag";
                    parameter.Value = _maxLagSeconds;
                    command.Parameters.Add(parameter);
                    if (await command.ExecuteScalarAsync(ct) is not true)
                    {
                        backoff.MarkUnavailable();
                        logger.LogWarning("Réplica do catálogo fora do limite de lag; leitura no primary.");
                        return await read(primary);
                    }
                    backoff.MarkHealthy();
                }
                return await read(replica);
            }
            catch (PostgresException exception)
            {
                backoff.MarkUnavailable();
                logger.LogWarning(exception, "Consulta da réplica falhou ({SqlState}); leitura no primary.", exception.SqlState);
            }
            catch (NpgsqlException exception)
            {
                backoff.MarkUnavailable();
                logger.LogWarning(exception, "Réplica do catálogo indisponível; leitura no primary.");
            }
            catch (InvalidOperationException exception) when (exception.InnerException is NpgsqlException)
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
