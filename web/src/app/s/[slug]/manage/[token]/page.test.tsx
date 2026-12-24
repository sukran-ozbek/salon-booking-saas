// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fakeApi } from "@/test/fakeApi";
import ManageBookingPage from "./page";

vi.mock("next/navigation", () => ({ useParams: () => ({ slug: "lumen", token: "tok123" }) }));
vi.mock("next/link", () => ({
  default: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

const booking = {
  id: "b1",
  status: "Confirmed",
  startUtc: "2027-03-03T10:00:00Z",
  endUtc: "2027-03-03T10:30:00Z",
  localDate: "2027-03-03",
  localTime: "10:00",
  timeZone: "Europe/London",
  serviceId: "svc-cut",
  serviceName: "Men's cut",
  durationMinutes: 30,
  staffId: "leo",
  staffName: "Leo Martins",
  customerName: "Ava Fletcher",
  price: 28,
  currency: "GBP",
  canCancel: true,
  cancelDeadlineUtc: "2027-03-03T08:00:00Z",
};

describe("Manage booking page", () => {
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it("asks before cancelling, then shows the booking as cancelled", async () => {
    const calls = fakeApi({
      "GET /api/t/lumen": () => ({ body: { name: "Lumen Hair & Beauty" } }),
      "GET /api/t/lumen/bookings/manage/tok123": () => ({ body: booking }),
      "POST /api/t/lumen/bookings/manage/tok123/cancel": () => ({ body: { ...booking, status: "Cancelled", canCancel: false } }),
    });
    const user = userEvent.setup();
    render(<ManageBookingPage />);

    expect(await screen.findByText("Men's cut")).toBeTruthy();
    expect(screen.getByText("Wednesday 3 March at 10:00")).toBeTruthy();

    await user.click(screen.getByRole("button", { name: "Cancel booking" }));
    expect(calls.some((c) => c.method === "POST")).toBe(false); // nothing happens until confirmed
    await user.click(screen.getByRole("button", { name: "Yes, cancel it" }));

    expect(await screen.findByText(/This booking is cancelled/)).toBeTruthy();
  });

  it("explains an unknown link", async () => {
    fakeApi({});
    render(<ManageBookingPage />);

    expect(await screen.findByText(/couldn't find this booking/)).toBeTruthy();
  });
});
