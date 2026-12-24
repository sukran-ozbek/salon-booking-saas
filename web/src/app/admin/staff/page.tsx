"use client";

import Link from "next/link";
import { useState } from "react";
import { AdminShell, useAdmin } from "@/components/AdminShell";
import { Card, ErrorNote, Field, inputClass, Spinner } from "@/components/ui";
import { ApiError } from "@/lib/api";
import { usageLine } from "@/lib/billing";
import { fromRows, hoursProblem, summariseHours, toRows, type DayRow } from "@/lib/hours";
import type { AdminService, AdminStaff, BillingOverview } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

export default function StaffPage() {
  return (
    <AdminShell ownerOnly>
      <StaffList />
    </AdminShell>
  );
}

type Draft = Omit<AdminStaff, "id">;

const palette = ["#db2777", "#2563eb", "#059669", "#ea580c", "#7c3aed", "#0f766e", "#b45309"];

function StaffList() {
  const { call, refreshBilling } = useAdmin();
  const { data, error, loading, reload } = useLoad(
    () =>
      Promise.all([
        call<AdminStaff[]>("/api/admin/staff"),
        call<AdminService[]>("/api/admin/services"),
        call<BillingOverview>("/api/admin/billing"),
      ]),
    "staff",
  );
  const [editing, setEditing] = useState<{ id: string | null; draft: Draft } | null>(null);

  if (loading && !data) return <Spinner />;
  if (error && !data) return <ErrorNote message={error.message} onRetry={reload} />;
  const [staff, services, billing] = data ?? [[], [], null];
  const atLimit = billing ? billing.usage.activeStaff >= billing.usage.maxStaff : false;
  const serviceName = (id: string) => services.find((s) => s.id === id)?.name ?? "";

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-semibold">Staff</h1>
          {billing && (
            <p className="text-sm text-stone-500">
              {usageLine(billing.usage.activeStaff, billing.usage.maxStaff, "staff calendars")} on the {billing.plan.name} plan.
              {atLimit && (
                <>
                  {" "}
                  <Link href="/admin/billing" className="text-rose-700 underline">
                    Upgrade
                  </Link>{" "}
                  to add more.
                </>
              )}
            </p>
          )}
        </div>
        <button
          onClick={() =>
            setEditing({
              id: null,
              draft: { name: "", title: "", color: palette[staff.length % palette.length], isActive: !atLimit, sortOrder: staff.length + 1, serviceIds: [], workingHours: [] },
            })
          }
          className="rounded-full bg-rose-600 px-4 py-2 text-sm font-medium text-white hover:bg-rose-700"
        >
          Add staff
        </button>
      </div>

      {editing && (
        <StaffForm
          id={editing.id}
          initial={editing.draft}
          services={services}
          onDone={() => {
            setEditing(null);
            reload();
            refreshBilling();
          }}
          onCancel={() => setEditing(null)}
        />
      )}

      {staff.length === 0 && !editing && <Card className="p-6 text-sm text-stone-500">No staff yet. Add yourself first if you work alone.</Card>}

      <ul className="grid gap-3 md:grid-cols-2">
        {staff.map((s) => (
          <li key={s.id}>
            <Card className="flex items-start justify-between gap-3 p-4">
              <div>
                <p className="flex items-center gap-2 font-medium">
                  <span className="size-3 rounded-full" style={{ backgroundColor: s.color }} aria-hidden />
                  {s.name}
                  {!s.isActive && <span className="rounded bg-stone-100 px-1.5 py-0.5 text-xs text-stone-500">Inactive</span>}
                </p>
                <p className="text-sm text-stone-500">{s.title}</p>
                <p className="mt-2 text-sm">{summariseHours(s.workingHours)}</p>
                <p className="text-sm text-stone-500">{s.serviceIds.length ? s.serviceIds.map(serviceName).join(", ") : "No services yet"}</p>
              </div>
              <button
                onClick={() => setEditing({ id: s.id, draft: s })}
                className="rounded-lg border border-stone-300 px-3 py-1.5 text-sm hover:bg-stone-100"
              >
                Edit
              </button>
            </Card>
          </li>
        ))}
      </ul>
    </div>
  );
}

function StaffForm({
  id,
  initial,
  services,
  onDone,
  onCancel,
}: {
  id: string | null;
  initial: Draft;
  services: AdminService[];
  onDone: () => void;
  onCancel: () => void;
}) {
  const { call } = useAdmin();
  const [form, setForm] = useState(initial);
  const [rows, setRows] = useState<DayRow[]>(() => toRows(initial.workingHours));
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | null>(null);
  const problem = hoursProblem(rows);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    if (problem) return;
    setBusy(true);
    setError(null);
    try {
      await call(id ? `/api/admin/staff/${id}` : "/api/admin/staff", {
        method: id ? "PUT" : "POST",
        body: JSON.stringify({ ...form, workingHours: fromRows(rows) }),
      });
      onDone();
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, "unknown", "Something went wrong."));
    } finally {
      setBusy(false);
    }
  }

  function updateRow(index: number, change: (row: DayRow) => DayRow) {
    setRows(rows.map((r, i) => (i === index ? change(r) : r)));
  }

  const fe = error?.fieldErrors ?? {};

  return (
    <Card className="p-5">
      <form onSubmit={submit} className="space-y-5">
        <h2 className="font-semibold">{id ? `Edit ${initial.name}` : "New staff member"}</h2>
        <div className="grid gap-4 sm:grid-cols-3">
          <Field label="Name" name="name" error={fe.name}>
            <input id="name" required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} className={inputClass} />
          </Field>
          <Field label="Title" name="title" hint="Shown to customers, e.g. Senior stylist." error={fe.title}>
            <input id="title" required value={form.title} onChange={(e) => setForm({ ...form, title: e.target.value })} className={inputClass} />
          </Field>
          <Field label="Calendar colour" name="color" error={fe.color}>
            <input id="color" type="color" value={form.color} onChange={(e) => setForm({ ...form, color: e.target.value })} className="h-10 w-full rounded-lg border border-stone-300" />
          </Field>
        </div>

        <fieldset>
          <legend className="mb-2 text-sm font-medium">Services</legend>
          {services.length === 0 && (
            <p className="text-sm text-stone-500">
              <Link href="/admin/services" className="text-rose-700 underline">
                Add services
              </Link>{" "}
              first, then choose them here.
            </p>
          )}
          <div className="flex flex-wrap gap-2">
            {services.map((s) => {
              const on = form.serviceIds.includes(s.id);
              return (
                <label key={s.id} className={`flex cursor-pointer items-center gap-2 rounded-full border px-3 py-1 text-sm ${on ? "border-rose-300 bg-rose-50" : "border-stone-300"}`}>
                  <input
                    type="checkbox"
                    checked={on}
                    onChange={() => setForm({ ...form, serviceIds: on ? form.serviceIds.filter((x) => x !== s.id) : [...form.serviceIds, s.id] })}
                    className="accent-rose-600"
                  />
                  {s.name}
                </label>
              );
            })}
          </div>
        </fieldset>

        <fieldset>
          <legend className="mb-2 text-sm font-medium">Weekly hours</legend>
          <div className="space-y-2">
            {rows.map((row, i) => (
              <div key={row.day} className="flex flex-wrap items-center gap-3 text-sm">
                <label className="flex w-32 items-center gap-2">
                  <input type="checkbox" checked={row.open} onChange={(e) => updateRow(i, (r) => ({ ...r, open: e.target.checked }))} className="accent-rose-600" />
                  {row.day}
                </label>
                {row.open ? (
                  <>
                    {row.blocks.map((b, bi) => (
                      <span key={bi} className="flex items-center gap-1">
                        <input
                          type="time"
                          aria-label={`${row.day} block ${bi + 1} start`}
                          value={b.start}
                          onChange={(e) => updateRow(i, (r) => ({ ...r, blocks: r.blocks.map((x, xi) => (xi === bi ? { ...x, start: e.target.value } : x)) }))}
                          className="rounded border border-stone-300 px-2 py-1"
                        />
                        –
                        <input
                          type="time"
                          aria-label={`${row.day} block ${bi + 1} end`}
                          value={b.end}
                          onChange={(e) => updateRow(i, (r) => ({ ...r, blocks: r.blocks.map((x, xi) => (xi === bi ? { ...x, end: e.target.value } : x)) }))}
                          className="rounded border border-stone-300 px-2 py-1"
                        />
                      </span>
                    ))}
                    {row.blocks.length === 1 ? (
                      <button
                        type="button"
                        onClick={() =>
                          updateRow(i, (r) => ({
                            ...r,
                            blocks: [
                              { start: r.blocks[0].start, end: "13:00" },
                              { start: "14:00", end: r.blocks[0].end },
                            ],
                          }))
                        }
                        className="text-xs text-rose-700 hover:underline"
                      >
                        Add lunch break
                      </button>
                    ) : (
                      <button
                        type="button"
                        onClick={() => updateRow(i, (r) => ({ ...r, blocks: [{ start: r.blocks[0].start, end: r.blocks[r.blocks.length - 1].end }] }))}
                        className="text-xs text-stone-500 hover:underline"
                      >
                        Remove break
                      </button>
                    )}
                  </>
                ) : (
                  <span className="text-stone-400">Not working</span>
                )}
              </div>
            ))}
          </div>
          {problem && (
            <p role="alert" className="mt-2 text-sm text-red-700">
              {problem}
            </p>
          )}
        </fieldset>

        <label className="flex items-center gap-2 text-sm">
          <input type="checkbox" checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} className="accent-rose-600" />
          Active (takes bookings and counts towards the plan&apos;s staff limit)
        </label>

        {error && Object.keys(fe).length === 0 && <ErrorNote message={error.message} />}
        <div className="flex gap-3">
          <button type="submit" disabled={busy || !!problem} className="rounded-full bg-rose-600 px-5 py-2 text-sm font-medium text-white hover:bg-rose-700 disabled:opacity-60">
            {busy ? "Saving…" : "Save"}
          </button>
          <button type="button" onClick={onCancel} className="rounded-full px-4 py-2 text-sm text-stone-600 hover:bg-stone-100">
            Cancel
          </button>
        </div>
      </form>
    </Card>
  );
}
