import type { CalendarColumn } from "./types";

export const PX_PER_MINUTE = 1.2;

export function toMinutes(hhmm: string): number {
  const [h, m] = hhmm.split(":").map(Number);
  return h * 60 + m;
}

/**
 * The hours the day view shows: from the earliest working hour or booking to the latest, rounded out to whole hours.
 * Falls back to 09:00-18:00 when nobody works that day.
 */
export function visibleRange(columns: CalendarColumn[]): { start: number; end: number } {
  const starts: number[] = [];
  const ends: number[] = [];
  for (const c of columns) {
    for (const w of c.workingHours) {
      starts.push(toMinutes(w.start));
      ends.push(toMinutes(w.end));
    }
    for (const b of c.bookings) {
      starts.push(b.startMinute);
      ends.push(b.startMinute + b.durationMinutes);
    }
  }
  if (starts.length === 0) return { start: 9 * 60, end: 18 * 60 };
  const start = Math.floor(Math.min(...starts) / 60) * 60;
  const end = Math.ceil(Math.max(...ends) / 60) * 60;
  return { start, end: Math.max(end, start + 60) };
}

export function position(startMinute: number, durationMinutes: number, rangeStart: number, pxPerMinute = PX_PER_MINUTE) {
  return {
    top: (startMinute - rangeStart) * pxPerMinute,
    height: Math.max(durationMinutes * pxPerMinute, 18),
  };
}

export function hourMarks(range: { start: number; end: number }): { minute: number; label: string }[] {
  const marks = [];
  for (let m = range.start; m <= range.end; m += 60) {
    marks.push({ minute: m, label: `${String(Math.floor(m / 60)).padStart(2, "0")}:00` });
  }
  return marks;
}

/** Gaps between working blocks (lunch breaks) and the time before/after work, for grey shading. */
export function closedPeriods(workingHours: { start: string; end: string }[], range: { start: number; end: number }) {
  const blocks = workingHours.map((w) => ({ start: toMinutes(w.start), end: toMinutes(w.end) })).sort((a, b) => a.start - b.start);
  const closed: { start: number; end: number }[] = [];
  let cursor = range.start;
  for (const b of blocks) {
    if (b.start > cursor) closed.push({ start: cursor, end: b.start });
    cursor = Math.max(cursor, b.end);
  }
  if (cursor < range.end) closed.push({ start: cursor, end: range.end });
  return closed;
}
