"use client";

import Link from "next/link";
import { useRouter } from "next/navigation";
import { useEffect, useState } from "react";
import { Card, ErrorNote, Field, inputClass } from "@/components/ui";
import { api, ApiError } from "@/lib/api";
import { saveSession } from "@/lib/session";
import { slugProblem, suggestSlug } from "@/lib/slug";
import type { LoginResponse, SlugCheck } from "@/lib/types";

const timeZones = ["Europe/London", "Europe/Dublin", "Europe/Berlin", "Europe/Amsterdam", "Europe/Istanbul", "America/New_York", "America/Chicago", "America/Los_Angeles", "Australia/Sydney"];
const currencies = ["GBP", "EUR", "USD", "TRY"];

export default function SignupPage() {
  const router = useRouter();
  const [form, setForm] = useState({
    businessName: "",
    slug: "",
    ownerName: "",
    email: "",
    password: "",
    timeZone: "Europe/London",
    currency: "GBP",
  });
  const [slugTouched, setSlugTouched] = useState(false);
  const [slugCheck, setSlugCheck] = useState<SlugCheck | null>(null);
  const [error, setError] = useState<ApiError | null>(null);
  const [busy, setBusy] = useState(false);

  const slug = slugTouched ? form.slug : suggestSlug(form.businessName);
  const localProblem = slug ? slugProblem(slug) : null;

  // Ask the API whether the address is free, a moment after typing stops.
  useEffect(() => {
    if (!slug || localProblem) return;
    let stale = false;
    const timer = setTimeout(() => {
      api<SlugCheck>(`/api/signup/slug?slug=${encodeURIComponent(slug)}`).then(
        (check) => !stale && setSlugCheck(check),
        () => undefined,
      );
    }, 400);
    return () => {
      stale = true;
      clearTimeout(timer);
    };
  }, [slug, localProblem]);

  const slugMessage = localProblem ?? (slugCheck?.slug === slug && !slugCheck.available ? slugCheck.reason : null);

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    setBusy(true);
    setError(null);
    try {
      const session = await api<LoginResponse>("/api/signup", { method: "POST", body: JSON.stringify({ ...form, slug }) });
      saveSession(session);
      router.replace("/admin/setup");
    } catch (err) {
      setError(err instanceof ApiError ? err : new ApiError(0, "unknown", "Something went wrong."));
    } finally {
      setBusy(false);
    }
  }

  const set = (key: keyof typeof form) => (e: React.ChangeEvent<HTMLInputElement | HTMLSelectElement>) =>
    setForm({ ...form, [key]: e.target.value });

  return (
    <main className="flex min-h-screen items-center justify-center bg-stone-50 px-4 py-10">
      <div className="w-full max-w-lg">
        <Link href="/" className="font-display mb-2 block text-center text-2xl font-semibold">
          Salon Booking <span className="text-rose-600">SaaS</span>
        </Link>
        <p className="mb-6 text-center text-sm text-stone-600">14 days free on the Studio plan. No card needed.</p>
        <Card className="p-6">
          <form onSubmit={submit} className="space-y-4" noValidate>
            <Field label="Business name" name="businessName" error={error?.fieldErrors.businessName}>
              <input id="businessName" required value={form.businessName} onChange={set("businessName")} className={inputClass} />
            </Field>

            <Field
              label="Booking page address"
              name="slug"
              hint={slug ? `Customers book at /s/${slug}` : "Lowercase letters, numbers and hyphens."}
              error={slugMessage ? [slugMessage] : error?.fieldErrors.slug}
            >
              <div className="flex items-center rounded-lg border border-stone-300 bg-white focus-within:border-rose-500 focus-within:ring-2 focus-within:ring-rose-200">
                <span className="pl-3 text-sm text-stone-500">/s/</span>
                <input
                  id="slug"
                  value={slug}
                  onChange={(e) => {
                    setSlugTouched(true);
                    setForm({ ...form, slug: e.target.value.toLowerCase() });
                  }}
                  className="w-full rounded-lg px-1 py-2 text-sm focus:outline-none"
                />
              </div>
            </Field>

            <div className="grid gap-4 sm:grid-cols-2">
              <Field label="Time zone" name="timeZone" error={error?.fieldErrors.timeZone}>
                <select id="timeZone" value={form.timeZone} onChange={set("timeZone")} className={inputClass}>
                  {timeZones.map((tz) => (
                    <option key={tz}>{tz}</option>
                  ))}
                </select>
              </Field>
              <Field label="Currency" name="currency" error={error?.fieldErrors.currency}>
                <select id="currency" value={form.currency} onChange={set("currency")} className={inputClass}>
                  {currencies.map((c) => (
                    <option key={c}>{c}</option>
                  ))}
                </select>
              </Field>
            </div>

            <Field label="Your name" name="ownerName" error={error?.fieldErrors.ownerName}>
              <input id="ownerName" required autoComplete="name" value={form.ownerName} onChange={set("ownerName")} className={inputClass} />
            </Field>
            <Field label="Email" name="email" error={error?.fieldErrors.email}>
              <input id="email" type="email" required autoComplete="email" value={form.email} onChange={set("email")} className={inputClass} />
            </Field>
            <Field label="Password" name="password" hint="At least 8 characters." error={error?.fieldErrors.password}>
              <input id="password" type="password" required autoComplete="new-password" value={form.password} onChange={set("password")} className={inputClass} />
            </Field>

            {error && Object.keys(error.fieldErrors).length === 0 && <ErrorNote message={error.message} />}

            <button
              type="submit"
              disabled={busy || !!localProblem}
              className="w-full rounded-full bg-rose-600 py-2.5 font-medium text-white hover:bg-rose-700 disabled:opacity-60"
            >
              {busy ? "Creating your business…" : "Start free trial"}
            </button>
            <p className="text-center text-xs text-stone-500">
              Already have an account?{" "}
              <Link href="/admin/login" className="text-rose-700 underline">
                Sign in
              </Link>
            </p>
          </form>
        </Card>
      </div>
    </main>
  );
}
