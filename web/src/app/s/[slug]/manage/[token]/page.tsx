"use client";

import Link from "next/link";
import { useParams } from "next/navigation";
import { useState } from "react";
import { SiteHeader } from "@/components/SiteHeader";
import { Card, DemoBanner, ErrorNote, Spinner, StatusBadge } from "@/components/ui";
import { api, ApiError } from "@/lib/api";
import { formatInZone, formatLongDate, formatPrice } from "@/lib/format";
import type { Booking, SalonInfo } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

export default function ManageBookingPage() {
  const { slug, token } = useParams<{ slug: string; token: string }>();
  const root = `/api/t/${encodeURIComponent(slug)}`;
  const { data: booking, error, loading, setData } = useLoad(
    () => api<Booking>(`${root}/bookings/manage/${encodeURIComponent(token)}`),
    token,
  );
  const { data: salon } = useLoad(() => api<SalonInfo>(root), slug);
  const [confirming, setConfirming] = useState(false);
  const [busy, setBusy] = useState(false);
  const [cancelError, setCancelError] = useState<string | null>(null);

  async function cancel() {
    setBusy(true);
    setCancelError(null);
    try {
      setData(await api<Booking>(`${root}/bookings/manage/${encodeURIComponent(token)}/cancel`, { method: "POST" }));
      setConfirming(false);
    } catch (e) {
      setCancelError(e instanceof ApiError ? e.message : "Something went wrong.");
    } finally {
      setBusy(false);
    }
  }

  return (
    <>
      <DemoBanner />
      <SiteHeader slug={slug} name={salon?.name} />
      <main className="mx-auto max-w-xl px-4 py-12">
        <h1 className="font-display mb-6 text-3xl font-semibold">Your booking</h1>
        {loading && <Spinner />}
        {error && (
          <ErrorNote message={error.status === 404 ? "We couldn't find this booking. Check the link in your email." : error.message} />
        )}
        {booking && (
          <Card className="p-6">
            <div className="flex items-start justify-between gap-4">
              <div>
                <p className="text-lg font-semibold">{booking.serviceName}</p>
                <p className="text-stone-600">with {booking.staffName}</p>
              </div>
              <StatusBadge status={booking.status} />
            </div>
            <dl className="mt-6 grid grid-cols-[auto_1fr] gap-x-6 gap-y-2 text-sm">
              <dt className="text-stone-500">When</dt>
              <dd>
                {formatLongDate(booking.localDate)} at {booking.localTime}
              </dd>
              <dt className="text-stone-500">Length</dt>
              <dd>{booking.durationMinutes} minutes</dd>
              <dt className="text-stone-500">Price</dt>
              <dd>{formatPrice(booking.price, booking.currency)}</dd>
              <dt className="text-stone-500">Name</dt>
              <dd>{booking.customerName}</dd>
            </dl>

            {booking.status === "Confirmed" && booking.canCancel && (
              <div className="mt-6 border-t border-stone-200 pt-6">
                {!confirming ? (
                  <>
                    <p className="text-sm text-stone-600">
                      You can cancel online until {formatInZone(booking.cancelDeadlineUtc, booking.timeZone)}.
                    </p>
                    <button onClick={() => setConfirming(true)} className="mt-3 rounded-full border border-red-300 px-5 py-2 text-sm font-medium text-red-700 hover:bg-red-50">
                      Cancel booking
                    </button>
                  </>
                ) : (
                  <div className="rounded-xl bg-red-50 p-4">
                    <p className="text-sm text-red-900">Cancel this appointment? The time will be offered to other customers.</p>
                    <div className="mt-3 flex gap-3">
                      <button onClick={cancel} disabled={busy} className="rounded-full bg-red-600 px-5 py-2 text-sm font-medium text-white hover:bg-red-700 disabled:opacity-60">
                        {busy ? "Cancelling…" : "Yes, cancel it"}
                      </button>
                      <button onClick={() => setConfirming(false)} className="rounded-full px-5 py-2 text-sm text-stone-700 hover:bg-stone-100">
                        Keep my booking
                      </button>
                    </div>
                  </div>
                )}
              </div>
            )}

            {booking.status === "Confirmed" && !booking.canCancel && (
              <p className="mt-6 border-t border-stone-200 pt-6 text-sm text-stone-600">
                Online cancellation has closed for this appointment. Please call the salon if you can&apos;t make it.
              </p>
            )}

            {booking.status === "Cancelled" && (
              <p className="mt-6 border-t border-stone-200 pt-6 text-sm text-stone-600">
                This booking is cancelled.{" "}
                <Link href={`/s/${slug}/book`} className="text-rose-700 underline">
                  Book another time
                </Link>
              </p>
            )}

            {cancelError && <div className="mt-4"><ErrorNote message={cancelError} /></div>}
          </Card>
        )}
      </main>
    </>
  );
}
