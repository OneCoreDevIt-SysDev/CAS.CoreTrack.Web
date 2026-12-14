# Policies (Policy Documents)

## Purpose

An administrator publishes a Word policy document to a department, to business units or to
specific employees. Every employee in that audience must read it and acknowledge it with a
signature. Management signs the document in one or more named roles, and can sign an individual
employee's copy. The dashboard shows, per document, how many of the required employees have
acknowledged; the summary page lists every required employee as Acknowledged or Pending and lets
a publisher add employees later. Preview and download give the signed Word copy, stamped on the
fly. Plan 06. Prototype: `docs/superpowers/specs/2026-11-20-coretrack/prototype-reference.md`
section 2, Policies and File Manager.

A policy acknowledgement is not a scorecard, a performance evaluation or a coaching log: it has
no score, no comment and no Pending / Completed status on the document. The status here is per
employee, Acknowledged or Pending (BR-POL-004).

"Mine" (My Records, `GET /mine`, the employee page) means the live documents that are assigned to
me (I am in the required set) or that I have acknowledged, even if I have since left the audience
(BR-POL-001, ruling R10).

## Carried over vs new

Old portal paths are under `C:\Users\Ralph.Magat\repos\core-ops-portal` (read only), client in
`cas.opsportal.web.client/src/features/document_policy`, server in
`Core.Agile.OpsPortal.Web.Server` (`PolicyController`, `DocumentPolicyServices`,
`PolicyDocumentHelper`, `PolicyDocumentTemplateRepository`, `PolicyEmployeeAcknowledgmentRepository`).
`PC`, `DPS`, `TplRepo` and `AckRepo` below are those files.

Carried over (verified in the old code):

- Three assignment levels (Department Only, Business Unit, Specific Employees) and the rows each
  writes (BR-POL-002; `DPS:43-93`); document name up to 550 characters
  (`PolicyDocumentTemplateConfig.cs:15-31`).
- The Department Lead sees documents that have a permission row for their department
  (BR-POL-001; `TplRepo:29-35`); soft delete keeps files, rows, acknowledgements and signatures
  (`TplRepo:134-160`).
- Who must acknowledge is worked out at query time from active employees, so new hires in scope
  appear as Pending and people who leave scope drop out (BR-POL-004; `AckRepo:80-102`).
- Add Employee later, with the `added` / `skipped` answer and the reasons `not_found`,
  `already_acknowledged`, `already_assigned` (BR-POL-004; `DPS:402-443`).
- Acknowledgement is a signature only, no comment, not gated on management signatures (BR-POL-005;
  `PC:162-183`).
- Management signs in a role; any `policy.sign` holder may sign any role; Sign Copy only after the
  employee acknowledged, and the copy signature replaces the Management slot in that employee's copy
  (BR-POL-006; `DPS:564-574`, `PolicyDocumentHelper.cs:44-57`).
- Word templates with `{EmployeeSignature}` and `{ManagementSignature}` style placeholders; the
  signature image followed by "First Last / MMMM dd, yyyy hh:mm:ss tt"; unfilled placeholders blanked
  (BR-POL-003; `PolicyDocumentHelper.cs:70-78,157,175,183`).
- Download of an acknowledged employee's copy named `{Document}_{First}_{Last}`, with the old text
  "This employee has not acknowledged the document." when not acknowledged (`DPS:270-297`).
- Dashboard card and table views, Preview, Document Summary with Add Employee and Sign Copy,
  and the employee page "ACKNOWLEDGE AND SIGN" (prototype; `PolicyTable.jsx`, `PolicyCards.jsx`,
  `AcknowledgementDocument.jsx`).

New in CoreTrack:

- One acknowledgement per employee per document, enforced by the database and answered 409 with a
  clear message; the old portal had no assignment check, no deleted check and no unique key, and a
  repeat post silently succeeded (BR-POL-005).
- Every route is scoped: a document outside the caller's reach, or a deleted one, answers 404; the old
  Department Lead filter applied to the dashboard list only (BR-POL-001, BR-ACC-005).
- The Senior Team Lead sees assigned documents only (the old portal gave STL the admin dashboard);
  Team Lead and Agent likewise (BR-POL-001).
- An employee row matches on the employee id alone, so a specifically assigned employee who transfers
  stays assigned; progress counts only required employees; "already assigned" covers coverage by
  department or business unit (BR-POL-004).
- The assignment label is derived (Department over Business Unit over Specific Employees), so Add
  Employee does not change a department document's label (BR-POL-002).
- A Department Lead publishes and adds employees only within their own department (BR-POL-002,
  BR-POL-004).
- Required signers are data (`ManagementRoles` and `DocumentManagementRoleMap`); with none named,
  "Management" applies (BR-POL-006).
- A re-signed management or copy signature keeps the earlier one as history (BR-POL-006, BR-SIG-007).
- The signed copy is stamped with OpenXML in memory and previewed in the browser; no Microsoft
  Graph conversion and no cached files on disk. `.docx` only (BR-POL-003; Ralph 2026-12-02).
- The file is saved before the row; a failed save leaves no orphan document (BR-POL-002).
- The summary filter defaults to All (BR-POL-004).
- The Home tile "Policy acknowledgement" and the Home awaiting / recent-activity rows for Policy
  Documents (BR-POL-004, `docs/modules/dashboard.md`).
- Delete confirmation says what really happens (the old text said "permanently").
- A document I acknowledged stays mine after I leave its audience: it stays in `/mine`, `GET /{id}`
  and my own preview and download, and acknowledging it again is 409 "You have already acknowledged
  this document." (BR-POL-001, BR-POL-005; ruling R10, 2026-12-02).
- A Word file is inspected before it is trusted: a corrupt or unsafe `.docx` is refused at upload (400)
  and, if one is stored anyway, at preview and download (409 "This document cannot be displayed.").
  See Known gotchas and `docs/SECURITY-NOTES.md` (BR-POL-003).
- A document whose file is unavailable cannot be acknowledged: 409, `canAcknowledge` is false and
  Home does not count it as awaiting (BR-POL-005, BR-ACC-007).
- A Department Lead's reach on a document that covers several departments is narrowed to the DL's
  own department (BR-POL-001; open question (ar)).
- A Business Unit is a Team Roster team, as in the record modules (ISS-010, ADR 0011 decision 8, BR-ACC-010):
  the pickers, the targets, who a Business Unit document requires (roster membership), the badges and the
  summary's Business Unit. The old portal used HRIS teams; its team targets are frozen into specific-employee
  targets by `Manual/pol_align_2_TeamTargetsToEmployees.sql` (Ralph, 2026-12-15).

## Main entities

Schema `pol` (`references/database/Sql/Policy_Schema.sql`, DESIGN NOTES at its top):

- `pol.Documents`: the policy document: name, original file name, soft delete, created by and at.
  Plan 06 adds `StoredFileName` (the file store's generated name; NULL for a migrated document whose
  file is not copied yet) through the align script `Manual/pol_align_1_StoredFileName.sql`, which
  Ralph runs (ADR 0008).
- `pol.DocumentPermissions`: the assignment rows (department; department and team; department, team
  and employee). The audience is these rows read against today's employees (BR-POL-004). `TeamId` is a
  Team Roster team (`app.RosterTeams.TeamId`, ISS-010, ADR 0011 decision 8), never an HRIS team: on a
  Business Unit row it is the target and `DepartmentId` is the roster team's department; on an employee
  row it records the employee's roster team at the time (NULL when unrostered) and `DepartmentId` their
  HRIS department. Rows written before ISS-010 held HRIS team ids; `Manual/pol_align_2_TeamTargetsToEmployees.sql`
  freezes those Business Unit targets into employee rows (see Known gotchas).
- `pol.Acknowledgments`: one row per employee per document, with the signature image and time;
  unique on (document, employee) (`UQ_Acknowledgments_Document_Employee`).
- `pol.ManagementRoles`: the signer roles (display name, `TemplatePlaceholder`, display order,
  active); the seeded role is `Management`.
- `pol.DocumentManagementRoleMap`: the roles a document requires; no rows means `Management`.
- `pol.ManagementSignatures`: one ACTIVE signature per document and role
  (`UX_ManagementSignatures_Document_Role_Active`), older ones soft-deleted.
- `pol.EmployeeAdminSignatures`: the per-employee copy signature, one active per document and
  employee (`UX_EmployeeAdminSignatures_Document_Employee_Active`).
- Employee and department names come from the HRIS directory views; Business Unit names, and the
  employees on a Business Unit, from the Team Roster (`app.RosterTeams`, `app.EmployeeRosters`); all read only.

## Lifecycle

1. Publish: an Admin, OM, BPM or DL (`policy.create`) uploads a `.docx`, names it, picks exactly one
   audience level and, optionally, the required management signers (BR-POL-002, BR-POL-003, BR-POL-006).
2. Required set: computed from the rows against active employees (BR-POL-004). Nothing is
   materialised.
3. Acknowledge: each required employee opens the document (preview of their own copy) and signs once
   (BR-POL-005).
4. Management signs the document in each required role, and may sign an acknowledged employee's copy
   (BR-POL-006). Neither is a precondition for acknowledging.
5. Add employees later (BR-POL-004).
6. Delete: soft; the document leaves every list and answers 404 (BR-POL-001).

## Business rules

IDs are in `docs/BUSINESS-RULES.md`; all are `Proposed`.

- BR-POL-001: access by manage reach and assigned reach (assigned includes documents I acknowledged);
  404 outside both; soft delete; DL narrowing on multi-department documents.
- BR-POL-002: exactly one assignment level; the rows written; derived label; DL publishes only into
  their own department; file saved before the row.
- BR-POL-003: `.docx` only; package inspected; stamped in memory; preview and download as `.docx`;
  migrated file missing is 409; unusable file 400 at upload, 409 at preview and download.
- BR-POL-004: required set at query time; Acknowledged / Pending; progress; add employees later; tile.
- BR-POL-005: one acknowledgement per employee per document; 404 / 409 cases, including a file that
  is unavailable.
- BR-POL-006: required signers; management signature with history; copy signature.
- Related: BR-ACC-001 to BR-ACC-005, BR-ACC-007, BR-ACC-008, BR-ACC-009, BR-SIG-004, BR-SIG-006,
  BR-SIG-007.

### Acceptance criteria

Test names start with the rule ID, e.g. `BR_POL_005_one_acknowledgment_per_employee`,
`BR_POL_004_new_hire_in_an_assigned_department_is_pending_and_inactive_drops_out`
(`tests/CAS.CoreTrack.Application.Tests/Policies/`; the package inspector tests are in
`Documents/PolicyPackageInspectorTests.cs`).
The values below are examples; the access-type codes are the stable codes, never names.

- BR-POL-001: Given an Admin, OM or BPM, then the dashboard table lists every live document.
- BR-POL-001: Given a Department Lead of department 5 and documents A (a permission row for
  department 5 and one for department 7), B (department 7 only), then the table lists A and not B,
  and `GET /{B}/summary` answers 404.
- BR-POL-001: Given a Team Lead, STL or Agent assigned document C, then `GET /mine` lists C, the
  employee page opens, `POST /table` returns no rows and `POST /{C}/employees` answers 403 (no
  `policy.edit`; the route filter answers before the service); given a caller with no `policy.*` permission (HR_PERSONNEL under D2), then every route
  answers 403.
- BR-POL-001: Given a document that is neither assigned to nor managed by the caller, then every route
  answers 404, the same as a missing id.
- BR-POL-001: Given an Admin who deletes document C, then it is soft-deleted (`IsDeleted`, who and
  when set), the files, rows, acknowledgements and signatures remain, and a second delete answers 404;
  given a DL who deletes a document outside their department, then 404.
- BR-POL-001: Given the delete confirmation, then the wording does not say "permanently".
- BR-POL-001: Given an employee who acknowledged document C and then left its audience, then C is still
  in `GET /mine`, `GET /{C}` opens and their own preview and download work; given one who never
  acknowledged, then C is gone (`R10_a_transferee_who_acknowledged_still_has_the_document_and_their_own_copy`,
  `R10_a_transferee_who_never_acknowledged_loses_the_document`).
- BR-POL-001: Given a Department Lead of department 19 on a document assigned to departments 19 and 7,
  then the summary lists only department 19's employees, the figures count only them, `download?employeeId=`
  and copy-sign for a department 7 employee answer 404 "Employee with id {id} was not found.", and delete
  and management sign answer 409 "This document also covers other departments. Ask an administrator."; an
  Admin sees everything (`SEC_M2_department_lead_on_a_two_department_document_sees_and_reaches_only_their_department`,
  `SEC_M2_department_lead_on_an_own_department_document_is_unchanged`,
  `SEC_M2_department_lead_badges_name_only_employees_in_reach`).
- BR-POL-001: Given a deleted document, then download, sign, copy-sign and add employees answer 404
  (`BR_POL_001_deleted_document_is_404_on_download_sign_copy_sign_and_add_employees`).
- BR-POL-001 / R7: Given a manager (`policy.view`) or an assignee (`policy.acknowledge`), then preview and
  download are open to either permission and the service picks the copy: a manager's preview is the template
  with the employee signature blank, an assignee's is their own copy, an assignee can download only their own
  copy, a manager only an acknowledged employee's copy, and a caller holding neither permission gets 403
  (`BR_POL_003_manager_preview_is_the_template_with_employee_signature_blank`,
  `BR_POL_003_assignee_preview_is_their_own_copy`, `BR_POL_001_an_assignee_downloads_only_their_own_copy`,
  `BR_POL_003_manager_downloads_an_acknowledged_employees_copy_only`).
- BR-POL-002: Given a create with `DepartmentIds [5]` and `EmployeeIds [101]`, then it is refused (400);
  given none of the three lists, then 400.
- BR-POL-002: Given `BusinessUnitIds [500]` where roster team 500 belongs to department 5, then one row is
  written (5, 500, none), whatever the HRIS departments of its members
  (`BR_POL_002_business_unit_target_stores_the_roster_team`,
  `BR_POL_002_business_unit_row_takes_the_roster_teams_department`). Given an HRIS team id, an inactive
  roster team, a roster team with no department, or one the caller's Business Unit picker does not offer
  (nobody on it in the caller's reach), then 400 "One or more business units are not valid. Choose them from
  the list."; given a DL and a roster team of another department, then 400 "You can publish only to business
  units of your own department." (`BR_POL_002_business_unit_must_be_an_active_roster_team_offered_to_the_caller`).
- BR-POL-002: Given `EmployeeIds [101]` where employee 101 is in HRIS department 5 and on roster team 500,
  then one row is written (5, 500, 101); given 101 is on no roster team, then (5, none, 101), never their HRIS
  team; with two active roster rows the most recently updated wins
  (`BR_POL_002_employee_row_stores_the_current_roster_team_or_null`,
  `BR_POL_002_employee_row_takes_the_most_recently_updated_active_roster_row`); given employee 101 has no
  department, then 400.
- BR-POL-002: Given `DepartmentIds [5, 5]`, then one row is written.
- BR-POL-002: Given a department document to which employee 101 is later added, then its label is
  still "Department"; a team document is "Business Unit"; an employee-only document is "Specific
  Employees".
- BR-POL-002: Given a DL of department 5 who targets department 7, a business unit of another
  department, or an employee of another department, then 400 keyed to that field; targeting
  department 5 succeeds.
- BR-POL-002: Given a login with no HRIS employee id, then create answers 403 and nothing is stored
  (`BR_POL_002_a_login_with_no_hris_id_cannot_publish_and_stores_nothing`).
- BR-POL-002: Given a document name of 551 characters, then 400; given a name with surrounding
  spaces, then it is trimmed.
- BR-POL-002: Given the file store fails, then no document row exists; given the row save fails after
  the file was stored, then the stored file is removed.
- BR-POL-003: Given a `.docx` upload, then it is stored under a generated name and the original name
  is kept; given a `.doc`, a `.pdf` or a file over 10 MB, then 400 and nothing is stored.
- BR-POL-003: Given a template with `{EmployeeSignature}` split across two runs and a
  `{ManagementSignature}` in a table and in the footer, then the preview of an acknowledged employee's
  copy shows the employee's signature and name/time, and both management slots filled.
- BR-POL-003: Given an employee who has not acknowledged, then the preview of their copy has
  `{EmployeeSignature}` blank (no placeholder text left).
- BR-POL-003: Given a signature that is not a PNG or JPEG data URL, then its slot is blank and the
  response is 200, not 500.
- BR-POL-003: Given a migrated document with no stored file name, then preview and download answer 409
  "This document's file is not available yet (migrated)."
- BR-POL-003: Given a `.docx` that is corrupt or unsafe (nesting past 128 levels, a zip bomb, more than
  1,000 entries, a macro-enabled main part, an external linked picture, a remote attached template, OLE,
  ActiveX, a VBA part, a DTD), then upload answers 400 keyed `File` "This Word file cannot be used.", the
  stored file is removed and no row is written; given one already stored, then preview and download
  answer 409 "This document cannot be displayed." and the stamper is never called
  (`SEC_H1_an_upload_the_inspector_refuses_is_400_on_File_and_purges_the_stored_file`,
  `SEC_H2_M1_hostile_uploads_are_refused_and_leave_nothing`,
  `SEC_H1_a_stored_bad_file_is_409_on_preview_and_download_and_is_never_stamped`).
- BR-POL-003: Given a caption with XML-illegal characters or lone surrogates, then they are dropped and
  the stamp succeeds (`SEC_L2_caption_drops_xml_illegal_characters_and_lone_surrogates`).
- BR-POL-003: Given preview or download, then the response carries `Content-Disposition: attachment`,
  `X-Content-Type-Options: nosniff` and no-store, and no copy is written to disk.
- BR-POL-004: Given department 5 with active employees A, B and inactive C, a department row for 5 and
  A acknowledged, then required is 2, acknowledged 1, pending 1, progress 50.
- BR-POL-004: Given a new active employee D in department 5, then D appears as Pending and progress
  becomes 33 (1 of 3); given B becomes inactive, then B drops out.
- BR-POL-004: Given a business-unit row for roster team 500, then the HRIS-active employees with an active
  roster row on 500 are required (while 500 is active), and nobody else: not the members of an HRIS team,
  whatever its id; an HRIS transfer does not move a member out; an employee moved to roster team 600 leaves
  the 500 document and joins a 600 one (`BR_POL_004_business_unit_row_requires_the_roster_members_not_the_hris_team`,
  `BR_POL_004_moving_on_the_roster_moves_the_employee_between_business_unit_documents`). Given an employee
  row for 101 and 101 transfers to department 7, then 101 is still required.
- BR-POL-004: Given Add Employees with an employee who has no roster row, then they are added (employee row
  with no team); BR-ACC-010's 409 does not apply to Policies
  (`BR_POL_004_add_employees_needs_no_roster_row_and_stores_the_roster_team`).
- BR-POL-002 / BR-ACC-010: Given a Business Unit document, then its badge is the roster team's name (an id that
  is no roster team shows "Business Unit {id}"); the summary's Business Unit per employee is their current
  roster team, blank when unrostered (`BR_POL_002_business_unit_label_names_the_roster_team`,
  `BR_ACC_010_summary_business_unit_is_the_current_roster_team`).
- BR-POL-004: Given an employee who acknowledged and then left the audience, then the summary lists
  them as Acknowledged but the progress counts only required employees.
- BR-POL-004: Given Add Employees `[101, 102, 103, 104, 105]` where 101 is unknown, 102 already
  acknowledged, 103 already required, 104 outside a DL caller's department and 105 valid, then
  `added` is [105] and `skipped` carries `not_found`, `already_acknowledged`, `already_assigned`,
  `outside_department`; given an empty list, then 400 "Select at least one employee."
- BR-POL-004 (ISS-006): Given a document for departments 19 and 7, a department-7 employee who
  acknowledged it and another who is pending, when the DL of 19 adds both, then both are skipped as
  `outside_department` (never `already_acknowledged` or `already_assigned`); an Admin adding them gets
  the real reasons
  (`ISS_006_add_employees_never_tells_a_department_lead_about_another_departments_employee`).
- BR-POL-004: Given the summary with no status filter, then both Acknowledged and Pending are listed.
- BR-POL-004: Given 3 of 4 required pairs acknowledged in the caller's reach, then the tile is 75 with
  hint "3 of 4 signatures"; 1 of 3 gives 33; 2 of 3 gives 67; 1 of 8 (12.5) gives 13; nothing required
  gives 0 and no hint.
- BR-POL-005: Given a required employee, a valid signature and an unacknowledged document, then 200 and
  one row with the caller as employee and the server time.
- BR-POL-005: Given the same employee posts again, then 409 "You have already acknowledged this
  document."; given two simultaneous posts, then one 200 and one 409 (the unique key).
- BR-POL-005: Given a caller who is neither assigned nor in manage reach, then 404; given a manager
  who is not assigned, then 409 "This document is not assigned to you."; given a deleted document, then
  404.
- BR-POL-005: Given an acknowledgement with management signatures missing, then it still succeeds.
- BR-POL-005: Given a migrated document whose file is unavailable, then acknowledge answers 409 "This
  document's file is not available yet (migrated)." after the 404, already-acknowledged and not-assigned
  checks, `canAcknowledge` is false, and Home awaiting excludes it
  (`BR_POL_005_acknowledge_with_the_file_unavailable_is_409_after_the_other_checks`,
  `BR_POL_005_can_acknowledge_needs_the_file`,
  `BR_ACC_007_policy_awaiting_excludes_documents_whose_file_is_unavailable`).
- BR-POL-006: Given a document published with no roles named, then its required signer is "Management";
  given roles [HR Manager, Management] named, then both are required, in display order; given an
  inactive role id, then 400.
- BR-POL-006: Given a management signature for a role that is not required by the document, then 400.
- BR-POL-006: Given the first signature for a role, then one active row; given a re-sign, then the old
  row is soft-deleted, one new active row exists, and the history is kept; given two simultaneous
  signs, then one 200 and one 409.
- BR-POL-006: Given a signature, then SignedByUserId is the login user id, SignedByEmployeeId and name
  are the caller's, and the time is the server's.
- BR-POL-006: Given a copy signature for an employee who has not acknowledged, then 409 "This
  employee has not acknowledged the document yet."; given one who has, then that employee's copy shows
  the copy signature in the `{ManagementSignature}` slot and other employees' copies are unchanged.
- BR-POL-006: Given a caller without `policy.sign`, then 403 on both signature routes.
- BR-POL-006: Given a document whose mapped roles are all inactive, then its required signer is
  Management (`BR_POL_006_a_document_whose_mapped_roles_are_all_inactive_falls_back_to_management`).
- BR-POL-006: Given a login with an HRIS id but no CoreTrack user id, then a signature answers 409 "Your
  sign-in has no CoreTrack user account, so it cannot sign. Sign in again or ask an administrator."; a login
  with no HRIS id answers 409 "Only an employee can sign; this login is not linked to an employee."
  (`BR_POL_006_an_employee_session_without_a_user_id_gets_an_accurate_message`,
  `BR_POL_006_signing_needs_manage_reach_and_an_hris_employee`).
- BR-ACC-007 / BR-ACC-008 / BR-ACC-009 (the Home rows): Given my assigned, unacknowledged live documents
  with a stored file, then Home awaiting counts them; recent activity lists acknowledgements by employees in
  my Policies reach; the tile follows BR-POL-004's formula
  (`BR_ACC_007_policy_awaiting_counts_only_my_unacknowledged_assigned_live_documents`,
  `BR_ACC_008_policy_recent_activity_out_of_scope_absent`,
  `BR_ACC_009_policy_acknowledgement_percent_and_hint_agree`).

## Roles and permissions

Permission strings are in the `app.Permissions` catalog and granted in
`references/database/Sql/App_Menus_And_Grants.sql`. Access-type codes, never names, decide reach
(BR-POL-001).

| Role / access type | Permission string | What it allows |
|--------------------|-------------------|----------------|
| Admin, OM, BPM, DL | `policy.view` | Dashboard table and cards, document summary, preview, download of an acknowledged copy (preview and download accept `policy.view` or `policy.acknowledge`): Admin, OM, BPM all live documents; DL documents with a permission row for the DL's department |
| Admin, OM, BPM, DL | `policy.create` | Publish a document (DL: own department only, BR-POL-002) |
| Admin, OM, BPM, DL | `policy.edit` | Add employees to a document in manage reach (BR-POL-004) |
| Admin, OM, BPM, DL | `policy.sign` | Management signatures and copy signatures on documents in manage reach (BR-POL-006) |
| Admin, OM, BPM, DL | `policy.delete` | Soft delete a document in manage reach (BR-POL-001) |
| Every access type except HR_PERSONNEL | `policy.acknowledge` | Open and acknowledge documents assigned to the caller, and keep one acknowledged after leaving its audience (BR-POL-005, BR-POL-001); My Records; own preview and download |
| STL, TL, Agent | `policy.acknowledge` (not `policy.view`) | Their assigned (or acknowledged) documents only: employee page, `GET /mine`, own preview and download; no table, no summary, no publish. A TL's `POST /{id}/employees` answers 403 (no `policy.edit`), not 404 |
| HR Personnel | none | No Policies permission (decision #2 = D2, BR-ACC-001). HR is granted the Policies My Records menu row (BR-ACC-002), but an HR-only caller is refused (403) until open question (d) is answered. The register's HR row (all documents, publish, sign, delete) applies only if decision #2 widens HR (open question (am)) |

Reach notes. The Department Lead's reach follows the DL's CURRENT department. The senior-staff
overlay does not apply (BR-ACC-003): an acknowledgement is not a performance record, and employees
reach their own acknowledgement under BR-ACC-002. Per-employee figures for the Home tile and the
recent-activity feed use the shared scope service with the Policies reach: Admin, OM, BPM all; DL
own department; STL own team and sub-team; TL own team; Agent own; HR none.

Menus: a Policies group under Compliance (sort 2) with Dashboard at `/policies` (Admin, OM, BPM, DL)
and My Records at `/policies/my-records` (all 8 access types incl. HR, BR-ACC-002). STL, TL and Agent
reach their documents through My Records. The old `/policies` row moves under the group.

## Endpoints

<!-- Summary only. The full API reference lives in Swagger/OpenAPI. -->

All under `api/policies` (`PoliciesController`). 404 = missing, deleted or out of reach (the same
answer); 403 = missing permission; 409 = a rule broken on a visible document; 400 = validation keyed by
field. Preview and download are files, everything else is the `ApiResponse` envelope. Table, summary,
mine, detail, preview and download are `no-store`.

| Method | Route | Permission | Purpose and codes |
|--------|-------|------------|-------------------|
| POST | `table` | `policy.view` | Paged list in manage reach (a read sent as POST, allowed during an Admin role preview). 200 |
| GET | `{id}/summary?status=` | `policy.view` | Signers and every required employee's status; `status` = all (default), acknowledged or pending; unpaged. 200, 404 |
| GET | `mine` | `policy.acknowledge` | My Records: live documents assigned to me or that I acknowledged, with my status. 200 |
| GET | `{id}` | `policy.acknowledge` | The employee page header, with `canAcknowledge` (assigned, not acknowledged, file available). 200, 404 |
| GET | `management-roles` | `policy.create` | Active signer roles for the upload picker. 200 |
| POST | `` (root) | `policy.create` | Publish: multipart `DocumentName`, exactly one of `DepartmentIds` / `BusinessUnitIds` / `EmployeeIds`, optional `ManagementRoleIds`, the `.docx` in `file` (up to 11,000,000 bytes). 200, 400 (keyed; `File` "This Word file cannot be used."), 403 (a login with no HRIS id) |
| POST | `{id}/employees` | `policy.edit` | Add employees later (up to 500, body up to 100,000 bytes); answers `added` and `skipped` with reasons. 200, 400, 404 |
| POST | `{id}/management-signatures` | `policy.sign` | Sign or re-sign as a required role (up to 1,000,000 bytes). 200, 400 (role), 404, 409 (no HRIS id or no user id; "This document also covers other departments. Ask an administrator."; race) |
| POST | `{id}/employees/{employeeId}/copy-signature` | `policy.sign` | Sign or re-sign an acknowledged employee's copy. 200, 404 (also an employee out of a DL's reach), 409 (not acknowledged yet; no HRIS id or user id; race) |
| POST | `{id}/acknowledge` | `policy.acknowledge` | Acknowledge and sign once (up to 1,000,000 bytes). 200, 400, 404, 409 (already acknowledged; not assigned; file not available yet) |
| DELETE | `{id}` | `policy.delete` | Soft delete. 200, 404, 409 ("This document also covers other departments. Ask an administrator.") |
| GET | `{id}/preview` | `policy.view` or `policy.acknowledge` (`[HasAnyPermission]`) | The stamped `.docx`: a manager gets the template with the employee signature blank, an assignee their own copy. Attachment, nosniff. 200, 403, 404, 409 (migrated file missing; "This document cannot be displayed.") |
| GET | `{id}/download?employeeId=` | `policy.view` or `policy.acknowledge` (`[HasAnyPermission]`) | An employee's stamped copy; `employeeId` omitted = my own. A manager only for an acknowledged employee. 200, 403, 404 (also a DL's out-of-reach employee), 409 (not acknowledged; the two file texts) |
| GET | `dropdowns/departments` | `policy.create` | Team Roster picker (`IRosterPickerService`, `ScopePolicies.Policy`, BR-ACC-010): the departments of the roster teams holding someone the caller reaches, never the caller. 200 |
| GET | `dropdowns/business-units?departmentId=` | `policy.create` | The active roster teams of that department holding someone the caller reaches; ids are `app.RosterTeams` ids, the ids `BusinessUnitIds` takes. `departmentId` missing binds 0 (empty list), as in the record modules. 200 |
| GET | `dropdowns/employees?departmentId=&businessUnitId=` | `policy.create` | The roster members of that team the caller reaches, HRIS-active, never the caller. `businessUnitId` is required (400 when missing or not an integer). 200, 400 |

Add Employees skip reasons, checked in this order: `not_found` (unknown id or no department),
`outside_department` (callers without All reach only; before anything that describes the employee, ISS-006),
`not_found` (inactive), `already_acknowledged`, `already_assigned`. A race on the permission row's unique key answers the Add Employees concurrency
text; any other unique violation stays the generic 409 (`BR_POL_004_add_employees_maps_only_its_own_unique_key_race`).

## Dependencies on other modules

- Access (Plan 01): `IRecordScope` with `ScopePolicies.Policy` for the Home sources and for a Department
  Lead's narrowing (BR-ACC-001 to BR-ACC-005, BR-ACC-007 to BR-ACC-009); `[HasPermission]` and
  `[HasAnyPermission]` (preview and download only).
- File store: `IFileStore` saves the `.docx` under `FilePurpose.PolicyDocument` (extension `docx` only,
  10 MB); `IFileReader` is read by `PolicyDocumentService` (to stamp) and, for the inspector, by
  `PolicyService` (reads back only the name its own save returned). `Files:Root` must be set.
- Package inspector: `IPolicyDocumentInspector` (Application) implemented by `PolicyPackageInspector`
  (Infrastructure), run at upload and at the start of every stamp. Limits: stored package 50 MiB; 1,000
  entries; real decompressed bytes 25 MiB per entry and 50 MiB total; XML depth 128; DTDs prohibited; main
  part content type exactly `wordprocessingml.document.main+xml`; external relationships only for
  hyperlinks; relationship types aFChunk, vbaProject, oleObject, control, attachedTemplate,
  activeXControlBinary, wordVbaData and vbaProjectSignature refused, and content types containing
  macroEnabled, vbaProject, vbaData, activeX or oleObject.
- Stamper: `OpenXmlPolicyDocumentStamper` with DocumentFormat.OpenXml 3.5.1 (MIT); `MaxCharactersInPart`
  50,000,000. No Microsoft Graph, no cached files.
- Client: `docx-preview` 0.4.1 (Apache-2.0; keep its licence notice in the bundle) renders the stamped
  file in a sandboxed frame (`docs/SECURITY-NOTES.md`).
- Team Roster (ISS-010, ADR 0011): the pickers are `IRosterPickerService` with `ScopePolicies.Policy`, under
  `policy.create` (as the record modules, with their own scope); create checks a Business Unit with
  `IRosterPickerService.OfferedBusinessUnitIdsAsync`; the required set, labels, summary Business Unit and
  employee rows read `app.RosterTeams` / `app.EmployeeRosters` (`RosterTeamNames`). `IScorecardDropdownService`
  (HRIS teams) is gone.
- Signatures: the shared signature validation and Saved Signatures; directory views for employees,
  departments and teams (read only).
- Portal Home (`docs/modules/dashboard.md`): `PolicyAwaitingSource` (BR-ACC-007; assigned, unacknowledged
  live documents whose file is available), `PolicyRecentSource` (BR-ACC-008; acknowledgements in the
  caller's `ScopePolicies.Policy` reach), the "Policy acknowledgement" tile (`PolicyAcknowledgementTileSource`,
  BR-ACC-009, formula BR-POL-004) and My Records at `/policies/my-records`.
- `IDateTimeProvider`; the audit interceptor; the app-wide unique-violation mapping to 409 (`docs/CONVENTIONS.md`).
- Database: schema `pol`, `pol.Documents.StoredFileName` from `Manual/pol_align_1_StoredFileName.sql`, and
  the Policies grants in `App_Menus_And_Grants.sql`.

## Known gotchas

- Step 0 of any test guide, and a merge precondition: run `references/database/Manual/pol_align_1_StoredFileName.sql`
  (without it every `pol` query fails on the missing `StoredFileName` column), then
  `references/database/Sql/App_Menus_And_Grants.sql` twice; the second run reports 0/0/0/0. `Files:Root`
  must be set.
- Step 0 too, since ISS-010: run `references/database/Manual/pol_align_2_TeamTargetsToEmployees.sql` on the
  database before testing (on .4 first). Business Unit rows written before ISS-010 hold HRIS team ids; the
  code now reads `TeamId` as a roster team, so until the script freezes them into employee rows those
  documents require the members of whatever roster team happens to share the number (or nobody), and their
  badge shows that roster team's name or "Business Unit {id}". The script is re-runnable (a marker says it
  has run).
- Policies does not apply BR-ACC-010's roster gate: an unrostered employee can be targeted by id and added
  later (their row has no team), but appears in no Business Unit and is never offered by the pickers.
- A login with no HRIS employee id gets 403 on create and 409 on signing (management and copy). A login
  with an HRIS id but no user id gets the "no CoreTrack user account" 409.
- Migrated documents answer 409 "not available yet (migrated)" on preview, download and acknowledge until
  `Migration/08_Policy_Files_Copy.ps1` and the SQL it generates have run (open question (ao)). Run them
  with `sqlcmd -I -x -f 65001`. Their awaiting count does not show on Home until then.
- A corrupt or unsafe `.docx` answers 409 "This document cannot be displayed." at preview and download
  even when it was stored (a migrated file, say); at upload it is 400. The inspector is stricter than
  Word: an unusual legitimate file over a limit is refused.
- The client route `/policies` is guarded by `policy.view`, but the menu shows Dashboard only to
  `policy.create` holders. An STL, TL or Agent who types the URL sees an empty table; their entry is
  My Records.
- HR edge (open questions (d), (am)): HR holds no `policy.*` grant, yet an HR employee can sit in a
  required set, and Home may show an awaiting count the HR user cannot act on.
- The publish pickers are the Team Roster's (ISS-010): only rostered employees active in HRIS, in the caller's
  `ScopePolicies.Policy` reach (no senior-staff overlay), and the caller is never offered, nor a team whose only
  reachable member is the caller. Create checks a Business Unit against the same picker, but Specific Employees
  still accepts any active HRIS employee by id, rostered or not. An Admin cannot pick themselves (open question
  (au)).
- The summary is unpaged (department audiences are hundreds at most).
- A Department Lead's narrowing uses employees' CURRENT department: an acknowledger who moved out of the
  DL's department disappears from the DL's summary and copies; an Admin still sees them. "Whole document in
  my department" uses the stored DepartmentId of the assignment rows.
- Field codes in every preview and download pass an allowlist that fails closed (`PolicyFieldSanitizer`): PAGE,
  DATE, TOC, HYPERLINK, MERGEFIELD and the other listed fields stay; every other field (INCLUDETEXT, LINK, DDE,
  DDEAUTO, MACROBUTTON, EMBED, unknown...) and any field that cannot be judged is removed keeping its displayed
  text; `w:updateFields`, `w:mailMerge`, `w:dirty` and form-field entry/exit macros go. The stored file keeps
  everything (ISS-012, open question (as) answered 2026-12-15; the list is in `docs/SECURITY-NOTES.md`).
- A comments or glossary part with the wrong root element now answers 409 "This document cannot be displayed."
  on preview and download (the sanitizer reads those parts; Word never writes such a file).
- Preview and download open the stored file twice (inspect, then stamp); both opens are bounded by the 50
  MiB cap.
- A re-signed signature saves the old row first so the unique index never sees two actives.
- docx-preview renders wide Word pages at their fixed width, so phones scroll sideways; Download is the
  alternative.

## Open questions

Lettered, in `docs/BUSINESS-RULES.md`:

- (m) Answered 2026-12-02: the required set and the tile formula (BR-POL-004).
- (am) HR Personnel and Policies under D2; an HR-only employee in a required set can never acknowledge
  and drags progress.
- (ao) Migrated policy files must be copied before preview works.
- (ap) Migrated acknowledgements may carry old user ids.
- (aq) Default signer when roles are added later.
- (ar) A Department Lead's reach on a document that covers several departments is narrowed (ruled).
- (as) Answered 2026-12-15: field codes are stripped at stamping by an allowlist (ISS-012).
- (au) Admins cannot pick themselves in the publish pickers (since ISS-010 OM peers on the roster can be picked).
- Related: (d) HR-only My Records; (at) is in `file-manager.md`.
