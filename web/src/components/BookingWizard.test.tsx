// @vitest-environment jsdom
import { cleanup, render, screen, within } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fakeApi, salon, services, staff } from "@/test/fakeApi";
import { BookingWizard } from "./BookingWizard";

vi.mock("next/navigation", () => ({ useSearchParams: () => new URLSearchParams() }));
vi.mock("next/link", () => ({
  default: ({ href, children, ...rest }: { href: string; children: React.ReactNode }) => (
    <a href={href} {...rest}>
      {children}
    </a>
  ),
}));

const availability = {
  date: "2027-03-03",
  timeZone: "Europe/London",
  serviceId: "svc-cut",
  durationMinutes: 30,
  slots: [
    { startUtc: "2027-03-03T10:00:00Z", localTime: "10:00", staffIds: ["leo"] },
    { startUtc: "2027-03-03T14:30:00Z", localTime: "14:30", staffIds: ["leo"] },
  ],
};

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

const baseRoutes = {
  "GET /api/t/lumen": () => ({ body: salon }),
  "GET /api/t/lumen/services": () => ({ body: services }),
  "GET /api/t/lumen/staff": () => ({ body: staff }),
  "GET /api/t/lumen/availability": () => ({ body: availability }),
};

async function pickCutAnyoneAndTen(user: ReturnType<typeof userEvent.setup>) {
  await user.click(await screen.findByRole("button", { name: /Men's cut/ }));
  // Only staff who offer the service are listed.
  expect(screen.queryByRole("button", { name: /Aisha Rahman/ })).toBeNull();
  await user.click(screen.getByRole("button", { name: /Anyone available/ }));
  expect(await screen.findByText("Morning")).toBeTruthy();
  await user.click(screen.getByRole("button", { name: "10:00" }));
}

describe("BookingWizard", () => {
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
  });

  it("walks through service, staff, time and details to a confirmation", async () => {
    const calls = fakeApi({ ...baseRoutes, "POST /api/t/lumen/bookings": () => ({ status: 201, body: { booking, manageToken: "tok123" } }) });
    const user = userEvent.setup();
    render(<BookingWizard slug="lumen" />);

    await pickCutAnyoneAndTen(user);
    await user.type(screen.getByRole("textbox", { name: "Full name" }), "Ava Fletcher");
    await user.type(screen.getByRole("textbox", { name: "Email" }), "ava@example.com");
    await user.click(screen.getByRole("radio", { name: "Email and SMS" }));
    await user.type(screen.getByLabelText("Mobile (optional)"), "+44 7700 900123");
    await user.click(screen.getByRole("button", { name: "Confirm booking" }));

    expect(await screen.findByText("You're booked in")).toBeTruthy();
    expect(screen.getByRole("link", { name: "Manage booking" }).getAttribute("href")).toBe("/s/lumen/manage/tok123");

    const post = calls.find((c) => c.method === "POST");
    expect(post?.body).toMatchObject({
      serviceId: "svc-cut",
      staffId: null,
      start: "2027-03-03T10:00:00Z",
      customer: { name: "Ava Fletcher", email: "ava@example.com", phone: "+44 7700 900123" },
      reminderChannel: "Both",
    });
  });

  it("sends the visitor back to the times when someone else took the slot", async () => {
    const calls = fakeApi({
      ...baseRoutes,
      "POST /api/t/lumen/bookings": () => ({
        status: 409,
        body: { type: "slot_unavailable", title: "Sorry, that time is no longer available. Please pick another one.", status: 409 },
      }),
    });
    const user = userEvent.setup();
    render(<BookingWizard slug="lumen" />);

    await pickCutAnyoneAndTen(user);
    await user.type(screen.getByRole("textbox", { name: "Full name" }), "Ava Fletcher");
    await user.type(screen.getByRole("textbox", { name: "Email" }), "ava@example.com");
    await user.click(screen.getByRole("button", { name: "Confirm booking" }));

    expect(await screen.findByRole("alert")).toBeTruthy();
    expect(screen.queryByRole("button", { name: "Confirm booking" })).toBeNull();
    expect(await screen.findByRole("button", { name: "14:30" })).toBeTruthy();
    // The free times were fetched again.
    expect(calls.filter((c) => c.path === "/api/t/lumen/availability").length).toBeGreaterThanOrEqual(2);
  });

  it("shows field errors from the API next to the fields", async () => {
    fakeApi({
      ...baseRoutes,
      "POST /api/t/lumen/bookings": () => ({
        status: 400,
        body: { type: "validation_failed", title: "Please check the highlighted fields.", errors: { "Customer.Email": ["'Email' is not a valid email address."] } },
      }),
    });
    const user = userEvent.setup();
    render(<BookingWizard slug="lumen" />);

    await pickCutAnyoneAndTen(user);
    await user.type(screen.getByRole("textbox", { name: "Full name" }), "Ava");
    await user.type(screen.getByRole("textbox", { name: "Email" }), "ava@");
    await user.click(screen.getByRole("button", { name: "Confirm booking" }));

    const emailField = screen.getByRole("textbox", { name: "Email" }).parentElement!;
    expect(await within(emailField).findByText(/not a valid email/)).toBeTruthy();
  });

  it("offers SMS reminders only when the business's plan includes them", async () => {
    fakeApi({ ...baseRoutes, "GET /api/t/lumen": () => ({ body: { ...salon, smsReminders: false } }) });
    const user = userEvent.setup();
    render(<BookingWizard slug="lumen" />);

    await pickCutAnyoneAndTen(user);

    expect(screen.getByRole("textbox", { name: "Full name" })).toBeTruthy();
    expect(screen.queryByRole("radio", { name: "Email and SMS" })).toBeNull();
  });

  it("explains when the business has paused online booking", async () => {
    fakeApi({ ...baseRoutes, "GET /api/t/lumen": () => ({ body: { ...salon, acceptingBookings: false } }) });
    render(<BookingWizard slug="lumen" />);

    expect(await screen.findByText("Online booking is paused")).toBeTruthy();
    expect(screen.getByText(/Please call \+44 20 0000 0000/)).toBeTruthy();
    expect(screen.queryByRole("button", { name: /Men's cut/ })).toBeNull();
  });
});
