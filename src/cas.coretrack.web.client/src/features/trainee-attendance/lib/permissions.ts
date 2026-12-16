import type { EvrCapabilitiesDto } from "@features/trainee-attendance/types";

/**
 * The ten EVR permission strings, spelled exactly as `EvrPermissions` on the server (BR-EVR-001; design §3.1: the
 * same strings on the server and the client). The `<Can>` / `PermissionGuard` checks use these.
 */
export const EVR_PERMISSIONS = {
  /** Tracker, Trainee Detail, Violation Reports, Certification Summary, rule sets. */
  view: "evr.view",
  /** Add, remove (Excluded) and extend a trainee. */
  enrol: "evr.enrol",
  /** Run detection and read the runs. */
  detect: "evr.detect",
  /** Manual EVR, override, memo, signing requests, mark reviewed. */
  edit: "evr.edit",
  /** Approve, issue, revert and cancel. */
  approve: "evr.approve",
  /** EVR notes and trainee remarks. */
  note: "evr.note",
  /** Team Violation Reports. */
  team: "evr.team",
  /** Roster and Team Roster (Admin, OM, BPM; ruling R27). */
  roster: "evr.roster",
  /** A new rule set version; recompute a certification summary. */
  settings: "evr.settings",
  /** My EVRs, the sign page, signing as head or trainee. */
  acknowledge: "evr.acknowledge",
} as const;

export type EvrPermission = (typeof EVR_PERMISSIONS)[keyof typeof EVR_PERMISSIONS];

/** Which capability flag answers for which permission (GET api/evr/trainees/permissions). */
export const CAPABILITY_FOR: Record<EvrPermission, keyof EvrCapabilitiesDto> = {
  "evr.view": "canView",
  "evr.enrol": "canEnrol",
  "evr.detect": "canDetect",
  "evr.edit": "canEdit",
  "evr.approve": "canApprove",
  "evr.note": "canNote",
  "evr.team": "canTeam",
  "evr.roster": "canRoster",
  "evr.settings": "canSettings",
  "evr.acknowledge": "canAcknowledge",
};
