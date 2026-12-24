"use client";

import { useSearchParams } from "next/navigation";
import { Suspense, useState } from "react";
import { AdminShell, useAdmin } from "@/components/AdminShell";
import { Card, ErrorNote, Spinner } from "@/components/ui";
import { ApiError } from "@/lib/api";
import { planPrice, stateLabel, usageLine } from "@/lib/billing";
import type { BillingOverview, Plan } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

export default function BillingPage() {
  return (
    <AdminShell ownerOnly>
      <Suspense fallback={<Spinner />}>
        <Billing />
      </Suspense>
    </AdminShell>
  );
}

const toneClass = { ok: "bg-emerald-50 text-emerald-800", warn: "bg-amber-50 text-amber-900", stop: "bg-red-50 text-red-800" };

function formatDate(utc: string | null) {
  return utc ? new Date(utc).toLocaleDateString("en-GB", { day: "numeric", month: "long", year: "numeric" }) : "";
}

function Billing() {
  const { call, refreshBilling } = useAdmin();
  const params = useSearchParams();
  const { data, error, loading, reload, setData } = useLoad(() => call<BillingOverview>("/api/admin/billing"), "billing");
  const [busy, setBusy] = useState<string | null>(null);
  const [actionError, setActionError] = useState<string | null>(null);

  async function act(key: string, run: () => Promise<BillingOverview | void>) {
    setBusy(key);
    setActionError(null);
    try {
      const next = await run();
      if (next) setData(next);
      refreshBilling();
    } catch (e) {
      setActionError(e instanceof ApiError ? e.message : "Something went wrong.");
    } finally {
      setBusy(null);
    }
  }

  async function choose(plan: Plan) {
    if (!data) return;
    if (data.hasPaidSubscription) {
      await act(plan.code, () => call<BillingOverview>("/api/admin/billing/change-plan", { method: "POST", body: JSON.stringify({ planCode: plan.code }) }));
      return;
    }
    await act(plan.code, async () => {
      const { checkoutUrl } = await call<{ checkoutUrl: string }>("/api/admin/billing/checkout", {
        method: "POST",
        body: JSON.stringify({ planCode: plan.code }),
      });
      // Stripe's hosted page, or the demo checkout in this app.
      window.location.assign(checkoutUrl);
    });
  }

  if (loading && !data) return <Spinner />;
  if (error && !data) return <ErrorNote message={error.message} onRetry={reload} />;
  if (!data) return null;

  const label = stateLabel(data.state);
  const returned = params.get("checkout");

  return (
    <div className="space-y-6">
      <h1 className="font-display text-2xl font-semibold">Plan &amp; billing</h1>

      {returned === "success" && <p role="status" className="rounded-xl bg-emerald-50 p-3 text-sm text-emerald-800">Thanks, your plan is active.</p>}
      {returned === "canceled" && <p role="status" className="rounded-xl bg-stone-100 p-3 text-sm text-stone-700">Checkout was cancelled. Nothing was charged.</p>}
      {data.mode === "demo" && (
        <p className="rounded-xl border border-violet-200 bg-violet-50 p-3 text-sm text-violet-900">
          Demo billing: checkout uses a built-in test card and no money moves. Connect Stripe in test mode to use Stripe&apos;s own checkout (see the README).
        </p>
      )}

      <Card className="grid gap-4 p-5 sm:grid-cols-3">
        <div>
          <p className="text-xs uppercase tracking-wide text-stone-500">Plan</p>
          <p className="text-lg font-semibold">{data.plan.name}</p>
          <p className="text-sm text-stone-500">{planPrice(data.plan)}</p>
        </div>
        <div>
          <p className="text-xs uppercase tracking-wide text-stone-500">Status</p>
          <span className={`mt-1 inline-block rounded-full px-2.5 py-0.5 text-sm font-medium ${toneClass[label.tone]}`}>{label.label}</span>
          <p className="mt-1 text-sm text-stone-600">
            {data.state === "trialing" && `Trial ends ${formatDate(data.trialEndsAtUtc)}.`}
            {data.state === "active" && data.currentPeriodEndUtc && `Renews ${formatDate(data.currentPeriodEndUtc)}.`}
            {data.state === "canceling" && `Ends ${formatDate(data.currentPeriodEndUtc)}.`}
            {!["trialing", "active", "canceling"].includes(data.state) && data.message}
          </p>
        </div>
        <div>
          <p className="text-xs uppercase tracking-wide text-stone-500">Usage</p>
          <p className="text-sm">{usageLine(data.usage.activeStaff, data.usage.maxStaff, "staff calendars")}</p>
          <p className="text-sm">{usageLine(data.usage.bookingsThisMonth, data.usage.maxBookingsPerMonth, "bookings this month")}</p>
        </div>
      </Card>

      {actionError && <ErrorNote message={actionError} />}

      <section aria-labelledby="plans-title">
        <h2 id="plans-title" className="mb-3 font-semibold">
          {data.hasPaidSubscription ? "Change plan" : "Choose a plan"}
        </h2>
        <div className="grid gap-4 md:grid-cols-3">
          {data.plans.map(({ plan, isCurrent, unavailable }) => (
            <Card key={plan.code} className={`flex flex-col p-5 ${isCurrent ? "ring-2 ring-rose-200" : ""}`}>
              <h3 className="font-semibold">{plan.name}</h3>
              <p className="mt-1 text-xl font-semibold">{planPrice(plan)}</p>
              <ul className="mt-3 flex-1 space-y-1 text-sm text-stone-600">
                {plan.highlights.map((h) => (
                  <li key={h}>· {h}</li>
                ))}
              </ul>
              {unavailable && <p className="mt-3 text-xs text-amber-800">{unavailable}</p>}
              <button
                disabled={(isCurrent && data.hasPaidSubscription) || !!unavailable || busy !== null}
                onClick={() => choose(plan)}
                className="mt-4 rounded-full bg-rose-600 py-2 text-sm font-medium text-white hover:bg-rose-700 disabled:cursor-not-allowed disabled:bg-stone-300"
              >
                {busy === plan.code
                  ? "One moment…"
                  : isCurrent && data.hasPaidSubscription
                    ? "Current plan"
                    : data.hasPaidSubscription
                      ? `Switch to ${plan.name}`
                      : `Subscribe to ${plan.name}`}
              </button>
            </Card>
          ))}
        </div>
      </section>

      {data.hasPaidSubscription && (
        <Card className="space-y-3 p-5">
          <h2 className="font-semibold">Cancel</h2>
          {data.cancelAtPeriodEnd ? (
            <>
              <p className="text-sm text-stone-600">Your plan ends on {formatDate(data.currentPeriodEndUtc)}. Online booking stays open until then.</p>
              <button
                disabled={busy !== null}
                onClick={() => act("resume", () => call<BillingOverview>("/api/admin/billing/resume", { method: "POST" }))}
                className="rounded-full border border-stone-300 px-4 py-2 text-sm hover:bg-stone-100 disabled:opacity-60"
              >
                Keep my plan
              </button>
            </>
          ) : (
            <>
              <p className="text-sm text-stone-600">Your plan runs to the end of the month you paid for, then online booking pauses.</p>
              <button
                disabled={busy !== null}
                onClick={() => act("cancel", () => call<BillingOverview>("/api/admin/billing/cancel", { method: "POST" }))}
                className="rounded-full border border-red-200 px-4 py-2 text-sm text-red-700 hover:bg-red-50 disabled:opacity-60"
              >
                Cancel at the end of the period
              </button>
            </>
          )}
        </Card>
      )}

      {data.mode === "demo" && data.hasPaidSubscription && (
        <Card className="space-y-3 border-dashed p-5">
          <h2 className="font-semibold">Try the renewal states (demo only)</h2>
          <p className="text-sm text-stone-600">
            These send the same signed events a payment provider sends when a monthly payment fails or a retry succeeds.
          </p>
          <div className="flex flex-wrap gap-3">
            <button
              disabled={busy !== null}
              onClick={() => act("fail", () => call<BillingOverview>("/api/admin/billing/demo/renewal-failed", { method: "POST" }))}
              className="rounded-full border border-stone-300 px-4 py-2 text-sm hover:bg-stone-100 disabled:opacity-60"
            >
              Simulate a failed payment
            </button>
            <button
              disabled={busy !== null}
              onClick={() => act("paid", () => call<BillingOverview>("/api/admin/billing/demo/renewal-paid", { method: "POST" }))}
              className="rounded-full border border-stone-300 px-4 py-2 text-sm hover:bg-stone-100 disabled:opacity-60"
            >
              Simulate a successful retry
            </button>
          </div>
        </Card>
      )}
    </div>
  );
}
