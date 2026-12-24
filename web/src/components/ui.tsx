import type { ReactNode } from "react";

export function Spinner({ label = "Loading" }: { label?: string }) {
  return (
    <div role="status" className="flex items-center gap-2 text-sm text-stone-500">
      <span className="size-4 animate-spin rounded-full border-2 border-stone-300 border-t-rose-600" aria-hidden />
      {label}…
    </div>
  );
}

export function ErrorNote({ message, onRetry }: { message: string; onRetry?: () => void }) {
  return (
    <div role="alert" className="rounded-xl border border-red-200 bg-red-50 px-4 py-3 text-sm text-red-800">
      {message}
      {onRetry && (
        <button onClick={onRetry} className="ml-3 font-medium underline underline-offset-2">
          Try again
        </button>
      )}
    </div>
  );
}

export function Card({ children, className = "" }: { children: ReactNode; className?: string }) {
  return <div className={`rounded-2xl border border-stone-200 bg-white shadow-sm ${className}`}>{children}</div>;
}

const statusStyles: Record<string, string> = {
  Confirmed: "bg-sky-50 text-sky-800 ring-sky-200",
  Completed: "bg-emerald-50 text-emerald-800 ring-emerald-200",
  NoShow: "bg-amber-50 text-amber-900 ring-amber-200",
  Cancelled: "bg-stone-100 text-stone-600 ring-stone-200",
};

export function StatusBadge({ status }: { status: string }) {
  return (
    <span className={`inline-flex rounded-full px-2 py-0.5 text-xs font-medium ring-1 ${statusStyles[status] ?? statusStyles.Cancelled}`}>
      {status === "NoShow" ? "No-show" : status}
    </span>
  );
}

export function DemoBanner() {
  return (
    <div className="bg-stone-900 px-4 py-2 text-center text-xs text-stone-200">
      Portfolio demo with a fictional salon. Bookings are real in the demo database, but no email or SMS leaves the server.
    </div>
  );
}
