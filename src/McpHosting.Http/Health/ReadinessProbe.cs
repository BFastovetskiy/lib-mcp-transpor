using McpHosting.Configuration;

namespace McpHosting.Http.Health;

/// <summary>Result of the server readiness check.</summary>
/// <param name="IsReady">The server is ready to accept traffic.</param>
/// <param name="Description">Failure reason (for logs and the response body).</param>
public sealed record ReadinessResult(bool IsReady, string? Description = null)
{
    /// <summary>Ready.</summary>
    public static ReadinessResult Ready { get; } = new(true);
}

/// <summary>
/// Readiness check (database is available, index is built, etc.). The consumer registers
/// implementations in DI; when there are no checks, the server is considered ready.
/// </summary>
public interface IReadinessCheck
{
    /// <summary>Returns the check result; an exception is treated as "not ready".</summary>
    Task<ReadinessResult> CheckAsync(CancellationToken cancellationToken);
}

/// <summary>
/// Runs readiness checks with the result cached for
/// <see cref="HealthOptions.ReadyCacheSeconds"/> seconds so that health probes do not load the dependencies.
/// </summary>
public sealed class ReadinessProbe
{
    private readonly IReadOnlyList<IReadinessCheck> _checks;
    private readonly TimeSpan _cacheDuration;
    private readonly TimeProvider _timeProvider;
    private readonly SemaphoreSlim _gate = new(1, 1);

    private ReadinessResult? _cached;
    private DateTimeOffset _cachedUntil;

    /// <summary>Creates the probe from the registered checks.</summary>
    public ReadinessProbe(IEnumerable<IReadinessCheck> checks, HealthOptions options, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(checks);
        ArgumentNullException.ThrowIfNull(options);

        _checks = checks.ToArray();
        _cacheDuration = TimeSpan.FromSeconds(Math.Max(0, options.ReadyCacheSeconds));
        _timeProvider = timeProvider ?? TimeProvider.System;
    }

    /// <summary>Returns the (possibly cached) readiness result.</summary>
    public async Task<ReadinessResult> CheckAsync(CancellationToken cancellationToken)
    {
        if (_checks.Count == 0)
            return ReadinessResult.Ready;

        if (TryGetCached(out var cached))
            return cached;

        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (TryGetCached(out cached))
                return cached;

            var result = await RunChecksAsync(cancellationToken).ConfigureAwait(false);

            _cached = result;
            _cachedUntil = _timeProvider.GetUtcNow() + _cacheDuration;

            return result;
        }
        finally
        {
            _gate.Release();
        }
    }

    private bool TryGetCached(out ReadinessResult result)
    {
        result = ReadinessResult.Ready;

        if (_cacheDuration <= TimeSpan.Zero || _cached is null || _timeProvider.GetUtcNow() >= _cachedUntil)
            return false;

        result = _cached;
        return true;
    }

    private async Task<ReadinessResult> RunChecksAsync(CancellationToken cancellationToken)
    {
        foreach (var check in _checks)
        {
            try
            {
                var result = await check.CheckAsync(cancellationToken).ConfigureAwait(false);
                if (!result.IsReady)
                    return result;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception)
            {
                return new ReadinessResult(false, exception.Message);
            }
        }

        return ReadinessResult.Ready;
    }
}
