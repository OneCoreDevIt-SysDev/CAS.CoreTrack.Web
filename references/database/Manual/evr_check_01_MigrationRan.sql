/* =============================================================================
   CORETRACK - CHECK: HAS Migration/10_EVR_Migration.sql RUN ON THIS DATABASE?
   -----------------------------------------------------------------------------
   Database : [cas.coretrack]  (run on the dev server .4 - or any copy)
   READ ONLY: no table is written; only #temp tables are used.
   Run      : SSMS, or sqlcmd -I (QUOTED_IDENTIFIER ON).

   Part A  works on its own: row counts, links that the foreign keys cannot
           see (level event <-> EVR, history rows), signatures per status, and
           the identity of evr.Reports past every id the history still uses.
   Part B  runs only if the [old] synonyms from 00_Migration_Setup.sql exist
           (linked server to [cas.ops_portal]): compares old vs new row by id,
           after leaving out the same CWD rows 10 leaves out (ruling R2).
   Part C  numbering (BR-EVR-004): the EVR- / DRAFT- codes per year, the next
           number CoreTrack will give, Draft Ready EVRs that hold an EVR- number
           (only after a revert), and - with Part B - any old number (a CWD EVR's)
           above the highest number present, which CoreTrack would issue again.

   "new-only" rows in Part B are normal once EVRs are raised in CoreTrack.
   Read the last result set (VERDICT) first.
   ============================================================================= */

USE [cas.coretrack];
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

DROP TABLE IF EXISTS #Check, #Codes;
CREATE TABLE #Check
(
    Part     CHAR(1)        NOT NULL,
    Seq      INT            NOT NULL,
    CheckFor NVARCHAR(200)  NOT NULL,
    Expected NVARCHAR(100)  NULL,
    Actual   NVARCHAR(200)  NULL,
    Outcome  NVARCHAR(10)   NOT NULL      -- OK / FAIL / INFO / SKIP
);
-- Every reference code split into series / year / sequence (Part C; Part B adds the old ones)
CREATE TABLE #Codes (Source NVARCHAR(10) NOT NULL, ReportId INT NOT NULL, ReferenceCode VARCHAR(20) NOT NULL,
                     Series NVARCHAR(10) NULL, Yr INT NULL, Seq INT NULL, IsCwd BIT NOT NULL DEFAULT (0));
GO

/* =============================================================================
   PART A - the evr tables on their own
   ============================================================================= */
IF SCHEMA_ID(N'evr') IS NULL OR OBJECT_ID(N'evr.Reports', N'U') IS NULL OR OBJECT_ID(N'evr.Histories', N'U') IS NULL
BEGIN
    INSERT INTO #Check VALUES ('A', 1, N'evr schema and its tables exist', N'yes', N'no', N'FAIL');
END
ELSE
BEGIN
    DECLARE @RuleSets INT  = (SELECT COUNT(*) FROM evr.RuleSets);
    DECLARE @Enrol INT     = (SELECT COUNT(*) FROM evr.Enrolments);
    DECLARE @Reports INT   = (SELECT COUNT(*) FROM evr.Reports);
    DECLARE @Events INT    = (SELECT COUNT(*) FROM evr.LevelEvents);
    DECLARE @Sigs INT      = (SELECT COUNT(*) FROM evr.ReportSignatures);
    DECLARE @Hist INT      = (SELECT COUNT(*) FROM evr.Histories);
    DECLARE @MapRows INT   = (SELECT COUNT(*) FROM evr.DepartmentRuleSetMap);

    -- links the foreign keys cannot see
    DECLARE @EventToOther INT = (SELECT COUNT(*) FROM evr.LevelEvents v JOIN evr.Reports r ON r.ReportId = v.ConsumedByReportId
                                 WHERE r.LevelEventId IS NULL OR r.LevelEventId <> v.LevelEventId);
    DECLARE @ConsumedNoEvr INT = (SELECT COUNT(*) FROM evr.LevelEvents WHERE Status = N'Consumed' AND ConsumedByReportId IS NULL);
    DECLARE @HistNoEvr INT  = (SELECT COUNT(*) FROM evr.Histories h WHERE h.EntityType = N'Evr'
                               AND NOT EXISTS (SELECT 1 FROM evr.Reports r WHERE r.ReportId = h.EntityId));
    DECLARE @HistNoEnr INT  = (SELECT COUNT(*) FROM evr.Histories h WHERE h.EntityType = N'Enrolment'
                               AND NOT EXISTS (SELECT 1 FROM evr.Enrolments e WHERE e.EnrolmentId = h.EntityId));
    DECLARE @HistCwd INT    = (SELECT COUNT(*) FROM evr.Histories WHERE Action LIKE N'Cwd%' OR (EntityType = N'Evr' AND Detail LIKE N'%"policy":"CWD"%'));
    DECLARE @CwdTrigger INT = (SELECT COUNT(*) FROM evr.Reports WHERE TriggerCounters LIKE N'%Cwd%');
    DECLARE @CommittedNoApprover INT = (SELECT COUNT(*) FROM evr.Reports r WHERE r.Status IN (N'Approved', N'Issued', N'Signed')
                                        AND NOT EXISTS (SELECT 1 FROM evr.ReportSignatures s WHERE s.ReportId = r.ReportId AND s.Role = N'Approver'));
    DECLARE @SignedNoTrainee INT = (SELECT COUNT(*) FROM evr.Reports r WHERE r.Status = N'Signed'
                                    AND NOT EXISTS (SELECT 1 FROM evr.ReportSignatures s WHERE s.ReportId = r.ReportId AND s.Role = N'Trainee'));
    DECLARE @ActiveNotIssued INT = (SELECT COUNT(*) FROM evr.SigningRequests q JOIN evr.Reports r ON r.ReportId = q.ReportId
                                    WHERE q.Status = N'Active' AND r.Status <> N'Issued');
    DECLARE @MaxEvrRef INT = (SELECT MAX(x.Id) FROM (SELECT MAX(ReportId) AS Id FROM evr.Reports
                                                     UNION ALL SELECT MAX(EntityId) FROM evr.Histories WHERE EntityType = N'Evr') x);
    DECLARE @IdentRep BIGINT = CAST(IDENT_CURRENT(N'evr.Reports') AS BIGINT);

    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome) VALUES
      ('A', 1,  N'evr.RuleSets rows (the old rule sets, v1 first)',       N'> 0', CAST(@RuleSets AS NVARCHAR(20)), CASE WHEN @RuleSets > 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 2,  N'evr.Enrolments rows',                                   N'> 0', CAST(@Enrol AS NVARCHAR(20)),    CASE WHEN @Enrol > 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 3,  N'evr.Reports rows',                                      N'> 0', CAST(@Reports AS NVARCHAR(20)),  CASE WHEN @Reports > 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 4,  N'evr.LevelEvents rows',                                  N'> 0 when EVRs exist', CAST(@Events AS NVARCHAR(20)),
                                                                          CASE WHEN @Reports = 0 OR @Events > 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 5,  N'evr.ReportSignatures rows',                             N'> 0 when EVRs exist', CAST(@Sigs AS NVARCHAR(20)),
                                                                          CASE WHEN @Reports = 0 OR @Sigs > 0 THEN N'OK' ELSE N'INFO' END),
      ('A', 6,  N'evr.Histories rows',                                    N'> 0', CAST(@Hist AS NVARCHAR(20)),     CASE WHEN @Hist > 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 7,  N'evr.DepartmentRuleSetMap rows (10 leaves it empty = global rule set)', N'0 right after 10', CAST(@MapRows AS NVARCHAR(20)), N'INFO'),
      ('A', 8,  N'Level event consumed by an EVR that is linked to another level event', N'0', CAST(@EventToOther AS NVARCHAR(20)),
                                                                          CASE WHEN @EventToOther = 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 9,  N'Consumed level events with no ConsumedByReportId',      N'0', CAST(@ConsumedNoEvr AS NVARCHAR(20)), CASE WHEN @ConsumedNoEvr = 0 THEN N'OK' ELSE N'INFO' END),
      ('A', 10, N'Evr history rows whose EVR does not exist (old drafts the old portal deleted - expected)', N'any', CAST(@HistNoEvr AS NVARCHAR(20)), N'INFO'),
      ('A', 11, N'Enrolment history rows whose enrolment does not exist', N'0', CAST(@HistNoEnr AS NVARCHAR(20)), CASE WHEN @HistNoEnr = 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 12, N'CWD history rows (10 leaves them out, ruling R2)',      N'0', CAST(@HistCwd AS NVARCHAR(20)),    CASE WHEN @HistCwd = 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 13, N'EVRs with a CWD trigger (10 leaves CWD EVRs out)',      N'0', CAST(@CwdTrigger AS NVARCHAR(20)), CASE WHEN @CwdTrigger = 0 THEN N'OK' ELSE N'FAIL' END),
      ('A', 14, N'Approved / Issued / Signed EVRs with no Approver signature', N'0', CAST(@CommittedNoApprover AS NVARCHAR(20)), CASE WHEN @CommittedNoApprover = 0 THEN N'OK' ELSE N'INFO' END),
      ('A', 15, N'Signed EVRs with no Trainee signature',                 N'0', CAST(@SignedNoTrainee AS NVARCHAR(20)), CASE WHEN @SignedNoTrainee = 0 THEN N'OK' ELSE N'INFO' END),
      ('A', 16, N'Active signing request on an EVR that is not Issued',   N'0', CAST(@ActiveNotIssued AS NVARCHAR(20)), CASE WHEN @ActiveNotIssued = 0 THEN N'OK' ELSE N'INFO' END),
      ('A', 17, N'evr.Reports identity past every EVR id in use (EVRs and Evr history; 10 step 5b)',
                CONCAT(N'>= ', ISNULL(@MaxEvrRef, 0)), CAST(@IdentRep AS NVARCHAR(20)),
                CASE WHEN @IdentRep >= ISNULL(@MaxEvrRef, 0) THEN N'OK' ELSE N'FAIL' END),
      ('A', 18, N'ReportId range (10 keeps the old ids)', N'old ids',
                CONCAT((SELECT MIN(ReportId) FROM evr.Reports), N' .. ', (SELECT MAX(ReportId) FROM evr.Reports)), N'INFO'),
      ('A', 19, N'Reports.CreatedAt range', N'old dates',
                CONCAT(CONVERT(NVARCHAR(10), (SELECT MIN(CreatedAt) FROM evr.Reports), 23), N' .. ',
                       CONVERT(NVARCHAR(10), (SELECT MAX(CreatedAt) FROM evr.Reports), 23)), N'INFO');
END
GO

/* =============================================================================
   PART B - old vs new, id by id (needs the [old] synonyms / linked server)
   Same CWD rule as 10 step 3: reports with policy 'CWD', their requests,
   signatures and notes, and the CWD-only history rows are not expected.
   ============================================================================= */
IF OBJECT_ID(N'old.evr_reports', N'SN') IS NULL
BEGIN
    INSERT INTO #Check VALUES ('B', 0, N'old.* synonyms (00_Migration_Setup.sql) - old vs new comparison', N'present', N'missing', N'SKIP');
END
ELSE IF OBJECT_ID(N'evr.Reports', N'U') IS NOT NULL
BEGIN
    BEGIN TRY
        DROP TABLE IF EXISTS #OldId, #OldRep, #OldCwd;
        CREATE TABLE #OldId (T NVARCHAR(40) NOT NULL, Id INT NOT NULL);
        CREATE TABLE #OldCwd (Id INT NOT NULL PRIMARY KEY);

        -- CWD EVRs (only once old script 018 has added the policy column)
        DECLARE @HasPolicy BIT = 0;
        BEGIN TRY
            EXEC (N'DECLARE @x INT; SELECT TOP (0) @x = 1 FROM old.evr_reports WHERE policy IS NULL;');
            SET @HasPolicy = 1;
        END TRY
        BEGIN CATCH
            IF ERROR_NUMBER() <> 207 THROW;
        END CATCH;
        IF @HasPolicy = 1
            EXEC (N'INSERT INTO #OldCwd (Id) SELECT id FROM old.evr_reports WHERE policy = N''CWD'';');

        -- one remote read per table
        SELECT id, reference_code INTO #OldRep FROM old.evr_reports;
        INSERT INTO #OldId SELECT N'RuleSets', id FROM old.evr_rule_sets;
        INSERT INTO #OldId SELECT N'RuleLevels', id FROM old.evr_rule_levels;
        INSERT INTO #OldId SELECT N'DetectionRuns', id FROM old.evr_detection_runs;
        INSERT INTO #OldId SELECT N'Enrolments', id FROM old.evr_trainee_enrolments;
        INSERT INTO #OldId SELECT N'TraineeStatuses', enrolment_id FROM old.evr_trainee_statuses;
        INSERT INTO #OldId SELECT N'TraineeRemarks', id FROM old.evr_trainee_remarks;
        INSERT INTO #OldId SELECT N'Occurrences', id FROM old.evr_occurrences;
        INSERT INTO #OldId SELECT N'LevelEvents', id FROM old.evr_level_events;
        INSERT INTO #OldId SELECT N'Reports', id FROM #OldRep o WHERE NOT EXISTS (SELECT 1 FROM #OldCwd c WHERE c.Id = o.id);
        INSERT INTO #OldId SELECT N'SigningRequests', id FROM old.evr_signing_requests o
                           WHERE NOT EXISTS (SELECT 1 FROM #OldCwd c WHERE c.Id = o.report_id);
        INSERT INTO #OldId SELECT N'ReportSignatures', id FROM old.evr_report_signatures o
                           WHERE NOT EXISTS (SELECT 1 FROM #OldCwd c WHERE c.Id = o.report_id);
        INSERT INTO #OldId SELECT N'ReportNotes', id FROM old.evr_report_notes o
                           WHERE NOT EXISTS (SELECT 1 FROM #OldCwd c WHERE c.Id = o.report_id);
        INSERT INTO #OldId SELECT N'CertificationSummaries', id FROM old.evr_certification_summaries;
        INSERT INTO #OldId SELECT N'Histories', id FROM old.evr_histories o
                           WHERE NOT (o.entity_type = N'Evr' AND EXISTS (SELECT 1 FROM #OldCwd c WHERE c.Id = o.entity_id))
                             AND o.action NOT LIKE N'Cwd%'
                             AND NOT (o.entity_type = N'Evr' AND ISNULL(o.detail, N'') LIKE N'%"policy":"CWD"%');

        DROP TABLE IF EXISTS #NewId;
        SELECT T, Id INTO #NewId FROM (
                      SELECT N'RuleSets' AS T, RuleSetId AS Id FROM evr.RuleSets
            UNION ALL SELECT N'RuleLevels', RuleLevelId FROM evr.RuleLevels
            UNION ALL SELECT N'DetectionRuns', DetectionRunId FROM evr.DetectionRuns
            UNION ALL SELECT N'Enrolments', EnrolmentId FROM evr.Enrolments
            UNION ALL SELECT N'TraineeStatuses', EnrolmentId FROM evr.TraineeStatuses
            UNION ALL SELECT N'TraineeRemarks', TraineeRemarkId FROM evr.TraineeRemarks
            UNION ALL SELECT N'Occurrences', OccurrenceId FROM evr.Occurrences
            UNION ALL SELECT N'LevelEvents', LevelEventId FROM evr.LevelEvents
            UNION ALL SELECT N'Reports', ReportId FROM evr.Reports
            UNION ALL SELECT N'SigningRequests', SigningRequestId FROM evr.SigningRequests
            UNION ALL SELECT N'ReportSignatures', ReportSignatureId FROM evr.ReportSignatures
            UNION ALL SELECT N'ReportNotes', ReportNoteId FROM evr.ReportNotes
            UNION ALL SELECT N'CertificationSummaries', CertificationSummaryId FROM evr.CertificationSummaries
            UNION ALL SELECT N'Histories', HistoryId FROM evr.Histories) x;

        INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome)
        SELECT 'B', t.Seq, t.T + N' (old kept rows present by id)',
               CONCAT(ISNULL(o.Cnt, 0), N' old (kept) - all present'),
               CONCAT(ISNULL(o.Cnt, 0) - ISNULL(m.Cnt, 0), N' present, ', ISNULL(m.Cnt, 0), N' missing, ', ISNULL(e.Cnt, 0), N' new-only'),
               CASE WHEN ISNULL(o.Cnt, 0) = 0 THEN N'INFO' WHEN ISNULL(m.Cnt, 0) = 0 THEN N'OK' ELSE N'FAIL' END
        FROM (VALUES (1, N'RuleSets'), (2, N'RuleLevels'), (3, N'DetectionRuns'), (4, N'Enrolments'), (5, N'TraineeStatuses'),
                     (6, N'TraineeRemarks'), (7, N'Occurrences'), (8, N'LevelEvents'), (9, N'Reports'), (10, N'SigningRequests'),
                     (11, N'ReportSignatures'), (12, N'ReportNotes'), (13, N'CertificationSummaries'), (14, N'Histories')) t (Seq, T)
        OUTER APPLY (SELECT COUNT(*) AS Cnt FROM #OldId x WHERE x.T = t.T) o
        OUTER APPLY (SELECT COUNT(*) AS Cnt FROM #OldId x WHERE x.T = t.T
                     AND NOT EXISTS (SELECT 1 FROM #NewId n WHERE n.T = x.T AND n.Id = x.Id)) m
        OUTER APPLY (SELECT COUNT(*) AS Cnt FROM #NewId n WHERE n.T = t.T
                     AND NOT EXISTS (SELECT 1 FROM #OldId x WHERE x.T = n.T AND x.Id = n.Id)) e;

        INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome)
        SELECT 'B', 15, N'CWD EVRs in the old database (left out, ruling R2)', N'not in evr.Reports',
               CONCAT((SELECT COUNT(*) FROM #OldCwd), N' CWD, ',
                      (SELECT COUNT(*) FROM #OldCwd c JOIN evr.Reports r ON r.ReportId = c.Id
                       JOIN #OldRep o ON o.id = c.Id AND o.reference_code = r.ReferenceCode), N' found in evr.Reports'),
               CASE WHEN EXISTS (SELECT 1 FROM #OldCwd c JOIN evr.Reports r ON r.ReportId = c.Id
                                 JOIN #OldRep o ON o.id = c.Id AND o.reference_code = r.ReferenceCode)
                    THEN N'FAIL' ELSE N'OK' END;

        -- old codes (CWD ones included) for Part C
        INSERT INTO #Codes (Source, ReportId, ReferenceCode, IsCwd)
        SELECT N'old', o.id, o.reference_code, CASE WHEN EXISTS (SELECT 1 FROM #OldCwd c WHERE c.Id = o.id) THEN 1 ELSE 0 END
        FROM #OldRep o;
    END TRY
    BEGIN CATCH
        INSERT INTO #Check VALUES ('B', 0, N'Reading the old database through old.* failed: ' + LEFT(ERROR_MESSAGE(), 150), N'readable', N'error', N'SKIP');
    END CATCH
END
GO

/* =============================================================================
   PART C - numbering (BR-EVR-004)
   CoreTrack gives the next EVR- number of a year as the highest EVR-YYYY-NNNN
   sequence in evr.Reports + 1 (DRAFT- likewise), so the migrated numbers must be
   readable and nothing above them may be lost.
   ============================================================================= */
IF OBJECT_ID(N'evr.Reports', N'U') IS NOT NULL
BEGIN
    INSERT INTO #Codes (Source, ReportId, ReferenceCode)
    SELECT N'new', ReportId, ReferenceCode FROM evr.Reports;

    UPDATE #Codes
    SET Series = CASE WHEN ReferenceCode LIKE 'EVR-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9]%'   THEN N'EVR'
                      WHEN ReferenceCode LIKE 'DRAFT-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9]%' THEN N'DRAFT' END,
        Yr     = TRY_CAST(SUBSTRING(ReferenceCode, CHARINDEX('-', ReferenceCode) + 1, 4) AS INT),
        Seq    = TRY_CAST(SUBSTRING(ReferenceCode, CHARINDEX('-', ReferenceCode) + 6, 20) AS INT);
    UPDATE #Codes SET Yr = NULL, Seq = NULL WHERE Series IS NULL;

    DECLARE @Unreadable INT = (SELECT COUNT(*) FROM #Codes WHERE Source = N'new' AND (Series IS NULL OR Seq IS NULL));
    DECLARE @CommittedDraft INT = (SELECT COUNT(*) FROM evr.Reports
                                   WHERE Status IN (N'Approved', N'Issued', N'Signed') AND ReferenceCode NOT LIKE 'EVR-%');
    DECLARE @RevertedKeepNo INT = (SELECT COUNT(*) FROM evr.Reports WHERE Status = N'Draft Ready' AND ReferenceCode LIKE 'EVR-%');
    DECLARE @RevertedNoHistory INT = (SELECT COUNT(*) FROM evr.Reports r
                                      WHERE r.Status = N'Draft Ready' AND r.ReferenceCode LIKE 'EVR-%'
                                        AND NOT EXISTS (SELECT 1 FROM evr.Histories h WHERE h.EntityType = N'Evr'
                                                        AND h.EntityId = r.ReportId AND h.Action = N'Reverted'));
    DECLARE @OldAbove INT = (SELECT COUNT(*) FROM (
                                 SELECT o.Series, o.Yr, MAX(o.Seq) AS OldMax
                                 FROM #Codes o WHERE o.Source = N'old' AND o.Series = N'EVR' GROUP BY o.Series, o.Yr) x
                             WHERE x.OldMax > ISNULL((SELECT MAX(n.Seq) FROM #Codes n
                                                      WHERE n.Source = N'new' AND n.Series = x.Series AND n.Yr = x.Yr), 0));
    DECLARE @HaveOld BIT = CASE WHEN EXISTS (SELECT 1 FROM #Codes WHERE Source = N'old') THEN 1 ELSE 0 END;

    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome) VALUES
      ('C', 1, N'Reference codes CoreTrack cannot number from (not EVR- / DRAFT-YYYY-NNNN)', N'0', CAST(@Unreadable AS NVARCHAR(20)),
               CASE WHEN @Unreadable = 0 THEN N'OK' ELSE N'FAIL' END),
      ('C', 2, N'Approved / Issued / Signed EVRs without an EVR- number (assigned at the first approval)', N'0', CAST(@CommittedDraft AS NVARCHAR(20)),
               CASE WHEN @CommittedDraft = 0 THEN N'OK' ELSE N'FAIL' END),
      ('C', 3, N'Draft Ready EVRs holding an EVR- number (only after a revert; they keep it)', N'any', CAST(@RevertedKeepNo AS NVARCHAR(20)), N'INFO'),
      ('C', 4, N'... of which have no Reverted history row', N'0', CAST(@RevertedNoHistory AS NVARCHAR(20)),
               CASE WHEN @RevertedNoHistory = 0 THEN N'OK' ELSE N'INFO' END),
      ('C', 5, N'Old EVR- numbers (CWD ones included) above the highest number in evr.Reports - CoreTrack would issue them again',
               N'0 years', CASE WHEN @HaveOld = 1 THEN CONCAT(@OldAbove, N' year(s)') ELSE N'needs Part B' END,
               CASE WHEN @HaveOld = 0 THEN N'SKIP' WHEN @OldAbove = 0 THEN N'OK' ELSE N'FAIL' END);
END
GO

/* =============================================================================
   RESULTS
   ============================================================================= */
SELECT Part, Seq, CheckFor, Expected, Actual, Outcome
FROM #Check
ORDER BY Part, Seq;

-- Numbering per series and year: the next number CoreTrack gives, and gaps (expected: CWD EVRs left out,
-- drafts the old portal deleted). OldMaxInclCwd needs Part B.
SELECT n.Series, n.Yr AS [Year], COUNT(*) AS Codes, MIN(n.Seq) AS LowestSeq, MAX(n.Seq) AS HighestSeq,
       MAX(n.Seq) + 1 AS NextNumber, MAX(n.Seq) - COUNT(DISTINCT n.Seq) AS GapsBelowHighest,
       (SELECT MAX(o.Seq) FROM #Codes o WHERE o.Source = N'old' AND o.Series = n.Series AND o.Yr = n.Yr) AS OldMaxInclCwd,
       (SELECT MAX(o.Seq) FROM #Codes o WHERE o.Source = N'old' AND o.IsCwd = 1 AND o.Series = n.Series AND o.Yr = n.Yr) AS OldMaxCwdOnly
FROM #Codes n
WHERE n.Source = N'new' AND n.Series IS NOT NULL
GROUP BY n.Series, n.Yr
ORDER BY n.Series DESC, n.Yr;

-- Draft Ready EVRs that hold an EVR- number, and unreadable codes (one line each)
SELECT r.ReportId, r.ReferenceCode, r.Status, r.UpdatedAt,
       CASE WHEN r.ReferenceCode LIKE 'EVR-%' AND r.Status = N'Draft Ready' THEN N'reverted - keeps its number'
            ELSE N'code CoreTrack cannot number from' END AS Note
FROM evr.Reports r
WHERE (r.Status = N'Draft Ready' AND r.ReferenceCode LIKE 'EVR-%')
   OR EXISTS (SELECT 1 FROM #Codes c WHERE c.Source = N'new' AND c.ReportId = r.ReportId AND c.Series IS NULL)
ORDER BY r.ReportId;

-- VERDICT
DECLARE @AFail INT = (SELECT COUNT(*) FROM #Check WHERE Part = 'A' AND Outcome = N'FAIL');
DECLARE @CFail INT = (SELECT COUNT(*) FROM #Check WHERE Part = 'C' AND Outcome = N'FAIL');
DECLARE @BRan  BIT = CASE WHEN EXISTS (SELECT 1 FROM #Check WHERE Part = 'B' AND Outcome <> N'SKIP') THEN 1 ELSE 0 END;
DECLARE @BFail INT = (SELECT COUNT(*) FROM #Check WHERE Part = 'B' AND Outcome = N'FAIL');
DECLARE @NoRows BIT = CASE WHEN EXISTS (SELECT 1 FROM #Check WHERE Part = 'A' AND Seq IN (1, 3) AND Outcome = N'FAIL') THEN 1 ELSE 0 END;

SELECT CASE
           WHEN @NoRows = 1
               THEN N'NOT RUN - the evr tables are missing or empty. Run 00_Migration_Setup.sql, then 10_EVR_Migration.sql.'
           WHEN @BRan = 1 AND @BFail = 0 AND @AFail = 0 AND @CFail = 0
               THEN N'RAN - every kept old row is in the evr tables, the CWD rows are absent, and the links and numbers are sound.'
           WHEN @BRan = 1 AND @BFail > 0
               THEN N'INCOMPLETE - rows are missing (see Part B FAIL rows). 10 may have stopped part-way or the old data changed since.'
           WHEN @AFail = 0 AND @CFail = 0
               THEN N'VERY LIKELY RAN - the evr tables hold the migrated shape. Old-vs-new comparison skipped: '
                    + ISNULL((SELECT TOP (1) CASE WHEN Actual = N'missing' THEN N'no old.* synonyms.' ELSE CheckFor END
                              FROM #Check WHERE Part = 'B' AND Outcome = N'SKIP' ORDER BY Seq), N'Part B did not run.')
           ELSE N'RAN WITH PROBLEMS - see the FAIL rows in Part A / Part C.'
       END AS Verdict;
GO

DROP TABLE IF EXISTS #Check, #Codes, #OldId, #OldRep, #OldCwd, #NewId;
GO
