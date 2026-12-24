import { describe, expect, it } from "vitest";
import { closedPeriods, hourMarks, position, toMinutes, visibleRange } from "./calendar";
import type { CalendarColumn } from "./types";

const column = (hours: [string, string][], bookings: [number, number][] = []): CalendarColumn => ({
  staffId: "s",
  staffName: "Maya",
  title: "Stylist",
  color: "#db2777",
  workingHours: hours.map(([start, end]) => ({ start, end })),
  bookings: bookings.map(([startMinute, durationMinutes], i) => ({
    id: String(i),
    status: "Confirmed",
    startUtc: "",
    endUtc: "",
    localStart: "",
    localEnd: "",
    startMinute,
    durationMinutes,
    serviceName: "Cut",
    customerName: "Ava",
    customerPhone: null,
    customerEmail: "ava@example.com",
    notes: null,
    price: 10,
  })),
  timeOff: [],
});

describe("calendar layout", () => {
  it("converts HH:mm to minutes", () => {
    expect(toMinutes("09:30")).toBe(570);
  });

  it("shows whole hours from the first start to the last end", () => {
    const range = visibleRange([column([["09:30", "13:00"]]), column([["10:00", "17:45"]])]);
    expect(range).toEqual({ start: 540, end: 1080 });
  });

  it("stretches to include a booking outside working hours", () => {
    expect(visibleRange([column([["09:00", "17:00"]], [[1110, 60]])]).end).toBe(1200);
  });

  it("falls back to a normal day when nobody works", () => {
    expect(visibleRange([column([])])).toEqual({ start: 540, end: 1080 });
  });

  it("places a booking on the grid", () => {
    expect(position(600, 30, 540, 2)).toEqual({ top: 120, height: 60 });
    expect(position(600, 5, 540, 2).height).toBe(18); // minimum height stays readable
  });

  it("lists hour marks", () => {
    expect(hourMarks({ start: 540, end: 660 }).map((m) => m.label)).toEqual(["09:00", "10:00", "11:00"]);
  });

  it("shades the lunch break and the time outside work", () => {
    const closed = closedPeriods(
      [
        { start: "14:00", end: "18:00" },
        { start: "09:30", end: "13:00" },
      ],
      { start: 540, end: 1140 },
    );
    expect(closed).toEqual([
      { start: 540, end: 570 },
      { start: 780, end: 840 },
      { start: 1080, end: 1140 },
    ]);
  });
});
