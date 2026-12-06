import { useEffect, useState, type ReactNode } from "react";
import { Link, useLocation, useNavigate } from "react-router";
import { AnimatePresence, motion } from "framer-motion";
import type { User, UserRole } from "@/types";
import { useSession } from "@/store/session";
import { dashboardView, isCurrent, navGroups, type NavGroup } from "@/lib/nav";
import { ROLE_LABELS } from "@/lib/utils";
import { DURATION, EASE_GLIDE, EASE_OUT } from "@/lib/motion";
import { ChevronRightIcon, MenuIcon, XIcon } from "@/components/ui/icons";
import { cn } from "@/lib/utils";

/**
 * The signed-in layout: a sidebar beside the page on desktop, a menu button
 * that opens the same sidebar as a drawer on a phone. App.tsx puts every page
 * that `hasSidebar` names inside it; the menu itself is `lib/nav.ts`.
 *
 * The frame sits outside PageTransition, so the sidebar stays put while the
 * page beside it changes.
 *
 * Like any web app's: the sidebar is docked to the left edge of the window and
 * the page fills the rest. Pages are written with a centred max width (they
 * also stand alone); inside the frame `.app-page` lifts it (index.css), so a
 * page uses the whole width beside the sidebar.
 *
 * The sidebar collapses to a rail of icons; the choice is kept in this browser.
 */
const COLLAPSED_KEY = "leash.sidebar.collapsed";

function readCollapsed(): boolean {
  try {
    return localStorage.getItem(COLLAPSED_KEY) === "1";
  } catch {
    return false;
  }
}

export function SignedInFrame({ user, children }: { user: User; children: ReactNode }) {
  const { activeRole } = useSession();
  const { pathname } = useLocation();
  const view = dashboardView(user, activeRole);
  const groups = navGroups(user, view);
  const [collapsed, setCollapsed] = useState(readCollapsed);

  function toggle() {
    setCollapsed((was) => {
      try {
        localStorage.setItem(COLLAPSED_KEY, was ? "0" : "1");
      } catch {
        /* private mode: the choice lasts this visit */
      }
      return !was;
    });
  }

  return (
    <div className="flex w-full flex-1">
      <aside
        aria-label="Your menu"
        className={cn(
          "sticky top-14 hidden h-[calc(100dvh-3.5rem)] shrink-0 overflow-y-auto overflow-x-hidden border-r border-mist bg-fog py-5 transition-[width] duration-300 ease-[cubic-bezier(0.22,1,0.36,1)] lg:block",
          collapsed ? "w-[72px] px-3" : "w-64 px-4",
        )}
      >
        <div className={cn("mb-4 flex", collapsed ? "justify-center" : "justify-end")}>
          <button
            type="button"
            onClick={toggle}
            aria-expanded={!collapsed}
            aria-label={collapsed ? "Expand menu" : "Collapse menu"}
            title={collapsed ? "Expand menu" : "Collapse menu"}
            className="flex h-8 w-8 items-center justify-center rounded-lg text-charcoal/55 transition-colors hover:bg-white hover:text-ink"
          >
            <ChevronRightIcon
              width={18}
              height={18}
              aria-hidden="true"
              className={cn("transition-transform duration-300", !collapsed && "rotate-180")}
            />
          </button>
        </div>
        <SidebarNav user={user} view={view} groups={groups} pathname={pathname} collapsed={collapsed} />
      </aside>

      <div className="flex min-w-0 flex-1 flex-col">
        <MobileMenu user={user} view={view} groups={groups} pathname={pathname} />
        <div className="app-page flex flex-1 flex-col">{children}</div>
      </div>
    </div>
  );
}

type NavProps = {
  user: User;
  view: UserRole | null;
  groups: NavGroup[];
  pathname: string;
  /** Called after a link or the role switch is used: the drawer closes. */
  onNavigate?: () => void;
  /** The desktop rail: icons only, each named by its tooltip and for screen readers. */
  collapsed?: boolean;
};

function SidebarNav({ user, view, groups, pathname, onNavigate, collapsed = false }: NavProps) {
  return (
    <nav className={cn("flex flex-col text-sm", collapsed ? "gap-3" : "gap-6")}>
      {!collapsed && <RoleSwitch user={user} view={view} onNavigate={onNavigate} />}

      {groups.map((group) => (
        <div key={group.label}>
          {group.divider && <div className={cn("border-t border-mist", collapsed ? "mb-3" : "mb-6")} />}
          {collapsed ? (
            <span className="sr-only">{group.label}</span>
          ) : (
            <p className="mb-1.5 px-3 font-mono text-[11px] uppercase tracking-widest text-charcoal/45">
              {group.label}
            </p>
          )}
          <ul className="flex flex-col gap-0.5">
            {group.items.map((item) => {
              const current = isCurrent(item, pathname);
              const Icon = item.icon;
              return (
                <li key={item.to}>
                  <Link
                    to={item.to}
                    onClick={onNavigate}
                    aria-current={current ? "page" : undefined}
                    title={collapsed ? item.label : undefined}
                    className={cn(
                      "flex items-center gap-3 rounded-lg py-2 transition-colors duration-200",
                      collapsed ? "justify-center px-0" : "px-3",
                      current
                        ? "bg-white font-medium text-ink shadow-sm ring-1 ring-mist"
                        : "text-charcoal/70 hover:bg-white/70 hover:text-ink",
                    )}
                  >
                    <Icon
                      width={18}
                      height={18}
                      aria-hidden="true"
                      className={current ? "text-leash" : "text-charcoal/45"}
                    />
                    <span className={cn(collapsed && "sr-only")}>{item.label}</span>
                  </Link>
                </li>
              );
            })}
          </ul>
        </div>
      ))}
    </nav>
  );
}

/**
 * Which dashboard a person with several roles is looking at. Single-role
 * people have nothing to switch, so it renders nothing for them. Switching
 * opens that role's dashboard: the other pages of the menu change with it.
 */
function RoleSwitch({ user, view, onNavigate }: Pick<NavProps, "user" | "view" | "onNavigate">) {
  const { setActiveRole } = useSession();
  const navigate = useNavigate();
  if (user.roles.length < 2) return null;

  const order: UserRole[] = ["owner", "caretaker", "vet", "shelter"];
  return (
    <div>
      <p className="mb-1.5 px-3 font-mono text-[11px] uppercase tracking-widest text-charcoal/45">
        Viewing as
      </p>
      <div role="radiogroup" aria-label="Switch role" className="flex flex-wrap gap-1 px-1">
        {order
          .filter((r) => user.roles.includes(r))
          .map((role) => (
            <button
              key={role}
              type="button"
              role="radio"
              aria-checked={view === role}
              onClick={() => {
                setActiveRole(role);
                navigate("/dashboard");
                onNavigate?.();
              }}
              className={cn(
                "rounded-full px-3 py-1 text-xs transition-colors",
                view === role
                  ? "bg-ink font-medium text-white"
                  : "bg-white text-charcoal/70 ring-1 ring-mist hover:text-ink",
              )}
            >
              {ROLE_LABELS[role]}
            </button>
          ))}
      </div>
    </div>
  );
}

/** Below `lg`: a bar naming the current page, opening the menu as a drawer. */
function MobileMenu(props: NavProps) {
  const [open, setOpen] = useState(false);
  const current = props.groups.flatMap((g) => g.items).find((i) => isCurrent(i, props.pathname));

  useEffect(() => {
    if (!open) return;
    const onKey = (e: KeyboardEvent) => e.key === "Escape" && setOpen(false);
    window.addEventListener("keydown", onKey);
    return () => window.removeEventListener("keydown", onKey);
  }, [open]);

  return (
    <div className="border-b border-mist px-4 py-2 sm:px-6 lg:hidden">
      <button
        type="button"
        onClick={() => setOpen(true)}
        aria-expanded={open}
        aria-controls="app-menu"
        className="flex items-center gap-2 rounded-lg px-2 py-1.5 text-sm text-charcoal/80 hover:bg-white hover:text-ink"
      >
        <MenuIcon width={18} height={18} aria-hidden="true" />
        <span className="font-medium text-ink">Menu</span>
        {current && <span className="text-charcoal/50">· {current.label}</span>}
      </button>

      <AnimatePresence>
        {open && (
          <>
            <motion.div
              key="scrim"
              initial={{ opacity: 0 }}
              animate={{ opacity: 1 }}
              exit={{ opacity: 0 }}
              transition={{ duration: DURATION.fast, ease: EASE_OUT }}
              className="fixed inset-0 z-50 bg-ink/30"
              onClick={() => setOpen(false)}
              aria-hidden="true"
            />
            <motion.div
              key="drawer"
              id="app-menu"
              role="dialog"
              aria-modal="true"
              aria-label="Your menu"
              initial={{ x: "-100%" }}
              animate={{ x: 0 }}
              exit={{ x: "-100%" }}
              transition={{ duration: DURATION.base, ease: EASE_GLIDE }}
              className="fixed inset-y-0 left-0 z-50 w-72 max-w-[85vw] overflow-y-auto bg-fog px-4 py-5 shadow-xl"
            >
              <div className="mb-4 flex items-center justify-between px-3">
                <span className="text-sm font-semibold text-ink">Menu</span>
                <button
                  type="button"
                  onClick={() => setOpen(false)}
                  aria-label="Close menu"
                  className="flex h-8 w-8 items-center justify-center rounded-full hover:bg-white"
                >
                  <XIcon width={18} height={18} />
                </button>
              </div>
              <SidebarNav {...props} onNavigate={() => setOpen(false)} />
            </motion.div>
          </>
        )}
      </AnimatePresence>
    </div>
  );
}
