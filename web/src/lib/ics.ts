/** Builds a minimal .ics file so the customer can add the appointment to their own calendar. */
export function buildIcs(input: {
  uid: string;
  title: string;
  location: string;
  description: string;
  startUtc: string;
  endUtc: string;
  now?: Date;
}): string {
  const stamp = toIcsDate((input.now ?? new Date()).toISOString());
  const lines = [
    "BEGIN:VCALENDAR",
    "VERSION:2.0",
    "PRODID:-//Salon Booking Demo//EN",
    "CALSCALE:GREGORIAN",
    "BEGIN:VEVENT",
    `UID:${input.uid}@salon-booking`,
    `DTSTAMP:${stamp}`,
    `DTSTART:${toIcsDate(input.startUtc)}`,
    `DTEND:${toIcsDate(input.endUtc)}`,
    `SUMMARY:${escapeText(input.title)}`,
    `LOCATION:${escapeText(input.location)}`,
    `DESCRIPTION:${escapeText(input.description)}`,
    "END:VEVENT",
    "END:VCALENDAR",
  ];
  return lines.join("\r\n") + "\r\n";
}

export function toIcsDate(iso: string): string {
  return new Date(iso).toISOString().replace(/[-:]/g, "").replace(/\.\d{3}/, "");
}

function escapeText(value: string): string {
  return value.replace(/\\/g, "\\\\").replace(/;/g, "\\;").replace(/,/g, "\\,").replace(/\r?\n/g, "\\n");
}
