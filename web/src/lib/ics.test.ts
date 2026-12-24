import { describe, expect, it } from "vitest";
import { buildIcs, toIcsDate } from "./ics";

describe("ics", () => {
  it("formats dates in UTC basic format", () => {
    expect(toIcsDate("2027-03-03T10:30:00Z")).toBe("20270303T103000Z");
  });

  it("builds a calendar file with escaped text", () => {
    const ics = buildIcs({
      uid: "abc",
      title: "Men's cut, Lumen",
      location: "12 Example Street; Springfield",
      description: "Line one\nLine two",
      startUtc: "2027-03-03T10:30:00Z",
      endUtc: "2027-03-03T11:00:00Z",
      now: new Date("2027-03-01T09:00:00Z"),
    });
    expect(ics).toContain("DTSTART:20270303T103000Z");
    expect(ics).toContain("SUMMARY:Men's cut\\, Lumen");
    expect(ics).toContain("LOCATION:12 Example Street\\; Springfield");
    expect(ics).toContain("DESCRIPTION:Line one\\nLine two");
    expect(ics.split("\r\n")[0]).toBe("BEGIN:VCALENDAR");
  });
});
