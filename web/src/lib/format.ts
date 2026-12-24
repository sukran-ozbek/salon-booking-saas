const symbols: Record<string, string> = { GBP: "£", EUR: "€", USD: "$", TRY: "₺" };

export function formatPrice(amount: number, currency: string): string {
  const symbol = symbols[currency];
  const value = Number.isInteger(amount) ? amount.toString() : amount.toFixed(2);
  return symbol ? `${symbol}${value}` : `${currency} ${value}`;
}

export function formatDuration(minutes: number): string {
  const h = Math.floor(minutes / 60);
  const m = minutes % 60;
  if (h === 0) return `${m} min`;
  if (m === 0) return `${h} h`;
  return `${h} h ${m} min`;
}

export function formatPercent(rate: number, digits = 1): string {
  return `${(rate * 100).toFixed(digits)}%`;
}

/** "2027-03-03" -> "Wednesday 3 March". The date is a salon-local calendar date, so no time zone maths. */
export function formatLongDate(isoDate: string): string {
  const [y, m, d] = isoDate.split("-").map(Number);
  return new Intl.DateTimeFormat("en-GB", { weekday: "long", day: "numeric", month: "long", timeZone: "UTC" }).format(
    new Date(Date.UTC(y, m - 1, d)),
  );
}

/** A UTC instant shown in the salon's time zone, e.g. "Tue 2 Mar, 14:30". */
export function formatInZone(utc: string, timeZone: string): string {
  return new Intl.DateTimeFormat("en-GB", {
    weekday: "short",
    day: "numeric",
    month: "short",
    hour: "2-digit",
    minute: "2-digit",
    hour12: false,
    timeZone,
  }).format(new Date(utc));
}

export function statusLabel(status: string): string {
  return status === "NoShow" ? "No-show" : status;
}
