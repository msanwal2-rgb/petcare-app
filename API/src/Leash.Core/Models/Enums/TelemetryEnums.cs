namespace Leash.Core.Models.Enums;

/// <summary>
/// Where a request came from, as the monitoring logs record it (STATUS §3-MON).
///
/// <b>Reported, not proven.</b> A native app says what it is in
/// <c>X-Leash-Platform</c>; a browser is recognised by the headers browsers
/// send. Either can be faked by anybody with curl, so a source is for reading
/// a chart, never for deciding what a caller may do.
/// </summary>
public static class ClientSources
{
    public const string Web = "web";
    public const string Ios = "ios";
    public const string Android = "android";

    /// <summary>A native client from before <c>X-Leash-Platform</c> (it sends only <c>X-Leash-Client: mobile</c>).</summary>
    public const string Mobile = "mobile";

    /// <summary>Nothing said what it was: curl, a script, a webhook.</summary>
    public const string Unknown = "unknown";

    /// <summary>Not a request at all: a background job.</summary>
    public const string System = "system";
}
