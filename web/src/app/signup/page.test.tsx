// @vitest-environment jsdom
import { cleanup, render, screen } from "@testing-library/react";
import userEvent from "@testing-library/user-event";
import { afterEach, describe, expect, it, vi } from "vitest";
import { fakeApi } from "@/test/fakeApi";
import SignupPage from "./page";

const replace = vi.fn();
vi.mock("next/navigation", () => ({ useRouter: () => ({ replace }) }));
vi.mock("next/link", () => ({
  default: ({ href, children }: { href: string; children: React.ReactNode }) => <a href={href}>{children}</a>,
}));

const login = {
  token: "t",
  expiresAtUtc: "2099-01-01T00:00:00Z",
  user: { id: "u1", email: "ida@fern.example", displayName: "Ida", role: "Owner", staffMemberId: null },
  business: { id: "b1", slug: "fern-nails", name: "Fern Nails" },
};

describe("Sign-up page", () => {
  afterEach(() => {
    cleanup();
    vi.unstubAllGlobals();
    sessionStorage.clear();
    replace.mockReset();
  });

  it("suggests an address from the business name and signs the owner in", async () => {
    const calls = fakeApi({
      "GET /api/signup/slug": (url) => ({ body: { slug: url.searchParams.get("slug"), available: true, reason: null } }),
      "POST /api/signup": () => ({ status: 201, body: login }),
    });
    const user = userEvent.setup();
    render(<SignupPage />);

    await user.type(screen.getByLabelText("Business name"), "Fern Nails");
    expect((screen.getByLabelText("Booking page address") as HTMLInputElement).value).toBe("fern-nails");
    expect(screen.getByText("Customers book at /s/fern-nails")).toBeTruthy();

    await user.type(screen.getByLabelText("Your name"), "Ida");
    await user.type(screen.getByLabelText("Email"), "ida@fern.example");
    await user.type(screen.getByLabelText("Password"), "a-long-password");
    await user.click(screen.getByRole("button", { name: "Start free trial" }));

    await vi.waitFor(() => expect(replace).toHaveBeenCalledWith("/admin/setup"));
    expect(calls.find((c) => c.method === "POST")?.body).toMatchObject({ businessName: "Fern Nails", slug: "fern-nails", timeZone: "Europe/London" });
    expect(sessionStorage.getItem("salon-saas-admin-session")).toContain("fern-nails");
  });

  it("explains a reserved address before sending anything", async () => {
    const calls = fakeApi({});
    const user = userEvent.setup();
    render(<SignupPage />);

    await user.type(screen.getByLabelText("Booking page address"), "admin");

    expect(screen.getByText("That address is reserved. Try another one.")).toBeTruthy();
    expect((screen.getByRole("button", { name: "Start free trial" }) as HTMLButtonElement).disabled).toBe(true);
    expect(calls).toHaveLength(0);
  });

  it("shows when an address is already taken", async () => {
    fakeApi({ "GET /api/signup/slug": () => ({ body: { slug: "lumen", available: false, reason: "That address is taken." } }) });
    const user = userEvent.setup();
    render(<SignupPage />);

    await user.type(screen.getByLabelText("Booking page address"), "lumen");

    expect(await screen.findByText("That address is taken.", {}, { timeout: 2000 })).toBeTruthy();
  });
});
