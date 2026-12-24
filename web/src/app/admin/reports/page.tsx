import { AdminShell } from "@/components/AdminShell";
import { ReportView } from "@/components/ReportView";

export const metadata = { title: "No-show report · Admin" };

export default function ReportsPage() {
  return (
    <AdminShell ownerOnly>
      <ReportView />
    </AdminShell>
  );
}
