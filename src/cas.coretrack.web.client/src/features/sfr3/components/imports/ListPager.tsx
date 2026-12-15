import { Button } from "@shared/components/ui/button";

interface ListPagerProps {
  page: number;
  pageSize: number;
  /** recordsFiltered from the server. */
  total: number;
  onPageChange: (page: number) => void;
  /** What is counted, e.g. "imports". */
  noun: string;
}

/** The DataTable pager for the server-paged lists inside the dialogs (rows there are stacked, not table columns). */
export function ListPager({ page, pageSize, total, onPageChange, noun }: ListPagerProps) {
  const lastPage = Math.max(1, Math.ceil(total / pageSize));
  const from = total === 0 ? 0 : (page - 1) * pageSize + 1;
  const to = Math.min(page * pageSize, total);
  return (
    <div className="flex flex-wrap items-center justify-between gap-2 text-sm text-muted-foreground">
      <span className="tabular-nums">{total === 0 ? `No ${noun}` : `Showing ${from}–${to} of ${total}`}</span>
      {lastPage > 1 ? (
        <div className="flex items-center gap-2">
          <Button type="button" variant="outline" size="sm" disabled={page <= 1} onClick={() => onPageChange(page - 1)}>Previous</Button>
          <span className="tabular-nums">Page {page} of {lastPage}</span>
          <Button type="button" variant="outline" size="sm" disabled={page >= lastPage} onClick={() => onPageChange(page + 1)}>Next</Button>
        </div>
      ) : null}
    </div>
  );
}
