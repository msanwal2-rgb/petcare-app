using Leash.Core.Models.Dtos;

namespace Leash.Core.Models.Entities;

/// <summary>One <c>erasure_jobs</c> row (GDPR_PLAN.md Phase 3).</summary>
public class ErasureJobEntity
{
    public string Id { get; set; } = "";
    public string UserId { get; set; } = "";
    public string Source { get; set; } = "";
    public string RequestedBy { get; set; } = "";
    public DateTimeOffset RequestedAt { get; set; }
    public DateTimeOffset DueAt { get; set; }
    public string Status { get; set; } = "";

    /// <summary>What the account was before it was restricted; restored if the request is cancelled.</summary>
    public string PriorStatus { get; set; } = "";

    /// <summary>Where the confirmation goes. Cleared once it is sent, or when the job is cancelled.</summary>
    public string? NotifyEmail { get; set; }

    public int Attempts { get; set; }
    public DateTimeOffset NextAttemptAt { get; set; }
    public DateTimeOffset? LockedAt { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset? CompletedAt { get; set; }
    public DateTimeOffset? CancelledAt { get; set; }

    public ErasureJobDto ToDto(IReadOnlyList<ErasureStepEntity> steps) => new(
        Id, UserId, Source, Status, RequestedAt, DueAt, CompletedAt, CancelledAt, LastError,
        [.. steps.OrderBy(s => s.Position).Select(s => new ErasureStepDto(s.Step, s.Status, s.RowsDone, s.Attempts, s.LastError, s.DoneAt))]);
}

/// <summary>One <c>erasure_steps</c> row.</summary>
public class ErasureStepEntity
{
    public string JobId { get; set; } = "";
    public string Step { get; set; } = "";
    public int Position { get; set; }
    public string Status { get; set; } = "";
    public int RowsDone { get; set; }
    public int Attempts { get; set; }
    public string? LastError { get; set; }
    public DateTimeOffset? DoneAt { get; set; }
}

/// <summary>The account as an erasure request needs it, read under a row lock.</summary>
public class ErasureSubjectEntity
{
    public string Id { get; set; } = "";
    public string Email { get; set; } = "";
    public string Name { get; set; } = "";
    public string Status { get; set; } = "";
    public string? PasswordHash { get; set; }
    public DateTimeOffset? LastLoginAt { get; set; }
}
