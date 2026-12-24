"use client";

import { useState } from "react";
import { api } from "@/lib/api";
import { addDays, todayInZone } from "@/lib/dates";
import { formatLongDate, formatPercent, formatPrice } from "@/lib/format";
import { barWidths, presets } from "@/lib/report";
import type { NoShowReport, ReportRow, SalonInfo } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";
import { useAdmin } from "./AdminShell";
import { Card, ErrorNote, Spinner } from "./ui";

export function ReportView() {
  const { call } = useAdmin();
  const salon = useLoad(() => api<SalonInfo>("/api/salon"), "salon");
  const [days, setDays] = useState<number>(90);
  const today = salon.data ? todayInZone(salon.data.timeZone) : null;
  const from = today ? addDays(today, -(days - 1)) : null;

  const report = useLoad(() => call<NoShowReport>(`/api/admin/reports/no-shows?from=${from}&to=${today}`), from && today ? `${from}|${today}` : null);
  const r = report.data;

  return (
    <div className="space-y-6">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-semibold">No-show report</h1>
          {r && <p className="text-sm text-stone-500">{formatLongDate(r.from)} to {formatLongDate(r.to)}</p>}
        </div>
        <div className="flex gap-1 rounded-lg bg-stone-200/60 p-1 text-sm" role="group" aria-label="Period">
          {presets.map((p) => (
            <button key={p.days} onClick={() => setDays(p.days)} aria-pressed={days === p.days}
              className={`rounded-md px-3 py-1 ${days === p.days ? "bg-white font-medium shadow-sm" : "text-stone-600"}`}>
              {p.label}
            </button>
          ))}
        </div>
      </div>

      {(salon.error || report.error) && <ErrorNote message={(salon.error ?? report.error)!.message} onRetry={report.reload} />}
      {report.loading && <Spinner label="Building report" />}

      {r && !report.loading && (
        <>
          <div className="grid gap-3 sm:grid-cols-4">
            <Kpi label="No-show rate" value={formatPercent(r.overall.noShowRate)} tone="amber" />
            <Kpi label="No-shows" value={String(r.overall.noShows)} sub={`of ${r.overall.completed + r.overall.noShows} appointments`} />
            <Kpi label="Late cancellations" value={String(r.overall.lateCancellations)} sub={`of ${r.overall.cancelled} cancellations`} />
            <Kpi label="Lost revenue" value={formatPrice(r.overall.lostRevenue, r.currency)} sub="No-shows and late cancellations" tone="rose" />
          </div>

          {r.openPastBookings > 0 && (
            <p className="rounded-xl bg-sky-50 px-4 py-3 text-sm text-sky-900">
              {r.openPastBookings} past appointment{r.openPastBookings === 1 ? " is" : "s are"} still marked as confirmed. Mark them
              in the calendar so the rate is accurate.
            </p>
          )}

          <div className="grid gap-4 lg:grid-cols-3">
            <Breakdown title="By staff member" rows={r.byStaff} currency={r.currency} />
            <Breakdown title="By service" rows={r.byService} currency={r.currency} />
            <Breakdown title="By weekday" rows={r.byWeekday} currency={r.currency} />
          </div>

          <p className="text-xs text-stone-500">
            No-show rate is no-shows divided by appointments that were either completed or missed. Cancellations are counted separately; a
            cancellation is late when it comes within the free cancellation window.
          </p>
        </>
      )}
    </div>
  );
}

function Kpi({ label, value, sub, tone }: { label: string; value: string; sub?: string; tone?: "amber" | "rose" }) {
  const color = tone === "amber" ? "text-amber-700" : tone === "rose" ? "text-rose-700" : "text-stone-900";
  return (
    <Card className="p-4">
      <p className="text-sm text-stone-500">{label}</p>
      <p className={`mt-1 text-2xl font-semibold ${color}`}>{value}</p>
      {sub && <p className="text-xs text-stone-500">{sub}</p>}
    </Card>
  );
}

function Breakdown({ title, rows, currency }: { title: string; rows: ReportRow[]; currency: string }) {
  const widths = barWidths(rows);
  return (
    <Card className="p-4">
      <h2 className="mb-3 font-semibold">{title}</h2>
      {rows.length === 0 && <p className="text-sm text-stone-500">No appointments in this period.</p>}
      <ul className="space-y-3">
        {rows.map((row, i) => (
          <li key={row.key}>
            <div className="flex justify-between text-sm">
              <span>{row.label}</span>
              <span className="font-medium">{formatPercent(row.noShowRate)}</span>
            </div>
            <div className="mt-1 h-2 rounded-full bg-stone-100" aria-hidden>
              <div className="h-2 rounded-full bg-amber-500" style={{ width: `${widths[i]}%` }} />
            </div>
            <p className="mt-0.5 text-xs text-stone-500">
              {row.noShows} no-show{row.noShows === 1 ? "" : "s"} · {formatPrice(row.lostRevenue, currency)} lost
            </p>
          </li>
        ))}
      </ul>
    </Card>
  );
}
