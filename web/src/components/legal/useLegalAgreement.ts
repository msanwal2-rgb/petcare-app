import { useState } from "react";
import { ApiError } from "@/api/_client";
import { getCurrentLegal, type LegalAgreement } from "@/api/legal";
import { useAsync } from "@/hooks/useAsync";

/**
 * The agreement a new account or a guest booking carries (GDPR_PLAN.md
 * Phase 2): the terms version shown, accepted by ticking; the privacy notice
 * version shown, linked beside it; and the age box. The server checks all
 * three and records the exact versions — this only collects them.
 *
 * Neither part is consent: nothing optional is switched on here. Consents
 * live under Your data, unticked by default.
 */
export function useLegalAgreement() {
  const { data: current, loading, reload } = useAsync(() => getCurrentLegal(), []);
  const [termsAccepted, setTermsAccepted] = useState(false);
  const [ageConfirmed, setAgeConfirmed] = useState(false);
  const [problem, setProblem] = useState<string | null>(null);

  const complete = !!current && ageConfirmed && (current.terms === null || termsAccepted);

  function value(): LegalAgreement {
    return {
      termsId: termsAccepted ? (current?.terms?.id ?? null) : null,
      noticeId: current?.privacyNotice?.id ?? null,
      ageConfirmed,
    };
  }

  /** What the form says when it is submitted incomplete. */
  function check(): boolean {
    if (complete) return true;
    setProblem(
      !current
        ? "The terms are still loading."
        : current.terms && !termsAccepted
          ? "Please accept the terms of service to continue."
          : `Please confirm you are ${current.minimumAge} or over.`,
    );
    return false;
  }

  /** Shows a refusal that was about the agreement, and says whether it was. */
  function handle(error: unknown): boolean {
    if (!(error instanceof ApiError)) return false;
    if (error.details?.code === "documents_changed") {
      setProblem(error.message);
      setTermsAccepted(false);
      reload();
      return true;
    }
    const issue = error.issues?.find((i) => i.path.startsWith("agreement."));
    if (issue) {
      setProblem(issue.message);
      return true;
    }
    return false;
  }

  return {
    current,
    loading,
    termsAccepted,
    ageConfirmed,
    complete,
    problem,
    setTermsAccepted: (on: boolean) => {
      setTermsAccepted(on);
      setProblem(null);
    },
    setAgeConfirmed: (on: boolean) => {
      setAgeConfirmed(on);
      setProblem(null);
    },
    setProblem,
    value,
    check,
    handle,
  };
}

export type LegalAgreementState = ReturnType<typeof useLegalAgreement>;
