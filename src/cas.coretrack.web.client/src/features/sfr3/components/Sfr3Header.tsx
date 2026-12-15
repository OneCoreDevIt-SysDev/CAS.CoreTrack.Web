import type { ReactNode } from "react";
import type { Sfr3DashboardSummaryDto } from "@features/sfr3/types";

/** The page title and the summary line (old `AnalyticDashboard.jsx:177-180`), with the period controls on the right. */
export function Sfr3Header({ summary, controls }: { summary?: Sfr3DashboardSummaryDto; controls?: ReactNode }) {
  const line = summary && summary.span
    ? `${summary.employeeCount} employees · ${summary.teams.length} teams · ${summary.span}`
    : "Performance analytics from SFR3 metrics and scorecard aggregates";
  return (
    <div className="flex flex-col gap-3 pb-4 sm:flex-row sm:items-start sm:justify-between">
      <div className="min-w-0">
        <h1 className="text-2xl font-semibold tracking-tight">SFR3 Analytic Dashboard</h1>
        <p className="text-sm text-muted-foreground">{line}</p>
      </div>
      {controls}
    </div>
  );
}
