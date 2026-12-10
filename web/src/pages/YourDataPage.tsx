import { useState } from "react";
import { Link } from "react-router";
import { toast } from "sonner";
import {
  cancelEmailChange,
  changeEmail,
  createPrivacyRequest,
  downloadMyData,
  getPrivacyOverview,
  OBJECTABLE_PURPOSES,
  PRIVACY_STATUS_LABELS,
  PRIVACY_STATUS_TONES,
  PRIVACY_TYPE_LABELS,
  withdrawPrivacyRequest,
  type ExportFormat,
  type PrivacyOverview,
  type PrivacyRequest,
} from "@/api/privacy";
import { useAsync } from "@/hooks/useAsync";
import { useSession } from "@/store/session";
import { Field, Input, Select, Textarea } from "@/components/ui/Field";
import { Button } from "@/components/ui/Button";
import { Panel } from "@/components/ui/Panel";
import { Skeleton } from "@/components/ui/Skeleton";
import { StatusBadge } from "@/components/ui/StatusBadge";
import { LegalRecordsPanels } from "@/components/legal/LegalRecordsPanels";
import { formatDate, formatDateTime } from "@/lib/utils";
import { errorMessage, serverProblems } from "@/lib/serverErrors";

type AskType = "rectification" | "restriction" | "objection";

const ASK_HELP: Record<AskType, { label: string; help: string; placeholder: string }> = {
  rectification: {
    label: "Something we hold about you is wrong",
    help: "Most things you can change yourself in your profile and settings. Use this for anything you can’t.",
    placeholder: "What is wrong, and what it should say",
  },
  restriction: {
    label: "Stop using your data while something is sorted out",
    help: "We keep it, but use it only to serve you, until it’s settled.",
    placeholder: "What you’d like us to stop, and why",
  },
  objection: {
    label: "Object to a use of your data",
    help: "For the uses we rely on our legitimate interests for. We stop unless we have a compelling reason, which we’ll explain.",
    placeholder: "Which use you object to, and why",
  },
};

/**
 * "Your data" (GDPR_PLAN.md Phase 4): a copy of everything Leash holds about
 * the person, the same in a form another service can read, the requests staff
 * answer, and changing the email address. The server checks the password and
 * builds every file; this page only asks and explains.
 */
export default function YourDataPage() {
  const { currentUser } = useSession();
  const { data, loading, reload } = useAsync(
    () => (currentUser ? getPrivacyOverview() : Promise.resolve(null)),
    [currentUser?.id],
  );

  return (
    <div className="mx-auto w-full max-w-2xl px-4 py-10 sm:px-6">
      <p className="font-mono text-xs uppercase tracking-widest text-leash">Your account</p>
      <h1 className="mt-1 text-3xl font-semibold tracking-tight text-ink">Your data</h1>
      <p className="mt-2 text-sm text-charcoal/70">
        See what Leash holds about you, take it with you, and tell us when something should change.
      </p>

      {loading && !data ? (
        <div className="mt-8 space-y-5">
          <Skeleton className="h-40 w-full rounded-2xl" />
          <Skeleton className="h-40 w-full rounded-2xl" />
        </div>
      ) : (
        data && (
          <div className="mt-8 space-y-5">
            {data.restrictedAt && (
              <p className="rounded-xl bg-fog px-3 py-2 text-sm text-charcoal/80">
                Since {formatDate(data.restrictedAt)}, we use your data only to serve you, as you asked.
              </p>
            )}
            <CopyPanel overview={data} onDone={reload} />
            <AskPanel overview={data} onDone={reload} />
            <EmailPanel overview={data} onDone={reload} />
            <RequestsPanel requests={data.requests} onDone={reload} />
            {currentUser && <LegalRecordsPanels userId={currentUser.id} />}

            <Panel title="Delete your account">
              <p className="text-sm text-charcoal/70">
                Removes you from Leash. We explain what goes and what we have to keep before you confirm.
              </p>
              <Link to="/account/delete" className="mt-2 inline-block text-sm font-medium text-leash hover:underline">
                Delete your account
              </Link>
            </Panel>
          </div>
        )
      )}
    </div>
  );
}

/** The two downloads, made at once once the person has proved it is them. */
function CopyPanel({ overview, onDone }: { overview: PrivacyOverview; onDone: () => void }) {
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState<"access" | "portability" | null>(null);
  const needsPassword = overview.confirm === "password";
  const canAsk = needsPassword ? password.length > 0 : overview.recentSignIn;

  async function ask(type: "access" | "portability") {
    setBusy(type);
    try {
      const request = await createPrivacyRequest(type, undefined, needsPassword ? password : undefined);
      setPassword("");
      await downloadMyData(request.id, type === "access" ? "html" : "json");
      toast.success("Your download has started", {
        description: "You can download it again from the list below for 7 days.",
      });
      onDone();
    } catch (e) {
      toast.error("We couldn’t prepare your data", { description: errorMessage(e) });
    } finally {
      setBusy(null);
    }
  }

  return (
    <Panel title="Get a copy of your data">
      <div className="space-y-3 text-sm text-charcoal/80">
        <p>
          <span className="font-medium text-ink">Everything we hold about you</span> — your account, pets, bookings,
          messages, orders and history — with why we hold it, who else sees it, and how long we keep it. A page you
          can open in your browser; the same as a JSON file below.
        </p>
        <p>
          <span className="font-medium text-ink">Your data to take elsewhere</span> — what you gave us, as a
          JSON file another service can read.
        </p>
        <p className="text-xs text-charcoal/60">
          Other people’s words, names and contact details are left out, apart from messages and reviews sent to you.
        </p>
      </div>

      <div className="mt-4 space-y-3">
        {needsPassword ? (
          <Field label="Your password" htmlFor="copy-password" hint="To confirm it’s you">
            <Input
              id="copy-password"
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              autoComplete="current-password"
            />
          </Field>
        ) : overview.recentSignIn ? (
          <p className="text-sm text-charcoal/70">You signed in a moment ago, so that confirms it’s you.</p>
        ) : (
          <SignInAgain />
        )}

        <div className="flex flex-wrap gap-2">
          <Button variant="cta" disabled={!canAsk || busy !== null} onClick={() => ask("access")}>
            {busy === "access" ? "Preparing…" : "Download a copy"}
          </Button>
          <Button variant="outline" disabled={!canAsk || busy !== null} onClick={() => ask("portability")}>
            {busy === "portability" ? "Preparing…" : "Download to take elsewhere"}
          </Button>
        </div>
      </div>
    </Panel>
  );
}

/** Requests a member of staff answers: within a month, or we say why it takes longer. */
function AskPanel({ overview, onDone }: { overview: PrivacyOverview; onDone: () => void }) {
  const [type, setType] = useState<AskType>("rectification");
  const [details, setDetails] = useState("");
  const [busy, setBusy] = useState(false);
  const waiting = overview.requests.some((r) => r.type === type && r.status === "open");

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    try {
      const request = await createPrivacyRequest(type, details.trim());
      setDetails("");
      toast.success("We’ve got your request", { description: `We’ll answer by ${formatDate(request.dueAt)}.` });
      onDone();
    } catch (err) {
      toast.error("Your request wasn’t sent", { description: errorMessage(err) });
    } finally {
      setBusy(false);
    }
  }

  return (
    <Panel title="Ask us to change something">
      <form onSubmit={submit} className="space-y-3">
        <Field label="What you’d like" htmlFor="ask-type">
          <Select id="ask-type" value={type} onChange={(e) => setType(e.target.value as AskType)}>
            {(Object.keys(ASK_HELP) as AskType[]).map((t) => (
              <option key={t} value={t}>
                {ASK_HELP[t].label}
              </option>
            ))}
          </Select>
        </Field>
        <p className="text-xs text-charcoal/60">{ASK_HELP[type].help}</p>
        {type === "objection" && (
          <ul className="list-disc space-y-0.5 pl-5 text-xs text-charcoal/60">
            {Object.entries(OBJECTABLE_PURPOSES).map(([id, label]) => (
              <li key={id} className={overview.objectedTo.includes(id) ? "line-through" : undefined}>
                {label}
                {overview.objectedTo.includes(id) && " — you objected, and we stopped"}
              </li>
            ))}
          </ul>
        )}
        <Field label="Details" htmlFor="ask-details">
          <Textarea
            id="ask-details"
            value={details}
            onChange={(e) => setDetails(e.target.value)}
            placeholder={ASK_HELP[type].placeholder}
            maxLength={4000}
            required
          />
        </Field>
        {waiting ? (
          <p className="text-sm text-charcoal/70">You already have one of these waiting. We’ll answer it soon.</p>
        ) : (
          <Button type="submit" variant="primary" disabled={busy || details.trim().length === 0}>
            {busy ? "Sending…" : "Send request"}
          </Button>
        )}
      </form>
    </Panel>
  );
}

/** A new address works only once its link is used; the old one is told. */
function EmailPanel({ overview, onDone }: { overview: PrivacyOverview; onDone: () => void }) {
  const [email, setEmail] = useState("");
  const [password, setPassword] = useState("");
  const [busy, setBusy] = useState(false);
  const [devLink, setDevLink] = useState<string | null>(null);
  // The server's messages from the last try, by field (VALIDATION_PLAN.md V6).
  const [problems, setProblems] = useState<Record<string, string>>({});
  const needsPassword = overview.confirm === "password";
  const canAsk = email.trim().length > 0 && (needsPassword ? password.length > 0 : overview.recentSignIn);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setProblems({});
    try {
      const started = await changeEmail(email.trim(), needsPassword ? password : undefined);
      setEmail("");
      setPassword("");
      setDevLink(started.devLink);
      toast.success("Check your new inbox", { description: `We sent a link to ${started.pendingEmail}.` });
      onDone();
    } catch (err) {
      const { fields, other } = serverProblems(err, ["newEmail", "password"]);
      setProblems(fields);
      if (other) toast.error("Your email wasn’t changed", { description: other });
    } finally {
      setBusy(false);
    }
  }

  async function cancel() {
    await cancelEmailChange();
    setDevLink(null);
    onDone();
  }

  return (
    <Panel title="Your email address">
      <p className="text-sm text-charcoal/80">
        We use <span className="font-medium text-ink">{overview.email}</span> to sign you in and to write to you.
      </p>

      {overview.pendingEmail && (
        <div className="mt-3 rounded-xl bg-fog px-3 py-2 text-sm text-charcoal/80">
          Waiting for you to confirm <span className="font-medium text-ink">{overview.pendingEmail}</span> from the
          link we sent there.{" "}
          <button type="button" onClick={cancel} className="font-medium text-leash hover:underline">
            Cancel the change
          </button>
          {devLink && (
            <p className="mt-1 break-all font-mono text-xs">
              Development: <a href={devLink} className="text-leash hover:underline">{devLink}</a>
            </p>
          )}
        </div>
      )}

      <form onSubmit={submit} className="mt-4 space-y-3">
        <Field label="New email address" htmlFor="new-email" error={problems.newEmail}>
          <Input id="new-email" type="email" value={email} onChange={(e) => setEmail(e.target.value)} autoComplete="email" />
        </Field>
        {needsPassword ? (
          <Field label="Your password" htmlFor="email-password" hint="To confirm it’s you" error={problems.password}>
            <Input
              id="email-password"
              type="password"
              value={password}
              onChange={(e) => setPassword(e.target.value)}
              autoComplete="current-password"
            />
          </Field>
        ) : (
          !overview.recentSignIn && <SignInAgain />
        )}
        <Button type="submit" variant="outline" disabled={busy || !canAsk}>
          {busy ? "Sending…" : "Send a confirmation link"}
        </Button>
      </form>
    </Panel>
  );
}

function RequestsPanel({ requests, onDone }: { requests: PrivacyRequest[]; onDone: () => void }) {
  const [busy, setBusy] = useState<string | null>(null);

  async function download(id: string, format: ExportFormat) {
    setBusy(id);
    try {
      await downloadMyData(id, format);
      onDone();
    } catch (e) {
      toast.error("That download isn’t available", { description: errorMessage(e) });
      onDone();
    } finally {
      setBusy(null);
    }
  }

  async function withdraw(id: string) {
    setBusy(id);
    try {
      await withdrawPrivacyRequest(id);
      onDone();
    } catch (e) {
      toast.error("Your request wasn’t withdrawn", { description: errorMessage(e) });
    } finally {
      setBusy(null);
    }
  }

  if (requests.length === 0) return null;

  return (
    <Panel title="Your requests">
      <ul className="space-y-2">
        {requests.map((r) => (
          <li key={r.id} className="rounded-xl border border-mist px-3 py-2.5 text-sm">
            <div className="flex flex-wrap items-center justify-between gap-2">
              <span className="font-medium text-ink">{PRIVACY_TYPE_LABELS[r.type]}</span>
              <StatusBadge tone={PRIVACY_STATUS_TONES[r.status]} label={PRIVACY_STATUS_LABELS[r.status]} />
            </div>
            <p className="mt-0.5 text-xs text-charcoal/60">
              Asked {formatDateTime(r.receivedAt)}
              {r.status === "open" && ` · we’ll answer by ${formatDate(r.dueAt)}`}
            </p>
            {r.extendedAt && r.status === "open" && (
              <p className="mt-1 text-xs text-charcoal/70">We need longer: {r.extensionReason}</p>
            )}
            {r.outcome && r.status !== "open" && !r.downloadable && (
              <p className="mt-1 text-xs text-charcoal/70">{r.outcome}</p>
            )}
            <div className="mt-2 flex flex-wrap items-center gap-3 text-xs">
              {r.downloadable && (
                <>
                  {r.type === "access" && (
                    <button
                      type="button"
                      disabled={busy === r.id}
                      onClick={() => download(r.id, "html")}
                      className="font-medium text-leash hover:underline"
                    >
                      Download page
                    </button>
                  )}
                  <button
                    type="button"
                    disabled={busy === r.id}
                    onClick={() => download(r.id, "json")}
                    className="font-medium text-leash hover:underline"
                  >
                    Download JSON
                  </button>
                  <span className="text-charcoal/50">until {formatDateTime(r.availableUntil!)}</span>
                </>
              )}
              {r.status === "open" && (
                <button
                  type="button"
                  disabled={busy === r.id}
                  onClick={() => withdraw(r.id)}
                  className="text-charcoal/60 hover:text-ink hover:underline"
                >
                  Withdraw
                </button>
              )}
            </div>
          </li>
        ))}
      </ul>
    </Panel>
  );
}

function SignInAgain() {
  return (
    <p className="rounded-xl bg-fog px-3 py-2 text-sm text-charcoal/80">
      Your account has no password, so to confirm it’s you,{" "}
      <Link to="/login?callbackUrl=/account/data" className="font-medium text-leash hover:underline">
        sign in again
      </Link>{" "}
      and come straight back.
    </p>
  );
}
