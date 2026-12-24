"use client";

import Link from "next/link";
import { useSearchParams } from "next/navigation";
import { useMemo, useState } from "react";
import { api, ApiError } from "@/lib/api";
import { groupSlots, nextDays, todayInZone } from "@/lib/dates";
import { formatDuration, formatLongDate, formatPrice } from "@/lib/format";
import { buildIcs } from "@/lib/ics";
import type { Availability, CreateBookingResponse, ReminderChannel, SalonInfo, Service, Slot, Staff } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";
import { Card, ErrorNote, Spinner } from "./ui";

const ANYONE = "anyone";
const DAYS_SHOWN = 14;

type Details = { name: string; email: string; phone: string; reminderChannel: ReminderChannel; notes: string };

export function BookingWizard({ slug }: { slug: string }) {
  const params = useSearchParams();
  const root = `/api/t/${encodeURIComponent(slug)}`;
  const [serviceId, setServiceId] = useState<string | null>(params.get("service"));
  const [staffChoice, setStaffChoice] = useState<string | null>(null);
  const [date, setDate] = useState<string | null>(null);
  const [slot, setSlot] = useState<Slot | null>(null);
  const [details, setDetails] = useState<Details>({ name: "", email: "", phone: "", reminderChannel: "Email", notes: "" });
  const [submitting, setSubmitting] = useState(false);
  const [submitError, setSubmitError] = useState<ApiError | null>(null);
  const [result, setResult] = useState<CreateBookingResponse | null>(null);

  const base = useLoad(
    () => Promise.all([api<SalonInfo>(root), api<Service[]>(`${root}/services`), api<Staff[]>(`${root}/staff`)]),
    slug,
  );
  const [salon, services, staff] = base.data ?? [null, [] as Service[], [] as Staff[]];

  const service = services.find((s) => s.id === serviceId) ?? null;
  const staffForService = staff.filter((s) => serviceId && s.serviceIds.includes(serviceId));
  const today = salon ? todayInZone(salon.timeZone) : null;
  const days = useMemo(() => (today ? nextDays(today, DAYS_SHOWN) : []), [today]);
  const activeDate = date ?? days[0]?.iso ?? null;

  const slotsKey = service && staffChoice && activeDate ? `${service.id}|${staffChoice}|${activeDate}` : null;
  const availability = useLoad(() => {
    const staffParam = staffChoice && staffChoice !== ANYONE ? `&staffId=${staffChoice}` : "";
    return api<Availability>(`${root}/availability?serviceId=${serviceId}&date=${activeDate}${staffParam}`);
  }, slotsKey);

  const staffName = (id: string) => staff.find((s) => s.id === id)?.name ?? "";

  async function submit(e: React.FormEvent) {
    e.preventDefault();
    if (!service || !slot) return;
    setSubmitting(true);
    setSubmitError(null);
    try {
      const created = await api<CreateBookingResponse>(`${root}/bookings`, {
        method: "POST",
        body: JSON.stringify({
          serviceId: service.id,
          staffId: staffChoice === ANYONE ? null : staffChoice,
          start: slot.startUtc,
          customer: { name: details.name, email: details.email, phone: details.phone || null },
          reminderChannel: details.reminderChannel,
          notes: details.notes || null,
        }),
      });
      setResult(created);
    } catch (err) {
      const apiError = err instanceof ApiError ? err : new ApiError(0, "unknown", "Something went wrong.");
      setSubmitError(apiError);
      if (apiError.code === "slot_unavailable") {
        // Someone took it first: go back to the times and refresh them.
        setSlot(null);
        availability.reload();
      }
    } finally {
      setSubmitting(false);
    }
  }

  if (base.loading) return <Spinner />;
  if (base.error) return <ErrorNote message={base.error.message} onRetry={base.reload} />;
  if (result && salon) return <Confirmation result={result} salon={salon} />;
  if (salon && !salon.acceptingBookings) {
    return (
      <Card className="p-8 text-center">
        <h1 className="font-display text-2xl font-semibold">Online booking is paused</h1>
        <p className="mt-3 text-stone-600">
          {salon.name} isn&apos;t taking online bookings right now.{salon.phone ? ` Please call ${salon.phone} to book.` : ""}
        </p>
      </Card>
    );
  }

  return (
    <div className="space-y-6">
      <h1 className="font-display text-3xl font-semibold">Book an appointment</h1>

      {/* 1. Service */}
      <Step number={1} title="Choose a service" done={!!service} summary={service ? `${service.name} · ${formatDuration(service.durationMinutes)}` : undefined}
        onEdit={() => { setServiceId(null); setStaffChoice(null); setSlot(null); }}>
        <div className="grid gap-2 sm:grid-cols-2">
          {services.map((s) => (
            <button key={s.id} onClick={() => { setServiceId(s.id); setStaffChoice(null); setSlot(null); }}
              className="rounded-xl border border-stone-200 bg-white p-3 text-left hover:border-rose-300 hover:bg-rose-50/40 focus:outline-none focus-visible:ring-2 focus-visible:ring-rose-500">
              <span className="block font-medium">{s.name}</span>
              <span className="text-sm text-stone-500">
                {formatDuration(s.durationMinutes)} · {formatPrice(s.price, salon?.currency ?? "GBP")}
              </span>
            </button>
          ))}
        </div>
      </Step>

      {/* 2. Staff */}
      {service && (
        <Step number={2} title="Who would you like?" done={!!staffChoice}
          summary={staffChoice === ANYONE ? "Anyone available" : staffChoice ? staffName(staffChoice) : undefined}
          onEdit={() => { setStaffChoice(null); setSlot(null); }}>
          <div className="grid gap-2 sm:grid-cols-2">
            <button onClick={() => setStaffChoice(ANYONE)}
              className="rounded-xl border border-stone-200 bg-white p-3 text-left hover:border-rose-300 focus:outline-none focus-visible:ring-2 focus-visible:ring-rose-500">
              <span className="block font-medium">Anyone available</span>
              <span className="text-sm text-stone-500">Most choice of times</span>
            </button>
            {staffForService.map((s) => (
              <button key={s.id} onClick={() => setStaffChoice(s.id)}
                className="flex items-center gap-3 rounded-xl border border-stone-200 bg-white p-3 text-left hover:border-rose-300 focus:outline-none focus-visible:ring-2 focus-visible:ring-rose-500">
                <span className="flex size-9 items-center justify-center rounded-full text-sm font-semibold text-white" style={{ background: s.color }} aria-hidden>
                  {s.name.split(" ").map((p) => p[0]).join("")}
                </span>
                <span>
                  <span className="block font-medium">{s.name}</span>
                  <span className="text-sm text-stone-500">{s.title}</span>
                </span>
              </button>
            ))}
          </div>
        </Step>
      )}

      {/* 3. Date and time */}
      {service && staffChoice && (
        <Step number={3} title="Pick a date and time" done={!!slot}
          summary={slot && activeDate ? `${formatLongDate(activeDate)} at ${slot.localTime}` : undefined}
          onEdit={() => setSlot(null)}>
          <div className="-mx-1 flex gap-2 overflow-x-auto px-1 pb-2" role="listbox" aria-label="Date">
            {days.map((d) => {
              const selected = d.iso === activeDate;
              return (
                <button key={d.iso} role="option" aria-selected={selected} onClick={() => { setDate(d.iso); setSlot(null); }}
                  className={`flex w-16 shrink-0 flex-col items-center rounded-xl border px-2 py-2 text-sm ${selected ? "border-rose-600 bg-rose-600 text-white" : "border-stone-200 bg-white hover:border-rose-300"}`}>
                  <span className={selected ? "text-rose-100" : "text-stone-500"}>{d.weekday}</span>
                  <span className="text-lg font-semibold">{d.day}</span>
                  <span className={selected ? "text-rose-100" : "text-stone-500"}>{d.month}</span>
                </button>
              );
            })}
          </div>

          <div className="mt-4">
            {submitError?.code === "slot_unavailable" && (
              <div className="mb-4">
                <ErrorNote message={submitError.message} />
              </div>
            )}
            {availability.loading && <Spinner label="Finding free times" />}
            {availability.error && <ErrorNote message={availability.error.message} onRetry={availability.reload} />}
            {availability.data && !availability.loading && availability.data.slots.length === 0 && (
              <p className="rounded-xl bg-stone-100 px-4 py-3 text-sm text-stone-600">
                No free times on this day. Try another date{staffChoice !== ANYONE ? " or choose “Anyone available”" : ""}.
              </p>
            )}
            {availability.data && !availability.loading &&
              groupSlots(availability.data.slots).map((group) => (
                <div key={group.label} className="mb-4">
                  <p className="mb-2 text-xs font-semibold uppercase tracking-widest text-stone-500">{group.label}</p>
                  <div className="grid grid-cols-4 gap-2 sm:grid-cols-6">
                    {group.slots.map((s) => (
                      <button key={s.startUtc} onClick={() => { setSlot(s); setSubmitError(null); }}
                        className="rounded-lg border border-stone-200 bg-white py-2 text-sm font-medium hover:border-rose-400 hover:bg-rose-50 focus:outline-none focus-visible:ring-2 focus-visible:ring-rose-500">
                        {s.localTime}
                      </button>
                    ))}
                  </div>
                </div>
              ))}
            {salon && <p className="text-xs text-stone-500">Times are shown in the business&apos;s local time ({salon.timeZone}).</p>}
          </div>
        </Step>
      )}

      {/* 4. Details */}
      {service && staffChoice && slot && activeDate && (
        <Step number={4} title="Your details">
          <form onSubmit={submit} className="space-y-4" noValidate>
            <div className="rounded-xl bg-rose-50 px-4 py-3 text-sm text-rose-900">
              <strong>{service.name}</strong> with {staffChoice === ANYONE ? staffName(slot.staffIds[0]) : staffName(staffChoice)} on{" "}
              {formatLongDate(activeDate)} at {slot.localTime} · {formatPrice(service.price, salon?.currency ?? "GBP")}
            </div>

            <Field label="Full name" name="name" error={submitError?.fieldErrors.name}>
              <input id="name" required autoComplete="name" value={details.name} onChange={(e) => setDetails({ ...details, name: e.target.value })} className={inputClass} />
            </Field>
            <Field label="Email" name="email" hint="Your confirmation and cancellation link go here." error={submitError?.fieldErrors.email}>
              <input id="email" type="email" required autoComplete="email" value={details.email} onChange={(e) => setDetails({ ...details, email: e.target.value })} className={inputClass} />
            </Field>
            <Field label="Mobile (optional)" name="phone" error={submitError?.fieldErrors.phone}>
              <input id="phone" type="tel" autoComplete="tel" placeholder="+44 7700 900123" value={details.phone} onChange={(e) => setDetails({ ...details, phone: e.target.value })} className={inputClass} />
            </Field>

            {salon?.smsReminders && (
            <fieldset>
              <legend className="mb-1 text-sm font-medium">Remind me by</legend>
              <div className="flex flex-wrap gap-4 text-sm">
                {(["Email", "Sms", "Both"] as const).map((c) => (
                  <label key={c} className="flex items-center gap-2">
                    <input type="radio" name="reminder" value={c} checked={details.reminderChannel === c} onChange={() => setDetails({ ...details, reminderChannel: c })} className="accent-rose-600" />
                    {c === "Sms" ? "SMS" : c === "Both" ? "Email and SMS" : "Email"}
                  </label>
                ))}
              </div>
            </fieldset>
            )}

            <Field label="Anything we should know? (optional)" name="notes" error={submitError?.fieldErrors.notes}>
              <textarea id="notes" rows={2} maxLength={500} value={details.notes} onChange={(e) => setDetails({ ...details, notes: e.target.value })} className={inputClass} />
            </Field>

            {submitError && submitError.code !== "slot_unavailable" && <ErrorNote message={submitError.message} />}

            <button type="submit" disabled={submitting}
              className="w-full rounded-full bg-rose-600 px-6 py-3 font-medium text-white hover:bg-rose-700 disabled:opacity-60">
              {submitting ? "Booking…" : "Confirm booking"}
            </button>
          </form>
        </Step>
      )}
    </div>
  );
}

const inputClass =
  "w-full rounded-lg border border-stone-300 bg-white px-3 py-2 text-sm focus:border-rose-500 focus:outline-none focus:ring-2 focus:ring-rose-200";

function Field({ label, name, hint, error, children }: { label: string; name: string; hint?: string; error?: string[]; children: React.ReactNode }) {
  return (
    <div>
      <label htmlFor={name} className="mb-1 block text-sm font-medium">{label}</label>
      {children}
      {hint && !error && <p className="mt-1 text-xs text-stone-500">{hint}</p>}
      {error && <p className="mt-1 text-xs text-red-700">{error.join(" ")}</p>}
    </div>
  );
}

function Step({ number, title, done, summary, onEdit, children }: {
  number: number; title: string; done?: boolean; summary?: string; onEdit?: () => void; children: React.ReactNode;
}) {
  return (
    <Card className="p-5">
      <div className="flex items-center justify-between gap-4">
        <h2 className="flex items-center gap-3 font-semibold">
          <span className={`flex size-7 items-center justify-center rounded-full text-sm ${done ? "bg-rose-600 text-white" : "bg-stone-100 text-stone-600"}`}>{number}</span>
          {title}
        </h2>
        {done && onEdit && (
          <button onClick={onEdit} className="text-sm text-rose-700 underline-offset-2 hover:underline">Change</button>
        )}
      </div>
      {done && summary ? <p className="mt-2 pl-10 text-stone-700">{summary}</p> : <div className="mt-4">{children}</div>}
    </Card>
  );
}

function Confirmation({ result, salon }: { result: CreateBookingResponse; salon: SalonInfo }) {
  const b = result.booking;
  const manageHref = `/s/${salon.slug}/manage/${result.manageToken}`;

  function downloadIcs() {
    const ics = buildIcs({
      uid: b.id,
      title: `${b.serviceName} at ${salon.name}`,
      location: salon.address ?? salon.name,
      description: `With ${b.staffName}. Manage your booking: ${window.location.origin}${manageHref}`,
      startUtc: b.startUtc,
      endUtc: b.endUtc,
    });
    const url = URL.createObjectURL(new Blob([ics], { type: "text/calendar" }));
    const a = document.createElement("a");
    a.href = url;
    a.download = "appointment.ics";
    a.click();
    URL.revokeObjectURL(url);
  }

  return (
    <Card className="p-8 text-center">
      <p className="text-4xl" aria-hidden>✓</p>
      <h1 className="font-display mt-2 text-3xl font-semibold">You&apos;re booked in</h1>
      <p className="mt-4 text-lg">
        {b.serviceName} with {b.staffName}
        <br />
        {formatLongDate(b.localDate)} at {b.localTime}
      </p>
      <p className="mt-2 text-stone-600">{formatPrice(b.price, b.currency)}, paid in person.</p>
      <p className="mx-auto mt-6 max-w-md text-sm text-stone-600">
        We&apos;ve sent a confirmation to your email with a link to manage your booking. In this demo the message appears in the
        admin panel instead. You can cancel free of charge up to {salon.freeCancellationHours} hours before.
      </p>
      <div className="mt-6 flex flex-wrap justify-center gap-3">
        <button onClick={downloadIcs} className="rounded-full border border-stone-300 px-5 py-2 text-sm font-medium hover:bg-stone-50">
          Add to calendar
        </button>
        <Link href={manageHref} className="rounded-full bg-rose-600 px-5 py-2 text-sm font-medium text-white hover:bg-rose-700">
          Manage booking
        </Link>
      </div>
    </Card>
  );
}
