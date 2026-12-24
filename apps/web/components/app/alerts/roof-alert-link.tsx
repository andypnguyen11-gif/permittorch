import Link from "next/link";
import { Bell } from "lucide-react";

/** The way from a roofing list to its alert settings. */
export function RoofAlertLink() {
  return (
    <Link href="/app/alerts#roofing"
      className="inline-flex h-9 items-center gap-1.5 rounded-lg border border-border bg-white px-3 text-sm font-medium text-stone-700 hover:border-stone-300 hover:text-stone-900 focus-visible:ring-3 focus-visible:ring-ring/50 focus-visible:outline-none">
      <Bell className="size-4 text-orange-500" aria-hidden />
      Email me new leads
    </Link>
  );
}
