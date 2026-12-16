import { PageHeader } from "@shared/components/common/PageHeader";
import { MyEvrsTabs } from "@features/trainee-attendance/components/my-evrs/MyEvrsTabs";
import { useMyEvrsPage } from "@features/trainee-attendance/hooks/useMyEvrsPage";

/**
 * My EVRs (route `/trainee-attendance/my-evrs`, which Home's Attendance EVR row links to; old EmployeeEvrDashboard):
 * the caller's own issued EVRs, and the EVRs they sign as immediate head. Each opens the sign page. Guarded by
 * evr.acknowledge; the server returns only the caller's own rows and those naming them as head.
 */
export default function MyEvrsPage() {
  const page = useMyEvrsPage();

  return (
    <div className="min-w-0 space-y-6">
      <PageHeader
        title="My EVRs"
        description="Attendance Employee Violation Reports issued to you, and the ones you sign as immediate head."
      />
      <MyEvrsTabs page={page} />
    </div>
  );
}
