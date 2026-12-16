import { useState } from "react";
import { IconExternalLink, IconFileDownload } from "@tabler/icons-react";
import { useNavigate } from "react-router-dom";
import type { RowAction } from "@shared/coretrack/components/RowActionsMenu";
import { useDataTable } from "@shared/hooks/useDataTable";
import { evrApi } from "@features/trainee-attendance/api";
import { useMemoDownload } from "@features/trainee-attendance/hooks/useMemoDownload";
import { EVR_PERMISSIONS } from "@features/trainee-attendance/lib/permissions";
import { defaultMyEvrsTab, searchMyEvrs, type MyEvrsTab } from "@features/trainee-attendance/lib/myEvrs";
import { signPath } from "@features/trainee-attendance/lib/paths";
import { sortRows } from "@features/trainee-attendance/lib/tracker";
import { useEvrsToSign, useMyEvrs } from "@features/trainee-attendance/queries";
import type { EvrMyReportDto } from "@features/trainee-attendance/types";

const PAGE_SIZE = 10;

/** One tab's list: search, sort (newest issued first) and paging over rows that arrive whole. */
function useList(rows: readonly EvrMyReportDto[]) {
  const table = useDataTable({ defaultSort: "issuedDate", defaultDirection: "desc", defaultPageSize: PAGE_SIZE });
  const sorted = sortRows(searchMyEvrs(rows, table.request.search ?? ""), table.sortColumn, table.sortDirection);
  const start = (table.page - 1) * table.pageSize;
  return {
    table,
    pageRows: sorted.slice(start, start + table.pageSize),
    total: sorted.length,
    onSearch: (value: string) => { table.setSearch(value); table.onPageChange(1); },
  };
}

/**
 * State and data behind My EVRs (old EmployeeEvrDashboard.jsx). "My EVRs" is GET api/evr/signing/my: the caller's own
 * Issued and Signed EVRs (ruling R13 (bt)), every one listed, so the page agrees with Home's Attendance EVR count.
 * "To sign" is GET api/evr/signing/to-sign: the EVRs waiting on the caller as the named head (an HRIS head may hold no
 * evr.team) or as trainee after the head; "Include EVRs I already signed" adds the rest. Each row opens the sign page.
 */
export function useMyEvrsPage() {
  const navigate = useNavigate();
  const [chosenTab, setTab] = useState<MyEvrsTab | null>(null);
  const [includeSigned, setIncludeSigned] = useState(false);
  const mine = useMyEvrs();
  const toSign = useEvrsToSign(includeSigned);
  const mineList = useList(mine.data ?? []);
  const toSignList = useList(toSign.data ?? []);
  const openMemo = useMemoDownload((id) => evrApi.downloadSignMemo(id));
  const loaded = mine.isSuccess && toSign.isSuccess;

  const actionsFor = (row: EvrMyReportDto): RowAction[] => [
    {
      id: "open", label: "Open EVR", icon: IconExternalLink, readonly: true, permission: EVR_PERMISSIONS.acknowledge,
      onSelect: () => void navigate(signPath(row.reportId)),
    },
    {
      id: "memo", label: "Download Memo", icon: IconFileDownload, readonly: true, permission: EVR_PERMISSIONS.acknowledge,
      when: row.memoAvailable, onSelect: () => openMemo(row),
    },
  ];

  return {
    mine, toSign, mineList, toSignList, actionsFor, includeSigned,
    /** The switch lives on the To sign tab, so using it keeps that tab open. */
    toggleIncludeSigned: () => {
      setTab("to-sign");
      setIncludeSigned((on) => !on);
    },
    /** Until the user picks a tab, the one the lists suggest once both have loaded. */
    tab: chosenTab ?? (loaded ? defaultMyEvrsTab(mine.data ?? [], toSign.data ?? []) : "mine"),
    setTab,
  };
}

export type MyEvrsPage = ReturnType<typeof useMyEvrsPage>;
