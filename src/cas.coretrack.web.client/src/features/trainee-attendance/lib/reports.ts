/**
 * EVR status and signing-state colours (old utils/evrActions STATUS_VARIANT and utils/evrSigning SIGNING_VARIANT, on
 * the CoreTrack tones). Pure. Task 3b's Violation Reports reuse these, so one EVR reads the same everywhere.
 */
import type { StatusTone } from "@shared/coretrack/lib/status";

const STATUS_TONE: Record<string, StatusTone> = {
  "Draft Ready": "neutral",
  Approved: "info",
  Issued: "warning",
  Signed: "success",
  Cancelled: "neutral",
};

const SIGNING_TONE: Record<string, StatusTone> = {
  "Not sent": "neutral",
  "Awaiting head": "warning",
  "Awaiting trainee": "warning",
  Signed: "success",
};

export const evrStatusTone = (status: string): StatusTone => STATUS_TONE[status] ?? "neutral";
export const signingStateTone = (state: string): StatusTone => SIGNING_TONE[state] ?? "neutral";
