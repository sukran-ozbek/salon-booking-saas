"use client";

import Link from "next/link";
import { useParams, useRouter } from "next/navigation";
import { useState } from "react";
import { AdminShell, useAdmin } from "@/components/AdminShell";
import { Card, ErrorNote, Spinner } from "@/components/ui";
import { ApiError } from "@/lib/api";
import { planPrice } from "@/lib/billing";
import type { DemoCheckout } from "@/lib/types";
import { useLoad } from "@/lib/useLoad";

/**
 * Stands in for Stripe's hosted checkout page in demo mode. Nothing here takes card details:
 * the button tells the API to act as if the test card 4242 4242 4242 4242 was accepted.
 */
export default function DemoCheckoutPage() {
  return (
    <AdminShell ownerOnly>
      <Checkout />
    </AdminShell>
  );
}

function Checkout() {
  const { session } = useParams<{ session: string }>();
  const { call, refreshBilling } = useAdmin();
  const router = useRouter();
  const { data, error, loading } = useLoad(() => call<DemoCheckout>(`/api/admin/billing/demo/checkout/${encodeURIComponent(session)}`), session);
  const [busy, setBusy] = useState(false);
  const [payError, setPayError] = useState<string | null>(null);

  async function pay() {
    setBusy(true);
    setPayError(null);
    try {
      await call(`/api/admin/billing/demo/checkout/${encodeURIComponent(session)}/pay`, { method: "POST" });
      refreshBilling();
      router.replace("/admin/billing?checkout=success");
    } catch (e) {
      setPayError(e instanceof ApiError ? e.message : "Something went wrong.");
      setBusy(false);
    }
  }

  if (loading) return <Spinner />;
  if (error) {
    return (
      <div className="mx-auto max-w-md space-y-3">
        <ErrorNote message="This checkout has expired or was already paid." />
        <Link href="/admin/billing" className="text-sm text-rose-700 underline">
          Back to plan &amp; billing
        </Link>
      </div>
    );
  }
  if (!data) return null;

  return (
    <div className="mx-auto max-w-md">
      <Card className="p-6">
        <p className="inline-block rounded-full bg-violet-50 px-2.5 py-0.5 text-xs font-medium text-violet-800">Test mode · no real payment</p>
        <h1 className="font-display mt-3 text-2xl font-semibold">Subscribe to {data.plan.name}</h1>
        <p className="mt-1 text-stone-600">{data.businessName}</p>
        <p className="mt-4 text-3xl font-semibold">{planPrice(data.plan)}</p>
        <ul className="mt-4 space-y-1 text-sm text-stone-600">
          {data.plan.highlights.map((h) => (
            <li key={h}>· {h}</li>
          ))}
        </ul>
        <div className="mt-6 rounded-xl border border-stone-200 bg-stone-50 p-4 text-sm">
          <p className="font-medium">Test card</p>
          <p className="mt-1 font-mono text-stone-700">4242 4242 4242 4242 · any future date · any CVC</p>
          <p className="mt-1 text-xs text-stone-500">Billed to {data.ownerEmail}. This page never asks for real card details.</p>
        </div>
        {payError && (
          <div className="mt-4">
            <ErrorNote message={payError} />
          </div>
        )}
        <button
          onClick={pay}
          disabled={busy}
          className="mt-6 w-full rounded-full bg-rose-600 py-3 font-medium text-white hover:bg-rose-700 disabled:opacity-60"
        >
          {busy ? "Confirming…" : "Pay with test card"}
        </button>
        <Link href="/admin/billing?checkout=canceled" className="mt-3 block text-center text-sm text-stone-600 hover:underline">
          Cancel and go back
        </Link>
      </Card>
    </div>
  );
}
