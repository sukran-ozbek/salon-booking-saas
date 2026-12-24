export type DayOption = { iso: string; weekday: string; day: number; month: string };

/** Today's date in the salon's time zone as YYYY-MM-DD, whatever the visitor's own time zone is. */
export function todayInZone(timeZone: string, now: Date = new Date()): string {
  const parts = new Intl.DateTimeFormat("en-CA", { timeZone, year: "numeric", month: "2-digit", day: "2-digit" }).formatToParts(now);
  const get = (type: string) => parts.find((p) => p.type === type)?.value;
  return `${get("year")}-${get("month")}-${get("day")}`;
}

export function addDays(isoDate: string, days: number): string {
  const [y, m, d] = isoDate.split("-").map(Number);
  const date = new Date(Date.UTC(y, m - 1, d + days));
  return date.toISOString().slice(0, 10);
}

export function nextDays(startIso: string, count: number): DayOption[] {
  return Array.from({ length: count }, (_, i) => {
    const iso = addDays(startIso, i);
    const [y, m, d] = iso.split("-").map(Number);
    const date = new Date(Date.UTC(y, m - 1, d));
    return {
      iso,
      weekday: new Intl.DateTimeFormat("en-GB", { weekday: "short", timeZone: "UTC" }).format(date),
      day: d,
      month: new Intl.DateTimeFormat("en-GB", { month: "short", timeZone: "UTC" }).format(date),
    };
  });
}

export type SlotGroup = { label: string; slots: { localTime: string }[] };

/** Splits slots into morning, afternoon and evening so a long list is easy to scan. */
export function groupSlots<T extends { localTime: string }>(slots: T[]): { label: string; slots: T[] }[] {
  const groups = [
    { label: "Morning", slots: [] as T[] },
    { label: "Afternoon", slots: [] as T[] },
    { label: "Evening", slots: [] as T[] },
  ];
  for (const slot of slots) {
    const hour = Number(slot.localTime.slice(0, 2));
    groups[hour < 12 ? 0 : hour < 17 ? 1 : 2].slots.push(slot);
  }
  return groups.filter((g) => g.slots.length > 0);
}
