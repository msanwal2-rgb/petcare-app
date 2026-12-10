using FluentValidation;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;

namespace Leash.Core.Validation;

// Notices, acceptances and consents (GDPR_PLAN.md Phase 2). The shapes only;
// whether a version is the current one is the service's to say.

public sealed class RespondLegalRequestValidator : AbstractValidator<RespondLegalRequest>
{
    public RespondLegalRequestValidator()
    {
        RuleFor(r => r.TermsId!).MaximumLength(100).When(r => r.TermsId is not null);
        RuleFor(r => r.NoticeId!).MaximumLength(100).When(r => r.NoticeId is not null);
    }
}

public sealed class CreateLegalDraftRequestValidator : AbstractValidator<CreateLegalDraftRequest>
{
    public CreateLegalDraftRequestValidator()
    {
        RuleFor(r => r.Kind).Must(LegalDocumentKinds.IsValid).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage("Kind must be terms, privacy_notice or cookie_policy");
        RuleFor(r => r.Title!).MaximumLength(200).When(r => r.Title is not null);
        RuleFor(r => r.Body!).MaximumLength(LegalLimits.Body).When(r => r.Body is not null);
        RuleFor(r => r.Language!).Matches("^[a-z]{2}(-[a-z]{2})?$")
            .When(r => r.Language is not null).WithMessage("Language must be a code such as en or de");
    }
}

public sealed class UpdateLegalDraftRequestValidator : AbstractValidator<UpdateLegalDraftRequest>
{
    public UpdateLegalDraftRequestValidator()
    {
        RuleFor(r => r.Title!).NotEmpty().MaximumLength(200).When(r => r.Title is not null);
        RuleFor(r => r.Body!).MaximumLength(LegalLimits.Body).When(r => r.Body is not null);
        RuleFor(r => r.ChangeSummary!).MaximumLength(1000).When(r => r.ChangeSummary is not null);
    }
}

/// <summary>
/// The review status is never assumed: the publisher says <c>pending</c> or
/// <c>approved</c>, and <c>approved</c> carries the approval's reference.
/// </summary>
public sealed class PublishLegalRequestValidator : AbstractValidator<PublishLegalRequest>
{
    public PublishLegalRequestValidator()
    {
        RuleFor(r => r.LegalReview).NotEmpty()
            .WithMessage("Say whether a lawyer approved this exact text: pending or approved");
        RuleFor(r => r.LegalReview!).Must(LegalReview.IsValid).WithErrorCode(IssueCodes.InvalidChoice).When(r => !string.IsNullOrEmpty(r.LegalReview))
            .WithMessage("Legal review must be pending or approved");
        RuleFor(r => r.ApprovalReference).NotEmpty().When(r => r.LegalReview == LegalReview.Approved)
            .WithMessage("An approved version needs the approval's reference: who approved it, when, and where that is recorded");
        RuleFor(r => r.ApprovalReference).Empty().When(r => r.LegalReview == LegalReview.Pending)
            .WithMessage("A version pending legal review has no approval reference");
        RuleFor(r => r.ApprovalReference!).MaximumLength(500).When(r => r.ApprovalReference is not null);
        RuleFor(r => r.ChangeSummary!).MaximumLength(1000).When(r => r.ChangeSummary is not null);
    }
}

public static class LegalLimits
{
    /// <summary>Characters in a document's text. The drafts are ~20,000.</summary>
    public const int Body = 200_000;
}
