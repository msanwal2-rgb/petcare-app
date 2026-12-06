import type { ComponentType, SVGProps } from "react";
import type { User, UserRole } from "@/types";
import { holdsRole, type ConsoleRole } from "@/lib/staff";
import { ROLE_LABELS } from "@/lib/utils";
import {
  ArchiveIcon,
  BagIcon,
  ChartIcon,
  DocumentIcon,
  GearIcon,
  GridIcon,
  HomeIcon,
  ListIcon,
  PackageIcon,
  PawIcon,
  PulseIcon,
  AlertIcon,
  ShieldCheckIcon,
  StarIcon,
  StethoscopeIcon,
  TrashIcon,
  UserIcon,
  UsersIcon,
  WalletIcon,
  ServerIcon,
} from "@/components/ui/icons";

/**
 * The signed-in navigation: which menu a person sees, in one place.
 *
 * Everything a signed-in person works in (their dashboard, account pages,
 * orders, the admin console) shares one sidebar (`components/app/AppSidebar`).
 * The public pages (home, Find care, Vets, Adopt, Store) keep the top header
 * only.
 *
 * What a menu shows is courtesy, as AdminShell's tabs were: a hidden item is
 * tidiness, never security. Every page asks the API, and every endpoint
 * re-checks the caller.
 */

export type NavIcon = ComponentType<SVGProps<SVGSVGElement>>;

export type NavItem = {
  to: string;
  label: string;
  icon: NavIcon;
  /** Is this item the current one? Defaults to its path and everything under it. */
  current?: (pathname: string) => boolean;
};

export type NavGroup = {
  label: string;
  items: NavItem[];
  /** Starts a new part of the menu: a line above it (the staff part, and Account after it). */
  divider?: boolean;
};

/**
 * Which dashboard a person is looking at. Multi-role users follow the role
 * switch; single-role users see their only role. The `includes` guard matters
 * because activeRole is a cached client value that can outlive a role being
 * removed. Null: no role yet (onboarding not finished).
 */
export function dashboardView(user: User, activeRole: UserRole): UserRole | null {
  if (user.roles.length === 0) return null;
  return user.roles.length > 1 && user.roles.includes(activeRole) ? activeRole : user.roles[0];
}

const under = (pathname: string, path: string) =>
  pathname === path || pathname.startsWith(`${path}/`);

/**
 * The dashboard is current on its own pages and on the detail pages it opens:
 * a pet, a booking, an appointment, an adoption application. Not on the other
 * `/dashboard/*` pages, which have items of their own.
 */
const onDashboard = (pathname: string) =>
  pathname === "/dashboard" ||
  under(pathname, "/dashboard/pets") ||
  /^\/booking\/[^/]+$/.test(pathname) ||
  /^\/appointments\/[^/]+$/.test(pathname) ||
  /^\/adoptions\/[^/]+$/.test(pathname);

/** Each role's own pages, after its dashboard. */
const ROLE_ITEMS: Record<UserRole, NavItem[]> = {
  owner: [],
  caretaker: [{ to: "/dashboard/caretaker-profile", label: "Your listing", icon: UserIcon }],
  vet: [{ to: "/dashboard/vet-profile", label: "Clinic profile", icon: StethoscopeIcon }],
  shelter: [{ to: "/dashboard/shelter-profile", label: "Shelter profile", icon: PawIcon }],
};

type StaffItem = NavItem & { role: ConsoleRole };

const exactly = (path: string) => (pathname: string) => pathname === path;

/**
 * The admin console, grouped. Roles as the API enforces them (REQUIREMENTS.md D1).
 * System (monitoring) first: it opens the staff part of the menu (owner, 2026-12-06).
 */
const ADMIN_GROUPS: { label: string; items: StaffItem[] }[] = [
  {
    label: "System",
    items: [
      // Monitoring is admin only (owner, 2026-11-28) — STATUS §3-MON.
      { to: "/dashboard/admin/monitoring", label: "Monitoring", icon: ChartIcon, role: "admin", current: exactly("/dashboard/admin/monitoring") },
      { to: "/dashboard/admin/monitoring/errors", label: "Errors", icon: AlertIcon, role: "admin" },
      { to: "/dashboard/admin/monitoring/activity", label: "Activity", icon: PulseIcon, role: "admin" },
      { to: "/dashboard/admin/monitoring/requests", label: "API requests", icon: ServerIcon, role: "admin" },
      { to: "/dashboard/admin/settings", label: "Settings", icon: GearIcon, role: "admin" },
    ],
  },
  {
    label: "Administration",
    items: [
      // Any staff role: the overview is the console's front door (§10.2). The
      // reference gated it on support, which left ops-only staff with no landing page.
      { to: "/dashboard/admin", label: "Overview", icon: GridIcon, role: "any", current: exactly("/dashboard/admin") },
    ],
  },
  {
    label: "People",
    items: [
      { to: "/dashboard/admin/users", label: "Users", icon: UsersIcon, role: "support" },
      { to: "/dashboard/admin/professionals", label: "Professionals", icon: StethoscopeIcon, role: "support" },
    ],
  },
  {
    label: "Money",
    items: [
      { to: "/dashboard/admin/payments", label: "Payments", icon: WalletIcon, role: "finance" },
      { to: "/dashboard/admin/subscriptions", label: "Memberships", icon: StarIcon, role: "finance" },
    ],
  },
  {
    label: "Operations",
    items: [{ to: "/dashboard/orders", label: "Fulfilment", icon: PackageIcon, role: "ops" }],
  },
  {
    label: "Privacy & compliance",
    items: [
      { to: "/dashboard/admin/privacy", label: "Privacy requests", icon: ShieldCheckIcon, role: "privacy" },
      { to: "/dashboard/admin/retention", label: "Retention", icon: ArchiveIcon, role: "privacy" },
      // Reading is privacy staff; drafting and publishing are admin only (the API checks).
      { to: "/dashboard/admin/legal", label: "Legal", icon: DocumentIcon, role: "privacy" },
      { to: "/dashboard/admin/audit", label: "Audit log", icon: ListIcon, role: "admin" },
    ],
  },
];

/** The menu for this person, viewing this dashboard. */
export function navGroups(user: User, view: UserRole | null): NavGroup[] {
  const groups: NavGroup[] = [
    {
      label: view ? ROLE_LABELS[view] : "Getting started",
      items: [
        { to: "/dashboard", label: "Dashboard", icon: HomeIcon, current: onDashboard },
        ...(view ? ROLE_ITEMS[view] : []),
      ],
    },
    {
      label: "Shopping",
      items: [
        { to: "/store/orders", label: "Orders", icon: BagIcon },
        ...(user.roles.includes("owner")
          ? [{ to: "/account/membership", label: "Leash Plus", icon: StarIcon }]
          : []),
      ],
    },
  ];

  let first = true;
  for (const group of ADMIN_GROUPS) {
    const items = group.items.filter((i) => holdsRole(user.staffRoles, i.role));
    if (items.length === 0) continue;
    groups.push({ label: group.label, items, divider: first });
    first = false;
  }

  // Account comes last, below the staff part when there is one.
  groups.push({
    label: "Account",
    items: [
      { to: "/account/data", label: "Your data", icon: ShieldCheckIcon },
      { to: "/account/delete", label: "Delete account", icon: TrashIcon },
    ],
    divider: !first,
  });
  return groups;
}

export function isCurrent(item: NavItem, pathname: string): boolean {
  return item.current ? item.current(pathname) : under(pathname, item.to);
}

/**
 * The pages that get the sidebar: a signed-in person's own work. Not the
 * public browsing pages, the sign-in flows, onboarding, or the start of a
 * booking (`/booking/new`, `/vets/book`) — those keep the full width.
 */
const APP_PATHS = [
  /^\/dashboard(\/|$)/,
  /^\/account\/(data|delete|membership)$/,
  /^\/store\/orders(\/|$)/,
  /^\/booking\/(?!new$|requested$)[^/]+$/,
  /^\/appointments\/[^/]+$/,
  /^\/adoptions\/[^/]+$/,
];

export function hasSidebar(pathname: string): boolean {
  return APP_PATHS.some((p) => p.test(pathname));
}
