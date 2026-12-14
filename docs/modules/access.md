# Access and signature (cross-cutting)

## Purpose

Defines who may reach, create, edit, sign and delete employee records in every module, and the
signature lifecycle they share. Record-level access is applied by one shared scoping service
(ADR 0006) on top of the `app` access tables (ADR 0005). Modules declare their rules; they do not
re-implement them.

## Main entities

All nine tables are in the `app` schema (`references/database/Sql/App_Schema.sql`, the schema of
record, ADR 0001) and mapped in `Domain/Entities/CurrentApplication/Tables/App/`.

- `app.UserAccessTypes` (stable `AccessTypeCode`; the eight codes are in `AccessTypeCodes`), `app.Permissions`, `app.UserAccessTypePermissions`
- `app.UserAccess` (which user holds which access type; a user may hold several)
- `app.SystemMenus` (one row per menu; section rows use a `#` path), `app.UserAccessTypeMenus` (access type x menu)
- `app.EmployeeSavedSignatures` (max 3 active per employee; stamped by `SavedSignatureService`)
- `app.RosterTeams`, `app.EmployeeRosters` (team and team lead; the source for team scope and, since ISS-001, for the Department / Business Unit / Employee pickers and the Business Unit shown on records, BR-ACC-010)

Read-only views as deployed (`references/database/Current/app_views.sql`, ADR 0008), all in `app`:

| View | Mapped as | Columns | Read by |
| --- | --- | --- | --- |
| `CombinedUserInformationView` | `VwCombinedUserInformation` | snake_case + `DepartmentId` | logins: `CurrentUser`, `UserAccessService`, the senior-staff overlay |
| `TraineeEmployeeView` | `VwEvrTraineeEmployee` | snake_case | the employee directory (identity, self-reach, Agent fallback, department reach) |
| `ShiftAttendanceLogsView` | `VwEvrShiftAttendanceLog` | snake_case | Trainee Attendance detection |
| `StaffingLogsView` | `VwStaffing` | PascalCase | Scorecard / Performance Evaluation attendance snapshots |
| `OperationEmployeeView` | `VwOperationEmployee` | PascalCase | Scorecard / Performance Evaluation |
| `DepartmentsView` | `VwDepartment` | `id`, `Name`, `alias` + PascalCase ids | the roster pickers (ISS-001): names for the `RosterTeams.DepartmentId` values |
| `DepartmentTeamsView` | not mapped | | the first module that needs it |

The C# names still carry the old view names (`VwEvr…`, `VwStaffing`); only the mapped object
changed.

Code that applies them: `CurrentUser` (effective access types and permissions, ADR 0005),
`PreviewContext` (ADR 0007), `EmployeeDirectory` (who is on whose team or in whose department; `IsRosteredAsync` = has an active roster row),
`RecordScope` + `ScopePolicies.EmployeeRecord` (ADR 0006), `RecordLifecycle` (signatures), `RecordFileReader`.

Roster pickers (ADR 0011, BR-ACC-010), in `Application/Features/Shared/Roster/`:

- `IRosterPickerService` (`GetDepartmentsAsync(policy)`, `GetBusinessUnitsAsync(policy, departmentId)`,
  `GetEmployeesAsync(policy, departmentId, businessUnitId)`): the three pickers, limited to the employees
  the policy's record scope reaches, never the caller, HRIS-active employees only. The Scorecard,
  Performance Evaluation, Coaching, PIP and OVR controllers call it from their `dropdowns/*` routes with
  `ScopePolicies.EmployeeRecord`, and the Policies controller with `ScopePolicies.Policy` (ISS-010).
  `OfferedBusinessUnitIdsAsync(policy, ids)` answers which submitted roster teams the Business Unit picker
  would offer the caller (Policies create checks its `BusinessUnitIds` with it).
- `RosterTeamNames`: the subject's current active roster team name (the Business Unit on detail, PDF and the
  Home Violations hint; no roster row = null, no HRIS fallback) and `MemberIds(team)`, the subquery behind the
  dashboard Business Unit filter.
- `ScopePolicy.RequiresRosteredSubject` (set on `ScopePolicies.EmployeeRecord`): `RecordScope.EnsureCanCreateAboutAsync`
  ends with `IEmployeeDirectory.IsRosteredAsync` and answers 409 "This employee is not on the Team Roster. Add them to a team before creating a record about them." It is the last gate, after the 404 and
  create-type checks.
- Policies is on the roster since ISS-010 (ADR 0011 section 8): pickers, Business Unit targets, the required
  set and the Business Unit shown all use roster teams (`docs/modules/policies.md`). It does not set
  `RequiresRosteredSubject`: a policy is not a record about the employee. `IScorecardDropdownService` is gone.
- `RosterTeamNames.CurrentTeamsAsync`: the current roster team id and name per employee (same selection as the
  names), used for the team Policies records on an employee row.

## Permissions and menus

- **Permission catalog.** 61 codes, seeded by `App_Schema.sql` section 6.2 (`app.Permissions`), including
  `savedsignature.view/create/delete` and `systemsettings.view/create/edit/delete`.
- **Who holds which permission, and who sees which menu**, is seeded by
  `references/database/Sql/App_Menus_And_Grants.sql`: 26 `app.SystemMenus` rows (5 section rows, the
  module rows, the 8 Trainee Attendance pages), 124 `app.UserAccessTypeMenus` grants and 287
  `app.UserAccessTypePermissions` grants. It joins by code and menu path, never by id, and a second
  run changes nothing. It never deletes; its drift report lists rows and grants it does not know.
- **System Configuration** (menu rows, access types, permissions, user access) is an Administration menu row
  granted to ADMIN only, and its endpoints use `systemsettings.*`. Its writes ALSO require the caller's
  real access types to include ADMIN (`ICurrentUser.IsRealAdminAsync`, security audit M2), so a
  `systemsettings.*` grant to another type never lets that type change access. Nobody creates,
  reactivates, retypes, deactivates or removes their own grant, and a grant must name an existing login
  (all 409).
- **The senior-staff overlay (BR-ACC-003) counts every senior grant ever held**, active or not, of an
  active or inactive type, keyed on the employee login (security audit M1). Offboarding does not lift it;
  a demotion does not either (open question (h) in `docs/BUSINESS-RULES.md`).

## Business rules

- Access and scope: BR-ACC-001, BR-ACC-002, BR-ACC-003, BR-ACC-004, BR-ACC-005, BR-ACC-006 (open, decision #3), BR-ACC-010 (roster pickers and the roster-membership gate)
- Signature lifecycle: BR-SIG-001, BR-SIG-002, BR-SIG-003, BR-SIG-004, BR-SIG-005, BR-SIG-006, BR-SIG-007, BR-SIG-008, BR-SIG-009

## Roles and permissions

| Role / access type | Permission string | What it allows |
|--------------------|-------------------|----------------|
| Admin (`ADMIN`) | See `app.Permissions` seed (61 codes) | All records; create; edit until signed; delete any |
| OM (`OPERATIONS_MANAGER`) | See `app.Permissions` seed | As Admin |
| BPM (`BUSINESS_PROCESS_MANAGER`) | See `app.Permissions` seed | As Admin |
| HR Personnel (`HR_PERSONNEL`) | See `app.Permissions` seed | All records, view only (decision #2 may narrow this) |
| Department Lead (`DEPARTMENT_LEAD`) | See `app.Permissions` seed | Own department; create; edit own until signed; delete own unsigned |
| Senior Team Lead (`SENIOR_TEAM_LEAD`) | See `app.Permissions` seed | Own team and sub-team (decided by Ralph, 2026-11-20, BR-ACC-001; sub-team definition pending his confirmation); create; edit own until signed; delete own unsigned |
| Team Lead (`TEAM_LEAD`) | See `app.Permissions` seed | Own team; create; edit own until signed; delete own unsigned |
| Agent (`AGENT`) | See `app.Permissions` seed | Own records only; no create, edit or delete |

A user holding several access types may do an action if any one type allows it; they are read-only only when every type is read-only (BR-ACC-001). Records about anyone holding a senior code (OM, BPM, STL) follow BR-ACC-003 even if the subject also holds a higher code. Open questions are listed in `docs/BUSINESS-RULES.md`.

Exact permission strings are per module and live in each module's doc and the `app.Permissions` seed.

## Endpoints

The record rules apply to every module's endpoints. The foundation itself exposes:

| Route | Purpose | Permission |
| --- | --- | --- |
| `GET api/authentication/verify_token` | The caller and their effective access types; also `preview` and `canPreview` (ADR 0007) | token only |
| `GET api/authentication/user_menus` | `{ accessTypes, menus }` for the sidebar, plus `preview` and `canPreview` | token only |
| `GET api/authentication/user_menu_paths` | Menu paths the caller may reach | token only |
| `api/saved-signatures` (GET, POST, DELETE `{id}`) | The caller's own saved signatures; max 3 active; 409 at 3 or for a non-employee login | `savedsignature.view/create/delete` |
| `api/system-menus`, `api/user-access`, `api/user-access-types` | System Configuration | `systemsettings.*` |

## Dependencies on other modules

- Every employee-record module (Scorecard, PEV, Coaching, PIP, OVR) applies these rules.
- Team Roster and HRIS employee data for team and department scope (ADR 0006); the Team Roster for the pickers (ADR 0011).
- System Settings for BR-SIG-009 (checklist items, signers, templates, metric sources).
- `[cas.coretrack]` reads logins and HRIS through its `app` views, so `[cas.super_application]`,
  `[core.hris]` and `[system_hris]` must be on the same SQL Server instance (they are on .3 and .4).
- File storage (`IFileStore`, `Files:Root`) for any module that uploads.

## Known gotchas

<!-- The most valuable section over time. Add an entry whenever something surprises you. -->

- **`CreatedBy` / `UpdatedBy` hold the HRIS EmployeeId, never the login id (ADR 0010).** The audit
  interceptor stamps `ICurrentUser.GetEmployeeIdAsync()`, and "own" (edit or delete for DL, STL, TL)
  compares `CreatedBy` with the caller's EmployeeId. `ICurrentUser.UserId` (the login) is only for
  `app.UserAccess.UserId`, the key a grant is attached to. A signed-in login that is not an HRIS
  employee gets 403 on any write. Old Ops Portal rows already hold the creator's EmployeeId, and for
  every employee login the login id equals the EmployeeId (checked 2026-11-24), so migrated rows count
  as "own" with no conversion.
- **Save with `SaveChangesAsync`.** Resolving the EmployeeId queries the database, so the synchronous
  `SaveChanges` throws when a signed-in user changes a row that has a "who" column.
- **No creator reach yet.** A creator loses sight of a record once the subject leaves their reach. The
  old portal let a creator keep seeing it; Plan 05 (BR-PIP-005 creator check-ins) must add a hook to `ScopePolicy`.
- **Some `app` unique constraints are not filtered on `IsActive`**, although ADR 0002 says uniqueness is
  active-scoped. Services work around it with a 409 on duplicates and by reactivating a deactivated row.
  The schema and align scripts still need a decision.
- **Two tables get their times from services, not the interceptor.** `EmployeeSavedSignature`
  (`CreatedAt`, `DeletedAt`) and `UserAccessTypeMenu` (`CreatedAt`) lack the auditable interface, so a
  new write path must set those times from `IDateTimeProvider` (EF always sends them, ADR 0009). Their
  "who" column (`UserAccessTypeMenu.CreatedBy`) is stamped by the interceptor, like every other.
- **SQL Server compatibility level must be 130 or higher** on `cas.coretrack`. EF Core 9 translates
  `Contains` over a list with `OPENJSON`, which older levels do not have. Confirm it before first run.
- **Map `ISignature.IsDeleted` where the signature table has the column.** The interface has a default
  member returning false, so a module that forgets to map it counts soft-deleted signatures as live
  (Scorecard's table has the column).
- **A module's signature table needs a unique index on (Record, Role)** (BR-SIG-006). Scorecard,
  Coaching and Performance Evaluation signature tables lack one; Scorecard's needs `WHERE IsDeleted = 0`.
  `RecordLifecycle` gives a clean 409 first, but the index is the backstop.
- **`rowActions` treats an action as a write unless it says `readonly: true`** (destructive ones always
  are writes), so View and Download menu items must be flagged, or they vanish for
  HR view-only users and during an Admin preview.
- **`[ReadDuringPreview]` goes only on POSTs whose service is side-effect free** (ADR 0007). The
  reflection test only allows it on `table` and `.../table` routes (a whitelist); it cannot see what the service does.
- **`npm run verify:templates` destroys uncommitted work.** `tools/verify-templates.mjs` ends with
  `git checkout -- .` and `git clean` (src and the generated SQL folder), success or failure. Commit
  first, check `git status` is clean, and never run it while anyone else has uncommitted edits.
- **`App_Menus_And_Grants.sql` runs AFTER `01_App_Migration.sql`.** The migration requires
  `UserAccessTypes` and `Permissions` empty and deletes them first; the grants script joins by code, so
  the migrated ids do not matter. Set `@SystemUserId` at the top, and run with `sqlcmd -I -b`. Run it a
  second time and every "changed" counter must read 0.
- **The view names changed on the dev server (2026-11-24).** The code first mapped the planned
  `app.vw_*` names; the deployed views are `app.*View` (table above). A mapping that names a view
  that does not exist builds and passes the unit tests, then fails at runtime with "Invalid object
  name". Map from `references/database/Current/`, not from the design scripts.
- **`app.TraineeEmployeeView` must LEFT JOIN Departments.** With an inner join an employee with no
  department drops out of the directory (no self-reach, no Agent fallback, and no EmployeeId, so they
  cannot write). Fixed on the dev server on 2026-11-24
  (`Manual/app_views_align_1_TraineeEmployeeView.sql`); production needs the same script.
- **`StaffingLogsView` reads `[system_hris]`, not `[core.hris]`.**
- **`Files:Root` must be set** (absolute path, outside the web root) in the environment's appsettings
  before anything resolves `IFileStore`; the app throws a message naming the key otherwise. It is
  unset in the shipped appsettings (only `.example` files show a placeholder). Agreed value, on the
  server and on development machines alike: `C:\systemroot\cas\system_documents\coretrack`, next to
  the old Ops Portal's `C:\systemroot\cas\system_documents\ops_portal` (its `BaseFileLocation`) and
  outside the deployed site. Each `FilePurpose` gets its own subfolder (e.g. `coaching-attachments`).
  Never point it inside the repo: the old portal's development rule (content root) committed real
  uploads into its source tree.
- **A user with no `app.UserAccess` row is an Agent only if they are an employee login.** Any other
  login gets no codes and no permissions. HR-only users have no own-record access (decision pending).
- **Edit and delete of a record about yourself are refused for everyone** (409), Admin included. See
  ADR 0006, Amendments.
- **Client write permissions come from the effective types.** During an Admin preview the sidebar,
  `accessTypes` and permissions are the previewed role's; the real Admin only sees the preview bar.
- **Roster team ids and HRIS team ids are different numbers; never join or compare them.** Roster team 11
  is "Recovery - Prevention Saves", HRIS team 11 is "Data Generalist (Utilities)". A Business Unit id from
  `dropdowns/business-units` or the dashboard filter is a `RosterTeams.TeamId`. Since ISS-010
  `pol.DocumentPermissions.TeamId` is a roster id too (rows written before it held HRIS ids until
  `pol_align_2_TeamTargetsToEmployees.sql` freezes them). A join between the two
  spaces builds, runs and returns wrong rows.
- **An employee with no active roster row cannot have a record created about them (409, BR-ACC-010)**, for
  every role, Admin included, until they are rostered, and they appear in no Employee picker. The same 409
  comes from the before-create endpoints (Coaching `form?employeeId=`, Performance Evaluation
  `template?employeeId=`, both summary reports, OVR `employees/{id}/placement`), after the 404 and access
  checks. PIP check-ins do not call it.
- **`dropdowns/employees` answers 400 without `businessUnitId`** (`[BindRequired]`), and OVR's also without
  `departmentId`. The client calls it only once the Business Unit is chosen.
- **ISS-001 roster coverage (Phase 0 of `docs/superpowers/plans/2026-12-09-iss-001-roster-pickers.md`).**
  Once the pickers read the Team Roster (ADR 0011), an employee with no active roster row cannot be
  picked or written about. `references/database/Manual/iss001_check_01_RosterCoverage.sql` counts the
  gaps (read-only). Counts only here; the rows (with names) stay out of the repo. `cas.coretrack` on .3
  is not in use yet, so .4 holds the current data. Ralph re-runs the script on .3 after the go-live
  migration (`docs/ISSUES.md` ISS-009).

  | Check | .4 (2026-12-09) |
  |---|---|
  | C1 Unrostered operations employees | 20 (department 14: 10, 19: 5, 15: 3, 25: 1, 27: 1) |
  | C2 Rostered but inactive or missing in HRIS | 0 |
  | C3 Active teams with no usable department | 0 |
  | C4 Team department differs from member's HRIS department | 0 |
  | C5 Employees on more than one active roster row | 0 |
  | C6 Team Lead / Senior Team Lead holders who lead nobody | 0 (only 3 holders on .4) |
  | C7 Active teams outside operations | 0 |
