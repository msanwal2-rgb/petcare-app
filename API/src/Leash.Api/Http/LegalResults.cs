using Leash.Core.Services.Interfaces;
using Leash.Core.Validation;
using Microsoft.AspNetCore.Mvc;

namespace Leash.Api.Http;

/// <summary>
/// The answers to a refused legal step (GDPR_PLAN.md Phase 2), one place for
/// every endpoint that takes an agreement: signup, Google sign-up, guest
/// booking and the update prompt. The <c>code</c> lets the web app react:
/// <c>documents_changed</c> reloads the documents, <c>terms_required</c>
/// shows the update prompt.
/// </summary>
public static class LegalResults
{
    public static ObjectResult Refused(LegalRefusal refusal) => refusal.Kind switch
    {
        LegalFailure.AgeNotConfirmed => ApiResults.ValidationFailed([new("agreement.ageConfirmed", refusal.Message, IssueCodes.Required)]),
        LegalFailure.TermsNotAccepted => ApiResults.ValidationFailed([new("agreement.termsId", refusal.Message, IssueCodes.Required)]),
        LegalFailure.NoticeNotShown => ApiResults.ValidationFailed([new("agreement.noticeId", refusal.Message, IssueCodes.Required)]),
        LegalFailure.NothingToRecord => ApiResults.BadRequest(refusal.Message),
        LegalFailure.DocumentsChanged => ApiResults.Conflict(ConflictCode.DocumentsChanged, refusal.Message),
        LegalFailure.UnknownPurpose => ApiResults.NotFound(refusal.Message),
        LegalFailure.PurposeNotOffered => ApiResults.Conflict(ConflictCode.NotOffered, refusal.Message),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal.Kind, null),
    };

    /// <summary>The new terms were not accepted yet: 409, and the web app shows the prompt.</summary>
    public static ObjectResult TermsRequired()
        => ApiResults.Conflict(
            ConflictCode.TermsRequired,
            "Our terms of service have changed. Please read and accept the new version to continue.");
}
