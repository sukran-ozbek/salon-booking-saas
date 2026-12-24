import { describe, expect, it } from "vitest";
import { normaliseFieldErrors, toApiError } from "./api";

describe("api errors", () => {
  it("uses the API's own message and code", () => {
    const error = toApiError(409, { title: "Sorry, that time is no longer available.", type: "slot_unavailable", status: 409 });
    expect(error.message).toBe("Sorry, that time is no longer available.");
    expect(error.code).toBe("slot_unavailable");
  });

  it("maps validation errors to form field names", () => {
    expect(normaliseFieldErrors({ "Customer.Email": ["Bad email"], Notes: ["Too long"] })).toEqual({
      email: ["Bad email"],
      notes: ["Too long"],
    });
  });

  it("explains rate limits and server errors in plain words", () => {
    expect(toApiError(429, null).message).toMatch(/Too many attempts/);
    expect(toApiError(500, "<html>").message).toMatch(/our side/);
  });
});
