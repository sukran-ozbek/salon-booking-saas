"use client";

import Link from "next/link";
import { DemoBanner, ErrorNote, Spinner } from "@/components/ui";
import { api } from "@/lib/api";
import { planPrice } from "@/lib/billing";
import type { Plan } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

const steps = [
  { title: "Sign up in a minute", text: "Name your business and pick an address for your booking page. No card for the 14-day trial." },
  { title: "Add services and staff", text: "Prices, durations, clean-up time, who does what and when each person works." },
  { title: "Share your booking link", text: "Customers book a real free time, get a confirmation and a reminder, and can cancel online." },
];

const features = [
  "Only real free times are offered, and the database refuses double bookings",
  "Day calendar with a column per staff member",
  "Email (and on Pro, SMS) confirmations and reminders",
  "No-show report: rate and lost revenue by staff, service and weekday",
  "Owner and staff roles; staff see only their own calendar",
  "Each business sees only its own data",
];

export default function LandingPage() {
  const { data: plans, error, loading, reload } = useLoad(() => api<Plan[]>("/api/plans"), "plans");

  return (
    <>
      <DemoBanner />
      <header className="border-b border-stone-200 bg-white/80 backdrop-blur">
        <div className="mx-auto flex max-w-6xl items-center justify-between px-4 py-4">
          <Link href="/" className="font-display text-xl font-semibold tracking-tight">
            Salon Booking <span className="text-rose-600">SaaS</span>
          </Link>
          <nav className="flex items-center gap-4 text-sm">
            <a href="#pricing" className="text-stone-600 hover:text-stone-900">
              Pricing
            </a>
            <Link href="/admin/login" className="text-stone-600 hover:text-stone-900">
              Sign in
            </Link>
            <Link href="/signup" className="rounded-full bg-rose-600 px-4 py-2 font-medium text-white hover:bg-rose-700">
              Start free trial
            </Link>
          </nav>
        </div>
      </header>

      <main>
        <section className="mx-auto max-w-6xl px-4 py-16 text-center sm:py-24">
          <p className="text-sm font-medium uppercase tracking-widest text-rose-600">Online booking for salons and studios</p>
          <h1 className="font-display mx-auto mt-3 max-w-3xl text-4xl font-semibold tracking-tight sm:text-5xl">
            Fill your chairs, cut no-shows, and stop answering the phone to book
          </h1>
          <p className="mx-auto mt-5 max-w-2xl text-stone-600">
            Each business gets its own booking page, staff calendars and reminders. Start a free trial, then pick a monthly plan.
          </p>
          <div className="mt-8 flex flex-wrap justify-center gap-3">
            <Link href="/signup" className="rounded-full bg-rose-600 px-6 py-3 font-medium text-white shadow-sm hover:bg-rose-700">
              Start your 14-day trial
            </Link>
            <Link href="/s/lumen" className="rounded-full border border-stone-300 bg-white px-6 py-3 font-medium hover:bg-stone-50">
              See a demo booking page
            </Link>
          </div>
        </section>

        <section className="border-y border-stone-200 bg-white">
          <div className="mx-auto grid max-w-6xl gap-8 px-4 py-14 sm:grid-cols-3">
            {steps.map((s, i) => (
              <div key={s.title}>
                <p className="flex size-8 items-center justify-center rounded-full bg-rose-50 text-sm font-semibold text-rose-700">{i + 1}</p>
                <h2 className="mt-3 font-semibold">{s.title}</h2>
                <p className="mt-1 text-sm text-stone-600">{s.text}</p>
              </div>
            ))}
          </div>
        </section>

        <section className="mx-auto max-w-6xl px-4 py-14">
          <h2 className="font-display text-2xl font-semibold">What&apos;s included</h2>
          <ul className="mt-5 grid gap-3 sm:grid-cols-2">
            {features.map((f) => (
              <li key={f} className="flex gap-3 text-stone-700">
                <span className="text-rose-600" aria-hidden>
                  ✓
                </span>
                {f}
              </li>
            ))}
          </ul>
        </section>

        <section id="pricing" aria-labelledby="pricing-title" className="mx-auto max-w-6xl px-4 pb-16">
          <h2 id="pricing-title" className="font-display text-2xl font-semibold">
            Pricing
          </h2>
          <p className="mt-1 text-sm text-stone-600">Every plan starts with a 14-day free trial. Cancel any time; the plan runs to the end of the month you paid for.</p>
          {loading && <Spinner label="Loading plans" />}
          {error && <ErrorNote message={error.message} onRetry={reload} />}
          <div className="mt-6 grid gap-4 md:grid-cols-3">
            {(plans ?? []).map((p) => (
              <div
                key={p.code}
                className={`rounded-2xl border bg-white p-6 shadow-sm ${p.code === "studio" ? "border-rose-300 ring-2 ring-rose-100" : "border-stone-200"}`}
              >
                <h3 className="font-semibold">{p.name}</h3>
                <p className="mt-2 text-2xl font-semibold">{planPrice(p)}</p>
                <ul className="mt-4 space-y-1.5 text-sm text-stone-600">
                  {p.highlights.map((h) => (
                    <li key={h}>· {h}</li>
                  ))}
                </ul>
                <Link
                  href="/signup"
                  className="mt-6 block rounded-full border border-rose-200 py-2 text-center text-sm font-medium text-rose-700 hover:bg-rose-50"
                >
                  Start free trial
                </Link>
              </div>
            ))}
          </div>
        </section>

        <section className="mx-auto max-w-6xl px-4 pb-20">
          <div className="rounded-2xl border border-dashed border-stone-300 p-6 text-sm text-stone-700">
            <p className="font-medium">Try the demo</p>
            <p className="mt-1">
              Two fictional businesses share this demo:{" "}
              <Link href="/s/lumen" className="text-rose-700 underline">
                Lumen Hair &amp; Beauty
              </Link>{" "}
              (Studio plan) and{" "}
              <Link href="/s/northside" className="text-rose-700 underline">
                Northside Barbers
              </Link>{" "}
              (Starter trial). Sign in to their admin panels from the{" "}
              <Link href="/admin/login" className="text-rose-700 underline">
                sign-in page
              </Link>
              , or sign up your own test business. Checkout uses a built-in test card; nothing is charged.
            </p>
          </div>
        </section>
      </main>
    </>
  );
}
