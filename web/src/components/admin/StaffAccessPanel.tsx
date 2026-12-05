import { Link } from "react-router";
import { useState } from "react";
import { toast } from "sonner";
import { getStaffAccessLog, type StaffAccessEntry } from "@/api/admin";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { Panel } from "@/components/ui/Panel";
import { Button } from "@/components/ui/Button";
import { formatDateTime } from "@/lib/utils";

const PAGE = 10;

type Props =
  | { subjectUserId: string; actorUserId?: undefined }
  | { actorUserId: string; subjectUserId?: undefined };

/**
 * Staff access records on the admin user page (GDPR_PLAN.md Phase 6):
 * with `subjectUserId`, who has opened this person's data; with
 * `actorUserId`, what this member of staff has opened. Admins only — the API
 * answers 403 to anyone else, and the panel then hides itself. Reading the
 * records is not itself recorded.
 */
export function StaffAccessPanel(props: Props) {
  const filter = props.subjectUserId !== undefined
    ? { subjectUserId: props.subjectUserId }
    : { actorUserId: props.actorUserId };
  const key = props.subjectUserId ?? props.actorUserId;

  const [more, setMore] = useState<{ key: string; items: StaffAccessEntry[]; cursor: string | null } | null>(null);
  const [busy, setBusy] = useState(false);

  const { data, loading } = useAsync(
    () =>
      getStaffAccessLog({ ...filter, limit: PAGE }).catch((e: unknown) => {
        if (e instanceof ApiError && e.status === 403) return null;
        throw e;
      }),
    // eslint-disable-next-line react-hooks/exhaustive-deps -- `filter` is rebuilt from `key` on every render
    [key],
  );

  if (!data && !loading) return null;

  // Pages fetched with "Show more" belong to the person they were fetched for.
  const extra = more?.key === key ? more : null;
  const items = [...(data?.items ?? []), ...(extra?.items ?? [])];
  const cursor = extra ? extra.cursor : (data?.nextCursor ?? null);

  async function loadMore() {
    if (!cursor || !key) return;
    setBusy(true);
    try {
      const page = await getStaffAccessLog({ ...filter, limit: PAGE, cursor });
      setMore({ key, items: [...(extra?.items ?? []), ...page.items], cursor: page.nextCursor });
    } catch {
      toast.error("Could not load more records");
    } finally {
      setBusy(false);
    }
  }

  const bySubject = props.subjectUserId !== undefined;

  return (
    <Panel title={bySubject ? "Who opened this person's data" : "What this staff member opened"}>
      {!data ? (
        <p className="text-sm text-charcoal/55">Loading…</p>
      ) : items.length === 0 ? (
        <p className="text-sm text-charcoal/55">
          {bySubject ? "No member of staff has opened this account's data." : "Nothing opened yet."}
        </p>
      ) : (
        <>
          <ul className="divide-y divide-charcoal/10 text-sm">
            {items.map((r) => (
              <li key={r.id} className="flex flex-wrap items-baseline justify-between gap-x-4 gap-y-0.5 py-2">
                <span className="text-ink">
                  {bySubject ? (
                    <>
                      <Link to={`/dashboard/admin/users/${r.actorUserId}`} className="font-medium hover:underline">
                        {r.actorName || r.actorUserId}
                      </Link>{" "}
                      · {r.label}
                      {r.subjectUserIds.length > 1 && (
                        <span className="text-charcoal/55">
                          {" "}
                          (with {r.subjectUserIds.length - 1} other{r.subjectUserIds.length === 2 ? "" : "s"})
                        </span>
                      )}
                    </>
                  ) : (
                    <>
                      {r.label}
                      {r.subjectUserIds.length === 1 ? (
                        <>
                          {" "}
                          ·{" "}
                          <Link to={`/dashboard/admin/users/${r.subjectUserIds[0]}`} className="font-mono text-xs hover:underline">
                            {r.subjectUserIds[0]}
                          </Link>
                        </>
                      ) : (
                        <span className="text-charcoal/55">
                          {" "}
                          · {r.subjectUserIds.length} {r.subjectUserIds.length === 1 ? "person" : "people"}
                        </span>
                      )}
                    </>
                  )}
                </span>
                <time className="text-xs text-charcoal/55" dateTime={r.createdAt}>
                  {formatDateTime(r.createdAt)}
                </time>
              </li>
            ))}
          </ul>
          <div className="mt-3 flex items-center justify-between gap-3">
            <p className="text-xs text-charcoal/55">
              {items.length} of {data.total} · kept 6 years · cannot be changed
            </p>
            {cursor && (
              <Button variant="ghost" size="sm" onClick={loadMore} disabled={busy}>
                {busy ? "Loading…" : "Show more"}
              </Button>
            )}
          </div>
        </>
      )}
    </Panel>
  );
}
