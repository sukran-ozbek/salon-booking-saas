import { describe, expect, it } from "vitest";
import { addDays, groupSlots, nextDays, todayInZone } from "./dates";

describe("dates", () => {
  it("uses the salon's date, not the visitor's", () => {
    // 23:30 UTC on 1 March is already 2 March in Istanbul, still 1 March in London.
    const now = new Date("2027-03-01T23:30:00Z");
    expect(todayInZone("Europe/London", now)).toBe("2027-03-01");
    expect(todayInZone("Europe/Istanbul", now)).toBe("2027-03-02");
  });

  it("adds days across month ends and leap years", () => {
    expect(addDays("2027-02-27", 2)).toBe("2027-03-01");
    expect(addDays("2028-02-28", 1)).toBe("2028-02-29");
  });

  it("builds the date strip", () => {
    const days = nextDays("2027-03-01", 3);
    expect(days.map((d) => d.iso)).toEqual(["2027-03-01", "2027-03-02", "2027-03-03"]);
    expect(days[0]).toMatchObject({ weekday: "Mon", day: 1, month: "Mar" });
  });

  it("groups slots into parts of the day and drops empty groups", () => {
    const groups = groupSlots([{ localTime: "09:00" }, { localTime: "12:00" }, { localTime: "16:45" }]);
    expect(groups.map((g) => [g.label, g.slots.length])).toEqual([
      ["Morning", 1],
      ["Afternoon", 2],
    ]);
  });
});
