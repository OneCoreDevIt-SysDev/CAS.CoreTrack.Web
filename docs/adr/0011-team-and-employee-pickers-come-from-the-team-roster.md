# 0011. Team and employee pickers come from the Team Roster

- **Status:** Accepted (2026-12-10)
- **Date:** 2026-12-09
- **Deciders:** Ralph Magat

## Context

ISS-001 (`docs/ISSUES.md`). Two sources describe teams, and CoreTrack used both:

- **Reach** (who a Team Lead or Senior Team Lead may list, open and create about) comes from the Team
  Roster: `app.EmployeeRosters` and `app.RosterTeams`, with the effective lead
  `EmployeeRosters.TeamLeadId ?? RosterTeams.DefaultTeamLeadId` (`EmployeeDirectory.LoadTeamAsync`).
- **The Business Unit dropdown, the dashboard Business Unit filter and the "Business Unit" shown on
  records** come from HRIS teams (`app.OperationEmployeeView.TeamId` / `TeamName`), through
  `ScorecardDropdownService` (also used by Coaching, PIP, OVR and Policies), `EvaluationDropdownService`,
  `OvrService.GetEmployeesAsync`, and the module readers.

The roster and HRIS team ids are unrelated numbers (roster team 11 "Recovery - Prevention Saves",
HRIS team 11 "Data Generalist (Utilities)"). So a Team Lead filters and picks by teams they do not
recognise, and any future join between the two id spaces would be wrong without failing.

## Decision

The Team Roster is the one source for teams and the employees on them, everywhere in CoreTrack's
record modules (BR-ACC-010):

1. **Department.** The departments offered are the `RosterTeams.DepartmentId` values of the teams
   the caller reaches. Names come from `app.DepartmentsView`. When exactly one is offered, as for a
   Department Lead or a Team Lead whose teams are all in one department, it is selected by default.
2. **Business Unit.** The active `app.RosterTeams` in the chosen department that have at least one
   active roster member the caller reaches. For a Team Lead this means the teams where they are the
   effective lead of at least one member. For a Senior Team Lead it is their teams plus sub-teams,
   for a Department Lead every roster team holding someone from their department, and for Admin, OM
   and BPM every roster team. When exactly one is offered it is selected by default.
3. **Employee Name.** The active `app.EmployeeRosters` rows of the chosen team that the caller
   reaches, never the caller (BR-ACC-004), and only employees active in HRIS.
4. **Business Unit is required on data entry** in Scorecard, Performance Evaluation, Coaching, PIP
   and OVR. Dashboard filters stay optional.
5. **The server refuses to create a record about an employee with no active roster row** (409),
   for every role. The pickers alone would not stop a direct API call.
6. **Dashboard Business Unit filters and the "Business Unit" shown on records use the subject's
   current active roster team.**
7. **Reach does not change.** Team Lead and Senior Team Lead reach was already the roster's.
   Department Lead reach stays the subject's current HRIS department (BR-ACC-001). Records keep
   storing the HRIS department they store today (BR-PEV-011 depends on it).
8. **Policies keeps HRIS teams until its own phase.** `pol.DocumentPermissions.TeamId` holds HRIS
   team ids, migrated ones included. Moving it needs a data conversion and is planned separately.
   *Closed 2026-12-15 (ISS-010, Ralph):* existing HRIS-team targets are frozen into specific-employee
   targets (the team's active members at conversion), and from then on `TeamId` holds `app.RosterTeams`
   ids. See "Implemented".

Plan: `docs/superpowers/plans/2026-12-09-iss-001-roster-pickers.md`.

## Alternatives considered

- **Roster for Team Lead and Senior Team Lead only; HRIS for everyone else.** Rejected: it keeps
  two sources of "team" in the same dropdown, depending on who is signed in.
- **Roster teams, with an HRIS fallback when no Business Unit is picked.** Rejected: employees not
  on the roster would stay invisible to the people who maintain the roster.
- **The old portal's union** (roster, HRIS team, HRIS reporting line, creator). Rejected: it was
  never pushed (`core-ops-portal`, uncommitted on `document-upload`). Its own HRIS-team clause is
  documented there as wrong, because a Team Lead's HRIS `TeamId` is the team they belong to, not
  the team they lead.
- **HRIS reporting lines (`ImmediateSuperior`) as the truth.** Rejected: CoreTrack's reach is
  already built on the roster, and the roster is what operations maintain.

## Consequences

- An employee with no active roster row cannot have a new record created about them by anyone
  until they are rostered. Phase 0 of the plan counts them on .4 and .3 before any code changes.
- A roster team with no `DepartmentId` is offered under no department. Phase 0 counts these too.
- OVR's employee picker no longer works with the department alone. This amends BR-OVR-002.
- The open question about creator reach ((c) in `docs/BUSINESS-RULES.md`) is not affected.

## Implemented

Commits `7618c8b..d835dd1` on branch `fix/iss-001-roster-pickers` (Phase 0 coverage counts, the roster
picker service, the roster-membership gate BR-ACC-010, the five modules' pickers and filters, the OVR
amendment of BR-OVR-002, and the client cascades). The live check on dev (.4) passed: see the ISS-001 section
of `docs/RUNTIME-ACCEPTANCE.md`.

Decision 8 (Policies) was implemented on branch `fix/iss-010-policies-roster` (ISS-010, plan
`docs/superpowers/plans/2026-12-15-iss-010-iss-012-policies.md` Part A): the Policies pickers call
`IRosterPickerService` with `ScopePolicies.Policy` (`businessUnitId` required on the employees picker); a
Business Unit target is an active roster team the caller's picker offers, stored with the roster team's
department; a Business Unit row requires the HRIS-active employees with an active roster row on that active
team (membership only); an employee row stores the HRIS department and the current roster team (or none);
badges and the summary's Business Unit name roster teams. Policies does not apply decision 5: a policy is not
a record about the employee. `IScorecardDropdownService` was deleted. The data conversion is
`references/database/Manual/pol_align_2_TeamTargetsToEmployees.sql` (Part B), which must run on a database
before the new code is tested there.
