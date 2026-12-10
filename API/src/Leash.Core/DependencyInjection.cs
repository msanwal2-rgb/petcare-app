using FluentValidation;
using Leash.Core.Configuration;
using Leash.Core.Email;
using Leash.Core.Payments;
using Leash.Core.Persistence;
using Leash.Core.Privacy;
using Leash.Core.Repositories;
using Leash.Core.Repositories.Interfaces;
using Leash.Core.Services;
using Leash.Core.Services.Interfaces;
using Leash.Core.Validation;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Leash.Core;

/// <summary>
/// Everything in this library, registered in one call.
///
/// The composition root lives here rather than in the API's <c>Program.cs</c> so
/// that adding a repository or a service is a one-line change in the project
/// that owns it, and so a second host — a background worker, an integration test
/// that skips HTTP — can get the same object graph without duplicating the
/// wiring.
/// </summary>
public static class DependencyInjection
{
    /// <param name="environmentName">
    /// The host's environment (<c>IHostEnvironment.EnvironmentName</c>). Email
    /// refuses to start outside Development without a real mailer (EmailSetup).
    /// </param>
    public static IServiceCollection AddLeashCore(
        this IServiceCollection services, IConfiguration config, string environmentName)
    {
        // ── Database ─────────────────────────────────────────────────────
        // One NpgsqlDataSource for the process. It pools internally, so nothing
        // in this library ever constructs an NpgsqlConnection directly:
        // repositories take the data source and open a connection per call, or
        // borrow the caller's via DbSession.
        var connectionString = config.GetConnectionString("Default")
            ?? throw new InvalidOperationException(
                "ConnectionStrings:Default is not set. Locally: " +
                "dotnet user-secrets set \"ConnectionStrings:Default\" \"Host=localhost;...\"");

        services.AddNpgsqlDataSource(connectionString, b => b.EnableDynamicJson());

        // Dapper's type handlers are global static state, which is how Dapper
        // works — so they are set once, here, rather than from whichever
        // service happens to run first.
        DapperSetup.Configure();

        services.AddSingleton<IUnitOfWork, UnitOfWork>();

        // ── Repositories ─────────────────────────────────────────────────
        services.AddSingleton<IUserRepository, UserRepository>();
        services.AddSingleton<IVerificationTokenRepository, VerificationTokenRepository>();
        services.AddSingleton<IRefreshTokenRepository, RefreshTokenRepository>();
        services.AddSingleton<IRateLimitRepository, RateLimitRepository>();
        services.AddSingleton<ISettingsRepository, SettingsRepository>();
        services.AddSingleton<ICatalogRepository, CatalogRepository>();

        // Its own repository rather than borrowing M3–M5's, so that widening a
        // feature projection can never widen an authorization query. See
        // IAccessRepository.
        services.AddSingleton<IAccessRepository, AccessRepository>();

        services.AddSingleton<IPetRepository, PetRepository>();
        services.AddSingleton<IMedicalRecordRepository, MedicalRecordRepository>();
        services.AddSingleton<IAppointmentRepository, AppointmentRepository>();
        services.AddSingleton<ICaretakerRepository, CaretakerRepository>();
        services.AddSingleton<IVetRepository, VetRepository>();
        services.AddSingleton<IBookingRepository, BookingRepository>();
        services.AddSingleton<IMessageRepository, MessageRepository>();
        services.AddSingleton<IReviewRepository, ReviewRepository>();
        services.AddSingleton<IOrderRepository, OrderRepository>();
        services.AddSingleton<IPaymentRepository, PaymentRepository>();
        services.AddSingleton<INotificationRepository, NotificationRepository>();
        services.AddSingleton<ISubscriptionRepository, SubscriptionRepository>();
        services.AddSingleton<IWebhookEventRepository, WebhookEventRepository>();
        services.AddSingleton<IAdminRepository, AdminRepository>();
        services.AddSingleton<IAuditRepository, AuditRepository>();
        services.AddSingleton<IShelterRepository, ShelterRepository>();
        services.AddSingleton<IAdoptionRepository, AdoptionRepository>();
        services.AddSingleton<IDashboardRepository, DashboardRepository>();
        services.AddSingleton<IErasureRepository, ErasureRepository>();
        services.AddSingleton<IPrivacyRepository, PrivacyRepository>();

        // ── Services ─────────────────────────────────────────────────────
        // Singletons: every one of these is stateless and holds only the data
        // source and its collaborators. Nothing here caches per-request state,
        // which is what would make a scoped lifetime necessary.
        services.AddSingleton<IAuthService, AuthService>();
        services.AddSingleton<IUserService, UserService>();
        services.AddSingleton<IEmailFlowService, EmailFlowService>();
        services.AddSingleton<ITokenService, TokenService>();
        services.AddSingleton<ISessionValidator, SessionValidator>();
        services.AddSingleton<IAccessService, AccessService>();
        services.AddSingleton<IRateLimitService, RateLimitService>();
        services.AddSingleton<ISettingsService, SettingsService>();
        services.AddSingleton<ICatalogService, CatalogService>();
        services.AddSingleton<IPetService, PetService>();
        services.AddSingleton<IMedicalRecordService, MedicalRecordService>();
        services.AddSingleton<ICaretakerService, CaretakerService>();
        services.AddSingleton<IVetService, VetService>();
        services.AddSingleton<IAppointmentService, AppointmentService>();
        services.AddSingleton<IBookingService, BookingService>();
        services.AddSingleton<IGuestBookingService, GuestBookingService>();
        services.AddSingleton<IMessageService, MessageService>();
        services.AddSingleton<IReviewService, ReviewService>();
        services.AddSingleton<IReputationService, ReputationService>();
        services.AddSingleton<IOrderLifecycle, OrderLifecycle>();
        services.AddSingleton<IOrderService, OrderService>();
        services.AddSingleton<IFulfilmentService, FulfilmentService>();
        services.AddSingleton<IDashboardService, DashboardService>();

        // ── Notifications ────────────────────────────────────────────────
        // INotifier is the one gate (N1) and is handed only to the status
        // machines; controllers get INotificationService. Each out-of-band
        // channel is one registration — the notifier enqueues for every enabled
        // one, and the outbox drain delivers through whichever the row names.
        services.AddSingleton<INotifier, Notifier>();
        services.AddSingleton<INotificationService, NotificationService>();
        services.AddSingleton<INotificationOutbox, NotificationOutbox>();
        services.AddSingleton<Notifications.INotificationChannel, Notifications.EmailChannel>();
        services.AddSingleton<Notifications.INotificationChannel, Notifications.PushChannel>();

        // ── Payments and membership (M7) ────────────────────────────────
        services.AddLeashPayments(config);
        services.AddSingleton<IPaymentLedger, PaymentLedger>();
        services.AddSingleton<IEntitlementService, EntitlementService>();
        services.AddSingleton<ISubscriptionReconciler, SubscriptionReconciler>();
        services.AddSingleton<IMembershipService, MembershipService>();
        services.AddSingleton<Payments.IWebhookEventStore, Payments.WebhookEventStore>();
        services.AddSingleton<Payments.IStripeWebhookHandler, Payments.StripeWebhookHandler>();
        services.AddSingleton<Payments.IStripeWebhookIntake, Payments.StripeWebhookIntake>();

        // ── The admin console (M9) ──────────────────────────────────────
        // Every service checks the caller's staff role itself (D1) through
        // StaffGate, and writes its audit row through IAuditLog (D3).
        services.AddSingleton<StaffGate>();
        services.AddSingleton<IAuditLog, AuditLog>();
        // Staff reads of personal data (GDPR_PLAN.md Phase 6, G13).
        services.AddSingleton<IStaffAccessRepository, StaffAccessRepository>();
        services.AddSingleton<IStaffAccessLog, StaffAccessLog>();
        services.AddSingleton<IAdminUserService, AdminUserService>();
        services.AddSingleton<IAdminProfessionalService, AdminProfessionalService>();
        services.AddSingleton<IAdminFinanceService, AdminFinanceService>();
        services.AddSingleton<IAdminConsoleService, AdminConsoleService>();

        // ── Erasure (GDPR_PLAN.md Phase 3) ───────────────────────────────
        // The person's own request and an admin's deletion share one job and one
        // runner; Leash.Api/Jobs/ErasureWorker works the ones that are due.
        services.AddSingleton<IErasureRunner, ErasureRunner>();
        services.AddSingleton<IErasureService, ErasureService>();

        // ── Privacy rights (GDPR_PLAN.md Phase 4) ────────────────────────
        services.AddSingleton<IPrivacyService, PrivacyService>();

        // ── Retention, deleted-accounts register, restore gate (Phase 5) ─
        // The register is a database of its own (ConnectionStrings:Register);
        // outside Development the API refuses to start without one unless
        // Privacy:Register:Provider=none (RegisterSetup). Leash.Api runs the
        // retention job every 6 hours and the gate at every start.
        services.AddDeletionRegister(config, environmentName);
        services.AddSingleton<IRetentionRepository, RetentionRepository>();
        services.AddSingleton<IRestoreGate, RestoreGate>();
        services.AddSingleton<IPrivacyRetention, PrivacyRetention>();

        // ── Notices, acceptances and consents (GDPR_PLAN.md Phase 2) ─────
        // Legal:* (LegalPolicy): the minimum age, the language, which consents
        // are offered. Leash.Api's RequiresCurrentTerms holds new bookings,
        // orders, memberships and applications until the current terms are
        // accepted.
        services.AddSingleton<Legal.LegalPolicy>();
        services.AddSingleton<ILegalRepository, LegalRepository>();
        services.AddSingleton<ILegalService, LegalService>();

        // ── Adoption (M10) ───────────────────────────────────────────────
        // The transfer is the one service that moves a pet between owners.
        services.AddSingleton<IShelterService, ShelterService>();
        services.AddSingleton<IAdoptionListingService, AdoptionListingService>();
        services.AddSingleton<IAdoptionApplicationService, AdoptionApplicationService>();
        services.AddSingleton<IAdoptionTransferService, AdoptionTransferService>();

        // ── Monitoring (STATUS §3-MON) ──────────────────────────────────
        // The request context is the system's here; the API replaces it with
        // one that reads the current request (Leash.Api/Http/HttpRequestContext).
        services.AddSingleton<IRequestContext, SystemRequestContext>();
        services.AddSingleton<ITelemetryMaintenanceRepository, TelemetryMaintenanceRepository>();
        services.AddSingleton<ITelemetryMaintenance, TelemetryMaintenance>();

        // The request log: one bounded queue per process, drained by the
        // API's RequestLogWriter; the reads are admin only (StaffGate).
        services.AddSingleton<IMonitoringRepository, MonitoringRepository>();
        services.AddSingleton<IApiRequestLog, ApiRequestLog>();
        services.AddSingleton<IErrorLog, ErrorLog>();
        services.AddSingleton<IMonitoringService, MonitoringService>();

        // The activity log (Phase 3): written inside each action's own
        // transaction, never queued; read by the same admin-only service.
        services.AddSingleton<IActivityRepository, ActivityRepository>();
        services.AddSingleton<IActivityLog, ActivityLog>();

        // The Overview's business figures (Phase 4), read by the same service.
        services.AddSingleton<IBusinessRepository, BusinessRepository>();

        // ── Supporting ───────────────────────────────────────────────────
        services.AddSingleton<AppOrigin>();
        services.AddSingleton<EmailDevMode>();

        // Real delivery when a provider is configured; a stand-in that logs
        // recipient and subject only in Development or with Email:Provider=none;
        // anywhere else, no key means the API refuses to start (EmailSetup).
        services.AddLeashEmail(config, environmentName);

        // Validators are resolved per request body type by the API's validation
        // filter. Their fallback messages are set once, in English, without
        // C# property names (Validation/DefaultMessages.cs).
        DefaultMessages.Apply();
        services.AddValidatorsFromAssemblyContaining<SignupRequestValidator>();

        return services;
    }
}
