// Shapes returned by the ASP.NET Core API (see /swagger on the API).

export type SalonInfo = {
  slug: string;
  name: string;
  tagline: string | null;
  address: string | null;
  phone: string | null;
  currency: string;
  timeZone: string;
  maxDaysAhead: number;
  freeCancellationHours: number;
  acceptingBookings: boolean;
  smsReminders: boolean;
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

export type BusinessRef = {
  id: string;
  slug: string;
  name: string;
};

export type LoginResponse = {
  token: string;
  expiresAtUtc: string;
  user: UserInfo;
  business: BusinessRef;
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

// ── SaaS: plans, billing and setup ──────────────────────────────────────────

export type Plan = {
  code: "starter" | "studio" | "pro";
  name: string;
  monthlyPrice: number;
  currency: string;
  maxStaff: number;
  maxBookingsPerMonth: number | null;
  smsReminders: boolean;
  noShowReport: boolean;
  highlights: string[];
};

export type BillingState =
  | "trialing"
  | "trial_ended"
  | "active"
  | "canceling"
  | "canceled"
  | "past_due"
  | "past_due_locked"
  | "incomplete";

export type BillingOverview = {
  mode: "demo" | "stripe_test";
  plan: Plan;
  status: string;
  state: BillingState;
  message: string;
  canTakeBookings: boolean;
  daysLeft: number | null;
  trialEndsAtUtc: string | null;
  currentPeriodEndUtc: string | null;
  cancelAtPeriodEnd: boolean;
  hasPaidSubscription: boolean;
  usage: { activeStaff: number; maxStaff: number; bookingsThisMonth: number; maxBookingsPerMonth: number | null };
  plans: { plan: Plan; isCurrent: boolean; unavailable: string | null }[];
};

export type DemoCheckout = {
  sessionId: string;
  businessName: string;
  plan: Plan;
  ownerEmail: string;
};

export type SetupChecklist = {
  hasServices: boolean;
  hasStaff: boolean;
  hasWorkingHours: boolean;
  staffOfferServices: boolean;
  done: boolean;
};

export type Business = {
  id: string;
  slug: string;
  name: string;
  tagline: string | null;
  address: string | null;
  phone: string | null;
  currency: string;
  timeZone: string;
  slotStepMinutes: number;
  minNoticeMinutes: number;
  maxDaysAhead: number;
  reminderHoursBefore: number;
  freeCancellationHours: number;
  setup: SetupChecklist;
};

export type AdminService = {
  id: string;
  name: string;
  category: string;
  description: string | null;
  durationMinutes: number;
  bufferMinutes: number;
  price: number;
  isActive: boolean;
  sortOrder: number;
};

export type Weekday = "Sunday" | "Monday" | "Tuesday" | "Wednesday" | "Thursday" | "Friday" | "Saturday";

export type HoursBlock = { dayOfWeek: Weekday; start: string; end: string };

export type AdminStaff = {
  id: string;
  name: string;
  title: string;
  color: string;
  isActive: boolean;
  sortOrder: number;
  serviceIds: string[];
  workingHours: HoursBlock[];
};

export type SlugCheck = { slug: string; available: boolean; reason: string | null };
