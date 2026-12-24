import { describe, expect, it } from "vitest";
import { billingNotice, stateLabel, usageLine } from "./billing";
import type { BillingOverview } from "./types";

const base = { state: "active", daysLeft: null, message: "Active." } as BillingOverview;

describe("billingNotice", () => {
  it("stays quiet for an active plan and an early trial", () => {
    expect(billingNotice(base)).toBeNull();
    expect(billingNotice({ ...base, state: "trialing", daysLeft: 10 })).toBeNull();
  });

  it("warns near the end of the trial", () => {
    expect(billingNotice({ ...base, state: "trialing", daysLeft: 1 })?.text).toMatch(/ends in 1 day/);
  });

  it("explains a failed payment and its grace period", () => {
    expect(billingNotice({ ...base, state: "past_due", daysLeft: 5 })).toEqual({
      text: "The last payment failed. Online booking stays open for 5 more days.",
      tone: "warn",
    });
  });

  it("passes on the API's message when booking is paused", () => {
    const notice = billingNotice({ ...base, state: "trial_ended", message: "The free trial has ended." });
    expect(notice).toEqual({ text: "The free trial has ended.", tone: "stop" });
  });
});

describe("labels", () => {
  it("names each state", () => {
    expect(stateLabel("past_due_locked").tone).toBe("stop");
    expect(stateLabel("trialing").label).toBe("Free trial");
  });

  it("writes usage with or without a limit", () => {
    expect(usageLine(3, 5, "staff calendars")).toBe("3 of 5 staff calendars");
    expect(usageLine(42, null, "bookings this month")).toBe("42 bookings this month");
  });
});
