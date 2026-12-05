import { Link } from "react-router";
import { LEGAL_KIND_PATHS } from "@/api/legal";
import type { LegalAgreementState } from "./useLegalAgreement";

/**
 * The terms box, the age box and the privacy notice link (GDPR_PLAN.md
 * Phase 2), for signup and a guest booking; the state is
 * {@link useLegalAgreement}.
 */
export function AgreementFields({ agreement, className }: { agreement: LegalAgreementState; className?: string }) {
  const { current } = agreement;
  if (!current) return <div className={className} aria-busy="true" />;

  const pending = current.terms?.legalReview === "pending" || current.privacyNotice?.legalReview === "pending";

  return (
    <fieldset className={className}>
      <legend className="sr-only">Terms and age</legend>
      <div className="space-y-2.5 text-sm text-charcoal/80">
        {current.terms && (
          <label className="flex items-start gap-2.5">
            <input
              type="checkbox"
              className="mt-0.5 h-4 w-4 accent-leash"
              checked={agreement.termsAccepted}
              onChange={(e) => agreement.setTermsAccepted(e.target.checked)}
            />
            <span>
              I accept the{" "}
              <Link to={LEGAL_KIND_PATHS.terms} target="_blank" className="font-medium text-leash hover:underline">
                terms of service
              </Link>{" "}
              (version {current.terms.version}).
            </span>
          </label>
        )}
        <label className="flex items-start gap-2.5">
          <input
            type="checkbox"
            className="mt-0.5 h-4 w-4 accent-leash"
            checked={agreement.ageConfirmed}
            onChange={(e) => agreement.setAgeConfirmed(e.target.checked)}
          />
          <span>I am {current.minimumAge} or older.</span>
        </label>
        {current.privacyNotice && (
          <p className="text-xs text-charcoal/60">
            How we use your information is in our{" "}
            <Link to={LEGAL_KIND_PATHS.privacy_notice} target="_blank" className="font-medium text-leash hover:underline">
              privacy notice
            </Link>{" "}
            (version {current.privacyNotice.version}). Reading it is not agreeing to anything optional.
          </p>
        )}
        {pending && <p className="text-xs text-charcoal/50">{current.pendingReviewBanner}: these documents are drafts.</p>}
        {agreement.problem && (
          <p role="alert" className="text-xs text-leash">
            {agreement.problem}
          </p>
        )}
      </div>
    </fieldset>
  );
}
