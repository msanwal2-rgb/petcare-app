import { Link } from "react-router";
import { useState } from "react";
import { getActivity } from "@/api/monitoring";
import { ApiError } from "@/api/_client";
import { useAsync } from "@/hooks/useAsync";
import { Panel } from "@/components/ui/Panel";
import { Skeleton } from "@/components/ui/Skeleton";
import { ActivityTimeline } from "./ActivityTimeline";

const DAYS = 30;
const SHOWN = 10;

/**
 * The admin user page's Activity section (STATUS §3-MON, Phase 3): the last
 * 30 days of what this person did and what was done to them, newest first.
 *
 * Shown to admins only — the same rule as the rest of the monitoring area.
 * Support can open the user page but not this: the API answers them 403 on
 * the same endpoint, and if it ever does the section simply hides itself.
 */
export function UserActivity({ userId }: { userId: string }) {
  const [refused, setRefused] = useState(false);

  const { data, loading } = useAsync(async () => {
    try {
      const to = Math.ceil(Date.now() / 60_000) * 60_000;
      return await getActivity({
        userId,
        from: new Date(to - DAYS * 86_400_000).toISOString(),
        to: new Date(to).toISOString(),
        limit: SHOWN,
      });
    } catch (e) {
      if (e instanceof ApiError && e.status === 403) {
        setRefused(true);
        return null;
      }
      throw e;
    }
  }, [userId]);

  if (refused) return null;

  const more = `/dashboard/admin/monitoring/activity?userId=${encodeURIComponent(userId)}&range=30d`;

  return (
    <Panel
      title="Activity"
      action={
        <Link to={more} className="text-xs text-leash hover:underline">
          Open in Activity →
        </Link>
      }
    >
      {!data && loading ? (
        <div className="space-y-2">
          {Array.from({ length: 3 }).map((_, i) => (
            <Skeleton key={i} className="h-12 w-full rounded-xl" />
          ))}
        </div>
      ) : !data || data.items.length === 0 ? (
        <p className="text-sm text-charcoal/55">Nothing in the last {DAYS} days.</p>
      ) : (
        <>
          <ActivityTimeline items={data.items} />
          {data.total > data.items.length && (
            <p className="mt-3 text-xs text-charcoal/55">
              The latest {data.items.length} of {data.totalCapped ? "10,000+" : data.total} in the last {DAYS} days.{" "}
              <Link to={more} className="text-leash hover:underline">
                See them all
              </Link>
            </p>
          )}
        </>
      )}
    </Panel>
  );
}
