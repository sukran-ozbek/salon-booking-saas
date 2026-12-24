import { AdminShell } from "@/components/AdminShell";
import { CalendarView } from "@/components/CalendarView";

export const metadata = { title: "Calendar · Lumen Admin" };

export default function AdminCalendarPage() {
  return (
    <AdminShell>
      <CalendarView />
    </AdminShell>
  );
}
