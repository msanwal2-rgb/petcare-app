using D = Leash.Core.Privacy.Decisions;
using DC = Leash.Core.Privacy.DataClass;
using E = Leash.Core.Privacy.ErasureRule;
using K = Leash.Core.Privacy.RecordKind;
using M = Leash.Core.Privacy.MayContain;
using P = Leash.Core.Privacy.Purposes;
using S = Leash.Core.Privacy.Shape;
using Sub = Leash.Core.Privacy.Subject;
using X = Leash.Core.Privacy.ExportRule;

namespace Leash.Core.Privacy;

public static partial class PersonalDataMap
{
    /// <summary>
    /// Where personal data goes beyond PostgreSQL (GDPR_PLAN.md C2). The schema
    /// test alone is not proof: a mailer, a payment SDK, a font host or a
    /// browser store holds personal data no <c>information_schema</c> query can
    /// see. Each entry lists the <see cref="PersonalDataRule.Triggers"/> that
    /// reach it, and <c>PersonalDataCoverageTests</c> scans the source for
    /// them. What no test can see (backups, host logs, staff practice) is
    /// listed too, for the release checklist.
    /// </summary>
    public static IReadOnlyList<PersonalDataRule> External => _external.Value;

    private static List<PersonalDataRule> BuildExternal() =>
    [
        Ext("backups", "database backups and point-in-time logs", DC.Personal, S.Json, K.SharedOperational,
            [P.P1, P.P2, P.P3, P.P4, P.P5, P.P6, P.P7], E.ExpireOnly,
            "none defined yet (G17); D14 proposes 35 days, encrypted, in the EU/EEA",
            "Hosting", processor: "the host (U1)", dependsOn: [D.U1, D.D14],
            note: "Copies of everything. Phase 5 adds the deletion register and the restore gate so a restore cannot bring an erased account back"),

        Ext("resend", "emails sent", DC.Personal, S.FreeText, K.AccountOwner,
            [P.P10, P.P1], E.ExpireOnly, "Resend's own log retention (U2); sent mail cannot be recalled",
            "Notifications", processor: "Resend", dependsOn: [D.U2, D.D12],
            triggers: ["config:Email:ResendApiKey", "config:Email:From", "host:api.resend.com", "http-client:ResendMailer"],
            note: "Recipient address and message text, which names the other party. Unset key: nothing is sent (see app-logs)"),

        Ext("email", "reset, verification and set-password links", DC.Credential, S.Secret, K.AccountOwner,
            [P.P1], E.ExpireOnly, "until the token is used or expires", "Identity",
            triggers: ["config:Email:DevMode"],
            note: "A working sign-in until it expires. Stored hashed (verification_tokens), but the raw token travels in the URL query string, " +
                  "so it reaches the web server's access log, browser history and any proxy (G21). DevMode returns it in the response, in Development only"),

        Ext("app-logs", "application log (stdout, ILogger)", DC.Personal, S.FreeText, K.SharedOperational,
            [P.P12], E.ExpireOnly, "not set — IIS has stdoutLogEnabled=\"false\"; host retention per U8, ≤ 30 days proposed",
            "Monitoring", dependsOn: [D.U8],
            note: "With no Resend key the development mailer (LogMailer) logs whole emails, reset links included, and nothing stops that in Production (G11). Errors are also captured to error_events, scrubbed"),

        Ext("infrastructure-logs", "web server access logs (IIS W3C)", DC.Personal, S.Value, K.SharedOperational,
            [P.P11], E.ExpireOnly, "IIS default: on, and never deleted (U8); ≤ 30 days proposed", "Hosting",
            dependsOn: [D.U8],
            note: "Client IP, URL with query string, user agent, for both sites. The frontend site's log records the token of every emailed link that is opened (G21)"),

        Ext("infrastructure-logs", "Cloudflare tunnel", DC.Personal, S.Value, K.SharedOperational,
            [P.P11], E.ExpireOnly, "Cloudflare's (U8)", "Hosting", processor: "Cloudflare", dependsOn: [D.U8, D.U1],
            note: "Used to make the review server public (deploy/README.md). Sees every request; a quick tunnel is not for real users"),

        Ext("stripe", "customer and payments", DC.Personal, S.Value, K.LegalFinancial,
            [P.P6], E.RetainLegal, "Stripe's own legal duties; the customer deleted through the Phase 3 outbox when D3 allows",
            "Payments", processor: "Stripe", dependsOn: [D.U3, D.D3],
            triggers: ["config:Payments:Provider", "config:Payments:Stripe:SecretKey", "config:Payments:Stripe:WebhookSecret"],
            note: "Name, email and user id on the customer (StripeProviders.cs); card details are Stripe's alone. Not live yet: payments run in demo mode"),

        Ext("stripe", "Stripe.js in the browser", DC.Personal, S.Value, K.LegalFinancial,
            [P.P6], E.NotApplicable, "Stripe's", "Payments", processor: "Stripe", dependsOn: [D.U3],
            triggers: ["package:@stripe/stripe-js", "package:@stripe/react-stripe-js"],
            note: "Loads from js.stripe.com and sends the visitor's address and device signals to Stripe for fraud checks. Phase 1 loads it on checkout only"),

        Ext("google", "Google sign-in", DC.Personal, S.Value, K.AccountOwner,
            [P.P1], E.NotApplicable, "Google's, as an independent controller", "Identity", processor: "Google",
            triggers: ["config:Auth:Google:ClientId", "config:Auth:Google:ClientSecret", "cookie:leash.oauth"],
            note: "Google sends name, email and Google id when the person chooses. The leash.oauth and correlation cookies live for the sign-in only. Not configured yet"),

        Ext("google-fonts", "fonts loaded from Google", DC.Personal, S.Value, K.NotApplicable,
            [P.Unneeded], E.NotApplicable, "Google's", "Web", processor: "Google",
            triggers: ["host:fonts.googleapis.com", "host:fonts.gstatic.com"],
            note: "Every page view sends the visitor's IP address to Google (G5). Removed in Phase 1"),

        Ext("unsplash", "pictures loaded from Unsplash", DC.Personal, S.Value, K.NotApplicable,
            [P.Unneeded], E.NotApplicable, "Unsplash's", "Web", processor: "Unsplash",
            triggers: ["host:images.unsplash.com"],
            note: "Seeded avatars and the landing pages' photos; each view sends the visitor's IP address to Unsplash (G5). Removed in Phase 1"),

        Ext("user-image-hosts", "pet photos and avatars at addresses users type", DC.Personal, S.Url, K.NotApplicable,
            [P.Unneeded], E.NotApplicable, "the host's", "Web", processor: "whoever runs the host a user names",
            note: "users.avatarUrl and pets.photoUrl accept any address; whoever runs that host learns the IP of everyone who views the profile (G6)"),

        Ext("browser", "the leash.session cookie", DC.Personal, S.Secret, K.AccountOwner,
            [P.P1], E.NotApplicable, "30 days, or until sign-out", "Identity",
            triggers: ["cookie:leash.session"],
            note: "HttpOnly; strictly necessary, so no consent needed"),

        Ext("browser", "the cart in localStorage (leash-cart)", DC.Personal, S.Json, K.AccountOwner,
            [P.P5], E.NotApplicable, "until the visitor clears it or checks out", "Store",
            triggers: ["storage:leash-cart"], may: M.Nothing,
            note: "Products and quantities on the visitor's own device; Leash never reads it back. Strictly necessary for the service asked for"),

        Ext("exports", "generated access and portability exports", DC.Personal, S.Json, K.AccountOwner,
            [P.P16], E.Delete, "7 days (Phase 4)", "Privacy",
            note: "None exist yet — Phase 4 builds them"),

        Ext("staff-exports", "personal data taken out of the app by staff", DC.Personal, S.FreeText, K.SharedOperational,
            [P.P16], E.NotApplicable, "unknown (U9)", "Admin", dependsOn: [D.U9],
            note: "The app has no export or download feature; anything taken out by hand (spreadsheets, email, database queries) is outside every control here"),

        Ext("temp-files", "temporary files", DC.NotPersonal, S.Value, K.NotApplicable,
            [P.Operations], E.NotApplicable, "none", "Platform",
            note: "None: no code writes temporary files (checked 2026-12-03)"),

        Ext("uploads", "uploads and object storage", DC.NotPersonal, S.Value, K.NotApplicable,
            [P.Operations], E.NotApplicable, "none", "Platform",
            note: "None: there is no upload endpoint and no object store; images are links (G6)"),

        Ext("cache", "in-memory or distributed cache", DC.NotPersonal, S.Value, K.NotApplicable,
            [P.Operations], E.NotApplicable, "none", "Platform",
            note: "None: no IMemoryCache or distributed cache in the API"),
    ];

    /// <summary>
    /// Web packages checked and found to send nothing to anyone. A package not
    /// here must be named as a trigger by an external location, or the
    /// coverage test fails — a new dependency gets looked at before it ships.
    /// </summary>
    public static readonly IReadOnlyList<string> WebPackagesThatSendNothing =
    [
        "@hookform/resolvers", "framer-motion", "react", "react-dom", "react-hook-form", "react-is",
        "react-router", "recharts", "sonner", "zod", "zustand",
    ];

    /// <summary>
    /// Hosts that appear in the source but are never contacted: XML namespaces
    /// and reserved example domains.
    /// </summary>
    public static readonly IReadOnlyList<string> HostsNeverContacted =
        ["www.w3.org", "example.com", "example.org", "example.net"];

    private static PersonalDataRule Ext(
        string system, string name, DC @class, S shape, K kind, Purpose[] purposes, E erasure,
        string retention, string owner, string? processor = null, Decision[]? dependsOn = null,
        string[]? triggers = null, M? may = null, string? note = null) => new()
    {
        Location = new DataLocation(system, name),
        Class = @class,
        Shape = shape,
        Kind = kind,
        Purposes = purposes,
        Subjects = [Sub.Owner, Sub.Guest, Sub.Caretaker, Sub.Vet, Sub.Shelter, Sub.Applicant, Sub.Staff, Sub.Visitor],
        Export = X.None,
        Erasure = erasure,
        Retention = retention,
        Owner = owner,
        Processor = processor,
        DependsOn = dependsOn ?? [],
        Triggers = triggers ?? [],
        MayContain = may ?? (shape is S.FreeText or S.Json ? M.OtherPeople | M.HealthOfAPerson : M.Nothing),
        Note = note,
    };
}
