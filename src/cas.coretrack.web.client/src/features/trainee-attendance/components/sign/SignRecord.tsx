import { IconDownload } from "@tabler/icons-react";
import { Button } from "@shared/components/ui/button";
import { RecordPageShell } from "@shared/coretrack/components/RecordPageShell";
import { StatusBadge } from "@shared/coretrack/components/StatusBadge";
import { LevelBadge } from "@features/trainee-attendance/components/EvrBadges";
import { SignActionPanel, SignDetailsPanel, SignMemoPanel } from "@features/trainee-attendance/components/sign/SignPanels";
import { useSignMemo } from "@features/trainee-attendance/hooks/useSignMemo";
import { shortDate } from "@features/trainee-attendance/lib/format";
import { evrStatusTone } from "@features/trainee-attendance/lib/reports";
import { signPageSignatures, signPageTimeline, signerRoleLabel } from "@features/trainee-attendance/lib/signPage";
import type { EvrSignPageDto } from "@features/trainee-attendance/types";

/**
 * The EVR sign page as a CoreTrack record page (old EmployeeEvrAcknowledgement.jsx): the trainee with the EVR's status
 * and level, the facts strip, the sign or acknowledge panel, the violation, the memo preview, and the Signatures side
 * panel with the head's and the trainee's signatures and the timeline. A Signed EVR shows the lock banner.
 */
export function SignRecord({ page }: { page: EvrSignPageDto }) {
  const memo = useSignMemo(page);

  return (
    <RecordPageShell
      recordLabel={`EVR ${page.referenceCode}`}
      person={{
        name: page.traineeName,
        subtitle: (
          <span className="flex flex-wrap items-center gap-2">
            <StatusBadge status={page.status} tone={evrStatusTone(page.status)} />
            <LevelBadge level={page.level} />
            <span>{[page.eid, page.position, page.departmentName, page.teamName].filter(Boolean).join(" · ")}</span>
          </span>
        ),
      }}
      actions={memo.available ? <Button variant="outline" size="sm" onClick={memo.download}><IconDownload aria-hidden />Download memo</Button> : null}
      facts={[
        { label: "Sanction", value: page.sanction },
        { label: "Issued", value: page.issuedDate ? shortDate(page.issuedDate) : "" },
        { label: "Signing", value: page.signingState ?? "" },
        { label: "Immediate head", value: page.headName ?? "" },
        { label: "You sign as", value: signerRoleLabel(page.myRole) },
      ]}
      locked={page.status === "Signed"}
      lockMessage={
        <>
          <span className="font-semibold">This EVR is signed.</span>{" "}
          <span className="text-muted-foreground">The immediate head and the trainee have both signed it, so it can no longer change.</span>
        </>
      }
      signatures={{ signatures: signPageSignatures(page), timeline: signPageTimeline(page) }}
    >
      <SignActionPanel page={page} />
      <SignDetailsPanel page={page} />
      <SignMemoPanel memo={memo} />
    </RecordPageShell>
  );
}
