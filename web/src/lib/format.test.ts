import { describe, expect, it } from "vitest";
import { formatDuration, formatInZone, formatLongDate, formatPercent, formatPrice, statusLabel } from "./format";

describe("format", () => {
  it("formats prices with the right symbol", () => {
    expect(formatPrice(55, "GBP")).toBe("£55");
    expect(formatPrice(32.5, "EUR")).toBe("€32.50");
    expect(formatPrice(10, "CHF")).toBe("CHF 10");
  });

  it("formats durations the way salons write them", () => {
    expect(formatDuration(30)).toBe("30 min");
    expect(formatDuration(120)).toBe("2 h");
    expect(formatDuration(90)).toBe("1 h 30 min");
  });

  it("formats rates as percentages", () => {
    expect(formatPercent(0.1224)).toBe("12.2%");
  });

  it("shows a calendar date without shifting it by the viewer's time zone", () => {
    expect(formatLongDate("2027-03-03")).toBe("Wednesday 3 March");
  });

  it("shows an instant in the salon's time zone", () => {
    // 13:30 UTC in July is 14:30 in London.
    expect(formatInZone("2027-07-13T13:30:00Z", "Europe/London")).toContain("14:30");
  });

  it("labels no-shows readably", () => {
    expect(statusLabel("NoShow")).toBe("No-show");
    expect(statusLabel("Completed")).toBe("Completed");
  });
});
