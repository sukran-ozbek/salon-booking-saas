"use client";

import Link from "next/link";
import { useState } from "react";
import { AdminShell, useAdmin } from "@/components/AdminShell";
import { Card, ErrorNote, Field, inputClass, Spinner } from "@/components/ui";
import { ApiError } from "@/lib/api";
import type { Business } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

export default function SetupPage() {
  return (
    <AdminShell ownerOnly>
      <Setup />
    </AdminShell>
  );
}

const timeZones = ["Europe/London", "Europe/Dublin", "Europe/Berlin", "Europe/Amsterdam", "Europe/Istanbul", "America/New_York", "America/Chicago", "America/Los_Angeles", "Australia/Sydney"];

function Setup() {
  const { call, session } = useAdmin();
  const { data, error, loading, reload, setData } = useLoad(() => call<Business>("/api/admin/business"), "business");

  if (loading && !data) return <Spinner />;
  if (error && !data) return <ErrorNote message={error.message} onRetry={reload} />;
  if (!data) return null;

  const steps = [
    { done: data.setup.hasServices, label: "Add the services you offer", href: "/admin/services" },
    { done: data.setup.hasStaff, label: "Add your staff", href: "/admin/staff" },
    { done: data.setup.hasWorkingHours, label: "Set each person's weekly hours", href: "/admin/staff" },
    { done: data.setup.staffOfferServices, label: "Choose which services each person does", href: "/admin/staff" },
  ];

  return (
    <div className="grid gap-6 lg:grid-cols-[1fr_1.4fr]">
      <div className="space-y-4">
        <h1 className="font-display text-2xl font-semibold">Set up {data.name}</h1>
        <Card className="p-5">
          <h2 className="font-semibold">{data.setup.done ? "Your booking page is ready" : "Get your booking page ready"}</h2>
          <ol className="mt-3 space-y-2 text-sm">
            {steps.map((s) => (
              <li key={s.label} className="flex items-center gap-3">
                <span
                  className={`flex size-6 shrink-0 items-center justify-center rounded-full text-xs ${s.done ? "bg-emerald-100 text-emerald-800" : "bg-stone-100 text-stone-500"}`}
                  aria-label={s.done ? "Done" : "To do"}
                >
                  {s.done ? "✓" : "·"}
                </span>
                {s.done ? <span className="text-stone-500">{s.label}</span> : <Link href={s.href} className="text-rose-700 hover:underline">{s.label}</Link>}
              </li>
            ))}
          </ol>
          <p className="mt-4 text-sm text-stone-600">
            Customers book at{" "}
            <Link href={`/s/${session.business.slug}`} className="font-medium text-rose-700 underline">
              /s/{session.business.slug}
            </Link>
          </p>
        </Card>
      </div>
      <BusinessForm business={data} onSaved={setData} />
    </div>
  );
}

function BusinessForm({ business, onSaved }: { business: Business; onSaved: (b: Business) => void }) {
  const { call } = useAdmin();
  const [form, setForm] = useState({
    name: business.name,
    tagline: business.tagline ?? "",
    address: business.address ?? "",
    phone: business.phone ?? "",
    currency: business.currency,
    timeZone: business.timeZone,
    slotStepMinutes: business.slotStepMinutes,
    minNoticeMinutes: business.minNoticeMinutes,
    maxDaysAhead: business.maxDaysAhead,
    reminderHoursBefore: business.reminderHoursBefore,
    freeCancellationHours: business.freeCancellationHours,
  });
  const [busy, setBusy] = useState(false);
  const [error, setError] = useState<ApiError | null>(null);
  const [saved, setSaved] = useState(false);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    setSaved(false);
    try {
      onSaved(await call<Business>("/api/admin/business", { method: "PUT", body: JSON.stringify(form) }));
      setSaved(true);
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, "unknown", "Something went wrong."));
    } finally {
      setBusy(false);
    }
  }

  const text = (key: "name" | "tagline" | "address" | "phone") => ({
    id: key,
    value: form[key],
    onChange: (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [key]: e.target.value }),
    className: inputClass,
  });
  const num = (key: "slotStepMinutes" | "minNoticeMinutes" | "maxDaysAhead" | "reminderHoursBefore" | "freeCancellationHours") => ({
    id: key,
    type: "number",
    value: form[key],
    onChange: (e: React.ChangeEvent<HTMLInputElement>) => setForm({ ...form, [key]: Number(e.target.value) }),
    className: inputClass,
  });
  const fe = error?.fieldErrors ?? {};

  return (
    <Card className="p-5">
      <form onSubmit={submit} className="space-y-4">
        <h2 className="font-semibold">Business details and booking rules</h2>
        <Field label="Business name" name="name" error={fe.name}>
          <input required {...text("name")} />
        </Field>
        <Field label="Tagline" name="tagline" hint="Shown at the top of your booking page." error={fe.tagline}>
          <input {...text("tagline")} />
        </Field>
        <div className="grid gap-4 sm:grid-cols-2">
          <Field label="Address" name="address" error={fe.address}>
            <input {...text("address")} />
          </Field>
          <Field label="Phone" name="phone" hint="Customers are asked to call this when online booking can't help." error={fe.phone}>
            <input {...text("phone")} />
          </Field>
          <Field label="Time zone" name="timeZone" error={fe.timeZone}>
            <select id="timeZone" value={form.timeZone} onChange={(e) => setForm({ ...form, timeZone: e.target.value })} className={inputClass}>
              {[...new Set([form.timeZone, ...timeZones])].map((tz) => (
                <option key={tz}>{tz}</option>
              ))}
            </select>
          </Field>
          <Field label="Currency" name="currency" error={fe.currency}>
            <select id="currency" value={form.currency} onChange={(e) => setForm({ ...form, currency: e.target.value })} className={inputClass}>
              {["GBP", "EUR", "USD", "TRY"].map((c) => (
                <option key={c}>{c}</option>
              ))}
            </select>
          </Field>
          <Field label="Start times every (minutes)" name="slotStepMinutes" error={fe.slotStepMinutes}>
            <input min={5} max={60} step={5} {...num("slotStepMinutes")} />
          </Field>
          <Field label="Minimum notice (minutes)" name="minNoticeMinutes" error={fe.minNoticeMinutes}>
            <input min={0} {...num("minNoticeMinutes")} />
          </Field>
          <Field label="Book up to (days ahead)" name="maxDaysAhead" error={fe.maxDaysAhead}>
            <input min={1} max={180} {...num("maxDaysAhead")} />
          </Field>
          <Field label="Reminder (hours before)" name="reminderHoursBefore" error={fe.reminderHoursBefore}>
            <input min={1} max={72} {...num("reminderHoursBefore")} />
          </Field>
          <Field label="Free cancellation until (hours before)" name="freeCancellationHours" error={fe.freeCancellationHours}>
            <input min={0} max={72} {...num("freeCancellationHours")} />
          </Field>
        </div>
        {error && Object.keys(fe).length === 0 && <ErrorNote message={error.message} />}
        <div className="flex items-center gap-3">
          <button type="submit" disabled={busy} className="rounded-full bg-rose-600 px-5 py-2 text-sm font-medium text-white hover:bg-rose-700 disabled:opacity-60">
            {busy ? "Saving…" : "Save"}
          </button>
          {saved && <span role="status" className="text-sm text-emerald-700">Saved</span>}
        </div>
      </form>
    </Card>
  );
}
