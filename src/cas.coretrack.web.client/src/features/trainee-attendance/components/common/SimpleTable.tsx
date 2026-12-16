import { useState, type ReactNode } from "react";
import {
  Table, TableBody, TableCell, TableHead, TableHeader, TableRow,
} from "@shared/components/ui/table";
import { cn } from "@shared/lib/cn";
import { ListPager } from "@features/sfr3/components/imports/ListPager";

export interface SimpleColumn<T> {
  id: string;
  header: ReactNode;
  cell: (row: T) => ReactNode;
  className?: string;
}

interface SimpleTableProps<T> {
  /** The table's accessible name, e.g. "Level events". */
  caption: string;
  columns: readonly SimpleColumn<T>[];
  rows: readonly T[];
  rowKey: (row: T) => string | number;
  emptyMessage: string;
  /** Pages the rows here when set (the tabs' lists are read whole). */
  pageSize?: number;
  /** What the pager counts, e.g. "days". */
  noun?: string;
}

/**
 * A read-only table for lists that arrive whole (the Trainee Detail tabs): no search box, optional paging here.
 * Scrolls sideways inside itself on narrow screens. Tasks 3b/4a reuse it for small lists inside records and dialogs.
 */
export function SimpleTable<T>({ caption, columns, rows, rowKey, emptyMessage, pageSize, noun = "records" }: SimpleTableProps<T>) {
  const [page, setPage] = useState(1);
  const lastPage = pageSize ? Math.max(1, Math.ceil(rows.length / pageSize)) : 1;
  const current = Math.min(page, lastPage); // the rows can shrink under the pager (a filter change)
  const shown = pageSize ? rows.slice((current - 1) * pageSize, current * pageSize) : rows;

  return (
    <div className="space-y-3">
      <div className="rounded-md border">
        <Table aria-label={caption}>
          <TableHeader>
            <TableRow>
              {columns.map((column) => <TableHead key={column.id} className={column.className}>{column.header}</TableHead>)}
            </TableRow>
          </TableHeader>
          <TableBody>
            {shown.length === 0 ? (
              <TableRow>
                <TableCell colSpan={columns.length} className="h-20 text-center text-muted-foreground">{emptyMessage}</TableCell>
              </TableRow>
            ) : (
              shown.map((row) => (
                <TableRow key={rowKey(row)}>
                  {columns.map((column) => <TableCell key={column.id} className={cn(column.className)}>{column.cell(row)}</TableCell>)}
                </TableRow>
              ))
            )}
          </TableBody>
        </Table>
      </div>
      {pageSize && rows.length > pageSize ? (
        <ListPager page={current} pageSize={pageSize} total={rows.length} onPageChange={setPage} noun={noun} />
      ) : null}
    </div>
  );
}
