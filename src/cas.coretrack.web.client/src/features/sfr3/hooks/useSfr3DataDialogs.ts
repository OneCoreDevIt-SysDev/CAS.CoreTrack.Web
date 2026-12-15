import { useState } from "react";
import type { Sfr3ImportBatchDetailDto, Sfr3UnmatchedRowDto } from "@features/sfr3/types";

/**
 * The one dialog a data tab shows at a time. The result can come straight from an upload (the answer already holds the
 * batch) or from the history (fetched by id, with a way back); the link opens from the unmatched panel and returns to it.
 */
export type Sfr3DataDialog =
  | { name: "none" }
  | { name: "upload" }
  | { name: "history" }
  | { name: "result"; batchId: number; batch?: Sfr3ImportBatchDetailDto; fromHistory: boolean }
  | { name: "unmatched" }
  | { name: "link"; row: Sfr3UnmatchedRowDto };

const NONE: Sfr3DataDialog = { name: "none" };

export function useSfr3DataDialogs() {
  const [dialog, setDialog] = useState<Sfr3DataDialog>(NONE);

  return {
    dialog,
    close: () => setDialog(NONE),
    openUpload: () => setDialog({ name: "upload" }),
    openHistory: () => setDialog({ name: "history" }),
    openUnmatched: () => setDialog({ name: "unmatched" }),
    /** After an upload: the server's answer is the batch, so nothing is fetched (BR-SFR3-006). */
    showResult: (batch: Sfr3ImportBatchDetailDto) => setDialog({ name: "result", batchId: batch.id, batch, fromHistory: false }),
    /** A past batch from the history: GET api/sfr3/imports/{id}. */
    openBatch: (batchId: number) => setDialog({ name: "result", batchId, fromHistory: true }),
    openLink: (row: Sfr3UnmatchedRowDto) => setDialog({ name: "link", row }),
  };
}

export type Sfr3DataDialogs = ReturnType<typeof useSfr3DataDialogs>;
