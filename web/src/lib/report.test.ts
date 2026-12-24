import { describe, expect, it } from "vitest";
import { barWidths } from "./report";
import type { ReportRow } from "./types";

const row = (noShowRate: number): ReportRow => ({
  key: String(noShowRate), label: "x", total: 10, completed: 9, noShows: 1, cancelled: 0, lateCancellations: 0, noShowRate, lostRevenue: 0,
});

describe("report bars", () => {
  it("scales bars to the worst row", () => {
    expect(barWidths([row(0.2), row(0.1), row(0)])).toEqual([100, 50, 0]);
  });

  it("handles a period with no no-shows", () => {
    expect(barWidths([row(0), row(0)])).toEqual([0, 0]);
  });
});
