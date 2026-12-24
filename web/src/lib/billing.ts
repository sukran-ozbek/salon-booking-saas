import type { BillingOverview, BillingState, Plan } from "./types";
import { formatPrice } from "./format";

const labels: Record<BillingState, { label: string; tone: "ok" | "warn" | "stop" }> = {
  trialing: { label: "Free trial", tone: "ok" },
  trial_ended: { label: "Trial ended", tone: "stop" },
  active: { label: "Active", tone: "ok" },
  canceling: { label: "Cancelled, ends soon", tone: "warn" },
  canceled: { label: "Ended", tone: "stop" },
  past_due: { label: "Payment failed", tone: "warn" },
  past_due_locked: { label: "Paused: payment failed", tone: "stop" },
  incomplete: { label: "Payment not finished", tone: "stop" },
};

export function stateLabel(state: BillingState) {
  return labels[state] ?? { label: state, tone: "warn" as const };
}

export function planPrice(plan: Plan) {
  return `${formatPrice(plan.monthlyPrice, plan.currency)} / month`;
}

/** One line for the banner at the top of the admin panel, or null when there's nothing to say. */
export function billingNotice(b: BillingOverview): { text: string; tone: "warn" | "stop" } | null {
  const days = b.daysLeft ?? 0;
  const inDays = days === 1 ? "in 1 day" : `in ${days} days`;
  switch (b.state) {
    case "trialing":
      return days <= 3 ? { text: `Your free trial ends ${inDays}. Choose a plan to keep online booking open.`, tone: "warn" } : null;
    case "past_due":
      return { text: `The last payment failed. Online booking stays open for ${days === 1 ? "1 more day" : `${days} more days`}.`, tone: "warn" };
    case "canceling":
      return { text: `Your plan is cancelled and ends ${inDays}.`, tone: "warn" };
    case "active":
      return null;
    default:
      return { text: b.message, tone: "stop" };
  }
}

/** "3 of 5 staff calendars" / "42 of 150 bookings this month" / "42 bookings this month". */
export function usageLine(used: number, limit: number | null, noun: string) {
  return limit === null ? `${used} ${noun}` : `${used} of ${limit} ${noun}`;
}
