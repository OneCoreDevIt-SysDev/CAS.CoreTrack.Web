/* =============================================================================
   CORETRACK - DATA MIGRATION 10: TRAINEE ATTENDANCE / EVR (evr)
   -----------------------------------------------------------------------------
   Target     : [cas.coretrack].evr   (structure: Current/evr_tables.sql, built by
                Sql/EVR_Attendance_Schema.sql)
   Source     : old.<table> synonyms -> [cas.ops_portal].dbo on the old server
                (run 00_Migration_Setup.sql first; it already creates the 14 old.evr_* synonyms)
   Needs      : the 15 evr tables on cas.coretrack. The script stops otherwise.
                Run it while nobody uses the old EVR module and no detection run is
                in progress (the old tables are read table by table, outside a transaction).
   Prepared   : 2026-12-16

   Decisions
     - Old IDs kept (IDENTITY_INSERT); evr tables empty before this runs; one module at a time.
     - Values copied EXACTLY (the 2026-11-18 "copy exactly" decision of 04): no status is re-cased,
       no text trimmed. A value the new CHECK constraints would refuse - including a wrong case or a
       trailing blank, which a case-insensitive CHECK would let through but the code's ordinal
       comparisons would not match - stops the script at step 4 and is listed. The old evr_* columns
       already have the new types (DATE stays DATE, DATETIME stays DATETIME), so no value is cut.
     - Ruling R11: the migrated data is copied as it is. Drafts the old detection hard-deleted are
       simply absent; their history rows are kept (their EntityId points at no report).
     - DDL history 001-016 is folded in: the column map below is the end state after 016.
     - CWD policy (old 017-021) is OUT OF SCOPE (ruling R2): see "CWD rows" below.
     - evr.DepartmentRuleSetMap is new in CoreTrack (BR-EVR-006) and stays EMPTY: with no map rows
       every trainee uses the global rule set, which is the old behaviour.
     - The schema file seeds rule set v1 (Sql/EVR_Attendance_Schema.sql section 9). The old portal
       has its own rule set v1 (and any later versions), which the old enrolments point at. The script
       stops when the seed is present unless @ReplaceSchemaSeed (step 0) is set to 1: then the load
       deletes the seeded rule set and its levels (nothing references them: every other evr table is
       empty) and loads the old rule sets with their old ids. Anything else in evr.RuleSets stops it.

   Old (cas.ops_portal.dbo)              ->  New (cas.coretrack.evr)
   ------------------------------------      ------------------------------------------------------
   evr_rule_sets (id)                    ->  RuleSets       (RuleSetId = old id; created_date -> CreatedAt)
   evr_rule_levels (id)                  ->  RuleLevels     (RuleLevelId = old id)
   (none)                                ->  DepartmentRuleSetMap stays EMPTY (= global rule set, as before)
   evr_detection_runs (id)               ->  DetectionRuns  (DetectionRunId = old id; started_date -> StartedAt,
                                                             finished_date -> FinishedAt; CWD counters
                                                             cwd_employees_processed / cwd_offenses_created
                                                             not migrated)
   evr_trainee_enrolments (id)           ->  Enrolments     (EnrolmentId = old id; modified_by -> UpdatedBy,
                                                             modified_date -> UpdatedAt)
   evr_trainee_statuses (enrolment_id)   ->  TraineeStatuses (last_evaluated_date -> LastEvaluatedAt)
   evr_trainee_remarks (id)              ->  TraineeRemarks (TraineeRemarkId = old id)
   evr_occurrences (id)                  ->  Occurrences    (OccurrenceId = old id)
   evr_level_events (id)                 ->  LevelEvents    (LevelEventId = old id; consumed_by_evr_id ->
                                                             ConsumedByReportId; alert_sent_date -> AlertSentAt;
                                                             created/modified_date -> CreatedAt/UpdatedAt)
   evr_reports (id)                      ->  Reports        (ReportId = old id; position_snapshot ->
                                                             EmployeePosition, department_snapshot ->
                                                             DepartmentName, team_snapshot -> TeamName,
                                                             date_issued -> IssuedDate, reviewed_date ->
                                                             ReviewedAt, approved/cancelled_date ->
                                                             ApprovedAt/CancelledAt; row_version regenerated;
                                                             CWD-only policy / cwd_offense_id /
                                                             cwd_offense_number / department_id / team_id
                                                             not migrated)
   evr_signing_requests (id)             ->  SigningRequests (SigningRequestId = old id; *_date -> *At)
   evr_report_signatures (id)            ->  ReportSignatures (ReportSignatureId = old id; signed_date -> SignedAt;
                                                             Signature NVARCHAR(MAX) copied as is)
   evr_report_notes (id)                 ->  ReportNotes    (ReportNoteId = old id)
   evr_certification_summaries (id)      ->  CertificationSummaries (CertificationSummaryId = old id;
                                                             finalised_date -> FinalisedAt,
                                                             last_recomputed_date -> LastRecomputedAt)
   evr_histories (id)                    ->  Histories      (HistoryId = old id; actor_user_id -> PerformedBy,
                                                             actor_date -> PerformedAt)

   LevelEvents <-> Reports are circular (LevelEvents.ConsumedByReportId, Reports.LevelEventId). Step 5
   loads LevelEvents with ConsumedByReportId NULL, then Reports (with LevelEventId), then sets
   LevelEvents.ConsumedByReportId with an UPDATE - all in the same transaction.

   CWD rows (ruling R2). When old evr_reports has the 018 `policy` column, every row with
   policy = 'CWD' is EXCLUDED, with its signing requests, signatures and notes, and the history rows
   that are CWD-only: EntityType 'Evr' of an excluded EVR, any action starting 'Cwd'
   (CwdOffenseCreated / Reopened / Withdrawn / Flagged), and 'Evr' rows whose detail says
   "policy":"CWD" (removed CWD drafts). Every excluded row is listed in the report. Step 4 stops if a
   kept (Training) row depends on a CWD row: a level event consumed by a CWD EVR, a CWD EVR linked to
   a level event, a Training EVR carrying a CWD offense, or a kept signature taken under a CWD EVR's
   signing request. evr_cwd_offenses / evr_cwd_sanctions / evr_cwd_excluded_departments have no
   synonym and are not read. Without the policy column (old database before 018) every row is Training.

   Employee / actor ids. EmployeeId, HeadEmployeeId and the old portal's employee columns hold the
   HRIS EmployeeId. The old "who" columns (created_by, modified_by, approved_by, cancelled_by,
   started_by, sent_by, voided_by, signed_by, last_recomputed_by, actor_user_id) hold the old LOGIN id
   (EvrUserContext.UserId). ADR 0010: for every employee login, login id = HRIS EmployeeId (confirmed
   2026-11-24), so they are copied without conversion, as 02_OVR and 03_PIP did. 0 is the old system
   actor (seed, scheduled runs: `actorUserId ?? 0`) and is copied as 0 (counted in the report).

   Times are Manila time in both databases (old ManilaClock / DATEADD(HOUR, 8, GETUTCDATE()); ADR 0009):
   copied as they are. Every old created date is NOT NULL; should one be missing anyway it gets the
   migration time and is counted in the report. A signature, request or history time is never
   invented: a missing one stops the script.

   Memo: MemoStatus, MemoPdfPath, MemoDocxPath and MemoError are copied as they are. CoreTrack never
   reads the paths (ruling R6: the memo is rendered on demand); MemoStatus keeps the Issue gate.

   Detection run counters (DraftsCreated / Updated / Removed, ErrorsJson) are copied as they are; in the
   old portal they also counted the CWD pass.

   Identities: after the load, evr.Reports, evr.Enrolments and evr.RuleSets are reseeded (5b) past every
   id a kept history row or an excluded CWD EVR still carries, so a new CoreTrack EVR never takes the id
   of an old deleted draft or CWD EVR and inherits its history.

   Steps: 0 setting  1 pre-flight  2 stage  3 transform (CWD exclusion)  4 data checks  5 load
          5b identities  6 report
   Run the whole file in ONE query window/session (SSMS, or sqlcmd -I). If it stops at step 1, 4 or 5,
   nothing was written - fix the cause and run the whole file again (step 5 rolls back and switches
   IDENTITY_INSERT off, so the same window can be reused). If a run was cut off (cancelled, timeout,
   lost connection), open a NEW query window before running it again. 5b and the report run only
   when step 5 committed.
   ============================================================================= */

USE [cas.coretrack];
GO

SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
SET ANSI_PADDING ON;
SET ANSI_WARNINGS ON;
SET ARITHABORT ON;
SET CONCAT_NULL_YIELDS_NULL ON;
SET NUMERIC_ROUNDABORT OFF;      -- required for writing to tables with filtered indexes
SET XACT_ABORT ON;               -- any run-time error ends its batch, so a step never half-finishes
GO


/* =============================================================================
   0. SETTING
   ============================================================================= */
DROP TABLE IF EXISTS #Settings, #StepsDone;
CREATE TABLE #Settings (ReplaceSchemaSeed BIT NOT NULL, SeedPresent BIT NOT NULL DEFAULT (0));
-- Each step records itself when it finishes; step 4 needs 2 and 3, step 5 needs 4.
CREATE TABLE #StepsDone (Step INT NOT NULL PRIMARY KEY);

-- >>> EDIT THIS LINE <<<  1 = delete the rule set v1 seeded by Sql/EVR_Attendance_Schema.sql and load the
-- old portal's rule sets in its place (only allowed while every other evr table is empty).
INSERT INTO #Settings (ReplaceSchemaSeed) VALUES (0);
GO


/* =============================================================================
   1. PRE-FLIGHT
   ============================================================================= */
IF OBJECT_ID(N'old.evr_reports', N'SN') IS NULL OR OBJECT_ID(N'old.evr_histories', N'SN') IS NULL
BEGIN
    RAISERROR (N'Synonyms in schema [old] not found. Run 00_Migration_Setup.sql first.', 16, 1);
    SET NOEXEC ON;
END
GO

DECLARE @Missing NVARCHAR(MAX) = N'';
SELECT @Missing += t.TableName + N'  '
FROM (VALUES (N'evr.RuleSets'), (N'evr.RuleLevels'), (N'evr.DepartmentRuleSetMap'), (N'evr.DetectionRuns'),
             (N'evr.Enrolments'), (N'evr.TraineeStatuses'), (N'evr.TraineeRemarks'), (N'evr.Occurrences'),
             (N'evr.LevelEvents'), (N'evr.Reports'), (N'evr.SigningRequests'), (N'evr.ReportSignatures'),
             (N'evr.ReportNotes'), (N'evr.CertificationSummaries'), (N'evr.Histories')) AS t (TableName)
WHERE OBJECT_ID(t.TableName, N'U') IS NULL;

IF @Missing <> N''
BEGIN
    RAISERROR (N'These evr tables are missing: %s. Run Sql/EVR_Attendance_Schema.sql first.', 16, 1, @Missing);
    SET NOEXEC ON;
END
GO

-- Rule set v1 seeded by the schema file: exactly one rule set, Version 1, and only its levels
DECLARE @SeedPresent BIT =
    CASE WHEN (SELECT COUNT(*) FROM evr.RuleSets) = 1
              AND EXISTS (SELECT 1 FROM evr.RuleSets WHERE Version = 1)
              AND NOT EXISTS (SELECT 1 FROM evr.RuleLevels l
                              WHERE NOT EXISTS (SELECT 1 FROM evr.RuleSets s WHERE s.RuleSetId = l.RuleSetId))
         THEN 1 ELSE 0 END;
UPDATE #Settings SET SeedPresent = @SeedPresent;

DECLARE @NotEmpty NVARCHAR(MAX) = N'';
SELECT @NotEmpty += t.TableName + N' (' + CAST(t.RowCnt AS NVARCHAR(20)) + N' rows)  '
FROM (VALUES
        (N'evr.RuleSets',               CASE WHEN @SeedPresent = 1 THEN 0 ELSE (SELECT COUNT(*) FROM evr.RuleSets) END),
        (N'evr.RuleLevels',             CASE WHEN @SeedPresent = 1 THEN 0 ELSE (SELECT COUNT(*) FROM evr.RuleLevels) END),
        (N'evr.DepartmentRuleSetMap',   (SELECT COUNT(*) FROM evr.DepartmentRuleSetMap)),
        (N'evr.DetectionRuns',          (SELECT COUNT(*) FROM evr.DetectionRuns)),
        (N'evr.Enrolments',             (SELECT COUNT(*) FROM evr.Enrolments)),
        (N'evr.TraineeStatuses',        (SELECT COUNT(*) FROM evr.TraineeStatuses)),
        (N'evr.TraineeRemarks',         (SELECT COUNT(*) FROM evr.TraineeRemarks)),
        (N'evr.Occurrences',            (SELECT COUNT(*) FROM evr.Occurrences)),
        (N'evr.LevelEvents',            (SELECT COUNT(*) FROM evr.LevelEvents)),
        (N'evr.Reports',                (SELECT COUNT(*) FROM evr.Reports)),
        (N'evr.SigningRequests',        (SELECT COUNT(*) FROM evr.SigningRequests)),
        (N'evr.ReportSignatures',       (SELECT COUNT(*) FROM evr.ReportSignatures)),
        (N'evr.ReportNotes',            (SELECT COUNT(*) FROM evr.ReportNotes)),
        (N'evr.CertificationSummaries', (SELECT COUNT(*) FROM evr.CertificationSummaries)),
        (N'evr.Histories',              (SELECT COUNT(*) FROM evr.Histories))
     ) AS t (TableName, RowCnt)
WHERE t.RowCnt > 0;

IF @NotEmpty <> N''
BEGIN
    RAISERROR (N'These evr tables already have data: %s. The migration expects them empty (see the RESET block at the end).', 16, 1, @NotEmpty);
    SET NOEXEC ON;
END
ELSE IF @SeedPresent = 1 AND (SELECT ReplaceSchemaSeed FROM #Settings) = 0
BEGIN
    RAISERROR (N'evr.RuleSets holds the rule set v1 seeded by Sql/EVR_Attendance_Schema.sql. The old portal''s rule sets (with their old ids, which the old enrolments use) replace it: set the step 0 line to 1 and run the whole file again.', 16, 1);
    SET NOEXEC ON;
END
GO


/* =============================================================================
   2. STAGE THE OLD ROWS  (linked-server reads, no transaction)
   ============================================================================= */
DROP TABLE IF EXISTS #OldRuleSets, #OldRuleLevels, #OldRuns, #OldEnrolments, #OldStatuses, #OldRemarks,
                     #OldOccurrences, #OldEvents, #OldReports, #OldReportPolicy, #OldShape, #OldRequests,
                     #OldSignatures, #OldNotes, #OldSummaries, #OldHistories, #OldCounts;

SELECT id, version, effective_date, grace_minutes, settlement_days, score_weight_percent,
       draft_on_same_level_occurrence, is_active, created_by, created_date
INTO   #OldRuleSets FROM old.evr_rule_sets;

SELECT id, rule_set_id, level, min_absences, min_late_count, min_late_minutes_exclusive, score_percent,
       sanction_name, certification_effect_text
INTO   #OldRuleLevels FROM old.evr_rule_levels;

SELECT id, trigger_type, range_start, range_end, department_id, team_id, status, started_by, started_date,
       finished_date, trainees_processed, trainees_finalised, events_created, events_flagged, events_withdrawn,
       drafts_created, drafts_updated, drafts_removed, drafts_superseded, errors_json
INTO   #OldRuns FROM old.evr_detection_runs;

SELECT id, employee_id, window_start, window_end, period_end_date, end_reason, rule_set_id, source, status,
       reason, created_by, created_date, modified_by, modified_date
INTO   #OldEnrolments FROM old.evr_trainee_enrolments;

SELECT enrolment_id, absence_count, late_count, late_minutes_total, current_level, highest_level_reached,
       score_percent, score_points, evaluated_through_date, last_run_id, last_evaluated_date
INTO   #OldStatuses FROM old.evr_trainee_statuses;

SELECT id, enrolment_id, remark, created_by, created_by_name, created_date
INTO   #OldRemarks FROM old.evr_trainee_remarks;

SELECT id, enrolment_id, shift_date, mnl_shift_date, source_attendance_log_id, schedule_tag_id, occurrence_type,
       effective_start, actual_clock_in, minutes_late, counter_sequence, last_detected_run_id
INTO   #OldOccurrences FROM old.evr_occurrences;

SELECT id, enrolment_id, level, previous_level, skipped_levels, trigger_counters, absence_count, late_count,
       late_minutes_total, occurrence_dates_json, status, consumed_by_evr_id, detected_run_id, alert_sent_date,
       created_date, modified_date
INTO   #OldEvents FROM old.evr_level_events;

SELECT id, enrolment_id, level_event_id, reference_code, employee_id, position_snapshot, department_snapshot,
       team_snapshot, level, previous_level, skipped_levels, superseded_levels, trigger_counters, absence_count,
       late_count, late_minutes_total, score_percent, score_points, occurrence_dates_json, sanction_name,
       policy_basis, sanction_override, policy_basis_override, override_reason, is_manual, manual_justification,
       status, needs_review, reviewed_date, date_issued, approved_by, approved_date, cancelled_by, cancelled_date,
       cancel_reason, memo_status, memo_pdf_path, memo_docx_path, memo_error, created_by, created_date,
       modified_by, modified_date
INTO   #OldReports FROM old.evr_reports;

SELECT id, report_id, head_employee_id, head_name, head_email, cc_emails, status, sent_by, sent_date,
       last_sent_date, completed_date, voided_by, voided_date, void_reason
INTO   #OldRequests FROM old.evr_signing_requests;

SELECT id, report_id, signing_request_id, role, signed_by, signer_name, signature, signed_date, comment
INTO   #OldSignatures FROM old.evr_report_signatures;

SELECT id, report_id, note, created_by, created_date
INTO   #OldNotes FROM old.evr_report_notes;

SELECT id, enrolment_id, employee_id, eid, trainee_name, position, department_id, department_name, team_id,
       team_name, window_start, window_end, period_end, end_type, end_reason, rule_set_id, rule_set_version,
       final_level, sanction_name, score_percent, score_points, absence_count, late_count, late_minutes_total,
       trigger_counters, evaluated_through, finalised_date, finalised_run_id, recompute_count,
       last_recomputed_by, last_recomputed_date, last_recompute_reason
INTO   #OldSummaries FROM old.evr_certification_summaries;

SELECT id, entity_type, entity_id, action, detail, actor_user_id, actor_date
INTO   #OldHistories FROM old.evr_histories;

-- The CWD columns of evr_reports exist only once old script 018 has run. Probe each one: error 207
-- (invalid column name) means "not there"; any other error (linked server) stops the script.
CREATE TABLE #OldShape (HasPolicy BIT NOT NULL, HasCwdOffenseId BIT NOT NULL, HasCwdOffenseNumber BIT NOT NULL);
DECLARE @HasPolicy BIT = 0, @HasCwdOffenseId BIT = 0, @HasCwdOffenseNumber BIT = 0;
BEGIN TRY
    EXEC (N'DECLARE @x INT; SELECT TOP (0) @x = 1 FROM old.evr_reports WHERE policy IS NULL;');
    SET @HasPolicy = 1;
END TRY
BEGIN CATCH
    IF ERROR_NUMBER() <> 207 THROW;
END CATCH;
BEGIN TRY
    EXEC (N'DECLARE @x INT; SELECT TOP (0) @x = 1 FROM old.evr_reports WHERE cwd_offense_id IS NULL;');
    SET @HasCwdOffenseId = 1;
END TRY
BEGIN CATCH
    IF ERROR_NUMBER() <> 207 THROW;
END CATCH;
BEGIN TRY
    EXEC (N'DECLARE @x INT; SELECT TOP (0) @x = 1 FROM old.evr_reports WHERE cwd_offense_number IS NULL;');
    SET @HasCwdOffenseNumber = 1;
END TRY
BEGIN CATCH
    IF ERROR_NUMBER() <> 207 THROW;
END CATCH;
INSERT INTO #OldShape VALUES (@HasPolicy, @HasCwdOffenseId, @HasCwdOffenseNumber);

CREATE TABLE #OldReportPolicy (id INT NOT NULL PRIMARY KEY, policy NVARCHAR(20) NULL,
                               cwd_offense_id INT NULL, cwd_offense_number INT NULL);
IF @HasPolicy = 1 OR @HasCwdOffenseId = 1 OR @HasCwdOffenseNumber = 1
BEGIN
    DECLARE @Sql NVARCHAR(MAX) =
        N'INSERT INTO #OldReportPolicy (id, policy, cwd_offense_id, cwd_offense_number) SELECT id, '
      + CASE WHEN @HasPolicy = 1           THEN N'policy'             ELSE N'NULL' END + N', '
      + CASE WHEN @HasCwdOffenseId = 1     THEN N'cwd_offense_id'     ELSE N'NULL' END + N', '
      + CASE WHEN @HasCwdOffenseNumber = 1 THEN N'cwd_offense_number' ELSE N'NULL' END
      + N' FROM old.evr_reports;';
    EXEC (@Sql);
END

-- Old row counts, before anything is excluded (step 6)
SELECT TableName, RowCnt
INTO   #OldCounts
FROM (VALUES (N'evr_rule_sets',               (SELECT COUNT(*) FROM #OldRuleSets)),
             (N'evr_rule_levels',             (SELECT COUNT(*) FROM #OldRuleLevels)),
             (N'evr_detection_runs',          (SELECT COUNT(*) FROM #OldRuns)),
             (N'evr_trainee_enrolments',      (SELECT COUNT(*) FROM #OldEnrolments)),
             (N'evr_trainee_statuses',        (SELECT COUNT(*) FROM #OldStatuses)),
             (N'evr_trainee_remarks',         (SELECT COUNT(*) FROM #OldRemarks)),
             (N'evr_occurrences',             (SELECT COUNT(*) FROM #OldOccurrences)),
             (N'evr_level_events',            (SELECT COUNT(*) FROM #OldEvents)),
             (N'evr_reports',                 (SELECT COUNT(*) FROM #OldReports)),
             (N'evr_signing_requests',        (SELECT COUNT(*) FROM #OldRequests)),
             (N'evr_report_signatures',       (SELECT COUNT(*) FROM #OldSignatures)),
             (N'evr_report_notes',            (SELECT COUNT(*) FROM #OldNotes)),
             (N'evr_certification_summaries', (SELECT COUNT(*) FROM #OldSummaries)),
             (N'evr_histories',               (SELECT COUNT(*) FROM #OldHistories))) AS x (TableName, RowCnt);

INSERT INTO #StepsDone VALUES (2);
PRINT N'Old rows staged.';
GO


/* =============================================================================
   3. TRANSFORM  (CWD exclusion, ruling R2; values are not changed)
   ============================================================================= */
DROP TABLE IF EXISTS #Excluded;
CREATE TABLE #Excluded (TableName NVARCHAR(60) NOT NULL, OldId INT NOT NULL, Reason NVARCHAR(200) NOT NULL,
                        PRIMARY KEY (TableName, OldId));

-- 3.1 CWD EVRs (policy is NOT NULL in the old table once 018 has run; NULL = before 018 = Training)
INSERT INTO #Excluded (TableName, OldId, Reason)
SELECT N'evr_reports', r.id, N'CWD policy EVR (' + r.reference_code + N')'
FROM   #OldReports r
JOIN   #OldReportPolicy p ON p.id = r.id
WHERE  p.policy = N'CWD';

-- 3.2 Their signing requests, signatures and notes
INSERT INTO #Excluded (TableName, OldId, Reason)
SELECT N'evr_signing_requests', q.id, CONCAT(N'belongs to CWD EVR id ', q.report_id)
FROM   #OldRequests q
WHERE  EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_reports' AND e.OldId = q.report_id);

INSERT INTO #Excluded (TableName, OldId, Reason)
SELECT N'evr_report_signatures', s.id, CONCAT(N'belongs to CWD EVR id ', s.report_id)
FROM   #OldSignatures s
WHERE  EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_reports' AND e.OldId = s.report_id);

INSERT INTO #Excluded (TableName, OldId, Reason)
SELECT N'evr_report_notes', n.id, CONCAT(N'belongs to CWD EVR id ', n.report_id)
FROM   #OldNotes n
WHERE  EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_reports' AND e.OldId = n.report_id);

-- 3.3 CWD-only history rows
INSERT INTO #Excluded (TableName, OldId, Reason)
SELECT N'evr_histories', h.id,
       CASE WHEN h.entity_type = N'Evr'
                 AND EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_reports' AND e.OldId = h.entity_id)
                 THEN CONCAT(N'history of CWD EVR id ', h.entity_id, N' (', h.action, N')')
            WHEN h.action LIKE N'Cwd%'
                 THEN CONCAT(N'CWD offense history (', h.entity_type, N' ', h.entity_id, N', ', h.action, N')')
            ELSE CONCAT(N'history of a removed CWD draft (Evr ', h.entity_id, N', ', h.action, N')')
       END
FROM   #OldHistories h
WHERE  (h.entity_type = N'Evr'
        AND EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_reports' AND e.OldId = h.entity_id))
   OR  h.action LIKE N'Cwd%'
   OR  (h.entity_type = N'Evr' AND h.detail LIKE N'%"policy":"CWD"%');

-- 3.4 Keep the excluded rows' data for the dependency checks of step 4, then drop them from staging
DROP TABLE IF EXISTS #CwdReports, #CwdRequests;
SELECT r.id, r.enrolment_id, r.level_event_id, r.reference_code, r.status
INTO   #CwdReports FROM #OldReports r
WHERE  EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_reports' AND e.OldId = r.id);
SELECT q.id, q.report_id
INTO   #CwdRequests FROM #OldRequests q
WHERE  EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_signing_requests' AND e.OldId = q.id);

DELETE r FROM #OldReports r    WHERE EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_reports'           AND e.OldId = r.id);
DELETE q FROM #OldRequests q   WHERE EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_signing_requests'  AND e.OldId = q.id);
DELETE s FROM #OldSignatures s WHERE EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_report_signatures' AND e.OldId = s.id);
DELETE n FROM #OldNotes n      WHERE EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_report_notes'      AND e.OldId = n.id);
DELETE h FROM #OldHistories h  WHERE EXISTS (SELECT 1 FROM #Excluded e WHERE e.TableName = N'evr_histories'         AND e.OldId = h.id);

INSERT INTO #StepsDone VALUES (3);
DECLARE @ExcludedCnt INT = (SELECT COUNT(*) FROM #Excluded);   -- PRINT cannot take a subquery
PRINT CONCAT(N'CWD rows set aside (not migrated): ', @ExcludedCnt, N'.');
GO


/* =============================================================================
   4. DATA CHECKS  (stop before loading)
   Allowed values are compared case- and blank-exactly (Latin1_General_BIN + no trailing blank).
   ============================================================================= */
DROP TABLE IF EXISTS #Issues;
CREATE TABLE #Issues (Issue NVARCHAR(200), Detail NVARCHAR(400));

IF NOT EXISTS (SELECT 1 FROM #StepsDone WHERE Step = 2) OR NOT EXISTS (SELECT 1 FROM #StepsDone WHERE Step = 3)
BEGIN
    RAISERROR (N'Step 2 (stage) or 3 (transform) did not finish - see the error above. Nothing was written.', 16, 1);
    SET NOEXEC ON;
END
GO

-- 4.0 Old data changed between the two reads of evr_reports (step 2)
IF (SELECT HasPolicy | HasCwdOffenseId | HasCwdOffenseNumber FROM #OldShape) = 1
BEGIN
    INSERT INTO #Issues SELECT N'evr_reports changed while it was being staged - run the whole file again', CONCAT(N'id ', p.id)
    FROM #OldReportPolicy p
    WHERE NOT EXISTS (SELECT 1 FROM #OldReports r WHERE r.id = p.id)
      AND NOT EXISTS (SELECT 1 FROM #CwdReports c WHERE c.id = p.id);
    INSERT INTO #Issues SELECT N'evr_reports changed while it was being staged - run the whole file again', CONCAT(N'id ', r.id)
    FROM #OldReports r WHERE NOT EXISTS (SELECT 1 FROM #OldReportPolicy p WHERE p.id = r.id);
END

-- 4.1 Values the new CHECK constraints allow (CK_* in Current/evr_tables.sql)
INSERT INTO #Issues SELECT N'evr_reports: policy is not Training or CWD', CONCAT(N'id ', id, N': [', policy, N']')
FROM #OldReportPolicy
WHERE policy IS NOT NULL
  AND (policy COLLATE Latin1_General_BIN NOT IN (N'Training', N'CWD') OR DATALENGTH(policy) <> DATALENGTH(RTRIM(policy)));

INSERT INTO #Issues SELECT N'evr_detection_runs: trigger_type not Manual / Scheduled (CK_DetectionRuns_TriggerType)', CONCAT(N'id ', id, N': [', trigger_type, N']')
FROM #OldRuns
WHERE trigger_type IS NULL OR trigger_type COLLATE Latin1_General_BIN NOT IN (N'Manual', N'Scheduled')
   OR DATALENGTH(trigger_type) <> DATALENGTH(RTRIM(trigger_type));
INSERT INTO #Issues SELECT N'evr_detection_runs: status not Running / Completed / CompletedWithErrors / Failed (CK_DetectionRuns_Status)', CONCAT(N'id ', id, N': [', status, N']')
FROM #OldRuns
WHERE status IS NULL OR status COLLATE Latin1_General_BIN NOT IN (N'Running', N'Completed', N'CompletedWithErrors', N'Failed')
   OR DATALENGTH(status) <> DATALENGTH(RTRIM(status));
INSERT INTO #Issues SELECT N'evr_detection_runs: range_end before range_start (CK_DetectionRuns_Range)', CONCAT(N'id ', id)
FROM #OldRuns WHERE range_end < range_start;

INSERT INTO #Issues SELECT N'evr_trainee_enrolments: source not Auto / Manual (CK_Enrolments_Source)', CONCAT(N'id ', id, N': [', source, N']')
FROM #OldEnrolments
WHERE source IS NULL OR source COLLATE Latin1_General_BIN NOT IN (N'Auto', N'Manual') OR DATALENGTH(source) <> DATALENGTH(RTRIM(source));
INSERT INTO #Issues SELECT N'evr_trainee_enrolments: status not Active / Excluded / Completed (CK_Enrolments_Status)', CONCAT(N'id ', id, N': [', status, N']')
FROM #OldEnrolments
WHERE status IS NULL OR status COLLATE Latin1_General_BIN NOT IN (N'Active', N'Excluded', N'Completed') OR DATALENGTH(status) <> DATALENGTH(RTRIM(status));
INSERT INTO #Issues SELECT N'evr_trainee_enrolments: window_end before window_start (CK_Enrolments_Window)', CONCAT(N'id ', id)
FROM #OldEnrolments WHERE window_end < window_start;

INSERT INTO #Issues SELECT N'evr_occurrences: occurrence_type not Absence / Late (CK_Occurrences_OccurrenceType)', CONCAT(N'id ', id, N': [', occurrence_type, N']')
FROM #OldOccurrences
WHERE occurrence_type IS NULL OR occurrence_type COLLATE Latin1_General_BIN NOT IN (N'Absence', N'Late')
   OR DATALENGTH(occurrence_type) <> DATALENGTH(RTRIM(occurrence_type));
INSERT INTO #Issues SELECT N'evr_occurrences: minutes_late below 0 (CK_Occurrences_MinutesLate)', CONCAT(N'id ', id, N': ', minutes_late)
FROM #OldOccurrences WHERE minutes_late < 0;

INSERT INTO #Issues SELECT N'evr_level_events: status not Pending / Consumed / NeedsReview / Withdrawn (CK_LevelEvents_Status)', CONCAT(N'id ', id, N': [', status, N']')
FROM #OldEvents
WHERE status IS NULL OR status COLLATE Latin1_General_BIN NOT IN (N'Pending', N'Consumed', N'NeedsReview', N'Withdrawn')
   OR DATALENGTH(status) <> DATALENGTH(RTRIM(status));

INSERT INTO #Issues SELECT N'evr_reports: status not Draft Ready / Approved / Issued / Signed / Cancelled (CK_Reports_Status)', CONCAT(N'id ', id, N': [', status, N']')
FROM #OldReports
WHERE status IS NULL OR status COLLATE Latin1_General_BIN NOT IN (N'Draft Ready', N'Approved', N'Issued', N'Signed', N'Cancelled')
   OR DATALENGTH(status) <> DATALENGTH(RTRIM(status));
INSERT INTO #Issues SELECT N'evr_reports: memo_status not None / Generated / Failed (CK_Reports_MemoStatus)', CONCAT(N'id ', id, N': [', memo_status, N']')
FROM #OldReports
WHERE memo_status IS NULL OR memo_status COLLATE Latin1_General_BIN NOT IN (N'None', N'Generated', N'Failed')
   OR DATALENGTH(memo_status) <> DATALENGTH(RTRIM(memo_status));

INSERT INTO #Issues SELECT N'evr_signing_requests: status not Active / Completed / Voided (CK_SigningRequests_Status)', CONCAT(N'id ', id, N': [', status, N']')
FROM #OldRequests
WHERE status IS NULL OR status COLLATE Latin1_General_BIN NOT IN (N'Active', N'Completed', N'Voided') OR DATALENGTH(status) <> DATALENGTH(RTRIM(status));

INSERT INTO #Issues SELECT N'evr_report_signatures: role not Approver / Head / Trainee (CK_ReportSignatures_Role)', CONCAT(N'id ', id, N': [', role, N']')
FROM #OldSignatures
WHERE role IS NULL OR role COLLATE Latin1_General_BIN NOT IN (N'Approver', N'Head', N'Trainee') OR DATALENGTH(role) <> DATALENGTH(RTRIM(role));

INSERT INTO #Issues SELECT N'evr_certification_summaries: end_type not Completed / Ended early (CK_CertificationSummaries_EndType)', CONCAT(N'id ', id, N': [', end_type, N']')
FROM #OldSummaries
WHERE end_type IS NULL OR end_type COLLATE Latin1_General_BIN NOT IN (N'Completed', N'Ended early') OR DATALENGTH(end_type) <> DATALENGTH(RTRIM(end_type));

INSERT INTO #Issues SELECT N'evr_rule_sets: grace_minutes or settlement_days below 0, or score_weight_percent outside 0-100', CONCAT(N'id ', id)
FROM #OldRuleSets
WHERE grace_minutes < 0 OR settlement_days < 0 OR score_weight_percent < 0 OR score_weight_percent > 100;
INSERT INTO #Issues SELECT N'evr_rule_levels: level below 1 or score_percent outside 0-100 (CK_RuleLevels_*)', CONCAT(N'id ', id)
FROM #OldRuleLevels WHERE level < 1 OR score_percent < 0 OR score_percent > 100;
INSERT INTO #Issues SELECT N'evr_trainee_statuses: a counter below 0 (CK_TraineeStatuses_Counters)', CONCAT(N'enrolment_id ', enrolment_id)
FROM #OldStatuses WHERE absence_count < 0 OR late_count < 0 OR late_minutes_total < 0;

-- 4.2 Required values the old table allowed to be empty, and times that are never invented
INSERT INTO #Issues SELECT N'evr_reports: Training EVR with no enrolment_id', CONCAT(N'id ', id, N' (', reference_code, N')')
FROM #OldReports WHERE enrolment_id IS NULL;
INSERT INTO #Issues SELECT N'evr_report_signatures: signature or signed_date missing (a signing time is not invented)', CONCAT(N'id ', id)
FROM #OldSignatures WHERE signature IS NULL OR signed_date IS NULL OR signer_name IS NULL;
INSERT INTO #Issues SELECT N'evr_signing_requests: sent_date or last_sent_date missing', CONCAT(N'id ', id)
FROM #OldRequests WHERE sent_date IS NULL OR last_sent_date IS NULL;
INSERT INTO #Issues SELECT N'evr_histories: actor_date missing', CONCAT(N'id ', id)
FROM #OldHistories WHERE actor_date IS NULL;
INSERT INTO #Issues SELECT N'evr_detection_runs: started_date missing', CONCAT(N'id ', id)
FROM #OldRuns WHERE started_date IS NULL;
INSERT INTO #Issues SELECT N'evr_certification_summaries: finalised_date missing', CONCAT(N'id ', id)
FROM #OldSummaries WHERE finalised_date IS NULL;

-- 4.3 A detection run in progress (the old portal clears a Running row only after 2 hours)
INSERT INTO #Issues SELECT N'evr_detection_runs: a detection run is in progress on the old portal - wait for it to finish',
       CONCAT(N'id ', id, N' started ', CONVERT(NVARCHAR(19), started_date, 120))
FROM #OldRuns
WHERE status = N'Running'
  AND started_date > DATEADD(HOUR, -2, CAST(SYSDATETIMEOFFSET() AT TIME ZONE N'Singapore Standard Time' AS DATETIME));

-- 4.4 References (FKs in the new tables; the old tables had no FK on the run ids and summary rule set)
INSERT INTO #Issues SELECT N'evr_rule_levels: unknown rule_set_id', CONCAT(N'id ', l.id, N': rule set ', l.rule_set_id)
FROM #OldRuleLevels l WHERE NOT EXISTS (SELECT 1 FROM #OldRuleSets s WHERE s.id = l.rule_set_id);
INSERT INTO #Issues SELECT N'evr_trainee_enrolments: unknown rule_set_id', CONCAT(N'id ', e.id, N': rule set ', e.rule_set_id)
FROM #OldEnrolments e WHERE NOT EXISTS (SELECT 1 FROM #OldRuleSets s WHERE s.id = e.rule_set_id);
INSERT INTO #Issues SELECT N'evr_trainee_statuses: unknown enrolment or last_run_id', CONCAT(N'enrolment_id ', t.enrolment_id, N', last_run_id ', t.last_run_id)
FROM #OldStatuses t
WHERE NOT EXISTS (SELECT 1 FROM #OldEnrolments e WHERE e.id = t.enrolment_id)
   OR (t.last_run_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #OldRuns r WHERE r.id = t.last_run_id));
INSERT INTO #Issues SELECT N'evr_trainee_remarks: unknown enrolment', CONCAT(N'id ', m.id, N': enrolment ', m.enrolment_id)
FROM #OldRemarks m WHERE NOT EXISTS (SELECT 1 FROM #OldEnrolments e WHERE e.id = m.enrolment_id);
INSERT INTO #Issues SELECT N'evr_occurrences: unknown enrolment or last_detected_run_id', CONCAT(N'id ', o.id, N': enrolment ', o.enrolment_id, N', run ', o.last_detected_run_id)
FROM #OldOccurrences o
WHERE NOT EXISTS (SELECT 1 FROM #OldEnrolments e WHERE e.id = o.enrolment_id)
   OR NOT EXISTS (SELECT 1 FROM #OldRuns r WHERE r.id = o.last_detected_run_id);
INSERT INTO #Issues SELECT N'evr_level_events: unknown enrolment or detected_run_id', CONCAT(N'id ', v.id, N': enrolment ', v.enrolment_id, N', run ', v.detected_run_id)
FROM #OldEvents v
WHERE NOT EXISTS (SELECT 1 FROM #OldEnrolments e WHERE e.id = v.enrolment_id)
   OR NOT EXISTS (SELECT 1 FROM #OldRuns r WHERE r.id = v.detected_run_id);
INSERT INTO #Issues SELECT N'evr_level_events: consumed_by_evr_id is an unknown EVR', CONCAT(N'id ', v.id, N': EVR ', v.consumed_by_evr_id)
FROM #OldEvents v
WHERE v.consumed_by_evr_id IS NOT NULL
  AND NOT EXISTS (SELECT 1 FROM #OldReports r WHERE r.id = v.consumed_by_evr_id)
  AND NOT EXISTS (SELECT 1 FROM #CwdReports c WHERE c.id = v.consumed_by_evr_id);
INSERT INTO #Issues SELECT N'evr_reports: unknown enrolment or level_event_id', CONCAT(N'id ', r.id, N': enrolment ', r.enrolment_id, N', level event ', r.level_event_id)
FROM #OldReports r
WHERE NOT EXISTS (SELECT 1 FROM #OldEnrolments e WHERE e.id = r.enrolment_id)
   OR (r.level_event_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #OldEvents v WHERE v.id = r.level_event_id));
INSERT INTO #Issues SELECT N'evr_signing_requests: unknown EVR', CONCAT(N'id ', q.id, N': EVR ', q.report_id)
FROM #OldRequests q WHERE NOT EXISTS (SELECT 1 FROM #OldReports r WHERE r.id = q.report_id);
INSERT INTO #Issues SELECT N'evr_report_signatures: unknown EVR or signing request', CONCAT(N'id ', s.id, N': EVR ', s.report_id, N', request ', s.signing_request_id)
FROM #OldSignatures s
WHERE NOT EXISTS (SELECT 1 FROM #OldReports r WHERE r.id = s.report_id)
   OR (s.signing_request_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #OldRequests q WHERE q.id = s.signing_request_id)
                                        AND NOT EXISTS (SELECT 1 FROM #CwdRequests c WHERE c.id = s.signing_request_id));
INSERT INTO #Issues SELECT N'evr_report_notes: unknown EVR', CONCAT(N'id ', n.id, N': EVR ', n.report_id)
FROM #OldNotes n WHERE NOT EXISTS (SELECT 1 FROM #OldReports r WHERE r.id = n.report_id);
INSERT INTO #Issues SELECT N'evr_certification_summaries: unknown enrolment, rule set or finalised_run_id',
       CONCAT(N'id ', c.id, N': enrolment ', c.enrolment_id, N', rule set ', c.rule_set_id, N', run ', c.finalised_run_id)
FROM #OldSummaries c
WHERE NOT EXISTS (SELECT 1 FROM #OldEnrolments e WHERE e.id = c.enrolment_id)
   OR NOT EXISTS (SELECT 1 FROM #OldRuleSets s WHERE s.id = c.rule_set_id)
   OR (c.finalised_run_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM #OldRuns r WHERE r.id = c.finalised_run_id));

-- 4.5 A kept (Training) row that depends on an excluded CWD row (ruling R2)
INSERT INTO #Issues SELECT N'CWD dependency: a level event is consumed by a CWD EVR', CONCAT(N'level event ', v.id, N' -> CWD EVR ', c.id, N' (', c.reference_code, N')')
FROM #OldEvents v JOIN #CwdReports c ON c.id = v.consumed_by_evr_id;
INSERT INTO #Issues SELECT N'CWD dependency: a CWD EVR is linked to a Training level event', CONCAT(N'CWD EVR ', c.id, N' (', c.reference_code, N') -> level event ', c.level_event_id)
FROM #CwdReports c WHERE c.level_event_id IS NOT NULL;
INSERT INTO #Issues SELECT N'CWD dependency: a Training EVR carries a CWD offense (cwd_offense_id / cwd_offense_number would be lost)',
       CONCAT(N'id ', r.id, N' (', r.reference_code, N'): offense ', p.cwd_offense_id, N', number ', p.cwd_offense_number)
FROM #OldReports r JOIN #OldReportPolicy p ON p.id = r.id
WHERE p.cwd_offense_id IS NOT NULL OR p.cwd_offense_number IS NOT NULL;
INSERT INTO #Issues SELECT N'CWD dependency: a Training EVR signature was taken under a CWD EVR''s signing request', CONCAT(N'signature ', s.id, N' -> request ', s.signing_request_id)
FROM #OldSignatures s JOIN #CwdRequests c ON c.id = s.signing_request_id;

-- 4.6 Unique keys of the new tables (the old tables carry the same keys; checked so a stop names the rows)
INSERT INTO #Issues SELECT N'evr_rule_sets: duplicate version (UQ_RuleSets_Version)', CONCAT(N'version ', version)
FROM #OldRuleSets GROUP BY version HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_rule_levels: duplicate rule set + level (UQ_RuleLevels_RuleSet_Level)', CONCAT(N'rule set ', rule_set_id, N', level ', level)
FROM #OldRuleLevels GROUP BY rule_set_id, level HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_trainee_enrolments: duplicate employee + window_start (UQ_Enrolments_Employee_WindowStart)', CONCAT(N'employee ', employee_id, N', ', window_start)
FROM #OldEnrolments GROUP BY employee_id, window_start HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_occurrences: duplicate enrolment + shift_date (UQ_Occurrences_Enrolment_ShiftDate)', CONCAT(N'enrolment ', enrolment_id, N', ', shift_date)
FROM #OldOccurrences GROUP BY enrolment_id, shift_date HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_level_events: two live events at one level (UX_LevelEvents_Enrolment_Level_Live)', CONCAT(N'enrolment ', enrolment_id, N', level ', level)
FROM #OldEvents WHERE status <> N'Withdrawn' GROUP BY enrolment_id, level HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_reports: duplicate reference_code (UQ_Reports_ReferenceCode)', reference_code
FROM #OldReports GROUP BY reference_code HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_reports: two EVRs on one level event (UX_Reports_LevelEventId)', CONCAT(N'level event ', level_event_id)
FROM #OldReports WHERE level_event_id IS NOT NULL GROUP BY level_event_id HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_signing_requests: two Active requests on one EVR (UX_SigningRequests_Report_Active)', CONCAT(N'EVR ', report_id)
FROM #OldRequests WHERE status = N'Active' GROUP BY report_id HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_report_signatures: same role twice on one EVR (UQ_ReportSignatures_Report_Role)', CONCAT(N'EVR ', report_id, N', ', role)
FROM #OldSignatures GROUP BY report_id, role HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_certification_summaries: two summaries for one enrolment (UQ_CertificationSummaries_EnrolmentId)', CONCAT(N'enrolment ', enrolment_id)
FROM #OldSummaries GROUP BY enrolment_id HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_detection_runs: more than one Running run (UX_DetectionRuns_SingleRunning)', CONCAT(COUNT(*), N' rows')
FROM #OldRuns WHERE status = N'Running' HAVING COUNT(*) > 1;
INSERT INTO #Issues SELECT N'evr_trainee_statuses: two rows for one enrolment (PK_TraineeStatuses)', CONCAT(N'enrolment ', enrolment_id)
FROM #OldStatuses GROUP BY enrolment_id HAVING COUNT(*) > 1;

IF EXISTS (SELECT 1 FROM #Issues)
BEGIN
    SELECT * FROM #Issues ORDER BY Issue, Detail;
    RAISERROR (N'Data checks failed - nothing was written. See the list above.', 16, 1);
    SET NOEXEC ON;
END
ELSE
    INSERT INTO #StepsDone VALUES (4);
GO


/* =============================================================================
   5. LOAD  (one transaction; old ids kept; parents before children)
   ============================================================================= */
BEGIN TRY
    IF NOT EXISTS (SELECT 1 FROM #StepsDone WHERE Step = 4)
        THROW 50011, N'Step 4 (data checks) did not finish - nothing was written.', 1;

    DECLARE @Now DATETIME = CAST(SYSDATETIMEOFFSET() AT TIME ZONE N'Singapore Standard Time' AS DATETIME);

    BEGIN TRAN;

    -- 5.0 The schema's rule set v1 seed, replaced only when step 0 says so (checked in step 1)
    IF (SELECT SeedPresent FROM #Settings) = 1
    BEGIN
        IF (SELECT ReplaceSchemaSeed FROM #Settings) = 0 OR (SELECT COUNT(*) FROM evr.RuleSets) <> 1
            OR EXISTS (SELECT 1 FROM evr.Enrolments) OR EXISTS (SELECT 1 FROM evr.CertificationSummaries)
            OR EXISTS (SELECT 1 FROM evr.DepartmentRuleSetMap)
            THROW 50010, N'evr.RuleSets is no longer only the schema seed, or the step 0 setting is 0 - nothing was written.', 1;
        DELETE FROM evr.RuleLevels;
        DELETE FROM evr.RuleSets;
    END

    -- 5.1 Rules
    SET IDENTITY_INSERT evr.RuleSets ON;
    INSERT INTO evr.RuleSets (RuleSetId, Version, EffectiveDate, GraceMinutes, SettlementDays, ScoreWeightPercent,
                              DraftOnSameLevelOccurrence, IsActive, CreatedBy, CreatedAt)
    SELECT id, version, effective_date, grace_minutes, settlement_days, score_weight_percent,
           draft_on_same_level_occurrence, is_active, created_by, ISNULL(created_date, @Now)
    FROM #OldRuleSets;
    SET IDENTITY_INSERT evr.RuleSets OFF;

    SET IDENTITY_INSERT evr.RuleLevels ON;
    INSERT INTO evr.RuleLevels (RuleLevelId, RuleSetId, Level, MinAbsences, MinLateCount, MinLateMinutesExclusive,
                                ScorePercent, SanctionName, CertificationEffectText)
    SELECT id, rule_set_id, level, min_absences, min_late_count, min_late_minutes_exclusive,
           score_percent, sanction_name, certification_effect_text
    FROM #OldRuleLevels;
    SET IDENTITY_INSERT evr.RuleLevels OFF;

    -- 5.2 Detection runs
    SET IDENTITY_INSERT evr.DetectionRuns ON;
    INSERT INTO evr.DetectionRuns (DetectionRunId, TriggerType, RangeStart, RangeEnd, DepartmentId, TeamId, Status,
                                   StartedBy, StartedAt, FinishedAt, TraineesProcessed, TraineesFinalised,
                                   EventsCreated, EventsFlagged, EventsWithdrawn, DraftsCreated, DraftsUpdated,
                                   DraftsRemoved, DraftsSuperseded, ErrorsJson)
    SELECT id, trigger_type, range_start, range_end, department_id, team_id, status,
           started_by, started_date, finished_date, trainees_processed, trainees_finalised,
           events_created, events_flagged, events_withdrawn, drafts_created, drafts_updated,
           drafts_removed, drafts_superseded, errors_json
    FROM #OldRuns;
    SET IDENTITY_INSERT evr.DetectionRuns OFF;

    -- 5.3 Trainees
    SET IDENTITY_INSERT evr.Enrolments ON;
    INSERT INTO evr.Enrolments (EnrolmentId, EmployeeId, WindowStart, WindowEnd, PeriodEndDate, EndReason, RuleSetId,
                                Source, Status, Reason, CreatedBy, CreatedAt, UpdatedBy, UpdatedAt)
    SELECT id, employee_id, window_start, window_end, period_end_date, end_reason, rule_set_id,
           source, status, reason, created_by, ISNULL(created_date, @Now), modified_by, modified_date
    FROM #OldEnrolments;
    SET IDENTITY_INSERT evr.Enrolments OFF;

    INSERT INTO evr.TraineeStatuses (EnrolmentId, AbsenceCount, LateCount, LateMinutesTotal, CurrentLevel,
                                     HighestLevelReached, ScorePercent, ScorePoints, EvaluatedThroughDate,
                                     LastRunId, LastEvaluatedAt)
    SELECT enrolment_id, absence_count, late_count, late_minutes_total, current_level,
           highest_level_reached, score_percent, score_points, evaluated_through_date,
           last_run_id, last_evaluated_date
    FROM #OldStatuses;

    SET IDENTITY_INSERT evr.TraineeRemarks ON;
    INSERT INTO evr.TraineeRemarks (TraineeRemarkId, EnrolmentId, Remark, CreatedBy, CreatedByName, CreatedAt)
    SELECT id, enrolment_id, remark, created_by, created_by_name, ISNULL(created_date, @Now)
    FROM #OldRemarks;
    SET IDENTITY_INSERT evr.TraineeRemarks OFF;

    -- 5.4 Detection results (level events first WITHOUT ConsumedByReportId - see 5.6)
    SET IDENTITY_INSERT evr.Occurrences ON;
    INSERT INTO evr.Occurrences (OccurrenceId, EnrolmentId, ShiftDate, MnlShiftDate, SourceAttendanceLogId,
                                 ScheduleTagId, OccurrenceType, EffectiveStart, ActualClockIn, MinutesLate,
                                 CounterSequence, LastDetectedRunId)
    SELECT id, enrolment_id, shift_date, mnl_shift_date, source_attendance_log_id,
           schedule_tag_id, occurrence_type, effective_start, actual_clock_in, minutes_late,
           counter_sequence, last_detected_run_id
    FROM #OldOccurrences;
    SET IDENTITY_INSERT evr.Occurrences OFF;

    SET IDENTITY_INSERT evr.LevelEvents ON;
    INSERT INTO evr.LevelEvents (LevelEventId, EnrolmentId, Level, PreviousLevel, SkippedLevels, TriggerCounters,
                                 AbsenceCount, LateCount, LateMinutesTotal, OccurrenceDatesJson, Status,
                                 ConsumedByReportId, DetectedRunId, AlertSentAt, CreatedAt, UpdatedAt)
    SELECT id, enrolment_id, level, previous_level, skipped_levels, trigger_counters,
           absence_count, late_count, late_minutes_total, occurrence_dates_json, status,
           NULL, detected_run_id, alert_sent_date, ISNULL(created_date, @Now), modified_date
    FROM #OldEvents;
    SET IDENTITY_INSERT evr.LevelEvents OFF;

    -- 5.5 Reports (Training only; CWD EVRs were set aside in step 3)
    SET IDENTITY_INSERT evr.Reports ON;
    INSERT INTO evr.Reports (ReportId, EnrolmentId, LevelEventId, ReferenceCode, EmployeeId, EmployeePosition,
                             DepartmentName, TeamName, Level, PreviousLevel, SkippedLevels, SupersededLevels,
                             TriggerCounters, AbsenceCount, LateCount, LateMinutesTotal, ScorePercent, ScorePoints,
                             OccurrenceDatesJson, SanctionName, PolicyBasis, SanctionOverride, PolicyBasisOverride,
                             OverrideReason, IsManual, ManualJustification, Status, NeedsReview, ReviewedAt,
                             IssuedDate, ApprovedBy, ApprovedAt, CancelledBy, CancelledAt, CancelReason,
                             MemoStatus, MemoPdfPath, MemoDocxPath, MemoError, CreatedBy, CreatedAt,
                             UpdatedBy, UpdatedAt)
    SELECT id, enrolment_id, level_event_id, reference_code, employee_id, position_snapshot,
           department_snapshot, team_snapshot, level, previous_level, skipped_levels, superseded_levels,
           trigger_counters, absence_count, late_count, late_minutes_total, score_percent, score_points,
           occurrence_dates_json, sanction_name, policy_basis, sanction_override, policy_basis_override,
           override_reason, is_manual, manual_justification, status, needs_review, reviewed_date,
           date_issued, approved_by, approved_date, cancelled_by, cancelled_date, cancel_reason,
           memo_status, memo_pdf_path, memo_docx_path, memo_error, created_by, ISNULL(created_date, @Now),
           modified_by, modified_date
    FROM #OldReports;
    SET IDENTITY_INSERT evr.Reports OFF;

    -- 5.6 Close the LevelEvents <-> Reports circle
    UPDATE n
    SET    n.ConsumedByReportId = o.consumed_by_evr_id
    FROM   evr.LevelEvents n
    JOIN   #OldEvents o ON o.id = n.LevelEventId
    WHERE  o.consumed_by_evr_id IS NOT NULL;

    -- 5.7 Signing (requests before signatures: ReportSignatures.SigningRequestId)
    SET IDENTITY_INSERT evr.SigningRequests ON;
    INSERT INTO evr.SigningRequests (SigningRequestId, ReportId, HeadEmployeeId, HeadName, HeadEmail, CcEmails, Status,
                                     SentBy, SentAt, LastSentAt, CompletedAt, VoidedBy, VoidedAt, VoidReason)
    SELECT id, report_id, head_employee_id, head_name, head_email, cc_emails, status,
           sent_by, sent_date, last_sent_date, completed_date, voided_by, voided_date, void_reason
    FROM #OldRequests;
    SET IDENTITY_INSERT evr.SigningRequests OFF;

    SET IDENTITY_INSERT evr.ReportSignatures ON;
    INSERT INTO evr.ReportSignatures (ReportSignatureId, ReportId, SigningRequestId, Role, SignedBy, SignerName,
                                      Signature, SignedAt, Comment)
    SELECT id, report_id, signing_request_id, role, signed_by, signer_name,
           signature, signed_date, comment
    FROM #OldSignatures;
    SET IDENTITY_INSERT evr.ReportSignatures OFF;

    SET IDENTITY_INSERT evr.ReportNotes ON;
    INSERT INTO evr.ReportNotes (ReportNoteId, ReportId, Note, CreatedBy, CreatedAt)
    SELECT id, report_id, note, created_by, ISNULL(created_date, @Now)
    FROM #OldNotes;
    SET IDENTITY_INSERT evr.ReportNotes OFF;

    -- 5.8 Certification
    SET IDENTITY_INSERT evr.CertificationSummaries ON;
    INSERT INTO evr.CertificationSummaries (CertificationSummaryId, EnrolmentId, EmployeeId, Eid, TraineeName, Position,
                                            DepartmentId, DepartmentName, TeamId, TeamName, WindowStart, WindowEnd,
                                            PeriodEnd, EndType, EndReason, RuleSetId, RuleSetVersion, FinalLevel,
                                            SanctionName, ScorePercent, ScorePoints, AbsenceCount, LateCount,
                                            LateMinutesTotal, TriggerCounters, EvaluatedThrough, FinalisedAt,
                                            FinalisedRunId, RecomputeCount, LastRecomputedBy, LastRecomputedAt,
                                            LastRecomputeReason)
    SELECT id, enrolment_id, employee_id, eid, trainee_name, position,
           department_id, department_name, team_id, team_name, window_start, window_end,
           period_end, end_type, end_reason, rule_set_id, rule_set_version, final_level,
           sanction_name, score_percent, score_points, absence_count, late_count,
           late_minutes_total, trigger_counters, evaluated_through, finalised_date,
           finalised_run_id, recompute_count, last_recomputed_by, last_recomputed_date,
           last_recompute_reason
    FROM #OldSummaries;
    SET IDENTITY_INSERT evr.CertificationSummaries OFF;

    -- 5.9 History
    SET IDENTITY_INSERT evr.Histories ON;
    INSERT INTO evr.Histories (HistoryId, EntityType, EntityId, Action, Detail, PerformedBy, PerformedAt)
    SELECT id, entity_type, entity_id, action, detail, actor_user_id, actor_date
    FROM #OldHistories;
    SET IDENTITY_INSERT evr.Histories OFF;

    INSERT INTO #StepsDone VALUES (5);   -- inside the transaction: gone again if the COMMIT does not happen
    COMMIT;
    PRINT N'EVR data loaded (CWD rows set aside - see the report).';
END TRY
BEGIN CATCH
    DECLARE @Err NVARCHAR(2048) = CONCAT(N'Msg ', ERROR_NUMBER(), N': ', ERROR_MESSAGE());   -- before the inner TRYs below
    IF @@TRANCOUNT > 0 ROLLBACK;
    -- IDENTITY_INSERT is a session setting that ROLLBACK does not undo: switch it off for every table,
    -- so a rerun in this same window shows its own error, not Msg 8107.
    BEGIN TRY SET IDENTITY_INSERT evr.RuleSets OFF;               END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.RuleLevels OFF;             END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.DetectionRuns OFF;          END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.Enrolments OFF;             END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.TraineeRemarks OFF;         END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.Occurrences OFF;            END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.LevelEvents OFF;            END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.Reports OFF;                END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.SigningRequests OFF;        END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.ReportSignatures OFF;       END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.ReportNotes OFF;            END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.CertificationSummaries OFF; END TRY BEGIN CATCH END CATCH;
    BEGIN TRY SET IDENTITY_INSERT evr.Histories OFF;              END TRY BEGIN CATCH END CATCH;
    -- RAISERROR first: once NOEXEC is ON, a THROW after it in the same batch never runs and the
    -- error would go unseen (tested on SQL Server 2019).
    RAISERROR (N'Load failed and was rolled back - nothing was written. %s', 16, 1, @Err);
    SET NOEXEC ON;   -- skip 5b and the report
END CATCH;
GO

-- Step 5 did not finish without a caught error (compile error in the step 5 batch, killed connection,
-- timeout): no reseed, no report.
IF NOT EXISTS (SELECT 1 FROM #StepsDone WHERE Step = 5)
BEGIN
    RAISERROR (N'Step 5 (load) did not finish - see the error above. Nothing was committed; 5b and the report are skipped. Open a new query window and run the whole file again.', 16, 1);
    SET NOEXEC ON;
END
GO


/* =============================================================================
   5b. IDENTITIES  - past every id a kept history row or an excluded CWD EVR still carries,
       so a new CoreTrack row never takes the id of an old deleted draft / CWD EVR
   ============================================================================= */
DECLARE @Max INT;

SELECT @Max = MAX(x.Id) FROM (
    SELECT MAX(ReportId) AS Id FROM evr.Reports
    UNION ALL SELECT MAX(EntityId) FROM evr.Histories WHERE EntityType = N'Evr'
    UNION ALL SELECT MAX(id) FROM #CwdReports) x
WHERE x.Id IS NOT NULL;
IF @Max > ISNULL(IDENT_CURRENT(N'evr.Reports'), 0) DBCC CHECKIDENT (N'evr.Reports', RESEED, @Max) WITH NO_INFOMSGS;

SET @Max = NULL;
SELECT @Max = MAX(x.Id) FROM (
    SELECT MAX(EnrolmentId) AS Id FROM evr.Enrolments
    UNION ALL SELECT MAX(EntityId) FROM evr.Histories WHERE EntityType = N'Enrolment') x
WHERE x.Id IS NOT NULL;
IF @Max > ISNULL(IDENT_CURRENT(N'evr.Enrolments'), 0) DBCC CHECKIDENT (N'evr.Enrolments', RESEED, @Max) WITH NO_INFOMSGS;

SET @Max = NULL;
SELECT @Max = MAX(x.Id) FROM (
    SELECT MAX(RuleSetId) AS Id FROM evr.RuleSets
    UNION ALL SELECT MAX(EntityId) FROM evr.Histories WHERE EntityType = N'RuleSet') x
WHERE x.Id IS NOT NULL;
IF @Max > ISNULL(IDENT_CURRENT(N'evr.RuleSets'), 0) DBCC CHECKIDENT (N'evr.RuleSets', RESEED, @Max) WITH NO_INFOMSGS;
GO


/* =============================================================================
   6. REPORT
   ============================================================================= */
SELECT o.TableName + N' -> ' + n.NewTable AS Mapping,
       o.RowCnt                                                                   AS OldRows,
       (SELECT COUNT(*) FROM #Excluded e WHERE e.TableName = o.TableName)          AS ExcludedCwd,
       n.NewRows                                                                  AS MigratedRows
FROM #OldCounts o
JOIN (VALUES (N'evr_rule_sets',               N'RuleSets',               (SELECT COUNT(*) FROM evr.RuleSets)),
             (N'evr_rule_levels',             N'RuleLevels',             (SELECT COUNT(*) FROM evr.RuleLevels)),
             (N'evr_detection_runs',          N'DetectionRuns',          (SELECT COUNT(*) FROM evr.DetectionRuns)),
             (N'evr_trainee_enrolments',      N'Enrolments',             (SELECT COUNT(*) FROM evr.Enrolments)),
             (N'evr_trainee_statuses',        N'TraineeStatuses',        (SELECT COUNT(*) FROM evr.TraineeStatuses)),
             (N'evr_trainee_remarks',         N'TraineeRemarks',         (SELECT COUNT(*) FROM evr.TraineeRemarks)),
             (N'evr_occurrences',             N'Occurrences',            (SELECT COUNT(*) FROM evr.Occurrences)),
             (N'evr_level_events',            N'LevelEvents',            (SELECT COUNT(*) FROM evr.LevelEvents)),
             (N'evr_reports',                 N'Reports',                (SELECT COUNT(*) FROM evr.Reports)),
             (N'evr_signing_requests',        N'SigningRequests',        (SELECT COUNT(*) FROM evr.SigningRequests)),
             (N'evr_report_signatures',       N'ReportSignatures',       (SELECT COUNT(*) FROM evr.ReportSignatures)),
             (N'evr_report_notes',            N'ReportNotes',            (SELECT COUNT(*) FROM evr.ReportNotes)),
             (N'evr_certification_summaries', N'CertificationSummaries', (SELECT COUNT(*) FROM evr.CertificationSummaries)),
             (N'evr_histories',               N'Histories',              (SELECT COUNT(*) FROM evr.Histories))
     ) AS n (OldTable, NewTable, NewRows) ON n.OldTable = o.TableName
UNION ALL
SELECT N'(none) -> DepartmentRuleSetMap (new; stays empty = global rule set)', 0, 0, (SELECT COUNT(*) FROM evr.DepartmentRuleSetMap);

-- Exact-copy check: every kept old row is in the new table with the same values (expect 0 rows)
SELECT N'RuleSets' AS TableName, o.id AS OldId FROM #OldRuleSets o
WHERE NOT EXISTS (SELECT 1 FROM evr.RuleSets n WHERE n.RuleSetId = o.id
                  AND EXISTS (SELECT o.version, o.effective_date, o.grace_minutes, o.settlement_days, o.score_weight_percent,
                                     o.draft_on_same_level_occurrence, o.is_active, o.created_by, o.created_date
                              INTERSECT
                              SELECT n.Version, n.EffectiveDate, n.GraceMinutes, n.SettlementDays, n.ScoreWeightPercent,
                                     n.DraftOnSameLevelOccurrence, n.IsActive, n.CreatedBy, n.CreatedAt))
UNION ALL
SELECT N'RuleLevels', o.id FROM #OldRuleLevels o
WHERE NOT EXISTS (SELECT 1 FROM evr.RuleLevels n WHERE n.RuleLevelId = o.id
                  AND EXISTS (SELECT o.rule_set_id, o.level, o.min_absences, o.min_late_count, o.min_late_minutes_exclusive,
                                     o.score_percent, o.sanction_name, o.certification_effect_text
                              INTERSECT
                              SELECT n.RuleSetId, n.Level, n.MinAbsences, n.MinLateCount, n.MinLateMinutesExclusive,
                                     n.ScorePercent, n.SanctionName, n.CertificationEffectText))
UNION ALL
SELECT N'DetectionRuns', o.id FROM #OldRuns o
WHERE NOT EXISTS (SELECT 1 FROM evr.DetectionRuns n WHERE n.DetectionRunId = o.id
                  AND EXISTS (SELECT o.trigger_type, o.range_start, o.range_end, o.department_id, o.team_id, o.status,
                                     o.started_by, o.started_date, o.finished_date, o.trainees_processed, o.trainees_finalised,
                                     o.events_created, o.events_flagged, o.events_withdrawn, o.drafts_created,
                                     o.drafts_updated, o.drafts_removed, o.drafts_superseded, o.errors_json
                              INTERSECT
                              SELECT n.TriggerType, n.RangeStart, n.RangeEnd, n.DepartmentId, n.TeamId, n.Status,
                                     n.StartedBy, n.StartedAt, n.FinishedAt, n.TraineesProcessed, n.TraineesFinalised,
                                     n.EventsCreated, n.EventsFlagged, n.EventsWithdrawn, n.DraftsCreated,
                                     n.DraftsUpdated, n.DraftsRemoved, n.DraftsSuperseded, n.ErrorsJson))
UNION ALL
SELECT N'Enrolments', o.id FROM #OldEnrolments o
WHERE NOT EXISTS (SELECT 1 FROM evr.Enrolments n WHERE n.EnrolmentId = o.id
                  AND EXISTS (SELECT o.employee_id, o.window_start, o.window_end, o.period_end_date, o.end_reason, o.rule_set_id,
                                     o.source, o.status, o.reason, o.created_by, o.created_date, o.modified_by, o.modified_date
                              INTERSECT
                              SELECT n.EmployeeId, n.WindowStart, n.WindowEnd, n.PeriodEndDate, n.EndReason, n.RuleSetId,
                                     n.Source, n.Status, n.Reason, n.CreatedBy, n.CreatedAt, n.UpdatedBy, n.UpdatedAt))
UNION ALL
SELECT N'TraineeStatuses', o.enrolment_id FROM #OldStatuses o
WHERE NOT EXISTS (SELECT 1 FROM evr.TraineeStatuses n WHERE n.EnrolmentId = o.enrolment_id
                  AND EXISTS (SELECT o.absence_count, o.late_count, o.late_minutes_total, o.current_level, o.highest_level_reached,
                                     o.score_percent, o.score_points, o.evaluated_through_date, o.last_run_id, o.last_evaluated_date
                              INTERSECT
                              SELECT n.AbsenceCount, n.LateCount, n.LateMinutesTotal, n.CurrentLevel, n.HighestLevelReached,
                                     n.ScorePercent, n.ScorePoints, n.EvaluatedThroughDate, n.LastRunId, n.LastEvaluatedAt))
UNION ALL
SELECT N'TraineeRemarks', o.id FROM #OldRemarks o
WHERE NOT EXISTS (SELECT 1 FROM evr.TraineeRemarks n WHERE n.TraineeRemarkId = o.id
                  AND EXISTS (SELECT o.enrolment_id, o.remark, o.created_by, o.created_by_name, o.created_date
                              INTERSECT
                              SELECT n.EnrolmentId, n.Remark, n.CreatedBy, n.CreatedByName, n.CreatedAt))
UNION ALL
SELECT N'Occurrences', o.id FROM #OldOccurrences o
WHERE NOT EXISTS (SELECT 1 FROM evr.Occurrences n WHERE n.OccurrenceId = o.id
                  AND EXISTS (SELECT o.enrolment_id, o.shift_date, o.mnl_shift_date, o.source_attendance_log_id, o.schedule_tag_id,
                                     o.occurrence_type, o.effective_start, o.actual_clock_in, o.minutes_late,
                                     o.counter_sequence, o.last_detected_run_id
                              INTERSECT
                              SELECT n.EnrolmentId, n.ShiftDate, n.MnlShiftDate, n.SourceAttendanceLogId, n.ScheduleTagId,
                                     n.OccurrenceType, n.EffectiveStart, n.ActualClockIn, n.MinutesLate,
                                     n.CounterSequence, n.LastDetectedRunId))
UNION ALL
SELECT N'LevelEvents', o.id FROM #OldEvents o
WHERE NOT EXISTS (SELECT 1 FROM evr.LevelEvents n WHERE n.LevelEventId = o.id
                  AND EXISTS (SELECT o.enrolment_id, o.level, o.previous_level, o.skipped_levels, o.trigger_counters,
                                     o.absence_count, o.late_count, o.late_minutes_total, o.occurrence_dates_json, o.status,
                                     o.consumed_by_evr_id, o.detected_run_id, o.alert_sent_date, o.created_date, o.modified_date
                              INTERSECT
                              SELECT n.EnrolmentId, n.Level, n.PreviousLevel, n.SkippedLevels, n.TriggerCounters,
                                     n.AbsenceCount, n.LateCount, n.LateMinutesTotal, n.OccurrenceDatesJson, n.Status,
                                     n.ConsumedByReportId, n.DetectedRunId, n.AlertSentAt, n.CreatedAt, n.UpdatedAt))
UNION ALL
SELECT N'Reports', o.id FROM #OldReports o
WHERE NOT EXISTS (SELECT 1 FROM evr.Reports n WHERE n.ReportId = o.id
                  AND EXISTS (SELECT o.enrolment_id, o.level_event_id, o.reference_code, o.employee_id, o.position_snapshot,
                                     o.department_snapshot, o.team_snapshot, o.level, o.previous_level, o.skipped_levels,
                                     o.superseded_levels, o.trigger_counters, o.absence_count, o.late_count,
                                     o.late_minutes_total, o.score_percent, o.score_points, o.occurrence_dates_json,
                                     o.sanction_name, o.policy_basis, o.sanction_override, o.policy_basis_override,
                                     o.override_reason, o.is_manual, o.manual_justification, o.status, o.needs_review,
                                     o.reviewed_date, o.date_issued, o.approved_by, o.approved_date, o.cancelled_by,
                                     o.cancelled_date, o.cancel_reason, o.memo_status, o.memo_pdf_path, o.memo_docx_path,
                                     o.memo_error, o.created_by, o.created_date, o.modified_by, o.modified_date
                              INTERSECT
                              SELECT n.EnrolmentId, n.LevelEventId, n.ReferenceCode, n.EmployeeId, n.EmployeePosition,
                                     n.DepartmentName, n.TeamName, n.Level, n.PreviousLevel, n.SkippedLevels,
                                     n.SupersededLevels, n.TriggerCounters, n.AbsenceCount, n.LateCount,
                                     n.LateMinutesTotal, n.ScorePercent, n.ScorePoints, n.OccurrenceDatesJson,
                                     n.SanctionName, n.PolicyBasis, n.SanctionOverride, n.PolicyBasisOverride,
                                     n.OverrideReason, n.IsManual, n.ManualJustification, n.Status, n.NeedsReview,
                                     n.ReviewedAt, n.IssuedDate, n.ApprovedBy, n.ApprovedAt, n.CancelledBy,
                                     n.CancelledAt, n.CancelReason, n.MemoStatus, n.MemoPdfPath, n.MemoDocxPath,
                                     n.MemoError, n.CreatedBy, n.CreatedAt, n.UpdatedBy, n.UpdatedAt))
UNION ALL
SELECT N'SigningRequests', o.id FROM #OldRequests o
WHERE NOT EXISTS (SELECT 1 FROM evr.SigningRequests n WHERE n.SigningRequestId = o.id
                  AND EXISTS (SELECT o.report_id, o.head_employee_id, o.head_name, o.head_email, o.cc_emails, o.status,
                                     o.sent_by, o.sent_date, o.last_sent_date, o.completed_date, o.voided_by,
                                     o.voided_date, o.void_reason
                              INTERSECT
                              SELECT n.ReportId, n.HeadEmployeeId, n.HeadName, n.HeadEmail, n.CcEmails, n.Status,
                                     n.SentBy, n.SentAt, n.LastSentAt, n.CompletedAt, n.VoidedBy,
                                     n.VoidedAt, n.VoidReason))
UNION ALL
SELECT N'ReportSignatures', o.id FROM #OldSignatures o
WHERE NOT EXISTS (SELECT 1 FROM evr.ReportSignatures n WHERE n.ReportSignatureId = o.id
                  AND EXISTS (SELECT o.report_id, o.signing_request_id, o.role, o.signed_by, o.signer_name, o.signature,
                                     o.signed_date, o.comment
                              INTERSECT
                              SELECT n.ReportId, n.SigningRequestId, n.Role, n.SignedBy, n.SignerName, n.Signature,
                                     n.SignedAt, n.Comment))
UNION ALL
SELECT N'ReportNotes', o.id FROM #OldNotes o
WHERE NOT EXISTS (SELECT 1 FROM evr.ReportNotes n WHERE n.ReportNoteId = o.id
                  AND EXISTS (SELECT o.report_id, o.note, o.created_by, o.created_date
                              INTERSECT
                              SELECT n.ReportId, n.Note, n.CreatedBy, n.CreatedAt))
UNION ALL
SELECT N'CertificationSummaries', o.id FROM #OldSummaries o
WHERE NOT EXISTS (SELECT 1 FROM evr.CertificationSummaries n WHERE n.CertificationSummaryId = o.id
                  AND EXISTS (SELECT o.enrolment_id, o.employee_id, o.eid, o.trainee_name, o.position, o.department_id,
                                     o.department_name, o.team_id, o.team_name, o.window_start, o.window_end, o.period_end,
                                     o.end_type, o.end_reason, o.rule_set_id, o.rule_set_version, o.final_level,
                                     o.sanction_name, o.score_percent, o.score_points, o.absence_count, o.late_count,
                                     o.late_minutes_total, o.trigger_counters, o.evaluated_through, o.finalised_date,
                                     o.finalised_run_id, o.recompute_count, o.last_recomputed_by,
                                     o.last_recomputed_date, o.last_recompute_reason
                              INTERSECT
                              SELECT n.EnrolmentId, n.EmployeeId, n.Eid, n.TraineeName, n.Position, n.DepartmentId,
                                     n.DepartmentName, n.TeamId, n.TeamName, n.WindowStart, n.WindowEnd, n.PeriodEnd,
                                     n.EndType, n.EndReason, n.RuleSetId, n.RuleSetVersion, n.FinalLevel,
                                     n.SanctionName, n.ScorePercent, n.ScorePoints, n.AbsenceCount, n.LateCount,
                                     n.LateMinutesTotal, n.TriggerCounters, n.EvaluatedThrough, n.FinalisedAt,
                                     n.FinalisedRunId, n.RecomputeCount, n.LastRecomputedBy,
                                     n.LastRecomputedAt, n.LastRecomputeReason))
UNION ALL
SELECT N'Histories', o.id FROM #OldHistories o
WHERE NOT EXISTS (SELECT 1 FROM evr.Histories n WHERE n.HistoryId = o.id
                  AND EXISTS (SELECT o.entity_type, o.entity_id, o.action, o.detail, o.actor_user_id, o.actor_date
                              INTERSECT
                              SELECT n.EntityType, n.EntityId, n.Action, n.Detail, n.PerformedBy, n.PerformedAt));

SELECT Status, COUNT(*) AS Reports FROM evr.Reports GROUP BY Status ORDER BY Status;

-- Rows NOT migrated (CWD policy, ruling R2), one line each
SELECT TableName, OldId, Reason AS NotMigratedBecause FROM #Excluded ORDER BY TableName, OldId;

-- Warnings (loaded, but worth a look)
SELECT N'Old evr_reports has no policy column (database before old script 018): every EVR taken as Training' AS Warning, N'' AS Detail
FROM #OldShape WHERE HasPolicy = 0
UNION ALL
SELECT N'Rule set v1 seeded by the schema file was replaced by the old portal''s rule sets', N'step 0 setting = 1'
FROM #Settings WHERE SeedPresent = 1
UNION ALL
-- Excluded CWD codes above the highest migrated code of the same series and year: CoreTrack numbers
-- from the highest code in evr.Reports, so it would issue these numbers again (open question for Ralph)
SELECT N'A CWD EVR number above the highest migrated number - CoreTrack would issue it again',
       CONCAT(c.Series, N'-', c.Yr, N': highest CWD ', c.MaxSeq, N', highest migrated ', ISNULL(k.MaxSeq, 0))
FROM (SELECT PARSENAME(REPLACE(reference_code, N'-', N'.'), 3) AS Series, PARSENAME(REPLACE(reference_code, N'-', N'.'), 2) AS Yr,
             MAX(TRY_CAST(PARSENAME(REPLACE(reference_code, N'-', N'.'), 1) AS INT)) AS MaxSeq
      FROM #CwdReports GROUP BY PARSENAME(REPLACE(reference_code, N'-', N'.'), 3), PARSENAME(REPLACE(reference_code, N'-', N'.'), 2)) c
LEFT JOIN (SELECT PARSENAME(REPLACE(ReferenceCode, '-', '.'), 3) AS Series, PARSENAME(REPLACE(ReferenceCode, '-', '.'), 2) AS Yr,
                  MAX(TRY_CAST(PARSENAME(REPLACE(ReferenceCode, '-', '.'), 1) AS INT)) AS MaxSeq
           FROM evr.Reports GROUP BY PARSENAME(REPLACE(ReferenceCode, '-', '.'), 3), PARSENAME(REPLACE(ReferenceCode, '-', '.'), 2)) k
       ON k.Series = c.Series AND k.Yr = c.Yr
WHERE c.MaxSeq > ISNULL(k.MaxSeq, 0)
UNION ALL
SELECT N'Detection run copied as Running (CoreTrack marks it Failed at the next run: stale after 2 hours)', CONCAT(N'run ', DetectionRunId)
FROM evr.DetectionRuns WHERE Status = N'Running'
UNION ALL
SELECT N'Draft Ready EVR holding an EVR- number (reverted in the old portal; keeps its number)', CONCAT(COUNT(*), N' EVR(s)')
FROM evr.Reports WHERE Status = N'Draft Ready' AND ReferenceCode LIKE 'EVR-%' HAVING COUNT(*) > 0
UNION ALL
SELECT N'Reference code CoreTrack cannot number from (not SERIES-YYYY-NNNN)', CONCAT(N'EVR ', ReportId, N': ', ReferenceCode)
FROM evr.Reports
WHERE ReferenceCode NOT LIKE 'EVR-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9]%' AND ReferenceCode NOT LIKE 'DRAFT-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9]%'
UNION ALL
SELECT N'Signature taken under a signing request of another EVR', CONCAT(N'signature ', s.ReportSignatureId, N': EVR ', s.ReportId, N', request of EVR ', q.ReportId)
FROM evr.ReportSignatures s JOIN evr.SigningRequests q ON q.SigningRequestId = s.SigningRequestId
WHERE q.ReportId <> s.ReportId
UNION ALL
SELECT N'History row of a type CoreTrack does not show (not Enrolment / Evr / RuleSet)', CONCAT(EntityType, N': ', COUNT(*), N' row(s)')
FROM evr.Histories WHERE EntityType NOT IN (N'Enrolment', N'Evr', N'RuleSet') GROUP BY EntityType
UNION ALL
SELECT N'"Who" column holds 0 (the old system actor: seed or scheduled run) - copied as 0', CONCAT(Cnt, N' row(s) in ', Tbl)
FROM (SELECT N'RuleSets.CreatedBy' AS Tbl, COUNT(*) AS Cnt FROM evr.RuleSets WHERE CreatedBy = 0
      UNION ALL SELECT N'Enrolments.CreatedBy', COUNT(*) FROM evr.Enrolments WHERE CreatedBy = 0
      UNION ALL SELECT N'Reports.CreatedBy',    COUNT(*) FROM evr.Reports    WHERE CreatedBy = 0
      UNION ALL SELECT N'Histories.PerformedBy', COUNT(*) FROM evr.Histories WHERE PerformedBy = 0) x
WHERE Cnt > 0
UNION ALL
SELECT N'Created date was missing - migration time used', CONCAT(Cnt, N' row(s) in ', Tbl)
FROM (SELECT N'evr_rule_sets' AS Tbl, COUNT(*) AS Cnt FROM #OldRuleSets WHERE created_date IS NULL
      UNION ALL SELECT N'evr_trainee_enrolments', COUNT(*) FROM #OldEnrolments WHERE created_date IS NULL
      UNION ALL SELECT N'evr_trainee_remarks',    COUNT(*) FROM #OldRemarks    WHERE created_date IS NULL
      UNION ALL SELECT N'evr_level_events',       COUNT(*) FROM #OldEvents     WHERE created_date IS NULL
      UNION ALL SELECT N'evr_reports',            COUNT(*) FROM #OldReports    WHERE created_date IS NULL
      UNION ALL SELECT N'evr_report_notes',       COUNT(*) FROM #OldNotes      WHERE created_date IS NULL) x
WHERE Cnt > 0;
GO

SET NOEXEC OFF;   -- always last
GO


/* =============================================================================
   RESET  (commented out) - empties the evr tables to run again. Before go-live only.
   Also removes the rule set v1 seed of the schema file, if it is still there; the migration
   loads the old portal's rule set v1 in its place (re-run section 9 of
   Sql/EVR_Attendance_Schema.sql only if you are NOT migrating).
   ============================================================================= */
/*
SET XACT_ABORT ON;
BEGIN TRAN;
    UPDATE evr.LevelEvents SET ConsumedByReportId = NULL;   -- LevelEvents <-> Reports circle
    DELETE FROM evr.ReportSignatures;
    DELETE FROM evr.ReportNotes;
    DELETE FROM evr.SigningRequests;
    DELETE FROM evr.Reports;
    DELETE FROM evr.LevelEvents;
    DELETE FROM evr.Occurrences;
    DELETE FROM evr.CertificationSummaries;
    DELETE FROM evr.TraineeRemarks;
    DELETE FROM evr.TraineeStatuses;
    DELETE FROM evr.Enrolments;
    DELETE FROM evr.DetectionRuns;
    DELETE FROM evr.Histories;
    DELETE FROM evr.DepartmentRuleSetMap;
    DELETE FROM evr.RuleLevels;
    DELETE FROM evr.RuleSets;
COMMIT;
GO
*/
