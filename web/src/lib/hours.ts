import type { HoursBlock, Weekday } from "./types";

export const WEEK: Weekday[] = ["Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday", "Sunday"];

/** One editable row per weekday: closed, or open with up to two blocks (a lunch break between them). */
export type DayRow = { day: Weekday; open: boolean; blocks: { start: string; end: string }[] };

export function toRows(blocks: HoursBlock[]): DayRow[] {
  return WEEK.map((day) => {
    const own = blocks.filter((b) => b.dayOfWeek === day).sort((a, b) => a.start.localeCompare(b.start));
    return { day, open: own.length > 0, blocks: own.length ? own.map(({ start, end }) => ({ start, end })) : [{ start: "09:00", end: "17:00" }] };
  });
}

export function fromRows(rows: DayRow[]): HoursBlock[] {
  return rows.filter((r) => r.open).flatMap((r) => r.blocks.map((b) => ({ dayOfWeek: r.day, start: b.start, end: b.end })));
}

/** The first problem in the week, worded for the form, or null. The API checks the same rules. */
export function hoursProblem(rows: DayRow[]): string | null {
  for (const row of rows.filter((r) => r.open)) {
    const sorted = [...row.blocks].sort((a, b) => a.start.localeCompare(b.start));
    for (const [i, b] of sorted.entries()) {
      if (!/^\d{2}:\d{2}$/.test(b.start) || !/^\d{2}:\d{2}$/.test(b.end)) return `${row.day}: use times like 09:00.`;
      if (b.end <= b.start) return `${row.day}: each block must end after it starts.`;
      if (i > 0 && b.start < sorted[i - 1].end) return `${row.day}: the two blocks overlap.`;
    }
  }
  return null;
}

/** "Mon–Fri 09:00–17:00" style summary for the staff list. */
export function summariseHours(blocks: HoursBlock[]): string {
  if (blocks.length === 0) return "No hours set";
  const days = WEEK.filter((d) => blocks.some((b) => b.dayOfWeek === d)).map((d) => d.slice(0, 3));
  return `${days.join(", ")}`;
}
