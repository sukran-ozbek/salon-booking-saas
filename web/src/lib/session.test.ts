import { describe, expect, it } from "vitest";
import { parseSession } from "./session";

const session = (expiresAtUtc: string, business: object | null = { id: "b1", slug: "lumen", name: "Lumen" }) =>
  JSON.stringify({
    token: "t",
    expiresAtUtc,
    user: { id: "1", email: "a@b.c", displayName: "A", role: "Owner", staffMemberId: null },
    business,
  });

describe("parseSession", () => {
  const now = new Date("2027-03-01T09:00:00Z");

  it("returns a session that hasn't expired", () => {
    expect(parseSession(session("2027-03-01T17:00:00Z"), now)?.token).toBe("t");
  });

  it("ignores expired, missing and broken sessions", () => {
    expect(parseSession(session("2027-03-01T08:00:00Z"), now)).toBeNull();
    expect(parseSession(null, now)).toBeNull();
    expect(parseSession("{not json", now)).toBeNull();
  });

  it("treats a session without a business as signed out", () => {
    expect(parseSession(session("2027-03-01T17:00:00Z", null), now)).toBeNull();
  });
});
