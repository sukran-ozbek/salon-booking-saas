"use client";

import { useState } from "react";
import { AdminShell, useAdmin } from "@/components/AdminShell";
import { Card, ErrorNote, Field, inputClass, Spinner } from "@/components/ui";
import { ApiError } from "@/lib/api";
import { formatDuration, formatPrice } from "@/lib/format";
import type { AdminService, Business } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

export default function ServicesPage() {
  return (
    <AdminShell ownerOnly>
      <Services />
    </AdminShell>
  );
}

type Draft = Omit<AdminService, "id">;

const empty: Draft = { name: "", category: "", description: "", durationMinutes: 30, bufferMinutes: 10, price: 0, isActive: true, sortOrder: 0 };

function Services() {
  const { call } = useAdmin();
  const { data, error, loading, reload } = useLoad(
    () => Promise.all([call<AdminService[]>("/api/admin/services"), call<Business>("/api/admin/business")]),
    "services",
  );
  const [editing, setEditing] = useState<{ id: string | null; draft: Draft } | null>(null);

  if (loading && !data) return <Spinner />;
  if (error && !data) return <ErrorNote message={error.message} onRetry={reload} />;
  const [services, business] = data ?? [[], null];

  return (
    <div className="space-y-4">
      <div className="flex flex-wrap items-end justify-between gap-3">
        <div>
          <h1 className="font-display text-2xl font-semibold">Services</h1>
          <p className="text-sm text-stone-500">What customers can book. Hidden services stay on past bookings but can&apos;t be booked.</p>
        </div>
        <button
          onClick={() => setEditing({ id: null, draft: { ...empty, sortOrder: services.length + 1 } })}
          className="rounded-full bg-rose-600 px-4 py-2 text-sm font-medium text-white hover:bg-rose-700"
        >
          Add a service
        </button>
      </div>

      {editing && (
        <ServiceForm
          id={editing.id}
          initial={editing.draft}
          currency={business?.currency ?? "GBP"}
          onDone={() => {
            setEditing(null);
            reload();
          }}
          onCancel={() => setEditing(null)}
        />
      )}

      {services.length === 0 && !editing && (
        <Card className="p-6 text-sm text-stone-500">No services yet. Add your first one to open your booking page.</Card>
      )}

      <ul className="divide-y divide-stone-200 rounded-2xl border border-stone-200 bg-white">
        {services.map((s) => (
          <li key={s.id} className="flex flex-wrap items-center justify-between gap-3 px-4 py-3">
            <div>
              <p className="font-medium">
                {s.name} {!s.isActive && <span className="ml-2 rounded bg-stone-100 px-1.5 py-0.5 text-xs text-stone-500">Hidden</span>}
              </p>
              <p className="text-sm text-stone-500">
                {s.category} · {formatDuration(s.durationMinutes)}
                {s.bufferMinutes ? ` + ${s.bufferMinutes} min clean-up` : ""} · {formatPrice(s.price, business?.currency ?? "GBP")}
              </p>
            </div>
            <button
              onClick={() => setEditing({ id: s.id, draft: { ...s, description: s.description ?? "" } })}
              className="rounded-lg border border-stone-300 px-3 py-1.5 text-sm hover:bg-stone-100"
            >
              Edit
            </button>
          </li>
        ))}
      </ul>
    </div>
  );
}

function ServiceForm({
  id,
  initial,
  currency,
  onDone,
  onCancel,
}: {
  id: string | null;
  initial: Draft;
  currency: string;
  onDone: () => void;
  onCancel: () => void;
}) {
  const { call } = useAdmin();
  const [form, setForm] = useState(initial);
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | null>(null);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      await call(id ? `/api/admin/services/${id}` : "/api/admin/services", {
        method: id ? "PUT" : "POST",
        body: JSON.stringify({ ...form, description: form.description || null }),
      });
      onDone();
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, "unknown", "Something went wrong."));
    } finally {
      setBusy(false);
    }
  }

  const fe = error?.fieldErrors ?? {};
  const num = (key: "durationMinutes" | "bufferMinutes" | "price") => ({
    id: key,
    type: "number",
    value: form[key],
    onChange: (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [key]: Number(e.target.value) }),
    className: inputClass,
  });

  return (
    <Card className="p-5">
      <form onSubmit={submit} className="space-y-4">
        <h2 className="font-semibold">{id ? `Edit ${initial.name}` : "New service"}</h2>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Name" name="name" error={fe.name}>
            <input id="name" required value={form.name} onChange={(e) => setForm({ ...form, name: e.target.value })} className={inputClass} />
          </Field>
          <Field label="Category" name="category" hint="Groups services on the booking page, e.g. Hair or Nails." error={fe.category}>
            <input id="category" required value={form.category} onChange={(e) => setForm({ ...form, category: e.target.value })} className={inputClass} />
          </Field>
          <Field label="Duration (minutes)" name="durationMinutes" error={fe.durationMinutes}>
            <input min={5} step={5} {...num("durationMinutes")} />
          </Field>
          <Field label="Clean-up after (minutes)" name="bufferMinutes" hint="The chair stays blocked, but customers don't see it." error={fe.bufferMinutes}>
            <input min={0} step={5} {...num("bufferMinutes")} />
          </Field>
          <Field label={`Price (${currency})`} name="price" error={fe.price}>
            <input min={0} step="0.01" {...num("price")} />
          </Field>
          <label className="flex items-center gap-2 self-end pb-2 text-sm">
            <input type="checkbox" checked={form.isActive} onChange={(e) => setForm({ ...form, isActive: e.target.checked })} className="accent-rose-600" />
            Bookable online
          </label>
        </div>
        <Field label="Description (optional)" name="description" error={fe.description}>
          <textarea id="description" rows={2} maxLength={500} value={form.description ?? ""} onChange={(e) => setForm({ ...form, description: e.target.value })} className={inputClass} />
        </Field>
        {error && Object.keys(fe).length === 0 && <ErrorNote message={error.message} />}
        <div className="flex gap-3">
          <button type="submit" disabled={busy} className="rounded-full bg-rose-600 px-5 py-2 text-sm font-medium text-white hover:bg-rose-700 disabled:opacity-60">
            {busy ? "Saving…" : "Save service"}
          </button>
          <button type="button" onClick={onCancel} className="rounded-full px-4 py-2 text-sm text-stone-600 hover:bg-stone-100">
            Cancel
          </button>
        </div>
      </form>
    </Card>
  );
}
