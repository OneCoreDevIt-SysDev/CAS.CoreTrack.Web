import { useEffect, useMemo } from "react";
import { saveBlob } from "@shared/coretrack/lib/download";
import { evrApi } from "@features/trainee-attendance/api";
import { useMemoDownload } from "@features/trainee-attendance/hooks/useMemoDownload";
import { memoVersion } from "@features/trainee-attendance/lib/signPage";
import { useEvrSignMemo } from "@features/trainee-attendance/queries";
import type { EvrSignPageDto } from "@features/trainee-attendance/types";

/**
 * The sign page's memo (GET api/evr/signing/{id}/memo, rendered on demand, ruling R6): fetched through the
 * authenticated client and shown from a blob URL, as the old MemoPreview and File Manager's viewer do. The bytes are
 * retyped as application/pdf here, never trusted from the response, so the frame can only ever hold a PDF. Download
 * saves the bytes already loaded, or fetches them when the preview has not loaded.
 */
export function useSignMemo(page: EvrSignPageDto) {
  const query = useEvrSignMemo(page.reportId, memoVersion(page), page.memoAvailable);
  const fetchAndSave = useMemoDownload((id) => evrApi.downloadSignMemo(id));
  const url = useMemo(() => (query.data ? URL.createObjectURL(new Blob([query.data.blob], { type: "application/pdf" })) : null), [query.data]);
  useEffect(() => () => {
    if (url) URL.revokeObjectURL(url);
  }, [url]);

  function download() {
    if (query.data) saveBlob(query.data.blob, query.data.fileName ?? `${page.referenceCode}.pdf`);
    else void fetchAndSave(page);
  }

  return { query, url, download, available: page.memoAvailable };
}

export type SignMemo = ReturnType<typeof useSignMemo>;
