using Leash.Core.Models.Entities;

namespace Leash.Core.Repositories.Interfaces;

/// <summary>The Overview's business figures: tiles for the window and the span before it, and the leaderboards.</summary>
public interface IBusinessRepository
{
    /// <summary>
    /// Everything for [<paramref name="from"/>, <paramref name="to"/>) in one
    /// read transaction under the 5 s statement timeout; the previous tiles
    /// cover the same span immediately before. Each board holds at most
    /// <paramref name="take"/> rows.
    /// </summary>
    Task<BusinessRows> ReadAsync(
        DateTimeOffset from, DateTimeOffset to, bool includeCancelled, int take, CancellationToken ct = default);
}
