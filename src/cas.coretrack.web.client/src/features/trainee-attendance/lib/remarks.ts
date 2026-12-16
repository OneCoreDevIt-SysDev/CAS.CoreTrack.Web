/**
 * The Remarks tab's timeline: remarks and logged training extensions together, newest first (old TraineeDetail
 * toTimeline). Pure.
 */
import type { EvrTraineeDetailDto } from "@features/trainee-attendance/types";

export type TimelineItem =
  | { key: string; kind: "remark"; at: string; author: string; text: string }
  | { key: string; kind: "extension"; at: string; author: string; text: string | null; days: number; previousEnd: string | null; newEnd: string | null };

/**
 * @example
 * remarksTimeline({ remarks: [{ traineeRemarkId: 1, remark: "Late bus", createdBy: 7, createdAt: "2026-11-02T09:00:00" }], extensions: [] })
 * // → [{ key: "r-1", kind: "remark", at: "2026-11-02T09:00:00", author: "Employee 7", text: "Late bus" }]
 */
export function remarksTimeline(detail: Pick<EvrTraineeDetailDto, "remarks" | "extensions">): TimelineItem[] {
  const remarks: TimelineItem[] = detail.remarks.map((r) => ({
    key: `r-${r.traineeRemarkId}`, kind: "remark", at: r.createdAt, author: r.createdByName || `Employee ${r.createdBy}`, text: r.remark,
  }));
  const extensions: TimelineItem[] = detail.extensions.map((x, index) => ({
    key: `x-${index}-${x.performedAt}`, kind: "extension", at: x.performedAt,
    author: x.performedByName || (x.performedBy ? `Employee ${x.performedBy}` : "System"),
    text: x.reason ?? null, days: x.days, previousEnd: x.previousEnd ?? null, newEnd: x.newEnd ?? null,
  }));
  return [...remarks, ...extensions].sort((a, b) => b.at.localeCompare(a.at));
}
