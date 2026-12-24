import { vi } from "vitest";

type Handler = (url: URL, init?: RequestInit) => { status?: number; body: unknown };

/** Replaces fetch with a tiny router so components can be tested without the real API. */
export function fakeApi(routes: Record<string, Handler>) {
  const calls: { method: string; path: string; body?: unknown }[] = [];
  const fetchMock = vi.fn(async (input: string | URL, init?: RequestInit) => {
    const url = new URL(String(input));
    const method = init?.method ?? "GET";
    calls.push({ method, path: url.pathname, body: init?.body ? JSON.parse(String(init.body)) : undefined });
    const handler = routes[`${method} ${url.pathname}`];
    if (!handler) return new Response(JSON.stringify({ title: `No fake for ${method} ${url.pathname}` }), { status: 404 });
    const { status = 200, body } = handler(url, init);
    return new Response(JSON.stringify(body), { status, headers: { "Content-Type": "application/json" } });
  });
  vi.stubGlobal("fetch", fetchMock);
  return calls;
}

export const salon = {
  slug: "lumen",
  name: "Lumen Hair & Beauty",
  tagline: "Hair, nails and skin care",
  address: "12 Example Street",
  phone: "+44 20 0000 0000",
  currency: "GBP",
  timeZone: "Europe/London",
  maxDaysAhead: 30,
  freeCancellationHours: 2,
  acceptingBookings: true,
  smsReminders: true,
};

export const services = [
  { id: "svc-cut", name: "Men's cut", category: "Hair", description: null, durationMinutes: 30, price: 28 },
  { id: "svc-mani", name: "Gel manicure", category: "Nails", description: null, durationMinutes: 45, price: 32 },
];

export const staff = [
  { id: "leo", name: "Leo Martins", title: "Stylist", color: "#2563eb", serviceIds: ["svc-cut"] },
  { id: "aisha", name: "Aisha Rahman", title: "Beauty therapist", color: "#059669", serviceIds: ["svc-mani"] },
];
