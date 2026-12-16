import { IconMessagePlus } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { dateTime, plural, shortDate } from "@features/trainee-attendance/lib/format";
import type { TimelineItem } from "@features/trainee-attendance/lib/remarks";

interface RemarksTabProps {
  items: readonly TimelineItem[];
  /** Offer Add remark (evr.note, writable view). */
  canAdd: boolean;
  onAdd: () => void;
}

/** Remarks (old TraineeDetail "remarks" tab): remarks and every training extension, newest first; Add remark. */
export function RemarksTab({ items, canAdd, onAdd }: RemarksTabProps) {
  return (
    <div className="space-y-3">
      <div className="flex flex-wrap items-center justify-between gap-2">
        <p className="text-sm text-muted-foreground">Remarks on this trainee, and every training extension. Newest first.</p>
        {canAdd ? <Button variant="outline" size="sm" onClick={onAdd}><IconMessagePlus aria-hidden />Add remark</Button> : null}
      </div>
      {items.length === 0 ? (
        <p className="rounded-md border border-dashed py-8 text-center text-sm text-muted-foreground">No remarks yet.</p>
      ) : (
        <ul className="divide-y rounded-md border" aria-label="Remarks and extensions">
          {items.map((item) => (
            <li key={item.key} className="space-y-1 p-3">
              <div className="flex flex-wrap items-center gap-2 text-xs text-muted-foreground">
                <span className="font-medium text-foreground">{item.author}</span>
                <span>{dateTime(item.at)}</span>
                {item.kind === "extension" ? <StatusBadge status={`Extended +${plural(item.days, "day")}`} tone="info" /> : null}
              </div>
              {item.kind === "extension" ? (
                <p className="text-sm">New end {shortDate(item.newEnd)} (was {shortDate(item.previousEnd)}).</p>
              ) : null}
              {item.text ? <p className="text-sm break-words whitespace-pre-wrap">{item.text}</p> : null}
            </li>
          ))}
        </ul>
      )}
    </div>
  );
}
