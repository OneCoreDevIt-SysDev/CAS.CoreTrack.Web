# SFR3 Analytics

## Purpose

SFR3 Analytics is the management view of how the SFR3 campaign is performing. Admin, OM and BPM
import two Excel exports from the SFR3 system, the Scorecard Aggregate (a monthly health score per
person) and the Performance Metrics (weekly or monthly metrics with free-text notes). The dashboard
turns them into health bands (Green, Yellow, Red, Grey), team rankings, trends and an at-risk
watchlist, at month, quarter or year grain. Two read-only lists show the imported rows. Nothing
imported is edited by hand (BR-SFR3-007).

Plan 08. Prototype: `docs/superpowers/specs/2026-11-20-coretrack/prototype-reference.md` section 2,
SFR3 Analytic Dashboard (tabs Overview, Teams, Employees, Trends, Deep Dives, Guide, then the two
data tabs Performance Metrics and Scorecard Aggregate; grain and period dropdowns top right; the
partial-period note, for example "1 of 3 months", underneath).

SFR3 Analytics is not the SFR3 cards on a Scorecard or Performance Evaluation. Those cards are a
frozen copy of one employee's scores inside one record (BR-SCR-003, BR-SCR-005, BR-PEV-010); this
module reads the live imports for the whole campaign. It is not the Summary Report either (see the
glossary).

## Carried over vs new

Old portal paths are under `C:\Users\Ralph.Magat\repos\core-ops-portal` (read only). Client:
`cas.opsportal.web.client/src/features/sfr3` (below, `sfr3/`). Server:
`Core.Agile.OpsPortal.Web.Server` (`Controllers/Sfr3Controller.cs`,
`Controllers/Sfr3ScorecardAggregateController.cs`, `Persistence/Repositories/Sfr3*Repository.cs`).

Carried over (verified in the old code):

- Health bands Green 80 / Yellow 60 / Red / Grey by score (BR-SFR3-002; `sfr3/constants/analytics.js:7`,
  `sfr3/utils/analytics.js:106-112`). The old stored-colour override is NOT carried over (ruling R9).
- The at-risk watchlist, three triggers, now listing every trigger that fired (ruling R10; BR-SFR3-003; `sfr3/constants/analytics.js:184-185`,
  `sfr3/utils/analytics.js:664-676`).
- The month / quarter / year reporting grain with partial-period coverage
  (`sfr3/utils/analytics.js:17-23, 49-57, 309-317`; `constants/analytics.js` `monthsPerPeriod`).
- People identified by normalized name across uploads (BR-SFR3-004; `utils/analytics.js:11-15`).
- Imports: `.xlsx` only, first worksheet, case-insensitive headers, required columns, blank rows
  skipped (BR-SFR3-006; `Sfr3Controller.cs:34-77`, `Sfr3ScorecardAggregateController.cs:24-64`).
- Name matching on the trimmed, case-insensitive system name; unmatched rows kept
  (BR-SFR3-004; `Sfr3ScorecardAggregateRepository.cs:14-49`).
- Two permissions only, `sfr3.view` and `sfr3.create` (BR-SFR3-001; `Sfr3Controller.cs:28, 173`).
- No edit or delete of imported rows (BR-SFR3-007).
- KPIs read from the Notes text of Performance Metric rows (`utils/analytics.js:132-155`,
  `:492`); in CoreTrack they sit in the Deep Dives section only, labelled "derived from Notes"
  (ruling R14); open question (bh).

New in CoreTrack:

- The match source is the Team Roster's `EmployeeSystemName` (BR-SFR3-004; schema design note 2),
  a name matching two or more active roster rows is left unmatched with a note in `ErrorsJson`, and an
  unmatched row can be linked later: the link sets `EmployeeId` on that SFR3 row only and never
  writes the roster (ruling R11).
- Re-uploads keep every old copy: `IsCurrent` flag, one current row per person + period + cadence,
  in one transaction (BR-SFR3-005). The old import only inserted and doubled the figures.
- One `ImportBatches` row per upload with the counts and the rejected rows, so a bad row is never
  lost (BR-SFR3-006). The old Performance Metrics import dropped bad rows without a word.
- The second access check on the caller's access type, and no import during an Admin preview
  (BR-SFR3-001, ADR 0007).
- The analytics are computed on the server in one pure class (ruling R7) instead of in the browser.

Spec versus old portal differences (all in `docs/BUSINESS-RULES.md`, open questions (bc) to (bh)):

- The old month-grain band lets the uploaded `Color` override the score; CoreTrack bands by score
  only and shows `Color` only in the Scorecard Aggregate table (ruling R9, bc).
- The watchlist "drop of 10" is against the last earlier period that has a score, and the Red
  streak and the period average depend on the grain (bd).
- Matching source, duplicate names and the link behaviour (be); cadence in the re-upload key (bf); whole-file versus
  per-row rejection and blank cadence (bg); the Notes KPIs are not in the spec (bh).

## Main entities

Schema `sfr3` (the mapping follows `references/database/Current/sfr3_tables.sql`, ADR 0008;
`references/database/Sql/SFR3_Schema.sql` is the design and holds the DESIGN NOTES):

| Table | What it holds | Key rules |
|-------|---------------|-----------|
| `ImportBatches` | One row per upload: `ImportType` (SCORECARD_AGGREGATES or PERFORMANCE_METRICS), `FileName`, `RowsRead`, `RowsImported`, `RowsUpdated`, `RowsUnmatched`, `RowsRejected`, `ErrorsJson`, `ImportedBy`, `ImportedAt` | BR-SFR3-006 |
| `ScorecardAggregates` | One row per person + month + cadence: `SystemName`, `Team`, `SubTeam`, `Month`, `ScorecardCadence`, `PerformanceScore` DECIMAL(6,3) null, `Color` null, `EmployeeId` null, `IsCurrent`, `ImportBatchId` | Unique (SystemName, Month, ScorecardCadence) where `IsCurrent = 1` (BR-SFR3-005) |
| `PerformanceMetrics` | One row per person + period + cadence: `SystemName`, `Team`, `SubTeam`, `StartOfPeriod` DATE, `Cadence`, `PerformanceScore` null, `Notes` null, `EmployeeId` null, `IsCurrent`, `ImportBatchId` | Unique (SystemName, StartOfPeriod, Cadence) where `IsCurrent = 1` |
| `app.EmployeeRosters` (not in `sfr3`) | `EmployeeSystemName`, unique among active rows | BR-SFR3-004 |

Who columns (`CreatedBy`, `UpdatedBy`, `ImportedBy`) hold the HRIS employee id (ADR 0010). `UpdatedBy`
and `UpdatedAt` are set when a re-upload marks a copy `IsCurrent = 0`.

### Import columns

| Import | Required | Optional |
|--------|----------|----------|
| Performance Metrics | `NAME`, `START_OF_PERIOD`, `CADENCE`, `TEAM` | `PERFORMANCE_SCORE`, `SUB_TEAM`, `NOTES` |
| Scorecard Aggregate | `NAME`, `MONTH`, `TEAM`, `SCORECARD_CADENCE` | `PERFORMANCE_SCORE`, `SUB_TEAM`, `COLOR` |

Headers are matched case-insensitively; a missing required column refuses the file (400 with the
names). Files are read on the server with ClosedXML (ruling R5), `.xlsx` only, first worksheet.

## Lifecycle

There is no record lifecycle (no Pending, Completed or signature). The data moves through:

1. Import: Admin, OM or BPM uploads a file; the server reads it, matches each name (BR-SFR3-004),
   rejects bad rows (BR-SFR3-006), and in one transaction replaces current copies and inserts the
   new rows (BR-SFR3-005).
2. Link: an unmatched row is linked to an employee; the employee id is set on that SFR3 row only,
   the roster is not written (BR-SFR3-004, ruling R11).
3. Read: the dashboard and the two lists read `IsCurrent = 1` rows only.
4. Correct: re-import the corrected row. No edit, no delete (BR-SFR3-007).

## Business rules

See `docs/BUSINESS-RULES.md`.

- BR-SFR3-001: who may view, import and link.
- BR-SFR3-002: health bands and their boundaries.
- BR-SFR3-003: the at-risk watchlist.
- BR-SFR3-004: matching names to employees; unmatched rows kept and linkable.
- BR-SFR3-005: re-upload with `IsCurrent`, one transaction.
- BR-SFR3-006: import batch, rejected rows, columns.
- BR-SFR3-007: imported rows are read-only.
- Related: BR-SYS-001 (SFR3 Employee Details), BR-SCR-003, BR-PEV-011, BR-ACC-001, ADR 0007.

### Acceptance criteria

Real values; test names follow the ID, for example `BR_SFR3_002_Score80_IsGreen`.

- BR-SFR3-001: Given a caller with `sfr3.view` who is an OM, when they read the dashboard, then 200;
  given a Team Lead (no `sfr3.view`), then 403.
- BR-SFR3-001: Given a Team Lead, when they POST an import or a link, then 403.
- BR-SFR3-001: Given a caller who holds `sfr3.create` but is not Admin, OM or BPM, then 403
  (`ScopePolicies.Sfr3`).
- BR-SFR3-001: Given an Admin previewing a Team Lead, when they import or link, then refused
  (ADR 0007); a read still works.
- BR-SFR3-002: Given a score of 80, then Green; 79.99, then Yellow; 60, then Yellow; 59.99, then
  Red; 0, then Red; no score (null), then Grey.
- BR-SFR3-002: Given a score of 79.999 stored as DECIMAL(6,3), then Yellow (no rounding to 80).
- BR-SFR3-002 (stand-in for (bc), ruling R9): Given a month-grain Scorecard Aggregate row with
  score 55 and `Color` "green", then the band is Red and the Aggregate table still shows "green" in
  its Color column; given score 85 and `Color` "red", then Green; given no score and `Color`
  "green", then Grey.
- BR-SFR3-002: Given a quarter with monthly scores 85, 70 and 62, then the period score is 72.3
  (average, 1 decimal) and the band is Yellow, whatever the monthly `Color` values.
- BR-SFR3-003: Given month grain, selected period 2026-06 and an employee Red in June, then listed
  (trigger 1).
- BR-SFR3-003: Given Red in April and May and Yellow in June (score 65, May 62, so no drop of 10),
  then not listed for June; given Red in May and June, then listed with 2 consecutive Red periods
  (trigger 2, which the old code makes always also trigger 1, see (bd)); given Red in April and
  June and no row in May while others have May data, then listed for June with a streak of 1.
- BR-SFR3-003: Given a June score 70 and a May score 80, then delta -10.0 and listed (trigger 3);
  given June 70.1, then delta -9.9 and not listed; given May with no score and April 82, then June
  71 is compared with April (delta -11.0) and listed.
- BR-SFR3-003: Given quarter grain and Red in 2026-Q1 and 2026-Q2, then listed for 2026-Q2 (2
  periods); given year grain, then only trigger 1 and trigger 3 can add anyone.
- BR-SFR3-003 (ruling R10): Given an employee Red in June (score 62) with a May score of 75 (delta
  -13.0), then listed once with BOTH triggers, "Red now" and "Drop of 10 or more"; given Red in May
  and June with no drop, then "Red now" and "2 or more Red periods"; given Yellow in June with a
  drop of 12, then only the drop trigger.
- BR-SFR3-003: Given an employee with no row in the selected period, then not listed even if Red
  last period.
- BR-SFR3-003: Given two listed employees with 3 and 2 consecutive Red periods, then the first is
  higher; given equal streaks, the lower score is first.
- BR-SFR3-004: Given the imported NAME "  jane DOE " and an active roster row with
  `EmployeeSystemName` "Jane Doe", then the row stores that employee's id; given the roster row is
  inactive, then the row is kept with no employee id and `RowsUnmatched` is counted.
- BR-SFR3-004 (ruling R11): Given an unmatched row, when `POST /api/sfr3/unmatched/{id}/link` is
  called with an employee id, then `EmployeeId` is set on that row only, other rows with the same
  name are unchanged and `app.EmployeeRosters` is not written.
- BR-SFR3-004 (ruling R11): Given the NAME "Jane Doe" and two active roster rows whose system
  names trim and compare equal to it, then the row is imported unmatched with no employee id and
  `ErrorsJson` carries a note naming the name.
- BR-SFR3-004: Given the names "Jane Doe" in one upload and "JANE DOE" in the next, then the
  analytics show one person.
- BR-SFR3-005: Given a current Scorecard Aggregate (Jane Doe, 2026-06-01, "Monthly") with score 70
  and a re-upload with score 82, then the old row has `IsCurrent = 0` with `UpdatedAt` set, the new
  row has `IsCurrent = 1`, and the dashboard shows 82 only.
- BR-SFR3-005: Given a file whose last row fails the insert, then nothing from the file is kept.
- BR-SFR3-005: Given the same person and period with cadence "Weekly" and "Monthly", then both rows
  are current (the key includes the cadence).
- BR-SFR3-006: Given a Performance Metrics file with 10 data rows, one with TEAM blank and one with
  START_OF_PERIOD "abc", then (stand-in for (bg)) 8 rows are imported, `RowsRejected` is 2 and
  `ErrorsJson` names the two spreadsheet row numbers.
- BR-SFR3-006: Given a Scorecard Aggregate file with no `MONTH` column, then 400 naming "MONTH" and
  nothing is stored; given an `.xls` or `.csv`, then 400.
- BR-SFR3-006: Given `performance_score` in lower case, then the column is found; given an empty
  PERFORMANCE_SCORE, then stored as no score and the row is imported.
- BR-SFR3-006: Given fully blank rows, then they are skipped and not counted as rejected.
- BR-SFR3-007: Given any imported row, then no edit or delete endpoint exists (404 or 405).

## Roles and permissions

Grants are in `references/database/Sql/App_Menus_And_Grants.sql` (Ralph's working copy, not
committed): `sfr3.view` and `sfr3.create` to ADMIN, OPERATIONS_MANAGER and
BUSINESS_PROCESS_MANAGER only (lines 621-622, 672-673, 719-720 as verified).

| Role / access type | Permission string | What it allows |
|--------------------|-------------------|----------------|
| Admin, OM, BPM | `sfr3.view` | Dashboard (analytics read model) and the two read-only lists |
| Admin, OM, BPM | `sfr3.create` | Import either file; link an unmatched name |
| Department Lead, Senior Team Lead, Team Lead, Agent, HR Personnel | none | 403. They see SFR3 scores only inside records they can open (BR-SCR-003, BR-PEV-011) |

The service also checks that the caller is Admin, OM or BPM (`ScopePolicies.Sfr3`, 403), so a
permission granted by mistake to another access type still opens nothing. Writes (import, link) are
refused during an Admin preview of a narrower role (ADR 0007); reads are allowed.

## Endpoints

Planned (Plan 08, rulings R1, R6, R7, R11). Swagger holds the full reference once built.

| Method | Route | Permission | Purpose |
|--------|-------|------------|---------|
| POST | `/api/sfr3/imports/metrics` | `sfr3.create` | Upload the Performance Metrics `.xlsx` (multipart), create the batch, return the counts and rejected rows (BR-SFR3-004 to BR-SFR3-006) |
| POST | `/api/sfr3/imports/aggregates` | `sfr3.create` | Same for the Scorecard Aggregate file (multipart) |
| GET | `/api/sfr3/imports` | `sfr3.view` | Import batches, newest first |
| GET | `/api/sfr3/imports/{id}` | `sfr3.view` | One batch with its counts and `ErrorsJson` |
| GET | `/api/sfr3/unmatched` | `sfr3.view` | Imported rows with no employee id |
| POST | `/api/sfr3/unmatched/{id}/link` | `sfr3.create` | Set `EmployeeId` on that SFR3 row only; never writes the roster (BR-SFR3-004, R11) |
| GET | `/api/sfr3/metrics` | `sfr3.view` | Read-only list of Performance Metric rows, `IsCurrent = 1` by default, period and cadence filters (BR-SFR3-007) |
| GET | `/api/sfr3/aggregates` | `sfr3.view` | Read-only list of Scorecard Aggregate rows, `IsCurrent = 1` by default, period and cadence filters; shows `Color` |
| GET | `/api/sfr3/dashboard?grain=&period=` | `sfr3.view` | The read model from the pure `Sfr3Analytics` class: periods, coverage, organisation and team buckets, employee series, watchlist with every fired trigger, rankings, Notes KPIs (BR-SFR3-002, BR-SFR3-003) |

Reads need `sfr3.view`; the two imports and the link need `sfr3.create` (and the Admin, OM or BPM
check, BR-SFR3-001). There is no PUT or DELETE on any imported row (BR-SFR3-007). The old routes, for reference:
`POST api/sfr3/import`, `POST api/sfr3/dashboard`, `POST api/sfr3scorecardaggregate/import`,
`POST api/sfr3scorecardaggregate/dashboard`.

## Dependencies on other modules

- Access (BR-ACC-001, ADR 0006): the `ScopePolicies.Sfr3` caller check; ADR 0007 for previews.
- Team Roster (`app.EmployeeRosters.EmployeeSystemName`, BR-ACC-010): the match source (read only here).
- System Settings, SFR3 Employee Details (BR-SYS-001, decision #4): the place that maintains
  employee to system-name links, built by Plan 10. The unmatched link here is separate: it sets the
  employee id on the SFR3 row only and never writes the roster (ruling R11), so the name stays
  unmatched on the next upload until the roster holds it.
- Scorecard and Performance Evaluation read the same `IsCurrent = 1` rows for their SFR3 cards and
  freeze them (BR-SCR-003, BR-SCR-005, BR-PEV-010); a re-upload never changes a signed record
  (BR-SIG-008).

## Technical notes

- Analytics are a pure class, `Sfr3Analytics`, a port of `sfr3/utils/analytics.js` (ruling R7), so
  it is testable without a database and the boundaries above are unit tests.
- Scores are `decimal`, never `double`, so 79.99 and 80 compare exactly.
- Files are parsed with ClosedXML (ruling R5, the old portal's package).
- Agents never query the shared databases; any check against dev or live is handed to Ralph.

## Known gotchas

To be filled in as the plan is built (Tasks 2 onward). Recorded so far:

- Parity difference (ruling R9): the old dashboard let the stored `Color` override the score at
  month grain, so a row with score 55 and Color "green" was Green there; CoreTrack bands by score
  only (Red) and shows `Color` only in the Scorecard Aggregate table. Open question (bc).

## Open questions

The lettered items are in `docs/BUSINESS-RULES.md` under "Open questions for Ralph".

- (bc) Score-only band (stand-in) versus the old stored-colour override (BR-SFR3-002).
- (bd) What the watchlist drop and streak compare with; period averages at quarter and year grain
  (BR-SFR3-003).
- (be) Link sets the SFR3 row only; a duplicate active roster name leaves the row unmatched;
  inactive employees (BR-SFR3-004).
- (bf) Cadence in the re-upload key and in the old month de-duplication (BR-SFR3-005).
- (bg) Whole-file or per-row rejection, blank cadence, unreadable score (BR-SFR3-006).
- (bh) Notes KPIs are not in the spec; placed in Deep Dives, labelled "derived from Notes"
  (BR-SFR3-002, BR-SFR3-003).
