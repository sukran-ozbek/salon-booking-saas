// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, beforeEach, describe, expect, it, vi } from "vitest";
import { fakeApi } from "@/test/fakeApi";
import BillingPage from "./page";

vi.mock("next/navigation", () => ({
  useRouter: () => ({ replace: vi.fn() }),
  usePathname: () => "/admin/billing",
  useSearchParams: () => new URLSearchParams(),
}));
vi.mock("next/link", () => ({
  default: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

const plan = (code: string, name: string, monthlyPrice: number, maxStaff: number) => ({
  code, name, monthlyPrice, currency: "GBP", maxStaff, maxBookingsPerMonth: null, smsReminders: false, noShowReport: true, highlights: [`Up to ${maxStaff} staff`],
});
const starter = plan("starter", "Starter", 19, 1);
const studio = plan("studio", "Studio", 39, 5);
const pro = plan("pro", "Pro", 79, 15);

const overview = {
  mode: "demo",
  plan: studio,
  status: "Active",
  state: "active",
  message: "Active.",
  canTakeBookings: true,
  daysLeft: null,
  trialEndsAtUtc: null,
  currentPeriodEndUtc: "2027-03-19T09:00:00Z",
  cancelAtPeriodEnd: false,
  hasPaidSubscription: true,
  usage: { activeStaff: 3, maxStaff: 5, bookingsThisMonth: 42, maxBookingsPerMonth: null },
  plans: [
    { plan: starter, isCurrent: false, unavailable: "Starter allows 1 staff calendar, and you have 3 active. Deactivate some staff first." },
    { plan: studio, isCurrent: true, unavailable: null },
    { plan: pro, isCurrent: false, unavailable: null },
  ],
};

describe("Plan & billing page", () => {
  beforeEach(() => {
    sessionStorage.setItem(
      "salon-saas-admin-session",
      JSON.stringify({
        token: "t",
        expiresAtUtc: "2099-01-01T00:00:00Z",
        user: { id: "u1", email: "owner@lumen.example", displayName: "Sam", role: "Owner", staffMemberId: null },
        business: { id: "b1", slug: "lumen", name: "Lumen Hair & Beauty" },
      }),
    );
  });

  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    sessionStorage.clear();
  });

  it("shows the plan, usage and why a downgrade isn't possible", async () => {
    fakeApi({ "GET /api/admin/billing": () => ({ body: overview }) });
    render(<BillingPage />);

    expect(await screen.findByText("Renews 19 March 2027.")).toBeTruthy();
    expect(screen.getByText("3 of 5 staff calendars")).toBeTruthy();
    expect(screen.getByText(/you have 3 active/)).toBeTruthy();
    expect((screen.getByRole("button", { name: "Switch to Starter" }) as HTMLButtonElement).disabled).toBe(true);
    expect((screen.getByRole("button", { name: "Current plan" }) as HTMLButtonElement).disabled).toBe(true);
  });

  it("changes a paid plan in place instead of starting a new checkout", async () => {
    const calls = fakeApi({
      "GET /api/admin/billing": () => ({ body: overview }),
      "POST /api/admin/billing/change-plan": () => ({ body: { ...overview, plan: pro, plans: overview.plans.map((p) => ({ ...p, isCurrent: p.plan.code === "pro" })) } }),
    });
    const user = userEvent.setup();
    render(<BillingPage />);

    await user.click(await screen.findByRole("button", { name: "Switch to Pro" }));

    expect(calls.find((c) => c.method === "POST")).toMatchObject({ path: "/api/admin/billing/change-plan", body: { planCode: "pro" } });
    expect(calls.some((c) => c.path === "/api/admin/billing/checkout")).toBe(false);
    expect(await screen.findAllByText("Pro")).toBeTruthy();
  });
});
