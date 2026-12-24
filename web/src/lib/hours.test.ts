import { describe, expect, it } from "vitest";
import { fromRows, hoursProblem, summariseHours, toRows } from "./hours";
import type { HoursBlock } from "./types";

const blocks: HoursBlock[] = [
  { dayOfWeek: "Tuesday", start: "14:00", end: "18:00" },
  { dayOfWeek: "Tuesday", start: "09:00", end: "13:00" },
  { dayOfWeek: "Friday", start: "10:00", end: "16:00" },
];

describe("weekly hours", () => {
  it("turns API blocks into one row per weekday and back", () => {
    const rows = toRows(blocks);
    expect(rows).toHaveLength(7);
    expect(rows[0]).toMatchObject({ day: "Monday", open: false });
    expect(rows[1].blocks).toEqual([
      { start: "09:00", end: "13:00" },
      { start: "14:00", end: "18:00" },
    ]);
    expect(fromRows(rows)).toHaveLength(3);
  });

  it("finds overlapping and backwards blocks", () => {
    const rows = toRows(blocks);
    expect(hoursProblem(rows)).toBeNull();
    rows[1].blocks[1].start = "12:00";
    expect(hoursProblem(rows)).toBe("Tuesday: the two blocks overlap.");
    rows[1].blocks = [{ start: "18:00", end: "09:00" }];
    expect(hoursProblem(rows)).toBe("Tuesday: each block must end after it starts.");
  });

  it("ignores closed days", () => {
    const rows = toRows([]);
    rows[0].blocks = [{ start: "18:00", end: "09:00" }];
    expect(hoursProblem(rows)).toBeNull();
  });

  it("summarises the working days", () => {
    expect(summariseHours(blocks)).toBe("Tue, Fri");
    expect(summariseHours([])).toBe("No hours set");
  });
});
