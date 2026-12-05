using Leash.Core.Services.Interfaces;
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
    public const string TermsRequiredCode = "terms_required";

    public static ObjectResult Refused(LegalRefusal refusal) => refusal.Kind switch
    {
        LegalFailure.AgeNotConfirmed => ApiResults.ValidationFailed([new("agreement.ageConfirmed", refusal.Message)]),
        LegalFailure.TermsNotAccepted => ApiResults.ValidationFailed([new("agreement.termsId", refusal.Message)]),
        LegalFailure.NoticeNotShown => ApiResults.ValidationFailed([new("agreement.noticeId", refusal.Message)]),
        LegalFailure.NothingToRecord => ApiResults.BadRequest(refusal.Message),
        LegalFailure.DocumentsChanged => ApiResults.Conflict(refusal.Message, new { code = "documents_changed" }),
        LegalFailure.UnknownPurpose => ApiResults.NotFound(refusal.Message),
        LegalFailure.PurposeNotOffered => ApiResults.Conflict(refusal.Message, new { code = "not_offered" }),
        _ => throw new ArgumentOutOfRangeException(nameof(refusal), refusal.Kind, null),
    };

    /// <summary>The new terms were not accepted yet: 409, and the web app shows the prompt.</summary>
    public static ObjectResult TermsRequired()
        => ApiResults.Conflict(
            "Our terms of service have changed. Please read and accept the new version to continue.",
            new { code = TermsRequiredCode });
}
