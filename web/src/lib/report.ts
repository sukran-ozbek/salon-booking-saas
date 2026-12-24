import type { ReportRow } from "./types";

/** Bar width as a share of the worst row, so the longest bar is always full width. */
export function barWidths(rows: ReportRow[]): number[] {
  const max = Math.max(0, ...rows.map((r) => r.noShowRate));
  return rows.map((r) => (max === 0 ? 0 : Math.round((r.noShowRate / max) * 100)));
}

export const presets = [
  { label: "Last 30 days", days: 30 },
  { label: "Last 90 days", days: 90 },
  { label: "Last 12 months", days: 365 },
] as const;
