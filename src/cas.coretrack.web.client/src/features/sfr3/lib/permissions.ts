/**
 * The two SFR3 permission strings, spelled exactly as `Sfr3Permissions` on the server (BR-SFR3-001). The server also
 * refuses every caller outside Admin, OM and BPM (403), so holding one of these is necessary, not sufficient.
 */
export const SFR3_PERMISSIONS = {
  /** The dashboard, the two read-only lists, the import history and the unmatched rows. */
  view: "sfr3.view",
  /** Both imports and the unmatched-name link. */
  create: "sfr3.create",
} as const;
