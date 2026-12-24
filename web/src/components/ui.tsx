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
      Portfolio demo with fictional businesses. Payments run in test mode only, and no email or SMS leaves the server.
    </div>
  );
}

export const inputClass =
  "w-full rounded-lg border border-stone-300 bg-white px-3 py-2 text-sm focus:border-rose-500 focus:outline-none focus:ring-2 focus:ring-rose-200";

export function Field({
  label,
  name,
  hint,
  error,
  children,
}: {
  label: string;
  name: string;
  hint?: string;
  error?: string[];
  children: ReactNode;
}) {
  return (
    <div>
      <label htmlFor={name} className="mb-1 block text-sm font-medium">
        {label}
      </label>
      {children}
      {hint && !error && <p className="mt-1 text-xs text-stone-500">{hint}</p>}
      {error && (
        <p className="mt-1 text-xs text-red-700" role="alert">
          {error.join(" ")}
        </p>
      )}
    </div>
  );
}
