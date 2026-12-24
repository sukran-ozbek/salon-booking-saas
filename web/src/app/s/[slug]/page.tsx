"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { DemoBanner, ErrorNote, Spinner } from "@/components/ui";
import { PoweredBy, SiteHeader } from "@/components/SiteHeader";
import { api } from "@/lib/api";
import { formatDuration, formatPrice } from "@/lib/format";
import type { SalonInfo, Service } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

export default function BusinessPage() {
  const { slug } = useParams<{ slug: string }>();
  const root = `/api/t/${encodeURIComponent(slug)}`;
  const { data, error, loading, reload } = useLoad(
    () => Promise.all([api<SalonInfo>(root), api<Service[]>(`${root}/services`)]),
    slug,
  );
  const [salon, services] = data ?? [null, []];
  const categories = [...new Set(services.map((s) => s.category))];

  return (
    <>
      <DemoBanner />
      <SiteHeader slug={slug} name={salon?.name} />
      <main className="mx-auto max-w-5xl px-4 pb-20">
        <section className="py-16 text-center sm:py-24">
          <p className="text-sm font-medium uppercase tracking-widest text-rose-600">Online booking</p>
          <h1 className="font-display mx-auto mt-3 max-w-2xl text-4xl font-semibold tracking-tight sm:text-5xl">
            {salon ? (salon.tagline ?? salon.name) : "\u00a0"}
          </h1>
          <p className="mx-auto mt-4 max-w-xl text-stone-600">
            Pick a service, choose who you&apos;d like or let us choose, and book a time that suits you. You get a confirmation
            and a reminder before your visit.
          </p>
          {salon && !salon.acceptingBookings && (
            <p className="mx-auto mt-6 max-w-md rounded-xl bg-amber-50 p-3 text-sm text-amber-900">
              Online booking is paused at the moment.{salon.phone ? ` Please call ${salon.phone} to book.` : ""}
            </p>
          )}
          <Link
            href={`/s/${slug}/book`}
            className="mt-8 inline-block rounded-full bg-rose-600 px-6 py-3 font-medium text-white shadow-sm hover:bg-rose-700"
          >
            Book an appointment
          </Link>
        </section>

        <section aria-labelledby="services" className="grid gap-10 sm:grid-cols-[1fr_2fr]">
          <div>
            <h2 id="services" className="font-display text-2xl font-semibold">
              Services and prices
            </h2>
            {salon && (
              <div className="mt-4 space-y-1 text-sm text-stone-600">
                <p>{salon.address}</p>
                <p>{salon.phone}</p>
                <p className="pt-2">Free cancellation up to {salon.freeCancellationHours} hours before your appointment.</p>
              </div>
            )}
          </div>

          <div>
            {loading && <Spinner label="Loading services" />}
            {error && <ErrorNote message={error.message} onRetry={reload} />}
            {categories.map((category) => (
              <div key={category} className="mb-8">
                <h3 className="mb-2 text-xs font-semibold uppercase tracking-widest text-stone-500">{category}</h3>
                <ul className="divide-y divide-stone-200 rounded-2xl border border-stone-200 bg-white">
                  {services
                    .filter((s) => s.category === category)
                    .map((s) => (
                      <li key={s.id} className="flex items-center justify-between gap-4 px-4 py-3">
                        <div>
                          <p className="font-medium">{s.name}</p>
                          <p className="text-sm text-stone-500">
                            {formatDuration(s.durationMinutes)}
                            {s.description ? ` · ${s.description}` : ""}
                          </p>
                        </div>
                        <div className="flex shrink-0 items-center gap-3">
                          <span className="font-medium">{formatPrice(s.price, salon?.currency ?? "GBP")}</span>
                          <Link
                            href={`/s/${slug}/book?service=${s.id}`}
                            className="rounded-full border border-rose-200 px-3 py-1 text-sm text-rose-700 hover:bg-rose-50"
                          >
                            Book
                          </Link>
                        </div>
                      </li>
                    ))}
                </ul>
              </div>
            ))}
          </div>
        </section>
      </main>
      <PoweredBy />
    </>
  );
}
