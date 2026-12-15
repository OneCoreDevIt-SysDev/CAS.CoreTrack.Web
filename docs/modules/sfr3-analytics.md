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
  writes the roster (ruling R11); a re-upload of the same row keeps the link (ruling R23); nobody links
  a row to themselves (409, ruling R25).
- Re-uploads keep every old copy: `IsCurrent` flag, one current row per person + period + cadence,
  in one transaction (BR-SFR3-005). The old import only inserted and doubled the figures.
- One `ImportBatches` row per upload with the counts and the rejected rows, so a bad row is never
  lost (BR-SFR3-006). The old Performance Metrics import dropped bad rows without a word.
- The second access check on the caller's access type, and no import during an Admin preview
  (BR-SFR3-001, ADR 0007).
- The analytics are computed on the server in one pure class (ruling R7) instead of in the browser.

Spec versus old portal differences (all in `docs/BUSINESS-RULES.md`, open questions (bc) to (bi)):

- The old month-grain band lets the uploaded `Color` override the score; CoreTrack bands by score
  only and shows `Color` only in the Scorecard Aggregate table (ruling R9, bc).
- The watchlist "drop of 10" is against the last earlier period that has a score, and the Red
  streak and the period average depend on the grain (bd).
- Matching source, duplicate names and the link behaviour (be); cadence in the re-upload key (bf); whole-file versus
  per-row rejection and blank cadence (bg); the Notes KPIs are not in the spec (bh); a MONTH that is not the 1st (bi).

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

As built (Plan 08 Task 3; `Features/Sfr3/Sfr3Importer.cs`, `Infrastructure/Sfr3/Sfr3FileParser.cs`):

- **Whole-file 400** only for: no file, an extension other than `.xlsx` (`.csv` and `.xls` included,
  ruling R5), more than 20 MB, content that is not a ZIP or not a readable workbook, a package that
  unpacks to more than 50 MB or holds more than 10,000 entries (zip-bomb guard, ruling R26), a first
  worksheet spanning more than 100,000 data rows (checked from its `dimension` before loading and from
  its used range after; ruling R26), an empty worksheet,
  a known column header repeated, or a missing required column. Nothing is stored and no batch is
  written. The uploaded file itself is never kept (deferred, `Manual/Deferred/sfr3_align_3_FileStorage.sql`).
- **Header row** = the first used row of the first worksheet, as in the old controllers. A header's
  column is its real column number (the old code counted only the non-empty header cells, so a blank
  header shifted every later column). Unknown columns are ignored.
- **Blank rows**: a row is skipped (and not counted) only when every known column is blank. The old
  code skipped a row whose required columns were blank even when it had a score or notes; here such a
  row is read and rejected with its reasons.
- **Per-row checks** (each failing row is rejected, counted in `RowsRejected` and listed with its
  spreadsheet row number, column and reason; a row lists every reason it fails): NAME, TEAM and the
  cadence (`CADENCE` / `SCORECARD_CADENCE`) required; the period (`START_OF_PERIOD` / `MONTH`)
  required and a date (a date cell, or text read in en-US such as `06/01/2026` or `2026-06-01`; an
  unformatted number is not read as an Excel date serial, as in the old import); PERFORMANCE_SCORE
  empty = no score (Grey), otherwise a number from 0 to 999.999, rounded to 3 decimals away from zero
  as DECIMAL(6,3) stores it (79.9995 is stored as 80.000); an Excel error value (#N/A) in any read
  column is a rejection; a text longer than its column (NAME 300, TEAM and SUB_TEAM 500, cadence 100,
  COLOR 50, NOTES 2,000 by ruling R26) is a rejection, so one long cell cannot fail the whole file's insert;
  a formula cell is read from its SAVED result and never calculated, and a formula with no saved result
  is a rejection like an error value (re-save the file in Excel to store the results).
- **Duplicates within one file**: two or more rows with the same NAME (trimmed, case-insensitive),
  period and cadence: the LAST row in the file is imported, and each earlier one is rejected with a
  `Duplicate` issue naming the row kept ("Duplicate in this file: row 9 has the same NAME, MONTH and
  SCORECARD_CADENCE, so row 9 was imported and this row was not."). This keeps one current copy per
  key (BR-SFR3-005) and loses no row silently (BR-SFR3-006).
- Stored text is trimmed; an empty SUB_TEAM, NOTES or COLOR is stored as NULL (the old import stored
  an empty string).

### Import counts

Every upload writes one `sfr3.ImportBatches` row (BR-SFR3-006) with these counts:

| Count | Definition |
|-------|------------|
| `RowsRead` | Data rows under the header that are not fully blank. Always `RowsImported + RowsRejected`. |
| `RowsImported` | Rows this batch inserted, new or replacing a current copy; all are inserted with `IsCurrent = 1` and this `ImportBatchId`. |
| `RowsUpdated` | Of `RowsImported`, the rows whose key (name, period, cadence; trimmed, case-insensitive) already had a current copy, which this batch set to `IsCurrent = 0`. A re-upload of identical content still counts (open question (bf)). |
| `RowsUnmatched` | Of `RowsImported`, the rows stored with no `EmployeeId`: no active roster name matched, or two or more employees did, and the replaced current copy had no employee either (BR-SFR3-004; a replaced copy's employee is carried over, ruling R23). |
| `RowsRejected` | Rows not imported: a failed per-row check, or an earlier duplicate in the same file. |

`ErrorsJson` is a JSON object (camelCase) `{ total, truncated, countsByKind, issues }` (ruling R26):
`issues` holds at most the FIRST 1,000 issues `{ row, field, message, kind }`, ordered by row; `total`
counts every issue, `countsByKind` counts them per kind and `truncated` says whether some were left
out. `RowsRejected` is always the true count of rejected rows, so BR-SFR3-006 holds: every rejected
row is counted, the first 1,000 issues are listed. `kind` is `Rejected` (a failed check), `Duplicate`
(an earlier row of the same key in the file; both counted in `RowsRejected`) or `Ambiguous` (the name
matches two or more employees on the active roster; imported with no employee id and counted in
`RowsUnmatched`, unless it keeps an earlier link, ruling R23). NULL when there is none. A batch written
before the cap holds a bare JSON array of issues and still reads. The import answer and
`GET /api/sfr3/imports/{id}` return `issues`, `issueCount`, `issueCountsByKind` and `issuesTruncated`;
the import result shows "Showing the first 1,000 of N issues" when the list is cut.

## Lifecycle

There is no record lifecycle (no Pending, Completed or signature). The data moves through:

1. Import: Admin, OM or BPM uploads a file; the server reads it, matches each name (BR-SFR3-004),
   rejects bad rows (BR-SFR3-006), and in one transaction replaces current copies and inserts the
   new rows (BR-SFR3-005).
2. Link: an unmatched row is linked to an employee; the employee id is set on that SFR3 row only,
   the roster is not written (BR-SFR3-004, ruling R11). A re-upload of the same row keeps it (R23).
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
- BR-SFR3-001: Given an Admin previewing Agent or HR Personnel (the only preview types, ADR 0007),
  when they read, then 403 (no `sfr3.view` in the preview); when they import or link, then 409
  "Preview is read-only" (ISS-016).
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
- BR-SFR3-003: Given Red in April and May and Yellow in June (score 65, May 55, so no drop of 10),
  then not listed for June; given Red in May and June, then listed with 2 consecutive Red periods
  (trigger 2, which the old code makes always also trigger 1, see (bd)); given Red in April and
  June and no row in May while others have May data, then listed for June with a streak of 1.
- BR-SFR3-003: Given a June score 70 and a May score 80, then delta -10.0 and listed (trigger 3);
  given June 70.1, then delta -9.9 and not listed; given May with no score and April 82, then June
  71 is compared with April (delta -11.0) and listed.
- BR-SFR3-003: Given quarter grain and Red in 2026-Q1 and 2026-Q2, then listed for 2026-Q2 (2
  periods); given year grain, then only trigger 1 and trigger 3 can add anyone.
- BR-SFR3-003 (ruling R10): Given an employee Red in June (score 58) with a May score of 75 (delta
  -17.0), then listed once with BOTH triggers, "Red now" and "Drop of 10 or more"; given Red in May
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
- BR-SFR3-004 (ruling R23): Given a row linked by hand and a re-upload of the same name, period and
  cadence that the roster still does not match, then the new current copy keeps the linked employee;
  given the roster now matches the name, then the roster's employee is stored.
- BR-SFR3-004 (ruling R25): Given an unmatched row, when the caller links it to their own employee
  id, then 409 and the row stays unmatched.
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
- BR-SFR3-006 (ruling R26): Given 1,002 rows without TEAM and one ambiguous name, then `RowsRejected`
  is 1,002, the first 1,000 issues are listed, `issueCount` is 1,003 and `issuesTruncated` is true.
- BR-SFR3-006 (ruling R26): Given NOTES of 2,001 characters, a formula with no saved result, a
  package over 50 MB unpacked or more than 100,000 data rows, then the row is rejected (the first
  two) or the file is refused with 400 (the last two); given a second import while one runs, then 409.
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

Plan 08 rulings R1, R6, R7, R11. Built in Task 3 (`Sfr3Controller`, `Sfr3ImportService`,
`Sfr3RowService`) except the dashboard (Task 4). Swagger holds the full reference.

| Method | Route | Permission | Purpose |
|--------|-------|------------|---------|
| POST | `/api/sfr3/imports/metrics` | `sfr3.create` | Upload the Performance Metrics `.xlsx` (multipart, field `file`, request limit 21,000,000 bytes), create the batch, answer `Sfr3ImportBatchDetailDto` (counts, the first 1,000 `issues`, `issueCount`, `issueCountsByKind`, `issuesTruncated`) (BR-SFR3-004 to BR-SFR3-006). 409 "Another import is running; try again in a moment." while another import runs (ruling R26); 409 when another import saved the same rows at the same time |
| POST | `/api/sfr3/imports/aggregates` | `sfr3.create` | Same for the Scorecard Aggregate file |
| GET | `/api/sfr3/imports` | `sfr3.view` | Import batches, paged (`start`, `length`, `search` over file name and type, `sortColumn`, `sortDirection`), newest first by default; `importType=PERFORMANCE_METRICS` or `SCORECARD_AGGREGATES` narrows. Rows carry `importedByName` |
| GET | `/api/sfr3/imports/{id}` | `sfr3.view` | One batch with its counts and `issues` (from `ErrorsJson`); 404 when there is none |
| GET | `/api/sfr3/unmatched` | `sfr3.view` | Current rows with no employee id from BOTH tables, paged, newest period first; each row has `type` (`metrics` or `aggregates`) and `id` (MetricId or AggregateId), `period`, `cadence`; `type=metrics` or `type=aggregates` narrows to one table |
| POST | `/api/sfr3/unmatched/{id}/link` | `sfr3.create` | Body `{ "type": "metrics" \| "aggregates", "employeeId": n }` (the type says which table `{id}` is in). Sets `EmployeeId` on that current row only; never writes the roster (BR-SFR3-004, R11). 404: no current row of that type and id (a retired copy included); 409: the row already has an employee, the employee is the caller (ruling R25), or the employee has no active `app.EmployeeRosters` row; 400: a bad type |
| GET | `/api/sfr3/dropdowns/departments` | `sfr3.create` | The link's employee picker, step 1 (ruling R18): the departments of the active Team Roster teams (ADR 0011, `IRosterPickerService` under `ScopePolicies.Sfr3`, so Admin, OM and BPM reach every roster row). 403 for anyone outside Admin, OM and BPM (BR-SFR3-001), not an empty list |
| GET | `/api/sfr3/dropdowns/business-units?departmentId=` | `sfr3.create` | Step 2: the active roster teams in that department |
| GET | `/api/sfr3/dropdowns/employees?departmentId=&businessUnitId=` | `sfr3.create` | Step 3: the active roster members of that team who are active in HRIS, never the caller (BR-ACC-004); `businessUnitId` is required |
| GET | `/api/sfr3/metrics` | `sfr3.view` | Read-only list of current Performance Metric rows (Id, EmployeeId, SystemName, StartOfPeriod, Cadence, PerformanceScore, Team, SubTeam, Notes, ImportBatchId), paged, newest period first by default; filters `from`, `to` (inclusive, on StartOfPeriod), `cadence`, `team` (exact), `search` (name, team, sub-team, cadence) |
| GET | `/api/sfr3/aggregates` | `sfr3.view` | Read-only list of current Scorecard Aggregate rows (Id, EmployeeId, SystemName, Month, Team, SubTeam, Color, PerformanceScore, ScorecardCadence, ImportBatchId), same paging and filters on Month; `search` also covers Color |
| GET | `/api/sfr3/dashboard?grain=&period=` | `sfr3.view` | `Sfr3DashboardDto` from the pure `Sfr3Analytics` (Task 4; see "Dashboard read model" below): the selected period and its coverage note, the period list for the dropdown, then one section per tab (`overview`, `teams`, `employees`, `trends`, `deepDives`) (BR-SFR3-002, BR-SFR3-003). `grain` = `Month` (default), `Quarter` or `Year`, case-insensitive; `period` = the grain's key (`2026-06`, `2026-Q2`, `2026`) or a month `yyyy-MM` at any grain; empty = the default period. 400 (`grain` / `period` in `errors`) for anything else; a well-formed period with no data falls back to the default |

The two lists show current rows only: BR-SFR3-005 says older copies are never shown, so there is no
"include history" switch (ruling R6 said "IsCurrent = 1 by default"; the rule wins). Permission strings
are `Sfr3Permissions.View` / `Sfr3Permissions.Create` on the server; the client must use the same
`sfr3.view` / `sfr3.create`.

Reads need `sfr3.view`; the two imports, the link and the link's three picker GETs need `sfr3.create` (and the Admin, OM or BPM
check, BR-SFR3-001). There is no PUT or DELETE on any imported row (BR-SFR3-007). The old routes, for reference:
`POST api/sfr3/import`, `POST api/sfr3/dashboard`, `POST api/sfr3scorecardaggregate/import`,
`POST api/sfr3scorecardaggregate/dashboard`.

## Dashboard read model

Plan 08 Task 4, rulings R7, R9, R10, R14. Code: `Features/Sfr3/Sfr3Analytics.cs` (bands, rounding, the grain model,
one person at a period), `Sfr3DashboardSections.cs` (Overview, Teams, Employees, Trends), `Sfr3NotesKpis.cs` (Deep
Dives), `Sfr3Periods.cs` (grain, keys, labels, coverage), `Sfr3DashboardDtos.cs` (contract and validator),
`Sfr3DashboardService.cs` (reads the rows, checks BR-SFR3-001). Everything is computed in `Sfr3Analytics`, which does no
data access, so every formula is a unit test (`tests/.../Sfr3/Sfr3AnalyticsTests.cs`).

Old sources (read only), under `cas.opsportal.web.client/src/features/sfr3/`: `utils/analytics.js` (below `analytics.js`),
`constants/analytics.js`, `pages/AnalyticDashboard.jsx`, `hooks/analytics/useSfr3Analytics.js`,
`components/analytics/PeriodFilter.jsx`, `components/analytics/tabs/*Tab.jsx` and `components/analytics/dialogs/*`.

### Datasets

As the old page did (`useSfr3Analytics.js:10-35` fetched both tables in full; `AnalyticDashboard.jsx:78-81` built one
model from both):

- **Scorecard Aggregates** (current rows, BR-SFR3-005) feed everything except Deep Dives: the period list, coverage,
  every score, band and bucket, the rankings, the trends and the watchlist. The old page shows "No scorecard data" when
  there are none (`AnalyticDashboard.jsx:115, 141-160`); here `period` is null and the period-scoped sections are empty.
- **Performance Metrics** (current rows) feed only the Deep Dives section, through the KPIs read from `Notes`. Their
  `PERFORMANCE_SCORE` is not used by the dashboard (the old one did not use it either).
- One person = the system name trimmed and lower-cased (BR-SFR3-004, `analytics.js:11-15, 126`). Scorecard rows are
  first reduced to one per person + MONTH, the highest `AggregateId` winning (`analytics.js:189-209`). CoreTrack already
  keeps one current row per person + month + cadence, so this only matters when one person has two cadences in the same
  month: the later upload wins and the other is not counted (open question (bf)). A Performance Metric row joins its
  person by employee id when a Scorecard row carries the same id, else by name (`analytics.js:521-526`).

### Grain and period

- Grain `Month`, `Quarter`, `Year` (`constants/analytics.js:141-178`); period keys `2026-06`, `2026-Q2`, `2026`
  (`analytics.js:49-57`), labels "Jun 2026" / "Q2 2026" / "2026" and short labels "Jun" / "Q2" / "2026" (`:70-97`).
- `periods` = every period at the grain in which ANY person has a Scorecard Aggregate row, oldest first
  (`analytics.js:302`); the dropdown lists them newest first (`PeriodFilter.jsx:61`). "Previous period" is the period
  before the selected one in that list (the previous one WITH data, not the calendar one; `analytics.js:629`).
- Default period (no `period`, or one without data): the latest period with data that is not after the current period
  (today from `IDateTimeProvider`, Asia/Manila); if every period is in the future, the latest. The old page took the
  latest period with data (`AnalyticDashboard.jsx:89-99`); the clamp is new, so a mistyped future month in an upload
  does not become the default. An explicit `period` with data is always honoured.
- A month `yyyy-MM` sent at Quarter or Year grain selects the period holding it (the old "anchor month",
  `AnalyticDashboard.jsx:83-105`). Each period in `periods` carries `lastMonthWithData`: when the user changes the grain,
  the client sends that month as `period`, so the new grain lands on real data, as the old page did.
- Coverage (`analytics.js:309-317`, `PeriodFilter.jsx:69-73`): `monthsWithData` = distinct months in the period with
  at least one Scorecard Aggregate row (anyone's, scored or not); `monthsInPeriod` = 1, 3 or 12; `isPartial` when fewer;
  `note` = "1 of 3 months" / "7 of 12 months" when partial, otherwise absent (never at Month grain).

### Formulas

Scores are `decimal` throughout. "1 decimal" means the old `round1` (`Math.round(x * 10) / 10`, `analytics.js:118-119`):
a half rounds UP towards +infinity (72.35 reads 72.4, -10.05 reads -10.0), applied to the exact decimal.

| Figure | Rule | Old source |
|--------|------|-----------|
| Band (BR-SFR3-002) | Green >= 80, Yellow >= 60, Red < 60, Grey = no score; the score as given, never rounded first. The imported `Color` is never used (ruling R9) | `analytics.js:106-112`, `constants/analytics.js:7`; the colour override at `:115-116, 344-349` is dropped |
| A person's score in a period | No scored month: none (Grey). One scored month: that month's score exactly. Two or more: their average, 1 decimal. The band is the band of that score at every grain | `analytics.js:327-351` |
| Bucket (organisation, team, sub-team) | One entry per PERSON per period (never person-months): `members`, `scored`, counts per band, `average` = average of the people's period scores, 1 decimal. A team's band is the band of its 1-decimal average | `analytics.js:161-187, 319-389, 641` |
| A person's team | The team and sub-team of their latest row: per period for the buckets, overall for the lists and the cohort | `analytics.js:263-270, 292-297` |
| Delta (person, team, organisation) | Person: this period's score minus the score of the nearest EARLIER period that has one (periods with no score or no row are skipped), 1 decimal. Team and organisation: average now minus the previous period's, both present | `analytics.js:599-608, 647-656, 715-718`; `TeamsTab.jsx:53-55` |
| Consecutive Red | Red periods in a row ending at the selected one; a period with no row for the person breaks it | `analytics.js:610-616` |
| Watchlist (BR-SFR3-003) | People WITH a row in the period and at least one trigger: `RedNow` (band Red), `RedStreak` (consecutive Red >= 2), `Drop` (delta <= -10.0; -9.9 is not). Every trigger that fired is listed (ruling R10). Order: consecutive Red descending, then score ascending (none last), then name | `analytics.js:664-676`; `constants/analytics.js:180-185` |
| Team ranking, top team | Teams with people in the period by average descending (no average = -1, so last), then name; top team = the first with an average | `analytics.js:637-645, 703-704` |
| Team movers, biggest move | Teams with an average now and before, delta descending; biggest move = the largest absolute delta (the first on a tie) | `analytics.js:647-656, 705-708` |
| Employee ranking and movers | `ranking`: everyone scored in the period, score descending; `topPerformers` its first 10. `movers`: everyone with a delta, descending; `mostImproved` the first 5 with delta > 0; `steepestDeclines` the 5 most negative, steepest first. A client-side search or team filter filters `ranking` / `movers` first and slices after | `analytics.js:678-691`; `EmployeesTab.jsx:159-176` |
| Team rank (employee dialog) | Rank among the people of the same latest team scored in the period | `EmployeeDrillDialog.jsx:46-58` |
| Mean and volatility | Over the person's MONTHLY scores, whatever the grain: mean and population standard deviation, 1 decimal; `monthsTracked` = months with a row, `scoredMonths` = months with a score; the consistency map shows people with 2 or more scored months | `analytics.js:391-417, 693-701` |
| Heatmap, team cards, cohort | Overview heatmap: teams by selected-period average descending (none = -1), then name. Teams tab: average descending, teams without one last, then name. Cohort: the team's people by selected-period score descending, unscored last, then name; default cohort team = the first watchlist entry's team, else the first team | `OverviewTab.jsx:21-46`; `TeamsTab.jsx:37-44`; `TrendsTab.jsx:62-66, 148-184` |
| Notes KPIs (Deep Dives, ruling R14) | Notes split on `\|`, `;`, line breaks, and on a comma followed by another `Key:`; a `Key: value` pair counts when the value, without `%`, `$`, commas and spaces, is entirely a number with at most 12 digits before the point (below one trillion; an id list such as "Tickets: 4512345, 4512346" is not a KPI, final fix wave). Per label and MONTH a Monthly row wins over Weekly rows (each side averaged), then the months of the period are averaged, 1 decimal (also for counts such as Points, open question (bh)). Primary KPI = the label a team reports most often (ties by name). Members are shown at their latest metric period, under the team of their latest metric row | `analytics.js:132-155, 448-588`; `DeepDivesTab.jsx:32-121` |

Ties the old code left to insertion order are broken by name (case-insensitive) so the order is stable.

### DTO shape (`Sfr3DashboardDto`, camelCase; null members are omitted)

```
grain, period?, periodLabel?, previousPeriod?, previousPeriodLabel?
coverage?: { monthsWithData, monthsInPeriod, isPartial, note? }
periods: [{ key, label, shortLabel, lastMonthWithData, coverage }]
summary: { employeeCount, teams[], scorecardRowCount, metricRowCount, span }
overview: { organisation: Mix, previousOrganisation?: Mix, organisationDelta?, organisationTrend: Point[],
            teamRanking: (Mix + team)[], movers: { team, delta }[], topTeam?, biggestMove?,
            heatmap: { team, cells: Point[] }[] }
teams: { teams: [{ team, current: Mix, previousAverage?, delta?, history: (Mix + period)[],
                   subTeams: { subTeam, members, average?, band }[] }] }
employees: { people: (Rank + employeeId?, subTeam?, teamRank?, teamScoredCount?, mean?, volatility?,
                      monthsTracked, scoredMonths, history: Point[])[],
             watchlist: (Rank + triggers: { code, label }[])[],
             ranking: Rank[], topPerformers: Rank[], movers: Rank[], mostImproved: Rank[], steepestDeclines: Rank[],
             consistencyMap: { key, name, team, mean, volatility, band }[] }
trends: { organisationTrend: Point[], teamTrajectories: { team, latestAverage?, points: Point[] }[],
          periodOverPeriod?: { period, previousPeriod, teams: { team, previousAverage?, average? }[] },
          defaultCohortTeam?, cohorts: { team, members: { key, name, cells: Point[] }[] }[] }
deepDives: { source: "Notes", sourceNote, scorecardTeamCount, coveredTeamCount,
             teams: [{ team, primaryKpi, periods: { key, label, shortLabel }[],
                       kpis: { label, latest?, points: { period, value }[] }[], memberLabels[],
                       members: { key, name, period, periodLabel, hasScoreHistory, values: { label, value }[] }[] }] }

Mix   = { members, scored, average?, band, green, yellow, red, grey }
Point = { period, score?, band }   (a period with no data: score absent, band "Grey")
Rank  = { key, name, team, score?, band, delta?, consecutiveRed }
```

`band` is `Green`, `Yellow`, `Red` or `Grey`; trigger codes are `RedNow` ("Red now"), `RedStreak` ("2 or more Red
periods"), `Drop` ("Drop of 10 or more"). `employees.people[].history` lists only the periods the person has a row in (a
row without a score has no `score`), so the client can tell "no row" from "no score" as the old dialog did; the heatmap,
trajectory and cohort `cells` / `points` have one entry for every period. Deep Dives is full history at the grain and is
not scoped to the selected period (`AnalyticDashboard.jsx:246-251` passes it the model only).

## Dependencies on other modules

- Access (BR-ACC-001, ADR 0006): the `ScopePolicies.Sfr3` caller check; ADR 0007 for previews.
- Team Roster (`app.EmployeeRosters.EmployeeSystemName`, BR-ACC-010): the match source (read only here).
- System Settings, SFR3 Employee Details (BR-SYS-001, decision #4): the place that maintains
  employee to system-name links, built by Plan 10. The unmatched link here is separate: it sets the
  employee id on the SFR3 row only and never writes the roster (ruling R11), so the name stays
  unmatched on the next upload of another period until the roster holds it (a re-upload of the same
  row keeps the link, ruling R23).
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

Recorded as the plan was built. Differences from the old portal are tracked in `docs/ISSUES.md` (ISS-014, ISS-015).

- Parity difference (ruling R9): the old dashboard let the stored `Color` override the score at
  month grain, so a row with score 55 and Color "green" was Green there; CoreTrack bands by score
  only (Red) and shows `Color` only in the Scorecard Aggregate table. Open question (bc).
- Re-upload order (BR-SFR3-005): the import retires the current copies and SAVES first, then inserts
  the batch and the new rows, inside one transaction (`IUnitOfWork.ExecuteInTransactionAsync`), so
  the filtered unique index never sees two current copies. EF Core already orders an UPDATE before
  an INSERT of the same table in one save; the explicit first save does not rely on that. All writes
  go through EF (no raw SQL, so the filtered-index SET options are always right, R4).
- Two imports of the same row at the same moment: the second one's insert hits the filtered unique
  index; the whole file is rolled back and the caller gets 409 "Another SFR3 import saved the same rows
  at the same time ... Upload it again."
- Matching reads every ACTIVE `app.EmployeeRosters` row with a system name (the team's own active
  flag is not checked, as BR-SFR3-004 says "active roster row"); two active rows of the SAME employee
  with the same name are one match, not ambiguous. The link uses the same test for the employee.
- Unreadable score: the old Performance Metrics import stored a non-numeric score as no score;
  CoreTrack rejects the row (ruling R13, open question (bg)). An empty score is still no score.
- Link picker (ruling R18): the employee list never offers the caller (BR-ACC-004), so an uploader cannot
  link a row to themselves from the UI, and the link endpoint refuses it too (409, ruling R25); another
  Admin, OM or BPM has to link it. The picker also needs an active roster TEAM with a department and the
  person active in HRIS, which is narrower than the link's own check (any active `app.EmployeeRosters`
  row), so a person on an inactive team or a team with no department can be linked only through the API.
- The Sfr3Import file purpose (`FilePurposes`, and the client's `FILE_PURPOSES`) takes `.xlsx` only, as
  the import does (ruling R5; final security pass).

### Differences from the old portal (expect these when comparing figures)

- **All copies versus current only.** The old portal showed every uploaded copy of a row; CoreTrack
  shows only `IsCurrent = 1` (BR-SFR3-005). After a re-upload the old copies are kept but never counted,
  so a month that was uploaded twice can differ. Compare against the newest copy. (ISS-014)
- **Colour override (R9).** The old month view let the stored `Color` win over the score; CoreTrack bands
  by score only. A row with score 55 and `Color` Green is Green in the old portal and Red here. Open
  question (bc).
- **Default period.** The old portal opened on the latest period with data; CoreTrack opens on the latest
  period with data that is not after today (a mistyped future month is not the default). An explicit
  period is always honoured.
- **Cadence de-duplication (bf).** The re-upload key includes the cadence. If one person has two cadences
  in the same month, both stay current, and the dashboard counts the one with the higher `AggregateId`
  (the later upload), as the old per-month reduction did.
- **Notes KPIs.** Derived from `Notes` (ruling R14), placed in Deep Dives and labelled as such; the spec
  does not list them. Averages include counts such as Points (open question (bh)).
- **Rejected rows.** Per-row rejection with a batch record (R13), where the old Performance Metrics
  import dropped bad rows silently and the old Scorecard Aggregate import refused the whole file.
- **Team trajectories (R21).** Neutral lines with click-to-highlight, not one colour per team.
- **Drop edge at 9.95.** Rounded to one decimal half-up, a raw drop of exactly 9.95 reads -9.9 and is not
  listed; the old JavaScript float arithmetic sometimes listed it. A drop of exactly 10.0 is listed.
  (ISS-014)

### Other traps

- **Streak is trigger 1 plus a quirk.** `RedStreak` needs the person to be Red now, so it never adds anyone
  `RedNow` has not already listed; it only shows the longer history (ruling R10). Every trigger that
  fired is shown as a reason.
- **In-memory key versus SQL collation.** The importer finds "the same row" with a trimmed, upper-cased
  name in memory; the unique index compares with the column's SQL collation, which can treat some names
  as equal that the in-memory key keeps apart (for example width variants). The result is a 409 that
  reads like a race ("Another SFR3 import saved the same rows at the same time ... Upload it again.")
  and repeats until the data is fixed. If it persists, look for two names that differ only in such
  characters. Pending Ralph's live check.
- **The link picker never lists the caller, and is narrower than the link check** (see "Link picker"
  above; ISS-015). The picker needs an active roster team with a department and an employee active in
  HRIS; the link accepts any active `app.EmployeeRosters` row other than the caller's own.
- **Two links of the same row at once: the later one wins.** Both requests pass the "still unmatched"
  check before either saves, so the second save overwrites the first (ruling R26 accepts it: the
  generic repository has no conditional update, and both links are deliberate). If two people work the
  unmatched list together, refresh it before linking. (ISS-015, `docs/SECURITY-NOTES.md`)
- **A link survives a re-upload of the same row** (ruling R23). When the roster still does not match the
  name, the new current copy keeps the employee of the copy it replaces; a roster match always wins.
  The carried employee is not re-checked against the roster, so an employee matched earlier whose
  roster row has since gone inactive stays on the re-uploaded row. The same name in ANOTHER period is
  unmatched until the roster holds it. Open question (be).
- **The import result lists at most 1,000 issues** (ruling R26). The tiles (Rejected, Unmatched) are
  the true counts; the list holds the first 1,000 issues in row order and says "Showing the first
  1,000 of N issues". Fix the listed rows and re-upload to see the rest. `ErrorsJson` stores the same
  capped list with the total and counts by kind.
- **Upload bounds** (ruling R26). One `.xlsx` of at most 20 MB, at most 50 MB unpacked and 100,000
  data rows on the first worksheet (other worksheets are not read, but they count toward the 50 MB);
  a larger file is a 400 naming the limit. NOTES over 2,000 characters reject the row. A formula is
  read from its saved result; a workbook saved by a tool that stores formulas without results (some
  exports) has those cells rejected, so open and save it in Excel first.
- **One import at a time.** A second import while one is running answers 409 "Another import is
  running; try again in a moment." at once (it does not queue). The gate is per server process: with
  more than one IIS worker process each has its own.
- **A Scorecard Aggregate MONTH that is not the 1st** (ruling R24, open question (bi)). The import keeps
  the date as given, and the re-upload key is the exact date, so a row dated 2026-10-31 and one dated
  2026-10-01 for the same person and cadence are TWO current rows for October: the dashboard counts the
  later upload for the month, while Scorecards and Performance Evaluations read both. The data list's
  month filter asks for the whole month (1st to last day), so both show there.
- **Import time limit and an aborted request.** The client waits 120 s for an import. Under IIS
  in-process hosting the ANCM `requestTimeout` does NOT apply, so the server is not cut off at 120 s;
  when the client gives up, the browser aborts the request, `RequestAborted` cancels the token passed
  into the parser and the transaction, and the import stops and rolls back, unless it is already
  committing (then it is saved). Either way the browser shows "failed": check Import history before
  uploading again. Not measured against a large real file yet; pending Ralph's live check.
- **The uploaded file is not kept.** Only the parsed rows and the batch record (counts, `ErrorsJson`) are
  stored; file storage is deferred (`sfr3_align_3`). A re-check needs the original from the uploader.
- **Team Leads see SFR3 numbers only in scorecards and evaluations.** The dashboard, the two lists and the
  imports are Admin, OM and BPM only (BR-SFR3-001); other roles get 403.
- **Notes KPI values are capped below one trillion.** A value with more than 12 digits before the point
  is not a KPI (an id list such as "Tickets: 4512345, 4512346" loses its commas and would read as one
  huge number); this keeps the per-month sums from overflowing, which made the dashboard answer 500 for
  everyone before the final fix wave. The dashboard still loads every current row of both tables per
  request (no cache): a performance watch item (`docs/SECURITY-NOTES.md`).

## Open questions

The lettered items are in `docs/BUSINESS-RULES.md` under "Open questions for Ralph".

- (bc) Score-only band (stand-in) versus the old stored-colour override (BR-SFR3-002).
- (bd) What the watchlist drop and streak compare with; period averages at quarter and year grain
  (BR-SFR3-003).
- (be) Link sets the SFR3 row only (a re-upload of the same row keeps it, R23); a duplicate active
  roster name leaves the row unmatched;
  inactive employees (BR-SFR3-004).
- (bf) Cadence in the re-upload key and in the old month de-duplication (BR-SFR3-005).
- (bg) Whole-file or per-row rejection, blank cadence, unreadable score (BR-SFR3-006).
- (bh) Notes KPIs are not in the spec; placed in Deep Dives, labelled "derived from Notes"
  (BR-SFR3-002, BR-SFR3-003).
- (bi) Normalise a Scorecard Aggregate MONTH to the first of its month at import, or keep the date as
  given (BR-SFR3-002, BR-SFR3-005).
