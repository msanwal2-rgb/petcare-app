/**
 * Minimal inline icon set (stroke-based, currentColor). Kept small and
 * functional — this is a photography-led product, not an icon-heavy one (§3).
 * No paw prints scattered around; the one signature motif is the leash line.
 */
import type { SVGProps } from "react";

type P = SVGProps<SVGSVGElement>;
const svg = (props: P) => ({
  viewBox: "0 0 24 24",
  fill: "none",
  stroke: "currentColor",
  strokeWidth: 1.75,
  strokeLinecap: "round" as const,
  strokeLinejoin: "round" as const,
  width: 20,
  height: 20,
  ...props,
});

export const SearchIcon = (p: P) => (
  <svg {...svg(p)}>
    <circle cx="11" cy="11" r="7" />
    <path d="m20 20-3.5-3.5" />
  </svg>
);
export const MapPinIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M12 21s7-5.6 7-11a7 7 0 1 0-14 0c0 5.4 7 11 7 11Z" />
    <circle cx="12" cy="10" r="2.5" />
  </svg>
);
export const CalendarIcon = (p: P) => (
  <svg {...svg(p)}>
    <rect x="3" y="4.5" width="18" height="16" rx="2.5" />
    <path d="M3 9h18M8 3v3M16 3v3" />
  </svg>
);
export const WalletIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M4 7.5A2.5 2.5 0 0 1 6.5 5H18v3" />
    <rect x="4" y="8" width="16" height="11" rx="2.5" />
    <path d="M16 13.5h1.5" />
  </svg>
);
export const ClockIcon = (p: P) => (
  <svg {...svg(p)}>
    <circle cx="12" cy="12" r="8.5" />
    <path d="M12 7.5V12l3 2" />
  </svg>
);
export const CheckIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="m4.5 12.5 5 5 10-11" />
  </svg>
);
export const ShieldCheckIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M12 3l7 3v5c0 4.5-3 7.5-7 9-4-1.5-7-4.5-7-9V6l7-3Z" />
    <path d="m9 12 2 2 4-4.5" />
  </svg>
);
export const PlusIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M12 5v14M5 12h14" />
  </svg>
);
export const ChevronRightIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="m9 6 6 6-6 6" />
  </svg>
);
export const ChevronDownIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="m6 9 6 6 6-6" />
  </svg>
);
export const XIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M6 6l12 12M18 6 6 18" />
  </svg>
);
export const MenuIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M4 7h16M4 12h16M4 17h16" />
  </svg>
);
export const HeartIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M12 20s-7-4.4-7-9.5A4.5 4.5 0 0 1 12 7a4.5 4.5 0 0 1 7 3.5C19 15.6 12 20 12 20Z" />
  </svg>
);
export const PawIcon = (p: P) => (
  <svg {...svg(p)}>
    <circle cx="6.5" cy="10" r="1.6" />
    <circle cx="10" cy="7" r="1.6" />
    <circle cx="14" cy="7" r="1.6" />
    <circle cx="17.5" cy="10" r="1.6" />
    <path d="M12 12c-2.5 0-4.5 1.7-4.5 3.8 0 1.6 1.4 2.2 2.8 1.8.9-.3 2.5-.3 3.4 0 1.4.4 2.8-.2 2.8-1.8 0-2.1-2-3.8-4.5-3.8Z" />
  </svg>
);
export const StarIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M12 3.5l2.6 5.27 5.82.85-4.21 4.1.99 5.79L12 16.77l-5.2 2.73.99-5.79-4.21-4.1 5.82-.85z" />
  </svg>
);
export const UserIcon = (p: P) => (
  <svg {...svg(p)}>
    <circle cx="12" cy="8" r="3.5" />
    <path d="M5 20c0-3.5 3-5.5 7-5.5s7 2 7 5.5" />
  </svg>
);
export const HomeIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M4 11 12 4l8 7" />
    <path d="M6 10v9h12v-9" />
  </svg>
);
export const StethoscopeIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M6 3v5a4 4 0 0 0 8 0V3" />
    <path d="M6 3H4.5M14 3h1.5" />
    <path d="M10 12v2.5a5 5 0 0 0 5 5 4 4 0 0 0 4-4V14" />
    <circle cx="19" cy="12" r="2" />
  </svg>
);
export const PillIcon = (p: P) => (
  <svg {...svg(p)}>
    <rect x="2.5" y="8.5" width="19" height="7" rx="3.5" transform="rotate(-45 12 12)" />
    <path d="m9 9 6 6" />
  </svg>
);
export const SyringeIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="m14 4 6 6M17.5 6.5 20.5 3.5" />
    <path d="m5.5 18.5 9-9 3 3-9 9H5.5v-3Z" />
    <path d="m10 11 2 2M12.5 8.5l2 2" />
  </svg>
);
export const BagIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M5 8h14l-1 12H6L5 8Z" />
    <path d="M9 8V6a3 3 0 0 1 6 0v2" />
  </svg>
);
export const TruckIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M3 6h11v11H3zM14 10h4l3 3v4h-7z" />
    <circle cx="7" cy="18" r="1.8" />
    <circle cx="17" cy="18" r="1.8" />
  </svg>
);
export const PackageIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M12 3 4 7v10l8 4 8-4V7l-8-4Z" />
    <path d="m4 7 8 4 8-4M12 11v10" />
  </svg>
);
export const AlertIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M12 4.5 21 19H3L12 4.5Z" />
    <path d="M12 10v4M12 16.5h.01" />
  </svg>
);
export const BellIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M18 9a6 6 0 1 0-12 0c0 4.5-2 6-2 6h16s-2-1.5-2-6Z" />
    <path d="M10.5 19a2 2 0 0 0 3 0" />
  </svg>
);
export const TrashIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M4 7h16M9 7V5h6v2M6 7l1 13h10l1-13" />
    <path d="M10 11v6M14 11v6" />
  </svg>
);
/**
 * The support assistant. A speech bubble on a leash-line tail, so the launcher
 * reads as part of this product rather than as a bolted-on widget.
 */
export const ChatIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M20 12a7 7 0 0 1-7 7H9l-4 3v-3.6A7 7 0 0 1 4 12a7 7 0 0 1 7-7h2a7 7 0 0 1 7 7Z" />
    <path d="M9 11h6M9 14h3" />
  </svg>
);

// ── Navigation (the signed-in sidebar, lib/nav.ts) ──
export const GridIcon = (p: P) => (
  <svg {...svg(p)}>
    <rect x="4" y="4" width="6.5" height="6.5" rx="1.5" />
    <rect x="13.5" y="4" width="6.5" height="6.5" rx="1.5" />
    <rect x="4" y="13.5" width="6.5" height="6.5" rx="1.5" />
    <rect x="13.5" y="13.5" width="6.5" height="6.5" rx="1.5" />
  </svg>
);
export const UsersIcon = (p: P) => (
  <svg {...svg(p)}>
    <circle cx="9" cy="8.5" r="3" />
    <path d="M3.5 19c0-3 2.5-4.8 5.5-4.8s5.5 1.8 5.5 4.8" />
    <path d="M15.5 5.8a3 3 0 0 1 0 5.4M17.5 14.5c1.8.6 3 2 3 4.5" />
  </svg>
);
export const ChartIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M4 4v16h16" />
    <path d="m8 15 3.5-4 3 2.5L19 8" />
  </svg>
);
export const DocumentIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M14 3.5H7a2 2 0 0 0-2 2v13a2 2 0 0 0 2 2h10a2 2 0 0 0 2-2V8.5l-5-5Z" />
    <path d="M14 3.5v5h5M9 13h6M9 16.5h4" />
  </svg>
);
export const GearIcon = (p: P) => (
  <svg {...svg(p)}>
    <circle cx="12" cy="12" r="3" />
    <path d="M12 3v2.2M12 18.8V21M3 12h2.2M18.8 12H21M5.6 5.6l1.6 1.6M16.8 16.8l1.6 1.6M5.6 18.4l1.6-1.6M16.8 7.2l1.6-1.6" />
  </svg>
);
export const ListIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M9 6h11M9 12h11M9 18h11" />
    <path d="M4.5 6h.01M4.5 12h.01M4.5 18h.01" />
  </svg>
);
export const ArchiveIcon = (p: P) => (
  <svg {...svg(p)}>
    <rect x="3.5" y="4.5" width="17" height="4.5" rx="1.2" />
    <path d="M5 9v9.5a1.5 1.5 0 0 0 1.5 1.5h11a1.5 1.5 0 0 0 1.5-1.5V9" />
    <path d="M10 13h4" />
  </svg>
);
export const PulseIcon = (p: P) => (
  <svg {...svg(p)}>
    <path d="M3 12h4l2.5-6 5 12 2.5-6h4" />
  </svg>
);
export const ServerIcon = (p: P) => (
  <svg {...svg(p)}>
    <rect x="4" y="4" width="16" height="6.5" rx="1.5" />
    <rect x="4" y="13.5" width="16" height="6.5" rx="1.5" />
    <path d="M8 7.25h.01M8 16.75h.01" />
  </svg>
);
