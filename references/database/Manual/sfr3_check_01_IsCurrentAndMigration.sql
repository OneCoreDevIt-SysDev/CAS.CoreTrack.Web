/* =============================================================================
   sfr3_check_01_IsCurrentAndMigration.sql   (READ ONLY - SELECT statements only)
   -----------------------------------------------------------------------------
   Plan 08 (SFR3 Analytics) pre-flight: have Manual/sfr3_align_2_IsCurrent.sql and
   Migration/04_SFR3_Migration.sql run on this database?
   Database : [cas.coretrack]  (dev server .4 - or any copy). Ralph runs it.
   Nothing is written; only #temp tables are used.

   SET options: the filtered unique indexes need QUOTED_IDENTIFIER and ANSI_NULLS
   ON in the session that reads/writes them. They are set below (SSMS default);
   if you run with sqlcmd, use  sqlcmd -I.

   Parts
     A  IsCurrent columns, filtered unique indexes (name, columns, unique, filter),
        old UQ constraints gone                          -> sfr3_align_2_IsCurrent
     B  Row counts per table and IsCurrent; groups of person + period + cadence
        with more than one current row (must be 0); rows with NULL EmployeeId
     C  Evidence that migration 04 ran (04 keeps no run log - it marks nothing -
        so the evidence is its fingerprints: rows with ImportBatchId NULL, old
        ids kept, empty ImportBatches, CreatedAt of all migrated rows = one
        migration moment). INFO rows when uploads were made in CoreTrack since.

   Read the last result set (VERDICT) first.
   ============================================================================= */
USE [cas.coretrack];
GO
SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

DROP TABLE IF EXISTS #Check;
CREATE TABLE #Check
(
    Part     CHAR(1)        NOT NULL,
    Seq      INT            NOT NULL,
    CheckFor NVARCHAR(200)  NOT NULL,
    Expected NVARCHAR(200)  NULL,
    Actual   NVARCHAR(400)  NULL,
    Outcome  NVARCHAR(10)   NOT NULL      -- OK / FAIL / INFO
);
GO

/* ============================ PART A - structure ============================ */
IF OBJECT_ID(N'sfr3.PerformanceMetrics', N'U') IS NULL OR OBJECT_ID(N'sfr3.ScorecardAggregates', N'U') IS NULL
BEGIN
    INSERT INTO #Check VALUES ('A', 1, N'sfr3.PerformanceMetrics and sfr3.ScorecardAggregates exist', N'yes', N'no', N'FAIL');
END
ELSE
BEGIN
    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome)
    SELECT 'A', 1, N'sfr3.ImportBatches exists', N'yes',
           CASE WHEN OBJECT_ID(N'sfr3.ImportBatches', N'U') IS NULL THEN N'no' ELSE N'yes' END,
           CASE WHEN OBJECT_ID(N'sfr3.ImportBatches', N'U') IS NULL THEN N'FAIL' ELSE N'OK' END;

    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome)
    SELECT 'A', v.Seq, v.CheckFor, N'BIT NOT NULL, default 1',
           ISNULL(CONCAT(UPPER(ty.name), CASE WHEN c.is_nullable = 0 THEN N' NOT NULL' ELSE N' NULL' END,
                         N', default ', dc.definition), N'column missing'),
           CASE WHEN ty.name = N'bit' AND c.is_nullable = 0 AND dc.definition = N'((1))' THEN N'OK' ELSE N'FAIL' END
    FROM (VALUES (2, N'sfr3.PerformanceMetrics.IsCurrent', N'sfr3.PerformanceMetrics'),
                 (3, N'sfr3.ScorecardAggregates.IsCurrent', N'sfr3.ScorecardAggregates')) v (Seq, CheckFor, Tbl)
    LEFT JOIN sys.columns c ON c.object_id = OBJECT_ID(v.Tbl) AND c.name = N'IsCurrent'
    LEFT JOIN sys.types ty ON ty.user_type_id = c.user_type_id
    LEFT JOIN sys.default_constraints dc ON dc.object_id = c.default_object_id;

    -- the two filtered unique indexes: name, key columns in order, unique, filter
    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome)
    SELECT 'A', v.Seq, CONCAT(N'Index ', v.IxName), v.Expected,
           ISNULL(x.Actual, N'index missing'),
           CASE WHEN x.Actual = v.Expected THEN N'OK' ELSE N'FAIL' END
    FROM (VALUES
        (4, N'UX_PerformanceMetrics_Current_SystemName_Period_Cadence', N'sfr3.PerformanceMetrics',
            N'unique; (SystemName, StartOfPeriod, Cadence); filter ([IsCurrent]=(1))'),
        (5, N'UX_ScorecardAggregates_Current_SystemName_Month_Cadence', N'sfr3.ScorecardAggregates',
            N'unique; (SystemName, Month, ScorecardCadence); filter ([IsCurrent]=(1))')) v (Seq, IxName, Tbl, Expected)
    LEFT JOIN (
        SELECT i.object_id, i.name,
               CONCAT(CASE WHEN i.is_unique = 1 THEN N'unique' ELSE N'NOT unique' END, N'; (',
                      STRING_AGG(CAST(c.name AS NVARCHAR(100)), N', ') WITHIN GROUP (ORDER BY ic.key_ordinal),
                      N'); filter ', ISNULL(i.filter_definition, N'NONE')) AS Actual
        FROM sys.indexes i
        JOIN sys.index_columns ic ON ic.object_id = i.object_id AND ic.index_id = i.index_id AND ic.is_included_column = 0
        JOIN sys.columns c ON c.object_id = ic.object_id AND c.column_id = ic.column_id
        WHERE i.has_filter = 1 OR i.is_unique = 1
        GROUP BY i.object_id, i.name, i.is_unique, i.filter_definition
    ) x ON x.object_id = OBJECT_ID(v.Tbl) AND x.name = v.IxName;

    -- the old one-row-per-period unique constraints must be gone
    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome)
    SELECT 'A', v.Seq, CONCAT(N'Old constraint ', v.Nm, N' gone'), N'absent',
           CASE WHEN o.object_id IS NULL THEN N'absent' ELSE N'STILL THERE - run sfr3_align_2_IsCurrent.sql' END,
           CASE WHEN o.object_id IS NULL THEN N'OK' ELSE N'FAIL' END
    FROM (VALUES (6, N'UQ_PerformanceMetrics_SystemName_Period_Cadence'),
                 (7, N'UQ_ScorecardAggregates_SystemName_Month_Cadence')) v (Seq, Nm)
    LEFT JOIN sys.objects o ON o.name = v.Nm AND o.schema_id = SCHEMA_ID(N'sfr3') AND o.type = N'UQ';
END
GO

/* ===================== PART B - counts and current-copy rules ===================== */
IF COL_LENGTH(N'sfr3.PerformanceMetrics', N'IsCurrent') IS NULL
   OR COL_LENGTH(N'sfr3.ScorecardAggregates', N'IsCurrent') IS NULL
BEGIN
    INSERT INTO #Check VALUES ('B', 0, N'IsCurrent columns present (needed for Part B)', N'present', N'missing - run sfr3_align_2_IsCurrent.sql', N'FAIL');
END
ELSE
BEGIN
    -- dynamic: IsCurrent may not exist when this batch is compiled on an older database
    EXEC (N'
    DECLARE @PmAll INT = (SELECT COUNT(*) FROM sfr3.PerformanceMetrics);
    DECLARE @PmCur INT = (SELECT COUNT(*) FROM sfr3.PerformanceMetrics WHERE IsCurrent = 1);
    DECLARE @PmOld INT = (SELECT COUNT(*) FROM sfr3.PerformanceMetrics WHERE IsCurrent = 0);
    DECLARE @SaAll INT = (SELECT COUNT(*) FROM sfr3.ScorecardAggregates);
    DECLARE @SaCur INT = (SELECT COUNT(*) FROM sfr3.ScorecardAggregates WHERE IsCurrent = 1);
    DECLARE @SaOld INT = (SELECT COUNT(*) FROM sfr3.ScorecardAggregates WHERE IsCurrent = 0);
    DECLARE @Ib    INT = CASE WHEN OBJECT_ID(N''sfr3.ImportBatches'', N''U'') IS NULL THEN NULL
                              ELSE (SELECT COUNT(*) FROM sfr3.ImportBatches) END;

    -- groups of person + period + cadence with more than one CURRENT row (same key as the unique index,
    -- compared case-insensitively like the import will; the index itself is case-insensitive under the default collation)
    DECLARE @PmDup INT = (SELECT COUNT(*) FROM (SELECT 1 AS x FROM sfr3.PerformanceMetrics WHERE IsCurrent = 1
                          GROUP BY UPPER(LTRIM(RTRIM(SystemName))), StartOfPeriod, UPPER(LTRIM(RTRIM(Cadence)))
                          HAVING COUNT(*) > 1) g);
    DECLARE @SaDup INT = (SELECT COUNT(*) FROM (SELECT 1 AS x FROM sfr3.ScorecardAggregates WHERE IsCurrent = 1
                          GROUP BY UPPER(LTRIM(RTRIM(SystemName))), [Month], UPPER(LTRIM(RTRIM(ScorecardCadence)))
                          HAVING COUNT(*) > 1) g);
    -- groups with NO current row (every group should have exactly one)
    DECLARE @PmNone INT = (SELECT COUNT(*) FROM (SELECT 1 AS x FROM sfr3.PerformanceMetrics
                          GROUP BY UPPER(SystemName), StartOfPeriod, UPPER(Cadence)
                          HAVING SUM(CASE WHEN IsCurrent = 1 THEN 1 ELSE 0 END) = 0) g);
    DECLARE @SaNone INT = (SELECT COUNT(*) FROM (SELECT 1 AS x FROM sfr3.ScorecardAggregates
                          GROUP BY UPPER(SystemName), [Month], UPPER(ScorecardCadence)
                          HAVING SUM(CASE WHEN IsCurrent = 1 THEN 1 ELSE 0 END) = 0) g);
    DECLARE @PmNull INT = (SELECT COUNT(*) FROM sfr3.PerformanceMetrics WHERE EmployeeId IS NULL);
    DECLARE @SaNull INT = (SELECT COUNT(*) FROM sfr3.ScorecardAggregates WHERE EmployeeId IS NULL);
    DECLARE @PmNullCur INT = (SELECT COUNT(*) FROM sfr3.PerformanceMetrics WHERE EmployeeId IS NULL AND IsCurrent = 1);
    DECLARE @SaNullCur INT = (SELECT COUNT(*) FROM sfr3.ScorecardAggregates WHERE EmployeeId IS NULL AND IsCurrent = 1);

    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome) VALUES
      (''B'', 1,  N''PerformanceMetrics rows (all / IsCurrent = 1 / IsCurrent = 0)'', N''> 0 after migration 04'',
                  CONCAT(@PmAll, N'' / '', @PmCur, N'' / '', @PmOld), CASE WHEN @PmAll > 0 THEN N''OK'' ELSE N''FAIL'' END),
      (''B'', 2,  N''ScorecardAggregates rows (all / IsCurrent = 1 / IsCurrent = 0)'', N''> 0 after migration 04'',
                  CONCAT(@SaAll, N'' / '', @SaCur, N'' / '', @SaOld), CASE WHEN @SaAll > 0 THEN N''OK'' ELSE N''FAIL'' END),
      (''B'', 3,  N''ImportBatches rows'', N''0 until the first CoreTrack upload'', CAST(@Ib AS NVARCHAR(20)), N''INFO''),
      (''B'', 4,  N''PerformanceMetrics: person+period+cadence groups with MORE THAN ONE current row'', N''0'',
                  CAST(@PmDup AS NVARCHAR(20)), CASE WHEN @PmDup = 0 THEN N''OK'' ELSE N''FAIL'' END),
      (''B'', 5,  N''ScorecardAggregates: person+month+cadence groups with MORE THAN ONE current row'', N''0'',
                  CAST(@SaDup AS NVARCHAR(20)), CASE WHEN @SaDup = 0 THEN N''OK'' ELSE N''FAIL'' END),
      (''B'', 6,  N''PerformanceMetrics: groups with NO current row'', N''0'',
                  CAST(@PmNone AS NVARCHAR(20)), CASE WHEN @PmNone = 0 THEN N''OK'' ELSE N''FAIL'' END),
      (''B'', 7,  N''ScorecardAggregates: groups with NO current row'', N''0'',
                  CAST(@SaNone AS NVARCHAR(20)), CASE WHEN @SaNone = 0 THEN N''OK'' ELSE N''FAIL'' END),
      (''B'', 8,  N''PerformanceMetrics rows with NULL EmployeeId (unmatched; all / current)'', N''known count (migration report)'',
                  CONCAT(@PmNull, N'' / '', @PmNullCur), N''INFO''),
      (''B'', 9,  N''ScorecardAggregates rows with NULL EmployeeId (unmatched; all / current)'', N''known count (migration report)'',
                  CONCAT(@SaNull, N'' / '', @SaNullCur), N''INFO'');');
END
GO

/* ================== PART C - did migration 04 run (fingerprints) ================== */
IF COL_LENGTH(N'sfr3.PerformanceMetrics', N'IsCurrent') IS NOT NULL
   AND COL_LENGTH(N'sfr3.ScorecardAggregates', N'IsCurrent') IS NOT NULL
BEGIN
    EXEC (N'
    DECLARE @PmNoBatch INT = (SELECT COUNT(*) FROM sfr3.PerformanceMetrics WHERE ImportBatchId IS NULL);
    DECLARE @SaNoBatch INT = (SELECT COUNT(*) FROM sfr3.ScorecardAggregates WHERE ImportBatchId IS NULL);
    DECLARE @PmAll INT = (SELECT COUNT(*) FROM sfr3.PerformanceMetrics);
    DECLARE @SaAll INT = (SELECT COUNT(*) FROM sfr3.ScorecardAggregates);
    -- 04 inserts every row with one CreatedAt = the migration moment (default GETDATE() at load)
    DECLARE @PmMigAt INT = (SELECT COUNT(*) FROM (SELECT CreatedAt FROM sfr3.PerformanceMetrics WHERE ImportBatchId IS NULL
                            GROUP BY CreatedAt) g);
    DECLARE @SaMigAt INT = (SELECT COUNT(*) FROM (SELECT CreatedAt FROM sfr3.ScorecardAggregates WHERE ImportBatchId IS NULL
                            GROUP BY CreatedAt) g);

    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome) VALUES
      (''C'', 1, N''PerformanceMetrics rows with ImportBatchId NULL (loaded by 04, no upload history)'', N''> 0'',
                 CONCAT(@PmNoBatch, N'' of '', @PmAll), CASE WHEN @PmNoBatch > 0 THEN N''OK'' ELSE N''FAIL'' END),
      (''C'', 2, N''ScorecardAggregates rows with ImportBatchId NULL (loaded by 04)'', N''> 0'',
                 CONCAT(@SaNoBatch, N'' of '', @SaAll), CASE WHEN @SaNoBatch > 0 THEN N''OK'' ELSE N''FAIL'' END),
      (''C'', 3, N''PerformanceMetrics: distinct CreatedAt among ImportBatchId NULL rows'', N''few (04 stamps one migration moment)'',
                 CAST(@PmMigAt AS NVARCHAR(20)), N''INFO''),
      (''C'', 4, N''ScorecardAggregates: distinct CreatedAt among ImportBatchId NULL rows'', N''few (04 stamps one migration moment)'',
                 CAST(@SaMigAt AS NVARCHAR(20)), N''INFO'');

    -- old ids kept (IDENTITY_INSERT): the lowest id is the old table''s, not 1..n from a fresh identity
    INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome)
    SELECT ''C'', 5, N''PerformanceMetrics id range (old ids kept)'', N''old ids'',
           CONCAT(MIN(MetricId), N'' .. '', MAX(MetricId), N'', rows '', COUNT(*)), N''INFO'' FROM sfr3.PerformanceMetrics
    UNION ALL
    SELECT ''C'', 6, N''ScorecardAggregates id range (old ids kept)'', N''old ids'',
           CONCAT(MIN(AggregateId), N'' .. '', MAX(AggregateId), N'', rows '', COUNT(*)), N''INFO'' FROM sfr3.ScorecardAggregates;');
END
GO

/* ============================ Old vs new (optional) ============================ */
-- Only when the [old] synonyms from 00_Migration_Setup.sql exist: 04 copies EVERY old row (exact copy),
-- so the counts must be equal unless rows were uploaded in CoreTrack since (then new > old).
IF OBJECT_ID(N'old.sfr3_performance_metrics', N'SN') IS NOT NULL AND OBJECT_ID(N'old.sfr3_scorecard_aggregate', N'SN') IS NOT NULL
BEGIN
    BEGIN TRY
        DECLARE @OldPm INT = (SELECT COUNT(*) FROM old.sfr3_performance_metrics);
        DECLARE @OldSa INT = (SELECT COUNT(*) FROM old.sfr3_scorecard_aggregate);
        DECLARE @NewPm INT = (SELECT COUNT(*) FROM sfr3.PerformanceMetrics);
        DECLARE @NewSa INT = (SELECT COUNT(*) FROM sfr3.ScorecardAggregates);
        INSERT INTO #Check (Part, Seq, CheckFor, Expected, Actual, Outcome) VALUES
          ('C', 7, N'old.sfr3_performance_metrics rows vs sfr3.PerformanceMetrics (04 copies every row)', CAST(@OldPm AS NVARCHAR(20)),
                   CAST(@NewPm AS NVARCHAR(20)), CASE WHEN @NewPm >= @OldPm THEN N'OK' ELSE N'FAIL' END),
          ('C', 8, N'old.sfr3_scorecard_aggregate rows vs sfr3.ScorecardAggregates (04 copies every row)', CAST(@OldSa AS NVARCHAR(20)),
                   CAST(@NewSa AS NVARCHAR(20)), CASE WHEN @NewSa >= @OldSa THEN N'OK' ELSE N'FAIL' END);
    END TRY
    BEGIN CATCH
        INSERT INTO #Check VALUES ('C', 7, N'Reading the old database through old.* failed: ' + LEFT(ERROR_MESSAGE(), 150), N'readable', N'error', N'INFO');
    END CATCH
END
ELSE
    INSERT INTO #Check VALUES ('C', 7, N'old.* synonyms (00_Migration_Setup.sql) - old vs new counts', N'present', N'missing - skipped', N'INFO');
GO

/* ================================== RESULTS ================================== */
SELECT Part, Seq, CheckFor, Expected, Actual, Outcome
FROM #Check
ORDER BY Part, Seq;

-- VERDICT
DECLARE @AFail INT = (SELECT COUNT(*) FROM #Check WHERE Part = 'A' AND Outcome = N'FAIL');
DECLARE @BFail INT = (SELECT COUNT(*) FROM #Check WHERE Part = 'B' AND Outcome = N'FAIL');
DECLARE @CFail INT = (SELECT COUNT(*) FROM #Check WHERE Part = 'C' AND Outcome = N'FAIL');
DECLARE @HasCol BIT = CASE WHEN COL_LENGTH(N'sfr3.PerformanceMetrics', N'IsCurrent') IS NOT NULL
                            AND COL_LENGTH(N'sfr3.ScorecardAggregates', N'IsCurrent') IS NOT NULL THEN 1 ELSE 0 END;
SELECT CASE
           WHEN @HasCol = 0
               THEN N'ALIGN NOT RUN - IsCurrent column missing. Run Manual/sfr3_align_2_IsCurrent.sql, then Migration/04_SFR3_Migration.sql.'
           WHEN @AFail > 0
               THEN N'ALIGN INCOMPLETE - see Part A FAIL rows (index, filter or old UQ constraint). Re-run sfr3_align_2_IsCurrent.sql.'
           WHEN @BFail > 0 OR @CFail > 0
               THEN N'ALIGN RAN, MIGRATION DOUBTFUL - see Part B / C FAIL rows (empty tables = 04 not run; duplicate or missing current rows = data problem).'
           ELSE N'OK - sfr3_align_2 has run (IsCurrent + filtered unique indexes, old UQs gone) and 04 left its fingerprints; one current row per group.'
       END AS Verdict;
GO

DROP TABLE IF EXISTS #Check;
GO
