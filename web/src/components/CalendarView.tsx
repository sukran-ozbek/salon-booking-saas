"use client";

import { useState } from "react";
import { api, ApiError } from "@/lib/api";
import { closedPeriods, hourMarks, position, PX_PER_MINUTE, visibleRange } from "@/lib/calendar";
import { addDays, todayInZone } from "@/lib/dates";
import { formatLongDate, formatPrice } from "@/lib/format";
import type { Booking, BookingStatus, CalendarBooking, CalendarResponse, SalonInfo } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";
import { useAdmin } from "./AdminShell";
import { Card, ErrorNote, Spinner, StatusBadge } from "./ui";

export function CalendarView() {
  const { call } = useAdmin();
  const salon = useLoad(() => api<SalonInfo>("/api/salon"), "salon");
  const today = salon.data ? todayInZone(salon.data.timeZone) : null;
  const [picked, setPicked] = useState<string | null>(null);
  const date = picked ?? today;

  const calendar = useLoad(() => call<CalendarResponse>(`/api/admin/calendar?date=${date}`), date);
  const [selected, setSelected] = useState<{ booking: CalendarBooking; staffName: string } | null>(null);

  if (salon.error) return <ErrorNote message={salon.error.message} onRetry={salon.reload} />;
  if (!date) return <Spinner />;

  const columns = calendar.data?.columns ?? [];
  const range = visibleRange(columns);
  const height = (range.end - range.start) * PX_PER_MINUTE;
  const counts = columns.flatMap((c) => c.bookings).filter((b) => b.status !== "Cancelled").length;

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-center justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-semibold">{formatLongDate(date)}</h1>
          <p className="text-sm text-stone-500">
            {calendar.loading ? "Loading…" : `${counts} appointment${counts === 1 ? "" : "s"}`}
          </p>
        </div>
        <div className="flex items-center gap-2">
          <button onClick={() => { setPicked(addDays(date, -1)); setSelected(null); }} className="rounded-lg border border-stone-300 bg-white px-3 py-1.5 text-sm hover:bg-stone-100" aria-label="Previous day">←</button>
          <button onClick={() => { setPicked(today); setSelected(null); }} className="rounded-lg border border-stone-300 bg-white px-3 py-1.5 text-sm hover:bg-stone-100">Today</button>
          <button onClick={() => { setPicked(addDays(date, 1)); setSelected(null); }} className="rounded-lg border border-stone-300 bg-white px-3 py-1.5 text-sm hover:bg-stone-100" aria-label="Next day">→</button>
          <input type="date" value={date} onChange={(e) => e.target.value && setPicked(e.target.value)} className="rounded-lg border border-stone-300 bg-white px-2 py-1.5 text-sm" aria-label="Go to date" />
        </div>
      </div>

      {calendar.error && <ErrorNote message={calendar.error.message} onRetry={calendar.reload} />}

      <div className="grid gap-4 lg:grid-cols-[1fr_20rem]">
        <Card className="overflow-x-auto">
          <div className="flex min-w-[36rem]">
            {/* Hour labels */}
            <div className="w-14 shrink-0 border-r border-stone-200">
              <div className="h-14 border-b border-stone-200" />
              <div className="relative" style={{ height }}>
                {hourMarks(range).map((m) => (
                  <span key={m.minute} className="absolute right-2 -translate-y-1/2 text-xs text-stone-400" style={{ top: (m.minute - range.start) * PX_PER_MINUTE }}>
                    {m.label}
                  </span>
                ))}
              </div>
            </div>

            {columns.map((col) => (
              <div key={col.staffId} className="min-w-40 flex-1 border-r border-stone-200 last:border-r-0">
                <div className="flex h-14 items-center gap-2 border-b border-stone-200 px-3">
                  <span className="size-2.5 rounded-full" style={{ background: col.color }} aria-hidden />
                  <div className="leading-tight">
                    <p className="text-sm font-medium">{col.staffName}</p>
                    <p className="text-xs text-stone-500">
                      {col.workingHours.length ? col.workingHours.map((w) => `${w.start}–${w.end}`).join(", ") : "Day off"}
                    </p>
                  </div>
                </div>
                <div className="relative" style={{ height }}>
                  {hourMarks(range).map((m) => (
                    <div key={m.minute} className="absolute inset-x-0 border-t border-stone-100" style={{ top: (m.minute - range.start) * PX_PER_MINUTE }} />
                  ))}
                  {closedPeriods(col.workingHours, range).map((p) => (
                    <div key={p.start} className="absolute inset-x-0 bg-[repeating-linear-gradient(45deg,#f5f5f4,#f5f5f4_6px,#fafaf9_6px,#fafaf9_12px)]"
                      style={{ top: (p.start - range.start) * PX_PER_MINUTE, height: (p.end - p.start) * PX_PER_MINUTE }} aria-hidden />
                  ))}
                  {col.timeOff.map((t) => {
                    const pos = position(t.startMinute, t.durationMinutes, range.start);
                    return (
                      <div key={t.id} className="absolute inset-x-1 rounded-md bg-stone-200/80 px-2 py-1 text-xs text-stone-700" style={pos}>
                        Time off{t.reason ? `: ${t.reason}` : ""}
                      </div>
                    );
                  })}
                  {col.bookings.map((b) => {
                    const pos = position(b.startMinute, b.durationMinutes, range.start);
                    const muted = b.status === "Cancelled";
                    return (
                      <button key={b.id} onClick={() => setSelected({ booking: b, staffName: col.staffName })}
                        className={`absolute inset-x-1 overflow-hidden rounded-md border-l-4 px-2 py-1 text-left text-xs shadow-sm focus:outline-none focus-visible:ring-2 focus-visible:ring-rose-500 ${muted ? "bg-stone-100 text-stone-400 line-through" : "bg-white hover:brightness-95"} ${selected?.booking.id === b.id ? "ring-2 ring-rose-400" : ""}`}
                        style={{ ...pos, borderLeftColor: col.color, background: muted ? undefined : `${col.color}14` }}>
                        <span className="block font-medium">{b.localStart} {b.customerName}</span>
                        <span className="block truncate">{b.serviceName}</span>
                        {b.status === "NoShow" && <span className="font-semibold text-amber-700">No-show</span>}
                      </button>
                    );
                  })}
                </div>
              </div>
            ))}
            {!calendar.loading && columns.length === 0 && <p className="p-6 text-sm text-stone-500">No staff to show.</p>}
          </div>
        </Card>

        <BookingPanel
          key={selected?.booking.id ?? "none"}
          selected={selected}
          currency={calendar.data?.currency ?? "GBP"}
          onChanged={() => { setSelected(null); calendar.reload(); }}
        />
      </div>
    </div>
  );
}

function BookingPanel({ selected, currency, onChanged }: {
  selected: { booking: CalendarBooking; staffName: string } | null;
  currency: string;
  onChanged: () => void;
}) {
  const { call } = useAdmin();
  const [busy, setBusy] = useState<BookingStatus | null>(null);
  const [error, setError] = useState<string | null>(null);

  if (!selected) {
    return (
      <Card className="h-fit p-5 text-sm text-stone-500">
        Select an appointment to see the customer&apos;s details and mark it as completed or a no-show.
      </Card>
    );
  }

  const { booking: b, staffName } = selected;
  const started = new Date(b.startUtc) <= new Date();

  async function setStatus(status: BookingStatus) {
    setBusy(status);
    setError(null);
    try {
      await call<Booking>(`/api/admin/bookings/${b.id}/status`, { method: "PATCH", body: JSON.stringify({ status }) });
      onChanged();
    } catch (e) {
      setError(e instanceof ApiError ? e.message : "Something went wrong.");
    } finally {
      setBusy(null);
    }
  }

  return (
    <Card className="h-fit p-5">
      <div className="flex items-start justify-between gap-2">
        <div>
          <p className="font-semibold">{b.customerName}</p>
          <p className="text-sm text-stone-600">{b.serviceName}</p>
        </div>
        <StatusBadge status={b.status} />
      </div>
      <dl className="mt-4 grid grid-cols-[auto_1fr] gap-x-4 gap-y-1.5 text-sm">
        <dt className="text-stone-500">Time</dt><dd>{b.localStart}–{b.localEnd}</dd>
        <dt className="text-stone-500">With</dt><dd>{staffName}</dd>
        <dt className="text-stone-500">Price</dt><dd>{formatPrice(b.price, currency)}</dd>
        <dt className="text-stone-500">Email</dt><dd className="break-all">{b.customerEmail}</dd>
        {b.customerPhone && (<><dt className="text-stone-500">Phone</dt><dd>{b.customerPhone}</dd></>)}
        {b.notes && (<><dt className="text-stone-500">Notes</dt><dd>{b.notes}</dd></>)}
      </dl>

      {b.status !== "Cancelled" && (
        <div className="mt-5 space-y-2">
          {started ? (
            <div className="grid grid-cols-2 gap-2">
              <button disabled={!!busy || b.status === "Completed"} onClick={() => setStatus("Completed")}
                className="rounded-lg bg-emerald-600 px-3 py-2 text-sm font-medium text-white hover:bg-emerald-700 disabled:opacity-50">
                {busy === "Completed" ? "Saving…" : "Completed"}
              </button>
              <button disabled={!!busy || b.status === "NoShow"} onClick={() => setStatus("NoShow")}
                className="rounded-lg bg-amber-500 px-3 py-2 text-sm font-medium text-white hover:bg-amber-600 disabled:opacity-50">
                {busy === "NoShow" ? "Saving…" : "No-show"}
              </button>
            </div>
          ) : (
            <p className="text-xs text-stone-500">You can mark it as completed or a no-show once it has started.</p>
          )}
          <button disabled={!!busy} onClick={() => setStatus("Cancelled")}
            className="w-full rounded-lg border border-stone-300 px-3 py-2 text-sm text-stone-700 hover:bg-stone-100 disabled:opacity-50">
            {busy === "Cancelled" ? "Cancelling…" : "Cancel appointment"}
          </button>
        </div>
      )}
      {error && <div className="mt-3"><ErrorNote message={error} /></div>}
    </Card>
  );
}
