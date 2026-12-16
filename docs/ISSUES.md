# Issues Register

One place to see every known problem in CoreTrack that is not yet closed: defects, design gaps, places
where CoreTrack differs from the old Ops Portal, data problems, and environment traps met during
development and testing.

This file is an **index**. Each row says what the issue is and where it is written up in detail. The
detail stays in the doc that owns it:

| Kind of detail | Owning doc |
|---|---|
| Business rule, or a question that needs Ralph's decision | `docs/BUSINESS-RULES.md` (rules and "Open questions for Ralph") |
| One module's behaviour, traps, open items | `docs/modules/<module>.md` ("Known gotchas", "Open items") |
| Security finding | `docs/SECURITY-NOTES.md` |
| Decision once made | `docs/adr/` |

## How to use this file

- **Found something?** Add a row here first, with the next `ISS-` number. Numbers are never reused.
  If it needs more than the row can hold, write it up in the owning doc and link it from the row.
- **Test notes do not count as a record.** `.superpowers/sdd/` (plan workspaces, test guides,
  `progress.md`) is gitignored. An issue that is written only there is lost to everyone else; copy it
  here.
- **Closing an issue:** set its status to Resolved or Won't fix, add the date and the commit, ADR or
  decision that closed it, and move the row to "Closed issues" at the bottom. Do not delete it.

**Type** is one of:

| Type | Meaning |
|---|---|
| Defect | The code does not do what the rules say |
| Design gap | The rules themselves are missing, contradictory or unsafe |
| Old-portal difference | CoreTrack behaves differently from the old Ops Portal, deliberately or not |
| Data | The data in the databases is wrong, missing or inconsistent |
| Environment | Local setup, servers, configuration or tooling; not a product problem |
| Deployment | Something that must be true on the server before go-live |

**Status** is one of: Open, Needs decision, Workaround, Resolved, Won't fix.

## Open issues

| ID | Since | Area | Type | Issue | Status | Detail |
|---|---|---|---|---|---|---|
| ISS-002 | 2026-12-09 | Sign-in, local testing | Environment | **Sign-in checks passwords against .3, but CoreTrack's data is on .4.** The identity server (`system.onecoredevit.com`) validates credentials against .3's `cas.super_application`. CoreTrack reads only the `user_id` and `email` claims and looks the user up on .4. A password changed on .4 has no effect, and a test account must exist on .3 with the same login id that .4 maps to an HRIS employee. Options not yet chosen: ask the platform team for a dev identity server on .4; a Development-only sign-in; or swap the grants on your own account on .4 to test another role. | Workaround | `src/CAS.CoreTrack.Infrastructure/Identity/CurrentUser.cs`; `app.CombinedUserInformationView` |
| ISS-003 | 2026-12-09 | Client, local testing | Environment | **Changing the test login in `.env.development.local` still shows the previous user.** `devAutoLogin.ts` skips itself while a valid `accessToken` is in localStorage, and Vite reads `.env` files only when it starts. Workaround: restart `npm run dev`, then delete `accessToken` (and any role-preview entry) in DevTools and reload, or use a private window per role. | Workaround | `src/cas.coretrack.web.client/src/shared/lib/devAutoLogin.ts` |
| ISS-004 | 2026-12-09 | Email | Environment; Deployment | **No email goes out until `Email:From` and `Email:Smtp:Host` are set.** The sender skips the message and logs a warning. Locally, smtp4dev catches all mail (SMTP on port 25, inbox at http://localhost:5000; set up 2026-12-05). The production sender address waits on decision #9. | Workaround (local); Open (production) | Open question (q); `src/CAS.CoreTrack.Infrastructure/Documents/SmtpEmailSender.cs` |
| ISS-005 | 2026-11-26 | Scorecard, Performance Evaluation | Defect (security) | **R21: a hostile Supervisor Comment can make its PDF render for minutes and print raw markup.** It also affects three Performance Evaluation rich fields. Real comments cannot reach it; a deliberately built one can. | Open | `docs/SECURITY-NOTES.md` "Plan 02 residuals" and M3 under "Plan 03 residuals"; `docs/modules/scorecard.md` "Open items" |
| ISS-007 | 2026-11-27 | Deployment | Deployment | **IIS request limit.** Production `maxAllowedContentLength` must be at least 70,000,000 bytes (Coaching attachments). This also covers Scorecard (16 MB), PIP and File Manager (30 MB). Not yet confirmed on the server. | Open | `docs/modules/coaching.md`, `scorecard.md`, `pip.md`, `file-manager.md` preconditions |
| ISS-008 | 2026-12-05 | Visual Studio | Environment | **Visual Studio shows about 200 errors after switching branches while `dotnet build` is clean.** Its IntelliSense cache is stale. Rebuild, or close Visual Studio, delete `.vs`, and reopen. Filter the Error List to "Build Only". The CLI build is the one to trust. | Workaround | — |
| ISS-009 | 2026-12-09 | Deployment, access | Deployment | **Re-run the Team Roster coverage check on .3 after the go-live migration.** Once ISS-001's fix ships, nobody can pick or create a record about an employee with no active roster row. `cas.coretrack` on .3 is not in use yet, so the check was run on .4 only (C1 = 20 unrostered operations employees; C2–C7 = 0). Ralph runs `references/database/Manual/iss001_check_01_RosterCoverage.sql` on .3 after the production migration; C1, C3 and C6 must be 0 or accepted, and C2, C4, C5 and C7 reviewed, before users get the new pickers. | Open | ISS-001; `docs/modules/access.md` "ISS-001 roster coverage"; the script is on branch `fix/iss-001-roster-pickers` until merged |
| ISS-014 | 2026-12-15 | SFR3 Analytics | Old-portal difference | **Dashboard figures differ from the old portal for the same month.** The old portal counted every uploaded copy of a row; CoreTrack counts the current copy only (BR-SFR3-005). Also: the stored `Color` no longer overrides the score band (R9), the default period is not after today, a 9.95 drop reads -9.9 (listed only from -10.0), and Notes KPIs and per-row import rejection are new. Deliberate; recorded so a comparison is not mistaken for a defect. | Open | `docs/modules/sfr3-analytics.md` "Known gotchas"; open questions (bc), (bf), (bg), (bh); the one-month comparison is pending Ralph's live check |
| ISS-015 | 2026-12-15 | SFR3 Analytics | Design gap | **The unmatched-link picker is narrower than the link check.** The picker lists active roster members of a team with a department who are active in HRIS, and never the caller. The link accepts any active `app.EmployeeRosters` row except the caller's own (a self-link answers 409 since the final fix wave, ruling R25). A person on an inactive team or a team without a department can be linked only through the API. Also: two links of the same row at the same moment both pass the "still unmatched" check and the later save wins (accepted, ruling R26; no conditional update on the generic repository). | Needs decision | `docs/modules/sfr3-analytics.md` "Known gotchas", rulings R18, R25, R26; `docs/SECURITY-NOTES.md` "Plan 08 (SFR3) residuals" |
| ISS-017 | 2026-12-16 | Trainee Attendance | Old-portal difference | **Trainee Attendance behaves differently from the old portal's EVR module.** Deliberate, recorded so a side-by-side comparison is not mistaken for a defect: no CWD policy or CWD EVRs (R2); detection only on demand, no daily scheduler (R5); memos rendered on demand, never stored (R6); an out-of-scope EVR answers 404 where the old portal answered 403, and a refused action on a visible EVR answers 409; OM and BPM reach every department where the old Manager role saw only their own; team reach uses the Team Roster where the old module used the HRIS team; the Level 4 alert is branded CoreTrack and shares the old setting `EvrLevel4AlertRecipients`; `evr.note` and `evr.team` are not granted to OM and BPM; HR has no `evr.*` grant (decision #2) where the old HR role read every EVR page. | Needs decision | `docs/modules/trainee-attendance.md` "Carried over vs new"; open questions (f), (bj) to (bv) |
| ISS-019 | 2026-12-17 | Trainee Attendance | Old-portal difference | **The CWD policy is not in CoreTrack.** The old portal also ran a Critical Work Day policy (CWD offenses, CWD EVRs, an all-employee CWD pass in every detection run; old DDL 017 to 021). CoreTrack ports the Training policy only: `evr.Reports` has no policy or offense columns and the spec has no CWD rule (ruling R2). The migration leaves CWD EVRs out and lists them. Production still holds them in the old portal. | Needs decision | `docs/modules/trainee-attendance.md`; open questions (bl), (bw); ISS-017 |
| ISS-020 | 2026-12-17 | Trainee Attendance | Old-portal difference | **There is no Excel export on the Certification Summary.** The old page exported the summary to Excel. CoreTrack has no spreadsheet writer in Infrastructure, and the prototype's row menus do not show an export, so it is deferred (ruling R24). | Open | `docs/modules/trainee-attendance.md` "Pages" and "Known gotchas" |
| ISS-021 | 2026-12-17 | Trainee Attendance | Old-portal difference | **Nothing runs detection by itself.** The old portal ran it daily by a hosted scheduler. CoreTrack has no hosted jobs yet, so detection runs only when an Admin, OM or BPM clicks Run detection (ruling R5). Until then no trainee is enrolled, no EVR draft, Level 4 alert or certification summary appears. | Needs decision | open question (bj); Plan 12 (hosted jobs); `docs/modules/trainee-attendance.md` "Known gotchas" |
| ISS-022 | 2026-12-17 | Data migration | Defect | **A failed migration load can end silently in `Migration/01` to `09`.** Each script's failure handler does `SET NOEXEC ON; THROW;`. After `SET NOEXEC ON` the `THROW` never runs, so a load that fails rolls back and the script reports nothing. Found in Plan 09 while writing `10_EVR_Migration.sql`; out of Plan 09's scope (ruling R19). The scripts may already have been run: their `*_check_*` scripts in `references/database/Manual/` are the evidence that a load happened. Fix in a separate session, one script at a time. | Open | `references/database/Migration/01_App_Migration.sql` to `09_FileManager_Import.sql` only (the `BEGIN CATCH` block at the end of each load); `10_EVR_Migration.sql` already raises before NOEXEC |
| ISS-023 | 2026-12-17 | Trainee Attendance | Old-portal difference | **The Certification Summary period-end filter also hides live trainees.** The server filters every row on the period end; the old portal applied it to finalised rows only. The page therefore has no default date range (ruling R35). | Needs decision | open question (cb); `docs/modules/trainee-attendance.md` "Known gotchas" |
| ISS-024 | 2026-12-17 | Trainee Attendance | Old-portal difference | **Assign to Team no longer pre-fills the team's default lead.** The old dialog filled the employee's lead with the team's default lead. CoreTrack leaves the lead at None, so the employee follows the team default (label "None (team default: X)"). Roster rows decide reach in every module (ADR 0011, BR-ACC-001), and a pinned lead goes stale when the team default changes (ruling R35a). Users who want a fixed lead pick one. | Open | `docs/modules/trainee-attendance.md` "Known gotchas"; BR-EVR-007 |
| ISS-025 | 2026-12-17 | Trainee Attendance | Old-portal difference | **My EVRs lists all the caller's own Issued and Signed EVRs.** The old portal's tab listed only those awaiting the trainee's signature, with an "include signed" switch. CoreTrack lists both so the page matches Home's count (ruling R36); the "To sign" tab shows those awaiting the caller. | Open | `docs/modules/trainee-attendance.md` "Pages"; open question (bs) |
| ISS-026 | 2026-12-17 | Trainee Attendance | Design gap | **Send for signing accepts any external Cc address.** Up to 10 well-formed addresses are accepted, inside or outside the company, and the Signed notice goes to the same list. Limiting Cc to company domains or to employees is a decision first (security review L1, ruling R42). | Needs decision | open question (cd); `docs/SECURITY-NOTES.md` "Plan 09 (EVR) residuals" |
| ISS-027 | 2026-12-17 | Trainee Attendance | Design gap | **Team Roster writes keep no before-and-after history.** Trainee Attendance is the first in-app writer of `app.EmployeeRosters` and `app.RosterTeams`, which decide team reach in every module (ADR 0011), yet a change to a team or an assignment keeps no record of the earlier values. A history table is a schema change, so it needs its own plan (security review L7, ruling R42). | Open | `docs/SECURITY-NOTES.md` "Plan 09 (EVR) residuals"; BR-EVR-007 |
| ISS-028 | 2026-12-17 | Trainee Attendance | Deployment | **A long detection run can outlast the IIS request timeout.** With IIS out-of-process hosting the ASP.NET Core Module waits 120 seconds by default (`requestTimeout`), then answers 502 to the browser. The run itself goes on and finishes, because it runs on `CancellationToken.None`, so a click that shows an error may still have completed. Check on dev with a full trainee list: time a run, then confirm the run appears in the run history after a timeout. Raise `requestTimeout` in `web.config` if runs are long. | Open | `docs/modules/trainee-attendance.md` "Known gotchas" |

## Undecided open questions

One line per open question in `docs/BUSINESS-RULES.md` that has no decision yet. Read the full text
there, and record the decision there; then remove the line here.

| Q | Area | Rule | Needs deciding |
|---|---|---|---|
| (a) | Access | BR-ACC-001 | Senior Team Lead sub-team and effective-lead definitions; see ISS-001 |
| (b) | Access | BR-ACC-004 | Refuse edit and delete of a record about yourself, not only create? |
| (c) | Access | BR-PIP-005, BR-ACC-001 | A creator stops seeing a record once its subject leaves their reach (the old portal kept it visible) |
| (d) | Access | BR-ACC-001 | An HR-only user cannot open their own records without the AGENT access type |
| (e) | Permissions | — | Email permissions for DL, STL and TL are missing from the matrix |
| (f) | Trainee Attendance | — | `evr.note` / `evr.team` for OM and BPM withheld |
| (g) | Dashboards | — | Does "Last 3 months" mean two full months plus the current month? |
| (h) | Access | BR-ACC-003 | A demoted ex-senior stays hidden by the senior-staff overlay |
| (i) | Home | BR-ACC-007 | Count definition; "—" for modules not built yet |
| (l) | Home | BR-ACC-001 | Should HR-only callers see the Home tiles at all? |
| (n) | Home | — | Wording of Recent Activity when someone other than the subject acted |
| (o) | Scorecard | BR-SCR-002 | Keep a LATE row whose duration is empty? |
| (p) | Scorecard | BR-SCR-003 | Hide the SFR3 cards on the acknowledgement page? |
| (q) | Scorecard | BR-SCR-004 | Recipients of the signed-scorecard email; sender address (decision #9) |
| (r) | Scorecard | BR-SCR-001 | 409 instead of the old 403 for an edit refused after signing |
| (s) | Scorecard | BR-SCR-003 | The employee can see the SFR3 cards on the detail page and in the PDF while Pending |
| (t) | Scorecard | BR-SIG-008 | Names and Business Unit read live from HRIS, not frozen |
| (u) | Scorecard | BR-SCR-003 | Default department 19 is applied per source |
| (v) | Performance Evaluation | BR-PEV-002 to 004 | Old scoring rules kept as they are |
| (w) | Performance Evaluation | BR-PEV-009 | The default template is a hard-coded TemplateId 1 |
| (x) | Performance Evaluation | BR-PEV-011 | HR scope uses the stored department, other reach uses the current one |
| (y) | Performance Evaluation | BR-PEV-001 | Section weights need not add up to 100 (template screen must validate) |
| (z) | Coaching | BR-CCH-003 | Files attached to migrated logs are not in the CoreTrack file store |
| (aa) | Coaching | — | Was `05_Coaching_Migration.sql` run on dev? |
| (ab) | Coaching | BR-CCH-003, 004, 007 | Cap of 5 PDFs; 409 refusals; other confirmations |
| (ac) | Coaching | BR-ACC-001, 002 | HR has the My Records menu row but no coaching permission |
| (ad) | Coaching | BR-CCH-003 | One PDF layout for every template |
| (ae) | PIP | BR-PIP-001 | Review length counts the end date (inclusive) |
| (ag) | PIP | BR-PIP-005 | Migrated check-ins hold login user ids, not HRIS employee ids |
| (ah) | PIP | BR-PIP-005, 008 | New PIP edit and check-in delete (the old portal had neither) |
| (ai) | PIP | BR-PIP-005 | Limit of 26 check-ins per PIP |
| (aj) | PIP | BR-PIP-001 | L1 and L2 Manager must come from the managers picker |
| (ak) | PIP | BR-SIG-002, BR-PIP-005 | An edit keeps the earlier signature and keeps no history of the change |
| (al) | PIP | — | CSV export dropped from the dashboard? |
| (am) | Policies | BR-POL-001, BR-ACC-001 | HR's Policies access (the register says full, decision D2 says none) |
| (an) | File Manager | BR-FMG-002 | Accept every seeded file type, or PDF only? |
| (ao) | Policies | BR-POL-003 | Files of migrated documents are not in the CoreTrack file store |
| (ap) | Policies | BR-POL-005, 004 | Migrated acknowledgements may hold login user ids |
| (aq) | Policies | BR-POL-006 | "Management" is the only required signer when no role map exists |
| (ar) | Policies | BR-POL-001 | Department Lead on a multi-department document; see ISS-006 |
| (at) | File Manager | BR-FMG-004 | PDF viewer frame is not sandboxed (accepted with conditions) |
| (au) | Policies | BR-POL-002 | Publish pickers exclude the caller and OM peers |
| (av) | OVR | BR-OVR-001 | Refuse offense items and sanctions the cascade would not offer |
| (aw) | OVR | BR-OVR-002 | Which fields are required |
| (ax) | OVR | BR-OVR-002, 003 | Stricter required write-ups than the old form |
| (ay) | OVR | BR-OVR-003 | Label of the fourth write-up |
| (ba) | OVR | BR-OVR-006 | Settings screen maintains the cascade maps |
| (bb) | OVR | BR-OVR-008 | Decision #26 (live sanction list) unanswered |
| (bj) | Trainee Attendance | BR-EVR-003, 005 | Detection runs on demand only; the old daily scheduler is not ported (Plan 12) |
| (bk) | Trainee Attendance | BR-EVR-002, 004 | Memo rendered on demand; migrated memo paths ignored; issue gate kept? |
| (bl) | Trainee Attendance | BR-EVR-003 | CWD policy out of scope; old CWD EVRs have no home in the schema |
| (bm) | Trainee Attendance | BR-EVR-001 | HR: spec says view only, grants (D2) give none, old portal gave read-only |
| (bn) | Trainee Attendance | BR-EVR-001 | OM and BPM reach all records; the old portal limited them to their department |
| (bp) | Trainee Attendance | BR-EVR-003 | `DraftOnSameLevelOccurrence` is stored but never read |
| (br) | Trainee Attendance | BR-EVR-004, 002, 001 | Head is whoever is named; team lead cancels Issued only; effective-lead reach |
| (bs) | Trainee Attendance | BR-ACC-007 | What an EVR adds to Home's "Awaiting your signature" |
| (bt) | Trainee Attendance | BR-EVR-001 | Agent reach; senior-staff overlay and no-self-records not applied to EVRs |
| (bu) | Trainee Attendance | BR-EVR-002, 005 | Cancel "at any step"; Level 4 recipients shared with the old portal |
| (bv) | Trainee Attendance | BR-EVR-001, 007 | Team reach and filters use the Team Roster, not the HRIS team |
| (bw) | Trainee Attendance | BR-EVR-004 | CWD EVRs share the EVR-/DRAFT- number series; reserve their maxima or accept |
| (bx) | Trainee Attendance | BR-EVR-006 | Migration `ReplaceSchemaSeed` flag: keep the seeded rule set v1 or load the old sets |
| (by) | Trainee Attendance | BR-EVR-004 | The Signed notice carries no memo attachment |
| (bz) | Trainee Attendance | BR-EVR-004 | A failed signing e-mail answers 200 with a warning, not 409 |
| (ca) | Trainee Attendance | BR-EVR-004 | What "has a CoreTrack login" means |
| (cb) | Trainee Attendance | BR-EVR-003 | Certification period-end filter also hides live trainees |
| (cc) | Trainee Attendance | BR-EVR-004 | A chosen head must be the default head or someone in reach (R37); the old portal allowed any active employee |
| (cd) | Trainee Attendance | BR-EVR-004 | Allow external Cc addresses, or limit Cc to company domains or employees; see ISS-026 |

Decided and not listed: (j), (k), (m), (af), (az), (bo) and (bq) (rulings R11 and R12, see `docs/BUSINESS-RULES.md`).

## Closed issues

| ID | Closed | Issue | How it was closed |
|---|---|---|---|
| ISS-018 | 2026-12-16 | **Removing an employee from their team and assigning them again dropped their SFR3 name link** (Trainee Attendance, SFR3 Analytics; design gap; found 2026-12-16 in Plan 09 Task 2d). Remove from Team is soft, so the removed `app.EmployeeRosters` row kept its `EmployeeSystemName`, but the new row started with none, and the SFR3 import matches active rows only. | **Resolved** 2026-12-16 by ruling R28 (commit `fix(evr): reassign keeps the SFR3 system name`): Assign carries the name over from the employee's most recent removed row unless an active row now holds it (`UX_EmployeeRosters_EmployeeSystemName_Active`). BR-EVR-007 updated; tests `BR_EVR_007_reassign_*`. |
| ISS-016 | 2026-12-16 | **SFR3 docs said an Admin preview can still read SFR3 Analytics** (SFR3 Analytics; doc defect; found 2026-12-16 while writing the manual test cases). A preview is only ever Agent or HR Personnel (ADR 0007), its permissions are that type's grants intersected with the Admin's, and neither type holds `sfr3.view`: reads answer 403, and imports or links answer 409 "Preview is read-only" (`PreviewReadOnlyMiddleware` runs before `[HasPermission]`). | **Resolved** 2026-12-16: BR-SFR3-001, the module doc's acceptance line and Ralph's test guide (step 2.3) corrected. No code change: the code was already right. Manual test case SFR3-006 tests the real behaviour. |
| ISS-012 | 2026-12-15 | **Downloaded policy copies kept risky Word field codes** (INCLUDEPICTURE, INCLUDETEXT, LINK, DDE/DDEAUTO and the like) that make Word fetch a file, leak the Windows login hash or offer to run a program when an employee opens the copy (Policies; design gap; raised 2026-12-04; open question (as)). | **Resolved** 2026-12-15 by Ralph's decision to strip at stamping. Merged to local main at `f50d199` (branch `fix/iss-012-strip-field-codes`: `fd717d6`, `67bd106`, `4929bb0`): `PolicyFieldSanitizer` keeps a field only when its instruction can be judged and its first word is on an allowlist (PAGE, DATE, TOC, HYPERLINK, MERGEFIELD and the like); every other field keeps only its displayed text, in the body, headers, footers, notes, comments and glossary; `w:updateFields`, `w:mailMerge`, `w:dirty` and form-field macros are removed; linear time. The stored original is unchanged. Two independent reviews (the second found no bypass). Accepted residual: embedded plain `.xlsx` is not inspected inside (`docs/SECURITY-NOTES.md`). |
| ISS-010 | 2026-12-15 | **Policies used HRIS teams** for its Business Unit picker and document targeting while every other module used the Team Roster (Policies; design gap; raised 2026-12-10; ADR 0011 decision 8). | **Resolved** 2026-12-15 by Ralph's decision to freeze existing HRIS-team targets to specific employees. Merged to local main: `e86f821` (server: roster pickers under `ScopePolicies.Policy`, Business Unit targets are roster team ids checked against the picker, required set by roster membership, roster names on badges and summary; `ScorecardDropdownService` deleted), `e60229a` (`Manual/pol_align_2_TeamTargetsToEmployees.sql` one-time freeze with backup table and `TeamIdSource = Roster` marker; `Migration/08_Policy_Migration.sql` freezes old-portal team rows at load), `1a1da18` (client Department → Business Unit → Employees picker). Plan `docs/superpowers/plans/2026-12-15-iss-010-iss-012-policies.md`. **Ralph runs `pol_align_2` on .4 before testing** (before any new Business Unit target is created). |
| ISS-013 | 2026-12-15 | **Three gaps in the Policies `.docx` inspector** (Policies; defect, security; raised 2026-12-04 at the CT-06 final re-review, until now only in the gitignored CT-06 `progress.md`): (R1) an internal relationship to a missing part passed and gave a 500 at preview; (R2) a second, case-variant `[Content_Types].xml` passed and the stamper returned an unstamped copy; (R3) the 1,000-entry limit was checked only after `ZipArchive` had built every entry. Also a stale `PurgeFolder` comment in `FileManagerController`. | **Resolved** 2026-12-15 on branch `fix/ct06-inspector-followups`, merged to local main: the inspector refuses internal relationships (other than hyperlinks) whose target is not an entry, duplicate part names ignoring case, and more than 1,000 entries read from the End Of Central Directory record and the raw central headers before enumeration. Tests `CT06_R1_*`, `CT06_R2_*`, `CT06_R3_*`; `docs/SECURITY-NOTES.md` Plan 06. |
| ISS-006 | 2026-12-15 | **Add Employees skip reasons told a Department Lead whether an employee outside their department acknowledged a multi-department document** (Policies; defect, security; raised 2026-12-04 at the CT-06 final review; it reached `origin/main` with the CT-06 merge). The `outside_department` check ran after `already_acknowledged` and `already_assigned`. | **Resolved** 2026-12-15 on branch `fix/iss-006-policy-skip-reason-order`, merged to local main: for a caller without All reach, `outside_department` is now checked right after an unknown id, before the inactive, acknowledged and assigned checks (`PolicyService.AddEmployeesAsync`). Test `ISS_006_add_employees_never_tells_a_department_lead_about_another_departments_employee`; BR-POL-004 and `docs/modules/policies.md` updated. Open question (ar) (confirm the DL narrowing itself) stays open. |
| ISS-011 | 2026-12-11 | **The production build shipped no app font** (Client; defect; raised 2026-12-11). Fonts were pulled in with `@import "@fontsource-variable/…"` inside `src/index.css`. Inlined there, the package's relative `url(./files/*.woff2)` no longer resolves, so `npm run build` warned "didn't resolve at build time", copied no `.woff2` into `dist/`, and the deployed client fell back to the browser's default sans. Dev was unaffected, which hid it. The DM Sans and Playfair Display `@import`s in `index.css` have the same flaw; they are harmless only because nothing renders in those fonts (the `.theme` block naming them is never applied). | **Resolved** 2026-12-11 together with the switch from Inter to **Albert Sans** (the old Ops Portal's font): the app font is imported from `src/main.tsx`, so Vite emits the `.woff2` files under `/cas/coretrack/assets/`. Working tree, not yet committed. Any future font must be imported the same way. |
| ISS-001 | 2026-12-10 | **Two sources defined teams: reach used the Team Roster, the pickers used HRIS** (Access, all modules; design gap; raised 2026-12-09). The Business Unit dropdown, dashboard Business Unit filter and the "Business Unit" on records used HRIS teams while Team Lead / Senior Team Lead reach used `app.EmployeeRosters` / `app.RosterTeams`. Roster and HRIS team ids are unrelated numbers that overlap; nothing may join them. (The old portal's four-way `TeamScope` was unpushed local work, not old-portal behaviour.) | **Resolved** for Scorecard, Performance Evaluation, Coaching, PIP and OVR: ADR 0011 (Accepted), BR-ACC-010, BR-OVR-002 amended; merged to local main at `47eafdb` (branch `fix/iss-001-roster-pickers`, from `7618c8b`; not pushed). Pickers, dashboard filter and record display read the roster; creates about unrostered employees are refused (409); dev live check passed 2026-12-10 (`docs/RUNTIME-ACCEPTANCE.md`). Ralph accepted the 20 unrostered active employees on .4 for the merge; they are to be rostered before go-live (re-count on .3: ISS-009). Policies continues as **ISS-010**. |
