namespace Leash.Api.Tests.Infrastructure;

/// <summary>
/// The agreement a signup, Google sign-up or guest booking sends (GDPR_PLAN.md
/// Phase 2): the seeded version 1 of the terms and the privacy notice
/// (db/devseed/D002_legal_documents.sql) and the age box.
/// </summary>
public static class TestAgreement
{
    public const string TermsId = "ld-seed-terms";
    public const string NoticeId = "ld-seed-notice";

    public static readonly object Body = new { termsId = TermsId, noticeId = NoticeId, ageConfirmed = true };
}
