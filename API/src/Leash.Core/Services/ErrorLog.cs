using System.Text.Json;
using System.Threading.Channels;
using Leash.Core.Models.Dtos;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services.Interfaces;
using Microsoft.Extensions.Configuration;

namespace Leash.Core.Services;

/// <summary>See <see cref="IErrorLog"/>.</summary>
public sealed class ErrorLog : IErrorLog
{
    private const int BatchSize = 200;
    private const int MaxMessage = 2_000;
    private const int MaxStack = 8_000;
    private const int MaxPath = 1_000;
    private const int MaxMetadataValue = 4_000;

    private readonly IMonitoringRepository _repository;
    private readonly Channel<ErrorRecord> _queue;
    private long _dropped;

    public ErrorLog(IMonitoringRepository repository, IConfiguration config)
    {
        _repository = repository;
        var capacity = Math.Clamp(config.GetValue("Telemetry:Errors:QueueCapacity", 2_000), 1, 100_000);
        _queue = Channel.CreateBounded<ErrorRecord>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
        });
    }

    public long Dropped => Interlocked.Read(ref _dropped);

    public bool TryEnqueue(ErrorRecord error)
    {
        if (_queue.Writer.TryWrite(error)) return true;
        Interlocked.Increment(ref _dropped);
        return false;
    }

    public ValueTask<bool> WaitForWorkAsync(CancellationToken ct = default) => _queue.Reader.WaitToReadAsync(ct);

    public async Task<int> FlushAsync(CancellationToken ct = default)
    {
        var written = 0;
        var batch = new List<ErrorRecord>(BatchSize);

        while (true)
        {
            batch.Clear();
            while (batch.Count < BatchSize && _queue.Reader.TryRead(out var error)) batch.Add(error);
            if (batch.Count == 0) return written;

            var events = batch.Select(Prepare).ToList();

            // One delta per problem, in fingerprint order so two servers
            // flushing at once lock the group rows in the same order. The
            // title is the latest occurrence's wording.
            var groups = events
                .Select((e, i) => (Event: e, Raw: batch[i]))
                .GroupBy(x => x.Event.Fingerprint)
                .OrderBy(g => g.Key, StringComparer.Ordinal)
                .Select(g =>
                {
                    var latest = g.MaxBy(x => x.Event.OccurredAt);
                    return new ErrorGroupDelta(
                        g.Key, latest.Event.Origin, ErrorFingerprint.Title(Scrubbed(latest.Raw)),
                        latest.Event.ExceptionType, latest.Event.Route, g.LongCount(),
                        g.Min(x => x.Event.OccurredAt), g.Max(x => x.Event.OccurredAt));
                })
                .ToList();

            try
            {
                await _repository.WriteErrorsAsync(events, groups, ct);
            }
            catch
            {
                Interlocked.Add(ref _dropped, batch.Count);
                throw;
            }

            written += batch.Count;
            if (batch.Count < BatchSize) return written;
        }
    }

    /// <summary>The record with every free-text field scrubbed — what fingerprint and title are computed from.</summary>
    private static ErrorRecord Scrubbed(ErrorRecord e) => e with
    {
        Message = ErrorScrubber.Clean(e.Message, MaxMessage),
        StackTrace = ErrorScrubber.Clean(e.StackTrace, MaxStack),
        Path = ErrorScrubber.Clean(e.Path, MaxPath),
    };

    private static ErrorEventWrite Prepare(ErrorRecord raw)
    {
        var e = Scrubbed(raw);
        var metadata = e.Metadata is { Count: > 0 }
            ? JsonSerializer.Serialize(e.Metadata.ToDictionary(
                kv => kv.Key, kv => ErrorScrubber.Clean(kv.Value, MaxMetadataValue)))
            : null;

        return new ErrorEventWrite(
            ErrorFingerprint.Of(e), e.OccurredAt.ToUniversalTime(), e.Origin, e.Level,
            Cut(e.ExceptionType, 200), e.Message, e.StackTrace, Cut(e.Method, 10), Cut(e.RouteTemplate, 300),
            e.Path, e.Status, e.UserId, e.Ip, Cut(e.UserAgent, 512), e.Source, Cut(e.AppVersion, 32),
            Cut(e.RequestId, 100), metadata);
    }

    private static string Cut(string? value, int max)
        => string.IsNullOrEmpty(value) ? "" : value.Length > max ? value[..max] : value;
}
