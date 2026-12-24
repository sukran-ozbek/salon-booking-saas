// Shapes returned by the ASP.NET Core API (see /swagger on the API).

export type SalonInfo = {
  name: string;
  tagline: string;
  address: string;
  phone: string;
  currency: string;
  timeZone: string;
  maxDaysAhead: number;
  freeCancellationHours: number;
};

export type Service = {
  id: string;
  name: string;
  category: string;
  description: string | null;
  durationMinutes: number;
  price: number;
};

export type Staff = {
  id: string;
  name: string;
  title: string;
  color: string;
  serviceIds: string[];
};

export type Slot = {
  startUtc: string;
  localTime: string;
  staffIds: string[];
};

export type Availability = {
  date: string;
  timeZone: string;
  serviceId: string;
  durationMinutes: number;
  slots: Slot[];
};

export type ReminderChannel = "Email" | "Sms" | "Both";

export type BookingStatus = "Confirmed" | "Completed" | "NoShow" | "Cancelled";

export type Booking = {
  id: string;
  status: BookingStatus;
  startUtc: string;
  endUtc: string;
  localDate: string;
  localTime: string;
  timeZone: string;
  serviceId: string;
  serviceName: string;
  durationMinutes: number;
  staffId: string;
  staffName: string;
  customerName: string;
  price: number;
  currency: string;
  canCancel: boolean;
  cancelDeadlineUtc: string;
};

export type CreateBookingResponse = {
  booking: Booking;
  manageToken: string;
};

export type UserInfo = {
  id: string;
  email: string;
  displayName: string;
  role: "Owner" | "Staff";
  staffMemberId: string | null;
};

export type LoginResponse = {
  token: string;
  expiresAtUtc: string;
  user: UserInfo;
};

export type CalendarBooking = {
  id: string;
  status: BookingStatus;
  startUtc: string;
  endUtc: string;
  localStart: string;
  localEnd: string;
  startMinute: number;
  durationMinutes: number;
  serviceName: string;
  customerName: string;
  customerPhone: string | null;
  customerEmail: string;
  notes: string | null;
  price: number;
};

export type CalendarColumn = {
  staffId: string;
  staffName: string;
  title: string;
  color: string;
  workingHours: { start: string; end: string }[];
  bookings: CalendarBooking[];
  timeOff: { id: string; localStart: string; localEnd: string; startMinute: number; durationMinutes: number; reason: string | null }[];
};

export type CalendarResponse = {
  date: string;
  timeZone: string;
  currency: string;
  columns: CalendarColumn[];
};

export type ReportRow = {
  key: string;
  label: string;
  total: number;
  completed: number;
  noShows: number;
  cancelled: number;
  lateCancellations: number;
  noShowRate: number;
  lostRevenue: number;
};

export type NoShowReport = {
  from: string;
  to: string;
  currency: string;
  overall: ReportRow;
  byStaff: ReportRow[];
  byService: ReportRow[];
  byWeekday: ReportRow[];
  openPastBookings: number;
};

export type NotificationEntry = {
  id: string;
  bookingId: string;
  kind: "Confirmation" | "Reminder" | "Cancellation";
  channel: string;
  recipient: string;
  subject: string;
  body: string;
  delivered: boolean;
  simulated: boolean;
  error: string | null;
  createdAtUtc: string;
};
