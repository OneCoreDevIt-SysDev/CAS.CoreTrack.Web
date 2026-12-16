# Trainee Attendance (EVR)

## Purpose

Trainee Attendance watches the attendance of operations trainees through their 90-day certification
window and raises a formal Employee Violation Report (EVR) when a trainee reaches a higher level of the
OPS Training EVR Policy (absences, tardiness count, late minutes). Admin, OM and BPM enrol trainees, run
detection, approve and issue EVRs and maintain the Team Roster; the trainee's immediate head and then the
trainee sign each issued EVR; team leads see and cancel the Issued EVRs of their team; HR is e-mailed when
a trainee reaches Level 4; every trainee ends with a frozen certification summary.

Plan 09 (CT-09). Prototype: `docs/superpowers/specs/2026-11-20-coretrack/prototype-reference.md`
section 2, "Trainee Attendance (EVR)". Spec: `business-rules-reference.md` section 8 (BR-EVR-001 to
BR-EVR-008). Schema: `references/database/Current/evr_tables.sql` (15 `evr` tables, ADR 0008; design in
`references/database/Sql/EVR_Attendance_Schema.sql`) and the two HRIS views `app.ShiftAttendanceLogsView`
and `app.TraineeEmployeeView`.

An EVR is not an OVR. The OVR (`docs/modules/ovr.md`, `api/violation-reports`) is a supervisor's report of
a rule breach with ticked violations and sanctions; an EVR is derived by the system from attendance and
follows its own five states (no Pending or Completed). The menu label "Violation Reports" under Trainee
Attendance is the EVR list, at `api/evr/reports`.

## Carried over vs new

Old portal paths are under `C:\Users\Ralph.Magat\repos\core-ops-portal` (read only). Server:
`Core.Agile.OpsPortal.Web.Server` (`Controllers/Evr*.cs`, `Controllers/Roster*.cs`,
`Controllers/EmployeeRostersController.cs`, `Core/Helpers/EvrAttendance/*`,
`Persistence/Applications/Evr*.cs`, `Persistence/Repositories/Evr*.cs`). Client:
`cas.opsportal.web.client/src/features/evr_attendance`. DDL history: `database/evr_attendance/001` to `016`
(`017` to `021` are the CWD policy, out of scope).

Carried over (verified in the old code; details and line numbers are in the rules):

- The five states and the nine permitted moves (BR-EVR-002; `EvrStatusMachine.cs:7-21`).
- Detection: 90-day window, settlement days, grace minutes, one result per shift date, the three counters,
  highest level wins, score by level (BR-EVR-003, BR-EVR-006; `EvrRules.cs`, `EvrReconciler.cs`).
- One EVR per live level event, skipped and superseded levels, correction handling (BR-EVR-003;
  `EvrDraftPlanner.cs`).
- Draft and permanent numbering, the Approver, Head and Trainee signatures and the signing request flow
  (BR-EVR-004; `EvrReferenceCode.cs`, `EvrSigningRules.cs`).
- The same-day Level 4 alert e-mail (BR-EVR-005; `EvrLevel4Alert.cs`, `EvrLevel4AlertService.cs`).
- Rule set versions and their validation (BR-EVR-006; `EvrRuleSetValidator.cs`).
- Team Roster teams and assignments (BR-EVR-007; `TeamRosterRules.cs`, `RosterTeamService.cs`,
  `EmployeeRosterService.cs`) and the view-only Roster page (`RosterService.cs`).
- Remove from Tracker is a status, not a delete; no EVR record is deleted (BR-EVR-008).
- The certification summary (export deferred, ruling R24) and Admin recompute (`EvrCertificationService.cs`), the trainee
  remarks, the extension of training (up to 90 days at a time) and the memo content (`EvrMemoContent.cs`).

New or changed in CoreTrack:

- Rule sets can be mapped to a campaign (`evr.DepartmentRuleSetMap`, BR-EVR-006, label N).
- Rosters are the shared `app.RosterTeams` and `app.EmployeeRosters` (BR-EVR-007, label N; ADR 0011).
- Record scope by ADR 0006: an EVR outside the caller's scope answers 404 (the old portal answered 403), a
  refused action on a visible EVR answers 409.
- OM and BPM reach every department (the old Manager role saw their own; open question (bn)). Team reach
  is the Team Roster (the old module used the HRIS team; open question (bv)).
- Permissions are the `evr.*` grants of `App_Menus_And_Grants.sql`. OM and BPM do not hold `evr.note` or
  `evr.team` (open question (f)); HR holds none (open question (bm)).
- The memo PDF is rendered on demand through `IPdfRenderer` and never stored (ruling R6; open question (bk)).
- Detection runs on demand only; the daily scheduler is not ported (ruling R5; open question (bj)).
- Out of scope: the CWD policy (ruling R2; open question (bl)).
- The Level 4 mail is branded CoreTrack and goes through `IEmailSender` (ruling R4).

The differences are summarised for comparison testing in `docs/ISSUES.md` (ISS-017).

## Main entities

Schema `evr` (15 tables). Times are Manila time (ADR 0009); `*By` columns hold the HRIS employee id
(ADR 0010).

- Rules: `RuleSets` (Version, EffectiveDate, GraceMinutes, SettlementDays, ScoreWeightPercent,
  DraftOnSameLevelOccurrence, IsActive), `RuleLevels` (Level, MinAbsences, MinLateCount,
  MinLateMinutesExclusive, ScorePercent, SanctionName, CertificationEffectText),
  `DepartmentRuleSetMap` (DepartmentId, RuleSetId).
- Detection: `DetectionRuns` (one `Running` row at a time, `UX_DetectionRuns_SingleRunning`; counts of
  trainees, events and drafts; `ErrorsJson`).
- Trainees: `Enrolments` (EmployeeId, WindowStart, WindowEnd, PeriodEndDate, EndReason, RuleSetId,
  Source Auto or Manual, Status Active, Excluded or Completed, Reason; unique per employee and start date),
  `TraineeStatuses` (current counters, CurrentLevel, HighestLevelReached, score), `TraineeRemarks`.
- Detection results: `Occurrences` (one Absence or Late per enrolment and shift date), `LevelEvents`
  (Level, PreviousLevel, SkippedLevels, trigger counters, occurrence dates, Status Pending, Consumed,
  NeedsReview or Withdrawn, `AlertSentAt`; one live event per level).
- Reports: `Reports` (the EVR: code, trainee and level snapshots, counters, score, sanction and optional
  override, manual flag and justification, Status, NeedsReview, approval and cancellation columns, memo
  columns, `RowVersion`), `SigningRequests` (one Active per EVR), `ReportSignatures` (one per role),
  `ReportNotes`.
- Certification: `CertificationSummaries` (one per enrolment, frozen).
- Audit: `Histories` (EntityType Enrolment, Evr or RuleSet; action and detail JSON).
- Read-only HRIS views: `app.ShiftAttendanceLogsView` (`VwEvrShiftAttendanceLog`),
  `app.TraineeEmployeeView` (`VwEvrTraineeEmployee`). Shared: `app.RosterTeams`, `app.EmployeeRosters`.

Not in the schema (and so not built): any policy, CWD offense, offense number, department or team column
on a report.

## Lifecycle

### The EVR state machine (BR-EVR-002)

| # | From | To | Action | Who (permission) |
| --- | --- | --- | --- | --- |
| 1 | Draft Ready | Approved | Approve (with Approver signature; assigns `EVR-` number once) | `evr.approve` |
| 2 | Draft Ready | Cancelled | Cancel (reason) | `evr.approve` |
| 3 | Approved | Issued | Issue (needs memo Generated) | `evr.approve` |
| 4 | Approved | Cancelled | Cancel (reason) | `evr.approve` |
| 5 | Approved | Draft Ready | Revert to Draft (reason) | `evr.approve` |
| 6 | Issued | Signed | Trainee signs, after the head | `evr.acknowledge` (the trainee only) |
| 7 | Issued | Cancelled | Cancel (reason); a team lead of the trainee may cancel only here | `evr.approve`, `evr.team` |
| 8 | Issued | Draft Ready | Revert to Draft (reason) | `evr.approve` |
| 9 | Signed | Cancelled | Cancel (reason) | `evr.approve` |

Any other move is 409 "An EVR in status '{status}' cannot be approved / issued / reverted / cancelled."
Cancelled is terminal. A Signed EVR cannot revert. Approve is also refused while the EVR needs review
(BR-EVR-002).

Move 2 is also made by detection, acting as the system actor, for a `DRAFT-` draft that a higher level
supersedes or a correction withdraws: it needs neither `evr.approve` nor a user reason (the `CancelReason` is
"Superseded by Level N" or "Withdrawn by detection"; BR-EVR-003, ruling R11). Detection makes no other move.

Side effects: Approve marks the level event Consumed and sets `ApprovedBy`, `ApprovedAt`; Revert returns the
event to Pending, removes the Approver signature, voids an Active signing request with its Head and Trainee
signatures, and before any signature row is removed (revert or void) writes an `evr.Histories` row recording
its signer, role and time (the table has no `IsDeleted` and its key is unfiltered, so the row must go for
re-signing; ruling R11). Revert also clears the approval date, issue date and memo state, keeps the `EVR-` number; Cancel of an Issued
EVR voids an Active signing request the same way and, when the event is still Pending, marks it Consumed so
the level is never drafted again.

### Signing flow (BR-EVR-004)

1. Approve: the approver signs (role Approver); the permanent number is assigned.
2. Issue: the issue date is set (today, Manila); the memo is re-rendered with it.
3. Send for signing (Issued only): `evr.edit` picks or accepts the default head (the trainee's Team Roster
   team lead, else the HRIS immediate superior), optional Cc addresses (at most 10, valid, de-duplicated). A
   signing request becomes Active; the head is e-mailed.
4. The head signs (role Head). The trainee is e-mailed.
5. The trainee signs (role Trainee), with an optional explanation of at most 2,000 characters. The EVR
   becomes Signed, the request Completed, and the sender of the request (Cc the request's Cc list) is e-mailed a Signed notice, with no memo attached.
6. Resend (head until signed, then trainee), Void (reason, at most 500 characters) and Mark reviewed
   (`evr.edit`) are the other signing actions. Bulk limits: Approve many 10, Send for signing many 10,
   team Sign many 10, team Cancel many 10 (each renders a memo).

Derived signing state shown on screens, never stored: Not sent, Awaiting head, Awaiting trainee, Signed
(`EvrSigningState.For`).

### Enrolment lifecycle

Active, then Completed (finalised: certification summary frozen) or Excluded (removed from the Tracker with a
reason). A manual add of an Excluded row reinstates it. Extend moves `WindowEnd` out by 1 to 90 days, per
extension, only for an Active enrolment whose period has not ended early. The Tracker shows Finalising for an
Active enrolment past its period end (derived, never stored).

## Detection overview

Detection is run on demand (`evr.detect`; trigger `Manual`; ruling R5). One run (BR-EVR-003):

1. Validate: start on or before end (400 "The start date must be on or before the end date."); a rule set
   must exist (409 "No rule set exists. Create a rule set before running detection."); only one run at a
   time (409 "A detection run is already in progress. Try again in a few minutes."; a run still `Running`
   after 2 hours is marked Failed). A manual run's end date later than the last settled day is clamped, not
   refused, and the run records the clamped end.
2. Auto-enrol: every operations employee who is active, whose HRIS employment status is Trainee or
   Probationary (trimmed, any case), in an operations department (department group 2 and core service 2), and
   whose hire-date window (start = date hired, 90 days) contains today. An existing enrolment of any status for
   that start date, or whose window overlaps, blocks it (an overlap with a different start date is reported in
   the run's errors). The rule set is the one
   for the start date (BR-EVR-006).
3. For each active enrolment in scope, one atomic save per trainee: early end, attendance, occurrences,
   counters, level event, EVR drafts, finalisation (a conflict on an EVR changed meanwhile skips that trainee
   with an error and nothing is saved for them).
4. Save the run (Completed, CompletedWithErrors or Failed), then send pending Level 4 alerts (BR-EVR-005).

### Window, cutoff and finalisation

| Item | Value |
| --- | --- |
| Window | 90 days from the start date, inclusive (`start + 89`); longer after an extension; shorter when the period ends early |
| Early end | Inside the window, an employee who is inactive in HRIS or whose status is no longer Trainee or Probationary: `PeriodEndDate` = yesterday (never before the start), `EndReason` "Inactive in HRIS" or "Employment status changed to {status}" |
| Cutoff (last day evaluated) | the earlier of the effective period end and (today, Manila, minus `SettlementDays`) |
| Finalise | an Active enrolment on the day `today - max(SettlementDays, 1)` reaches the effective end, never on the end day itself: the certification summary is written (end type Completed, or Ended early) and the enrolment becomes Completed |
| Time | Manila time everywhere (ADR 0009) |

### Day classification (one result per shift date)

HRIS tag ids are those of `EvrRules.cs:9-16`. First match wins, in this order:

| Order | Day is | When |
| --- | --- | --- |
| 1 | No shift | the row has no scheduled start |
| 2 | Excused | the row is flagged excuse, or its tag group is Leave (group id 2) |
| 3 | Compliant (not counted) | tag id 19, 21, 23 or 27 (the employee notified in time; these sit in the Absent group, so this is tested before absence) |
| 4 | Not counted | tag id 25 (Suspended) |
| 5 | Absence | tag group is Absent (group id 5) |
| 6 | Late | actual clock-in is strictly after the effective start plus `GraceMinutes` (the effective start is the approved shift-change start, else the scheduled start); minutes late = the full lateness (clock-in minus effective start), rounded up |
| 7 | On time | anything else, including a missing punch with no Absent tag |

When a shift date has several rows the day takes the best result by precedence Excused, Compliant, Not
counted, Absence, Late, On time. Only Absence and Late days count. (The CWD classification of the old code is
not ported.)

### Counters, level and score

- Absences = number of Absence days. Late count = number of Late days. Late minutes = sum of minutes late.
- Level = the highest level any ONE counter reaches: absences at or above the level's `MinAbsences`; late
  count at or above `MinLateCount`; late minutes strictly above `MinLateMinutesExclusive`. A counter whose
  bounds are empty is off. Level 0 means no level reached.
- Score points = `ScorePercent` x `ScoreWeightPercent` / 100, 2 decimals; level 0 scores like level 1;
  level 4 has no score ("Below Certification Threshold").

Rule set version 1 (seed; BR-EVR-006): grace 0 minutes, settlement 2 days, score weight 40%.

| Level | Absences at or above | Late count at or above | Late minutes above | Score % | Points | Sanction |
| --- | --- | --- | --- | --- | --- | --- |
| 1 | 1 | 1 | 0 | 100.00 | 40.00 | Verbal Warning |
| 2 | 2 | 4 | 60 | 90.00 | 36.00 | Written Warning |
| 3 | 3 | 7 | 120 | 80.00 | 32.00 | Final Written Warning |
| 4 | 5 | 10 | 180 | none | none | End of Probationary Employment / Non-Certification |

`TriggerCounters` is the set of counters that reached the highest level, written as the flag names
`Absence`, `LateCount`, `LateMinutes` joined by ", " (for example "Absence, LateCount, LateMinutes"); a manual
EVR uses "Manual".

### Memo (ruling R6)

The memo is the EVR as a PDF. It is rendered on demand through `IPdfRenderer` from the EVR's stored snapshot,
signatures and the content built by the old `EvrMemoContent` (`Core/Helpers/EvrAttendance/EvrMemoContent.cs`),
and streamed; nothing is written to disk. Open streams it; Regenerate re-renders and sets `MemoStatus`
Generated (or Failed with `MemoError`); Approve and Issue render it. `MemoPdfPath` and `MemoDocxPath` stay NULL
on new rows. A cancelled EVR has no memo to regenerate (409 "A cancelled EVR has no memo.").

## Pages, dialogs and row menus

From the prototype (section 2) and the seeded menus (`App_Menus_And_Grants.sql:248-256`). Routes are in
`src/cas.coretrack.web.client/src/app/routes/routes.config.tsx` and `router.tsx`; every route sits under
`/trainee-attendance` and has a route guard on the permission shown (a missing permission shows the unauthorized
page; the server checks it again). The bare `/trainee-attendance` and `/trainee-attendance/trainee` redirect to the
Tracker, and `/trainee-attendance/sign` redirects to My EVRs. The Trainee Detail route is fixed by ruling R21 (the
Level 4 mail links it); the sign page and `violation-reports` are fixed by the signing e-mails
(`EvrSigningEmail.SignPagePath`, `ReportsPath`). Trainee Detail, EVR detail and the sign page have no menu row.

| Page (route) | Permission | Who | Contents |
| --- | --- | --- | --- |
| Attendance Tracker (`/tracker`) | `evr.view` | Admin, OM, BPM, DL, STL, TL | Filters (start date range, status Active / Finalising / Completed / Excluded / All, stage 1-30, 31-60, 61-90, 91+, department, team), level tiles, one row per enrolment with day number, counters, level and latest EVR; Add trainee and Run detection (`evr.enrol`, `evr.detect`); row menu View Trainee Detail, Remove from Tracker (`evr.enrol`) |
| Trainee Detail (`/trainee/{enrolmentId}`) | `evr.view` | same | Progress and counters with the next bound per counter; tabs Day by day, Level events, Violation reports (links to the EVR detail), Remarks, Certification |
| Violation Reports (`/violation-reports`) | `evr.view` (actions `evr.approve`, `evr.edit`) | Admin, OM, BPM | Filters (Cancelled hidden by default, R11); a "Select" pill toggle that becomes "x Done"; a floating bulk bar with Approve & issue (n), Send for signing (n), Clear, x; the EVR list with signing state |
| EVR detail (`/violation-reports/{reportId}`) | `evr.view` (actions as above; Override `evr.edit`) | Admin, OM, BPM, and others who reach the EVR | The EVR with signatures, signing requests, notes and history; the lifecycle actions; Override on a Draft Ready EVR (this is the only place Override is offered); memo download |
| Certification Summary (`/certification-summary`) | `evr.view` (Recompute `evr.settings`) | Admin, OM, BPM | Frozen and live rows with the day, stage and end type filters and EVR counts; no Excel export (deferred, R24) |
| Roster (`/roster`) | `evr.roster` | Admin, OM, BPM | View-only list of active operations employees |
| Team Roster (`/team-roster`) | `evr.roster` | Admin, OM, BPM | Tabs Employees and Teams (BR-EVR-007) |
| Team Violation Reports (`/team-violation-reports`) | `evr.team` (View EVR Detail also needs `evr.view`) | Admin, DL, STL, TL | EVRs of the caller's team; Sign as Immediate Head, Open Memo, Cancel EVR (Issued only); bulk Sign as head and Cancel |
| My EVRs (`/my-evrs`) | `evr.acknowledge` | everyone holding it | Tabs "My EVRs" (all the caller's own Issued and Signed EVRs, ISS-025) and "To sign" (with "Include EVRs I already signed"); opens the sign page |
| EVR sign page (`/sign/{reportId}`) | `evr.acknowledge` | the named head, the trainee | Memo preview (iframe, with Download), the signature and, for the trainee, an optional explanation; a reached non-signer gets 403 |
| Rule Settings (`/rule-settings`) | `evr.settings` | Admin | Rule set versions (v1 as seeded) and New rule set version |

Dialogs: Add trainee, Remove, Extend training, Raise EVR, Run detection, Approve with signature, reason
dialogs (revert, cancel, void, mark reviewed), Send for signing, New rule set version.

Row menus:

- Tracker: View Trainee Detail, Remove from Tracker.
- Violation Reports: View EVR Detail, Approve & Issue, Open / Regenerate Memo, Issue EVR, Revert to Draft,
  Send / Resend / Void Signing Request, Mark Reviewed, Cancel EVR.
- Certification: View Trainee Detail, Recompute Summary (Admin).
- Team Roster: Employees: Edit Assignment, Remove from Team, or Assign to Team; Teams: Edit Team, Delete Team.
- Team Violation Reports: View EVR Detail, Sign as Immediate Head, Open Memo, Cancel EVR.

## Business rules

See `docs/BUSINESS-RULES.md`.

- BR-EVR-001: access (permission, then scope), the `evr.*` grants.
- BR-EVR-002: five states, the nine moves, everything else 409.
- BR-EVR-003: a new EVR only at a higher level; level skips, superseded levels, corrections.
- BR-EVR-004: `DRAFT-` then `EVR-` number once; Approver, Head and Trainee signatures.
- BR-EVR-005: Level 4 alert to the configured recipients.
- BR-EVR-006: rule set per campaign, else global; versions never edited.
- BR-EVR-007: Team Roster teams and assignments (shared `app` tables).
- BR-EVR-008: no EVR record is deleted; signatures are removed after a history row.
- Shared: BR-ACC-001 to BR-ACC-005, BR-ACC-010, BR-SIG-006, BR-SIG-007.

### Acceptance criteria

Real values come from rule set version 1 (BR-EVR-006). Test names follow the rule ID, for example
`BR_EVR_002_DraftReadyToIssued_Is409`.

BR-EVR-001 (access):

- Given a Team Lead (holds `evr.view`) and an EVR about a trainee on another team, when they open it, then 404.
- Given a Team Lead and an EVR about a trainee on their own team, when they open it on Team Violation
  Reports, then 200; when they call `approve`, then 403 (no `evr.approve`).
- Given an OM, when they add a remark or a note, then 403 (no `evr.note`; open question (f)); given a Department
  Lead, then it succeeds for a trainee on their team.
- Given an Admin, OM or BPM, when they list EVRs, then every department's EVRs are returned.
- Given an Agent with an Issued EVR about themselves, when they open My EVRs, then it is listed; their own
  Draft Ready, Approved or Cancelled EVR is not listed and answers 404 on open; another trainee's EVR answers 404.
- Given an Agent, when they call `reports/{id}/approve` then 403 (no `evr.approve`); when they list the Tracker,
  then no rows; when they open Trainee Detail for any enrolment, then 404 (open question (bt)).
- Given an HR Personnel caller holding no `evr.*` grant, when they call any Trainee Attendance route, then 403
  (open question (bm)).
- Given an Admin previewing an Agent, when they POST any write, then 409 "Preview is read-only" (ADR 0007).
- Given `evr.settings` held by Admin only, when an OM creates a rule set or recomputes a summary, then 403.
- Given a team lead who is also an enrolled trainee, when they list Violation Reports or Team Violation Reports,
  then their own Draft Ready EVR is not listed, and its detail, memo and every write answer 404; their own Issued
  EVR is listed and its detail shows no notes, override reason, cancel reason, Cc or history; their own
  enrolment is not on the Tracker or the Certification Summary, and Trainee Detail for it answers 404 (ruling R39).

BR-EVR-002 (state machine):

- Given an EVR Draft Ready, when approved with a signature, then Approved; when Approved is issued (memo
  Generated), then Issued; when the trainee signs after the head, then Signed.
- Given each of the nine permitted moves in the table above, when performed by an allowed caller, then 200.
- Given a Draft Ready EVR, when `issue` is called, then 409 "An EVR in status 'Draft Ready' cannot be issued."
- Given a Signed EVR, when `revert` is called, then 409 "An EVR in status 'Signed' cannot be reverted."
- Given a Cancelled EVR, when `approve`, `issue`, `revert` or `cancel` is called, then 409 for each
  ("... cannot be cancelled." for cancel).
- Given an Approved EVR, when `revert` is called with reason "Wrong occurrence date", then Draft Ready, the
  Approver signature is gone, the level event is Pending again and the `EVR-` number is unchanged.
- Given an Issued EVR with an Active signing request and a Head signature, when it is reverted, then the
  request is Voided, the Head signature is gone and the EVR is Draft Ready.
- Given that revert, then each removed signature (Approver, Head, Trainee) has an `evr.Histories` row, action
  `SignatureRemoved`, written before the row is removed, whose detail holds the role, signer name, signer id,
  signed time and the reason (ruling R11).
- Given an EVR in any of Draft Ready, Approved, Issued or Signed, when `cancel` is called with a reason, then
  Cancelled; with a blank reason, then 400 and nothing changes.
- Given an EVR with `NeedsReview` set, when `approve` is called, then 409 "This EVR needs review. Cancel it or
  ask an admin before approving."; given its level event is Withdrawn, then the same.
- Given an Approved EVR whose memo is not Generated, when `issue` is called, then 409 "Generate the memo
  before issuing this EVR."
- Given a Draft Ready EVR and two `approve` calls at the same moment, then one answers 200 and the other 409
  ("An EVR in status 'Approved' cannot be approved.", or the concurrency message "This record was changed by
  someone else at the same time, so your change was not saved. Reload it and try again.", or, when the
  second Approver signature reaches `UQ_ReportSignatures_Report_Role` first, the unique-constraint message
  "This change conflicts with one saved at the same time, so it was not saved. Reload and try again."), and
  the EVR has one Approver signature and one `EVR-` number. Two Head or two Trainee signatures racing on one
  EVR (a double click, two tabs) meet the same index and answer 409 "You have already signed this EVR."

BR-EVR-003 (when an EVR is drafted):

- Given a trainee with one settled Absence day (tag group 5), when detection runs, then counters 1 / 0 / 0, a
  level event Level 1 (Pending, PreviousLevel 0, SkippedLevels empty, TriggerCounters "Absence") and one EVR
  `Draft Ready` with code `DRAFT-2026-0001`, sanction "Verbal Warning", ScorePercent 100.00, ScorePoints 40.00.
- Given that trainee at Level 1 and a Late day of 5 minutes, when detection runs, then still Level 1, no new
  level event, no new EVR, and the existing draft shows LateCount 1, LateMinutesTotal 5 and
  TriggerCounters "Absence, LateCount, LateMinutes" (the run reports DraftsUpdated 1, DraftsCreated 0).
- Given 3 Late days totalling 60 minutes, then Level 1 (60 is not above 60); with 61 minutes, then Level 2.
- Given 4 Late days of 1 minute each (count 4, minutes 4), then Level 2 (late count 4 reaches level 2).
- Given 1 absence at Level 1 (draft open) and a second Absence day, when detection runs, then a Level 2 event
  (PreviousLevel 1) and EVR with SupersededLevels "1", ScorePercent 90.00, ScorePoints 36.00; the Level 1 event
  is Withdrawn and the Level 1 draft is Cancelled by the system actor (`CancelReason` "Superseded by Level 2",
  `CancelledBy` NULL, history action `DraftCancelled`, `DetectionRuns.DraftsRemoved` 1, its notes stay; ruling
  R11).
- Given that Level 1 draft was `DRAFT-2026-0003` (the highest draft code) and is now Cancelled, when detection
  later creates another draft in 2026, then the new code is `DRAFT-2026-0004`: the sequence counts Cancelled
  rows, so `DRAFT-2026-0003` is never issued again (BR-EVR-004).
- Given Cancelled drafts exist, when the Tracker or Violation Reports list is opened with no filter, then they
  are not shown; with the status filter set to Cancelled they are (BR-EVR-008).
- Given 1 absence at Level 1 whose EVR is already Approved (event Consumed) and a second Absence day, then a
  Level 2 event and EVR with PreviousLevel 1 and no SupersededLevels; the Level 1 EVR is untouched.
- Given a trainee first detected with 3 Absence days, then one event, Level 3, PreviousLevel 0,
  SkippedLevels "1,2", one EVR, ScorePercent 80.00, ScorePoints 32.00, and no EVR for Levels 1 or 2.
- Given a Level 2 draft only (Level 1 superseded earlier) and an absence later excused (leave tag, group 2),
  when detection runs, then the Level 2 event is Withdrawn, its draft is Cancelled by the system actor
  (`CancelReason` "Withdrawn by detection", history `DraftCancelled`), and a new Level 1 event and
  `Draft Ready` EVR are created.
- Given a Level 2 EVR that is Approved and an absence later excused, when detection runs, then its level event
  is NeedsReview (not Withdrawn: an event whose EVR was already acted on is flagged, never withdrawn; Withdrawn
  is the status of an event whose draft is cancelled), the EVR stays Approved and `NeedsReview = 1`; when Mark reviewed is done, then `NeedsReview = 0`, `ReviewedAt`
  is set, and the next run with unchanged data does not flag it again.
- Given a reverted EVR that holds `EVR-2026-0004` whose level event is Withdrawn by a correction, then the EVR
  is never cancelled by detection, only flagged `NeedsReview = 1`; a Withdrawn event is the status a cancelled
  draft's level event has, so a test can assert it on both paths (the NeedsReview event stays NeedsReview).
- Given an EVR cancelled while its level event was Pending, when detection runs again at the same level, then
  no new level event or EVR (the event is Consumed).
- Given detection run twice on unchanged data, then the second run creates, updates and cancels nothing.
- Given a Late day exactly on the grace boundary (grace 0, clock-in equal to the scheduled start), then On
  time; one minute later, then Late with 1 minute; given an approved shift change, then lateness is measured
  from the changed start.
- Given a day tagged 19, 21, 23 or 27, then it is not counted although its tag group is Absent; given tag 25,
  not counted.

BR-EVR-004 (number and signatures):

- Given a draft `DRAFT-2026-0007` and existing `EVR-2026-0012` and `EVR-2025-0300`, when it is approved with a
  signature, then the code is `EVR-2026-0013` and an Approver signature is stored under the caller's name.
- Given no `EVR-2027-` code and an approval on 2027-01-05, then `EVR-2027-0001`.
- Given `EVR-2026-0013` reverted and approved again, then the code is still `EVR-2026-0013` and the next
  new approval gets `EVR-2026-0014`.
- Given `EVR-2026-0013` cancelled, then the next approval gets `EVR-2026-0014` (a number is never reused).
- Given two approvals racing for the same next number, then both succeed with different numbers or the loser
  answers 409 "Could not allocate an EVR number; please try again." after one retry; no two EVRs share a code.
- Given an approve with no signature or an unusable image, then 400 and the EVR is unchanged.
- Given an Issued EVR with no Active request, when `signing/send` is called, then a request is Active and the
  head is e-mailed; given a second `send`, then 409 "This EVR is already out for signing. Resend or void it
  instead."; given an Approved EVR, then 409 "Only an issued EVR can be sent for signing."
- Given the head has no e-mail address or no login, then `send` answers 409 with that reason; given the head is
  the trainee, then 409 "The head cannot be the trainee."
- Given an Active request, when someone other than the named head signs as head, then 403 "You are not the
  signer for this EVR."; the head signing twice gives 409 "You have already signed this EVR."
- Given the head has not signed, when the trainee signs, then 409 "Your immediate head must sign first.";
  after the head signed, the trainee signs and the EVR is Signed, the request is Completed and a second
  trainee signature is 409.
- Given an Active request with the Head signature, when `signing/void` is called with a reason, then the
  request is Voided, the Head signature row is removed after an `evr.Histories` row records its signer, role
  "Head" and time, the Approver signature stays and the state is Not sent; the same recording applies to the
  Head, Trainee and Approver rows removed by a revert (BR-EVR-002).
- Given an Issued EVR, when it is sent with a chosen head who is an Agent outside the trainee's reach, then 409
  "Choose the trainee's default head or someone whose CoreTrack access covers this trainee (an Administrator,
  Operations Manager, Business Process Manager, or a lead with the trainee on their Team Roster team)." and no
  request or e-mail; with the default head or a team lead who has the trainee on their team, then 200 (R37).
- Given a Cc list of 11 distinct addresses, or more than 50 entries, then 400 "Add at most 10 Cc addresses.";
  an address over 254 characters, then 400 "A Cc address is limited to 254 characters."; the same address twice in
  different case is kept once (R38).
- Given a head signing while a void of the same request commits, then the later save answers 409 and no Head
  signature is left; given a Head signature with no Active request, when the EVR is sent again, then the signature
  is removed after a `SignatureRemoved` history row and the new head can sign (R40).

BR-EVR-005 (Level 4 alert):

- Given a Level 4 event created today and the setting `EvrLevel4AlertRecipients` = "hr1@x.com; hr2@x.com,
  bad", when the run finishes, then one e-mail goes to hr1@x.com and hr2@x.com and `AlertSentAt` is set; a
  second run sends nothing.
- Given the setting missing or empty, then no e-mail, a warning is logged, `AlertSentAt` stays NULL and the run
  is still Completed; given the setting added before the next run, then that run sends it.
- Given a Level 4 event 8 days old with `AlertSentAt` NULL, then it is never mailed; at 7 days it is.
- Given the mail sender throws, then `AlertSentAt` stays NULL and the run status is unchanged.
- Given a Withdrawn Level 4 event or an Excluded enrolment, then nothing is sent.
- Given the mail, then the subject is "Trainee reached Level 4 — {name} ({EID})" with no "[OpsPortal]".

BR-EVR-006 (rule sets):

- Given only version 1 (global) and a trainee in department 19, then the enrolment's rule set is version 1.
- Given version 2 effective 2026-07-01 mapped to department 19, then a department 19 trainee starting
  2026-08-01 gets version 2, and a department 5 trainee starting the same day gets version 1.
- Given that same mapping, a department 19 trainee starting 2026-06-01 gets version 1: the mapped set is not
  yet effective, so the effective global set is used (ruling R12).
- Given two effective sets, version 3 effective 2026-03-01 and version 2 effective 2026-05-01, then the later
  `EffectiveDate` wins (version 2); given equal `EffectiveDate`, the higher `Version` wins.
- Given no effective mapped or global set on the start date, then 409 "No rule set is effective on {date}." (ruling R23)
- There is no screen or endpoint for `evr.DepartmentRuleSetMap` in Plan 09; it is maintained as data.
- Given a new version created with levels scored 100, 90, 80, none, then it is saved as `Version` = highest + 1
  and existing enrolments keep their rule set.
- Given level scores 100, 100, 80, then 400 "Scores must decrease from level 1 to level 3."; given a score on
  level 4, then 400 "Level 4 has no score (Below Certification Threshold)."; given absences bounds 1, 2, 2,
  then 400 "The absences bounds must increase from level to level."; given an effective date of yesterday,
  then 400 "Effective date cannot be in the past."; given only some levels with a late-minutes bound, then 400
  "The late minutes bounds must be set for every level, or left empty for every level to switch the counter
  off."; given a missing sanction name, then 400 "Every level needs a sanction name."; given levels 1, 2, 3
  only, then 400 "Levels 1 to 4 must each be given exactly once."
- Given an OM, when they POST a rule set, then 403.

BR-EVR-007 (Team Roster):

- Given a team name " Alpha " with active teams none named "Alpha", when created, then it is saved as "Alpha";
  given another active team named "Alpha", then 409 "A team named "Alpha" already exists."; given a blank
  name, 400; given 101 characters, 400.
- Given a team with 2 active members, when it is deleted, then 409 "This team still has 2 member(s). Move or
  remove them before deleting the team."; with no members, then it is soft deleted (`IsActive = 0`) and
  answers 404 on reading.
- Given an employee already assigned to an active team, when they are assigned again, then 409 "This employee is
  already assigned to a team. Edit their existing assignment instead."
- Given team lead id equal to the employee id, then 400 "An employee cannot be their own team lead."; given a
  deleted team, then 409 "The selected team does not exist or has been deleted."; given an employee who is not an
  active operations employee, then 409 "Only active operations employees can be assigned to a team."; given a new
  team lead (or default team lead) who is not an active employee, then 409 "The selected team lead is not an active
  employee."
- Given an assignment edited with a different employee id in the body, then the employee, `EmployeeName` and
  `EmployeeSystemName` are unchanged.
- Given an assignment removed, then `IsActive = 0`, the employee drops out of team reach and a record about
  them is refused with BR-ACC-010's 409.
- Given an employee removed from their team whose removed row has system name "J Cruz", when they are assigned
  again, then the new row carries "J Cruz" (ruling R28); given that another active row now holds "J Cruz", then the
  new row has no system name and the assignment still succeeds.
- Given a caller with `evr.view` only, when they read the Roster or Team Roster, or POST, PUT or DELETE a team or an
  assignment, then 403; given a caller holding `evr.roster` through a type that does not reach every trainee, then 403.

BR-EVR-008 (nothing deleted):

- Given every controller action of the Trainee Attendance module (excluding the Team Roster routes, which act on
  the shared `app` tables), when its attributes are read by reflection, then none is `[HttpDelete]`.
- Given an Active enrolment with a Pending level event, when removed with reason "Moved to another campaign",
  then Status Excluded, the Pending event Withdrawn, a history row, and the enrolment row still exists; given a
  Completed or Excluded enrolment, then 409 "Only an active trainee can be removed."
- Given an Excluded enrolment, when auto-enrolment runs, then it is not re-enrolled; when added manually for
  the same start date, then it is reinstated as Active, source Manual.
- Given an Approved EVR that is cancelled, then the row, its number and its signatures remain.

## Roles and permissions

Reach per access type is BR-EVR-001 (and BR-ACC-001). Grants are in
`references/database/Sql/App_Menus_And_Grants.sql:571-845` (menus 248-256, 309-533).

| Role / access type | Permission string | What it allows |
|--------------------|-------------------|----------------|
| Admin, OM, BPM, DL, STL, TL, Agent | `evr.view` | Read in scope: Tracker, Trainee Detail, Violation Reports, Certification Summary, rule sets (an Agent only their own Issued and Signed EVRs) |
| Admin, OM, BPM | `evr.enrol` | Add, remove (Excluded) and extend a trainee |
| Admin, OM, BPM | `evr.detect` | Run detection, read runs |
| Admin, OM, BPM | `evr.edit` | Raise a manual EVR, override sanction, regenerate memo, send / resend / void signing, mark reviewed |
| Admin, OM, BPM | `evr.approve` | Approve (single and bulk), issue, revert, cancel |
| Admin, OM, BPM | `evr.roster` | Read the Roster and Team Roster; maintain Team Roster teams and assignments (BR-EVR-007; the two menus are granted to exactly these types) |
| Admin | `evr.settings` | New rule set version; recompute a certification summary |
| Admin, DL, STL, TL | `evr.note` | EVR notes and trainee remarks (OM and BPM: open question (f)) |
| Admin, DL, STL, TL | `evr.team` | Team Violation Reports, memo, bulk sign as head, bulk cancel of Issued EVRs (OM and BPM: open question (f)) |
| Admin, OM, BPM, DL, STL, TL, Agent | `evr.acknowledge` | My EVRs, sign page, sign as head (the named head) or as trainee (the EVR's trainee) |
| HR Personnel | none | No `evr.*` grant (decision #2 = D2; open question (bm)) |

Writes are not `[ReadDuringPreview]` (ADR 0007). Out of scope answers 404, a missing permission 403, a
refused action on a visible EVR 409 (ADR 0006).

## Endpoints

Planned; summary only (the full reference will be in Swagger). Route shapes are derived from the old
controllers and follow CoreTrack's style: kebab-case under `api/evr/`. (`api/violation-reports` is the OVR's.)
The old route is in the last column; ids are ids of the named entity (an enrolment id for trainees).

| Method | Route | Permission | Purpose | Old route |
|--------|-------|------------|---------|-----------|
| GET | `api/evr/trainees` | `evr.view` | Tracker (filters `startFrom`, `startTo`, `status`, `stage`, `departmentId`, `teamId`) | `EvrTrainee` |
| GET | `api/evr/trainees/permissions` | `evr.view` | The caller's EVR capabilities for button state | `EvrTrainee/permissions` |
| GET | `api/evr/trainees/{id}` | `evr.view` | Trainee Detail | `EvrTrainee/{id}` |
| GET | `api/evr/trainees/{id}/days` | `evr.view` | Day by day (classification of each shift date) | `EvrTrainee/{id}/days` |
| POST | `api/evr/trainees` | `evr.enrol` | Add trainee (manual enrolment, reason required) | `EvrTrainee` |
| PUT | `api/evr/trainees/{id}/exclude` | `evr.enrol` | Remove from Tracker (reason) | `.../exclude` |
| PUT | `api/evr/trainees/{id}/extend` | `evr.enrol` | Extend training (1 to 90 days, reason) | `.../extend` |
| POST | `api/evr/trainees/{id}/remarks` | `evr.note` | Add a remark (at most 2,000 characters) | `.../remarks` |
| GET | `api/evr/reports` | `evr.view` | Violation Reports list (filters, signing state) | `EvrReport` |
| GET | `api/evr/reports/{id}` | `evr.view` | EVR detail with signatures, requests, notes, history | `EvrReport/{id}` |
| POST | `api/evr/reports` | `evr.edit` | Raise a manual EVR (level 1 to 4, justification) | `EvrReport` |
| PUT | `api/evr/reports/{id}/override` | `evr.edit` | Override sanction or policy basis on a Draft Ready EVR (reason) | `.../override` |
| POST | `api/evr/reports/{id}/notes` | `evr.note` | Add a note (at most 2,000 characters) | `.../notes` |
| POST | `api/evr/reports/{id}/approve` | `evr.approve` | Approve with the Approver signature | `.../approve` |
| POST | `api/evr/reports/approve-many` | `evr.approve` | Approve up to 10 with one signature | `EvrReport/approve-many` |
| POST | `api/evr/reports/{id}/issue` | `evr.approve` | Issue | `.../issue` |
| POST | `api/evr/reports/{id}/revert` | `evr.approve` | Revert to Draft Ready (reason) | `.../revert` |
| POST | `api/evr/reports/{id}/cancel` | `evr.approve` | Cancel (reason) | `.../cancel` |
| GET | `api/evr/reports/{id}/memo` | `evr.view` | Stream the memo PDF (rendered on demand, R6) | `.../memo` |
| POST | `api/evr/reports/{id}/memo/regenerate` | `evr.edit` | Re-render the memo | `.../memo/regenerate` |
| POST | `api/evr/reports/{id}/signing/send` | `evr.edit` | Send for signing (head, Cc) | `EvrReport/{id}/signing/send` |
| POST | `api/evr/reports/signing/send-many` | `evr.edit` | Send up to 10 | `.../signing/send-many` |
| POST | `api/evr/reports/signing/preview` | `evr.edit` | Preview heads and blockers for 1 to 50 EVRs | `.../signing/preview` |
| GET | `api/evr/reports/{id}/signing/head-candidates` | `evr.edit` | Possible heads | `.../head-candidates` |
| POST | `api/evr/reports/{id}/signing/resend` | `evr.edit` | Resend to the head, then to the trainee | `.../resend` |
| POST | `api/evr/reports/{id}/signing/void` | `evr.edit` | Void the Active request (reason) | `.../void` |
| POST | `api/evr/reports/{id}/mark-reviewed` | `evr.edit` | Clear NeedsReview on an Approved, Issued or Signed EVR (reason) | `.../mark-reviewed` |
| GET | `api/evr/signing/my` | `evr.acknowledge` | My EVRs (own Issued and Signed) | `EvrSigning/my` |
| GET | `api/evr/signing/to-sign` | `evr.acknowledge` | EVRs awaiting the caller (`includeSigned`) | `EvrSigning/to-sign` |
| GET | `api/evr/signing/{id}` | `evr.acknowledge` | The sign page's EVR (the head or the trainee) | `EvrSigning/{id}` |
| GET | `api/evr/signing/{id}/memo` | `evr.acknowledge` | Stream the memo to the head or trainee | `.../memo` |
| POST | `api/evr/signing/{id}/sign-head` | `evr.acknowledge` | Sign as head | `.../sign-head` |
| POST | `api/evr/signing/{id}/sign-trainee` | `evr.acknowledge` | Sign as trainee (optional explanation) | `.../sign-trainee` |
| GET | `api/evr/team/reports` | `evr.team` | Team Violation Reports | `EvrTeam/reports` |
| GET | `api/evr/team/{id}/memo` | `evr.team` | Memo of a team EVR | `EvrTeam/{id}/memo` |
| POST | `api/evr/team/sign-many` | `evr.team` | Sign up to 10 as head | `EvrTeam/sign-many` |
| POST | `api/evr/team/cancel-many` | `evr.team` | Cancel up to 10 Issued EVRs (reason) | `EvrTeam/cancel-many` |
| POST | `api/evr/detection/run` | `evr.detect` | Run detection (range, department, team). Always 200 with the run (ruling R26): the client branches on `run.status` (`Completed`, `CompletedWithErrors` with `errors`, `Failed`); 409 when a run is in progress or no rule set exists | `EvrDetection/run` |
| GET | `api/evr/detection/runs`, `api/evr/detection/runs/{id}` | `evr.detect` | Recent runs, one run | `EvrDetection/runs` |
| GET | `api/evr/rule-sets`, `api/evr/rule-sets/active` | `evr.view` | All versions, the one in effect today | `EvrRuleSet` |
| POST | `api/evr/rule-sets` | `evr.settings` | New rule set version | `EvrRuleSet` |
| GET | `api/evr/certifications`, `.../{enrolmentId}` | `evr.view` | Summary list, one summary (the old Excel export is deferred, ruling R24) | `EvrCertification` |
| POST | `api/evr/certifications/{enrolmentId}/recompute` | `evr.settings` | Admin recompute (reason) | `.../recompute` |
| GET | `api/evr/roster` | `evr.roster` | Roster page (view-only list of operations employees) | `Roster` |
| GET | `api/evr/roster-teams`, `.../{id}` | `evr.roster` | Team Roster teams | `RosterTeams` |
| GET | `api/evr/roster-teams/departments` | `evr.roster` | Department picker of the team form (active HRIS departments) | (global department dropdown) |
| POST, PUT, DELETE | `api/evr/roster-teams`, `.../{id}` | `evr.roster` | Add, edit, soft delete a team (BR-EVR-007) | `RosterTeams` |
| GET | `api/evr/employee-rosters`, `.../{id}` | `evr.roster` | Team Roster assignments (Employees tab) | `EmployeeRosters` |
| GET | `api/evr/employee-rosters/team-lead-candidates` | `evr.roster` | Team Lead and Default Team Lead pickers (active HRIS employees) | (global employee dropdown) |
| POST, PUT, DELETE | `api/evr/employee-rosters`, `.../{id}` | `evr.roster` | Assign, edit, soft remove (BR-EVR-007) | `EmployeeRosters` |

No other DELETE exists (BR-EVR-008). The only DELETE routes are the two roster ones, which act on the shared
`app` tables and soft delete; the reflection test of BR-EVR-008 excludes them. Not carried: the CWD offenses,
policy filters and counters of the old DTOs, and the scheduled trigger.

## Dependencies on other modules

- Access (BR-ACC-001 to BR-ACC-005, BR-ACC-010): `IRecordScope` and `ScopePolicies.Evr` for scope, 404 for out
  of scope, the Team Roster pickers.
- HRIS data: attendance (`app.ShiftAttendanceLogsView`) and trainees (`app.TraineeEmployeeView`), read only.
- Team Roster (`app.RosterTeams`, `app.EmployeeRosters`): team reach, default head, Business Unit.
- Signature lifecycle (BR-SIG-006, BR-SIG-007) and the shared signature image handling.
- Application services: `IApplicationSettingsService` (`EvrLevel4AlertRecipients`), `IEmailSender`
  (head and trainee requests, Signed notice, Level 4 alert), `IPdfRenderer` (the memo).
- Portal Home: the "Attendance EVR" module row links to `/trainee-attendance/my-evrs`
  (`DashboardModuleKeys.Evr`); what it counts is open question (bs). Awaiting = the caller's own Issued EVRs
  without their trainee signature. Recent activity (ruling R30a) covers every status within `ScopePolicies.Evr`;
  the caller's own EVR appears there only once it is Issued or Signed (R13 (bt)); a caller who holds only the Agent
  type gets no Recent activity at all (BR-ACC-009).
- Plan 12 (hosted jobs): scheduled detection, if wanted (open question (bj)).

## Known gotchas

- **`DRAFT-` codes until the first approval.** A new EVR carries `DRAFT-YYYY-NNNN`; the permanent `EVR-` number is
  given once, at the first approval, and a reverted EVR keeps it. The `DRAFT-` sequence counts cancelled drafts too,
  so a code is never reused and gaps are normal. Lists hide Cancelled EVRs by default; filter the status to Cancelled
  to see them (ruling R11).
- **EF adds four foreign-key indexes the database does not have.** `CertificationSummaries.FinalisedRunId`,
  `CertificationSummaries.RuleSetId`, `LevelEvents.ConsumedByReportId` and `TraineeStatuses.LastRunId`. It is
  design-time only: `references/database/Current/*.sql` is the schema of record and migrations are never applied
  (ruling R15; pinned by a test).
- **Excluding a trainee leaves their open drafts.** Remove from Tracker withdraws the Pending level events but does
  not cancel Draft Ready EVRs already raised; cancel them by hand. This is the old behaviour (ruling R25).
- **A team deleted while someone is assigned to it** is a race that ends in the generic 409, not a clear message
  (ruling R29; same gap in the old portal).
- **A mail failure is not an error here.** Send for signing and Resend save first, then mail; if the
  mail fails the call still answers 200 with the warning "The e-mail could not be sent; use Resend to try again."
  This differs from Performance Evaluation and Scorecard, which answer 409. The head and trainee sign steps mail
  after saving and show no warning at all. The Signed notice carries no memo
  attachment (old portal parity). Both are open questions (ruling R30).
- **A memo render failure after approve still approves.** The EVR becomes Approved with `MemoStatus` Failed, and
  Issue answers 409 "Generate the memo before issuing this EVR." until Regenerate succeeds.
- **`EvrRecentSource` implements `IRecentActivitySource` directly,** not through `RecentActivitySource<T>`, because
  it needs the caller's employee id asynchronously. Any change to the base class flow must be mirrored in
  `Features/Evr/EvrHomeSources.cs` (the interface's doc comment says so).
- **Assign to Team leaves the team lead at None,** so the employee follows the team's default lead. The old portal
  pre-filled the team's default lead on the assignment. CoreTrack does not (ruling R35a): roster rows decide reach in
  every module (ADR 0011), and a pinned lead goes stale when the team's default lead changes.
- **The Certification period-end filter also hides live trainees.** The server filters every row on `PeriodEndDate`;
  the old portal applied it to finalised rows only. So the page has no default date range (ruling R35).
- **Detection is manual only.** Someone must click Run detection (`evr.detect`); there is no daily job (ruling R5).
  Level 4 mails go out at the end of a run, so they wait for the next click too.
- **Override lives on the EVR detail only.** The Violation Reports row menu has no Override item (old portal
  parity, ruling R34).
- **Rule Settings carries the certification effect text over from the base version.** The New version dialog has no
  field for it (old dialog parity, ruling R36).
- **A Failed detection run answers 200** with the run; the client reads `run.status` (ruling R26).
- **A long detection run can outlast the IIS request timeout** (ISS-028). Out-of-process hosting cuts the browser
  off after 120 seconds by default (502), but the run goes on, because it runs on `CancellationToken.None`. Check the
  run history before running it again.
- **A head signature and a void, revert or cancel cannot both be saved** (ruling R40). Head sign and void both
  update the EVR row, so whichever saves second answers 409 with the concurrency message "This record was changed by
  someone else at the same time, so your change was not saved. Reload it and try again." Send for signing also
  removes any Head or Trainee signature left without an Active request (history action `SignatureRemoved`, reason
  "Not tied to an active signing request") before it creates the new request.
- **A chosen head must be in reach** (ruling R37 stand-in, open question (cc)). Send refuses with 409 a head who is
  neither the trainee's default head nor someone whose own access reaches the trainee under `ScopePolicies.Evr`
  (Admin, OM, BPM, or a DL, STL or TL with the trainee on their Team Roster team). The head search returns
  `canBeHead` and greys the others out. The old portal let OPS pick any active employee. The check reads the head's
  access types and Team Roster reach through `IEmployeeDirectory`, because `IRecordScope` answers for the caller only.
- **A lead who is also a trainee sees only their own Issued and Signed EVRs** (ruling R39). Their own Draft Ready,
  Approved and Cancelled EVRs are not in the Violation Reports, Team Violation Reports or Home lists and answer 404,
  their visible own EVR has no notes, override reason, cancel reason, Cc or history, and their own enrolment is not
  on the Tracker or the Certification Summary (Trainee Detail: 404). One helper applies it: `EvrSelfView`.
- **A memo status save that loses a race still approves** (final review Minor 1). Approve and issue commit first;
  if the memo status save that follows hits a concurrent change, it is discarded with a warning and the call
  answers 200 (bulk approve counts it as approved). Regenerate memo still answers 409.

## Open questions

All are in `docs/BUSINESS-RULES.md`, "Open questions for Ralph": (f) `evr.note` and `evr.team` for OM and BPM;
(bj) scheduled detection; (bk) memo on demand and migrated memo paths; (bl) CWD out of scope; (bm) HR access; (bn) OM and BPM reach;
(bo) decided by R11: drafts are cancelled, signatures are removed after a history row; (bp)
`DraftOnSameLevelOccurrence`; (bq) decided by R12: mapped set then global, `EffectiveDate` then `Version`, no
map screen; (br) the named head and team lead cancel; (bs) Home count; (bt) Agent reach and
overlay; (bu) other spec and old-code differences; (bv) Team Roster instead of HRIS team; (bw) CWD numbers share
the EVR- series; (bx) the migration's rule set v1 flag; (by) Signed notice without the memo; (bz) mail failure as 200 with a
warning; (ca) "CoreTrack login"; (cb) Certification period-end filter on live trainees; (cc) a chosen head in reach (R37);
(cd) external Cc addresses.
