/* =============================================================================
   CORETRACK - POL ALIGN 2: HRIS-TEAM POLICY TARGETS -> SPECIFIC EMPLOYEES   2026-12-15
   -----------------------------------------------------------------------------
   Database   : [cas.coretrack]   Schema: pol
   Issue      : ISS-010 (Policies on the Team Roster; ADR 0011 decision 8).
                Plan docs/superpowers/plans/2026-12-15-iss-010-iss-012-policies.md, Part B.
   Matches    : Sql/Policy_Schema.sql (DESIGN NOTES note 6). No column, index or constraint
                changes, so Current/pol_tables.sql stays as it is.

   Run        : sqlcmd -S <server> -d "cas.coretrack" -I -b -x -f 65001 -i pol_align_2_TeamTargetsToEmployees.sql
                  -I        QUOTED_IDENTIFIER ON (the script also sets it, with ANSI_NULLS ON)
                  -b        stop at the first error
                  -x -f 65001  no sqlcmd variables; UTF-8 output (employee and team names are listed)
   Run after  : Sql/Policy_Schema.sql (+ Manual/pol_align_1_StoredFileName.sql), app.OperationEmployeeView,
                the Team Roster tables (app.EmployeeRosters, app.RosterTeams).
   Run before : anyone creates a Business Unit target with the ISS-010 code. From that code on, a TEAM
                row holds a ROSTER team id, and this script would read it as an HRIS team.
                Dev (.4): step 0 of the next Policies test.
                Production (.3): either order with Migration/08_Policy_Migration.sql is safe. 08 freezes
                the old portal's team rows itself and sets the same marker, so this script then prints
                "already converted"; run before 08 on an empty table, it only sets the marker.

   Why: pol.DocumentPermissions.TeamId held HRIS team ids. Policies now uses Team Roster teams
   (app.RosterTeams) like the record modules, and the two id ranges are unrelated numbers. Ralph's
   decision (2026-12-15): every existing HRIS-team target is FROZEN to specific-employee targets, the
   team's active members at the time of the conversion.

   Steps
     0  Setting   @DryRunOnly: 1 = show the dry run and stop, nothing written. 0 (default) = convert.
     1  Pre-flight. The marker, extended property TeamIdSource = 'Roster' on pol.DocumentPermissions:
        present -> "already converted", nothing changes. Any other value stops the script.
     2  Stage (no transaction): active HRIS employees, as PolicyReader.RequiredPairs reads them
        (app.OperationEmployeeView, IsActive = 1, a team row matches DepartmentId AND TeamId; the view
        can repeat an employee, so DISTINCT), and each employee's current roster team (ADR 0011
        decision 6, as RosterTeamNames.CurrentTeamNamesAsync: active EmployeeRosters row on an active
        RosterTeams team, latest UpdatedAt ?? CreatedAt, then the highest EmployeeRosterId).
     3  Plan + DRY RUN (SELECT only): per document, each HRIS-team row and the employees it becomes;
        documents that would end with no target; employee rows whose TeamId changes.
     4  Data checks: stop before writing (problem list as a result set).
     5  Convert, ONE transaction (pol.DocumentPermissions locked; stops if the table changed after
        the dry run):
          - backup table pol.DocumentPermissions_HrisTeamBackup (created if missing, only when there
            is something to record): the team rows removed, the employee rows added, and the old
            TeamId of every employee row whose TeamId changes - enough for the ROLLBACK block below;
          - one employee row per active HRIS member of each team row (DepartmentId = the team row's,
            which is the member's HRIS department); a (document, employee) pair that already has an
            employee row is skipped; CreatedBy / CreatedAt copied from the team row (ADR 0009/0010);
          - TeamId on ALL employee rows (new and existing) = the employee's current roster team, or
            NULL when unrostered;
          - the converted team rows are deleted (a team with no active member leaves nothing: it
            required nobody before either);
          - the marker is set.
     6  State (always shown, also on "already converted"): marker and row counts by ScopeLevel.

   Re-runnable: the marker makes a second run print "already converted" and change nothing. A run that
   stops (pre-flight, data checks, dry-run-only, error) wrote nothing and can simply be run again.

   Never: touches department rows, pol.Documents, acknowledgments or signatures; changes HRIS, the
   roster or the old database; deletes a team row without its backup row in the same transaction;
   deletes duplicates (step 4 lists them, Ralph decides). The time stamp is Manila time (ADR 0009).
   ============================================================================= */

USE [cas.coretrack];
GO

SET NOCOUNT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO


/* =============================================================================
   0. SETTING
   ============================================================================= */
-- 1 = dry run only (steps 1-4, then stop; nothing is written). 0 = dry run, then convert.
DECLARE @DryRunOnly BIT = 0;
EXEC sys.sp_set_session_context @key = N'pol_align_2.DryRunOnly', @value = @DryRunOnly;
GO


/* =============================================================================
   1. PRE-FLIGHT
   ============================================================================= */
IF OBJECT_ID(N'pol.DocumentPermissions', N'U') IS NULL OR OBJECT_ID(N'pol.Documents', N'U') IS NULL
   OR OBJECT_ID(N'app.OperationEmployeeView', N'V') IS NULL
   OR OBJECT_ID(N'app.EmployeeRosters', N'U') IS NULL OR OBJECT_ID(N'app.RosterTeams', N'U') IS NULL
BEGIN
    RAISERROR (N'pol.DocumentPermissions / pol.Documents, app.OperationEmployeeView or the Team Roster tables (app.EmployeeRosters, app.RosterTeams) are missing. Nothing was changed.', 16, 1);
    SET NOEXEC ON;
END
GO

DECLARE @Marker NVARCHAR(4000) =
    (SELECT CAST(ep.value AS NVARCHAR(4000))
     FROM sys.extended_properties ep
     WHERE ep.class = 1 AND ep.major_id = OBJECT_ID(N'pol.DocumentPermissions') AND ep.minor_id = 0
       AND ep.name = N'TeamIdSource');

IF @Marker = N'Roster'
BEGIN
    PRINT N'pol.DocumentPermissions is already converted (TeamIdSource = Roster) - nothing to do.';
    SET NOEXEC ON;
END
ELSE IF @Marker IS NOT NULL
BEGIN
    RAISERROR (N'pol.DocumentPermissions has TeamIdSource = ''%s''; expected no marker or ''Roster''. Nothing was changed.', 16, 1, @Marker);
    SET NOEXEC ON;
END
GO


/* =============================================================================
   2. STAGE  (reads only; no transaction)
   ============================================================================= */
DROP TABLE IF EXISTS #HrisActive, #People, #HrisTeamNames, #RosterNow;

-- Active HRIS members by department and team: PolicyReader.RequiredPairs' source and test.
SELECT DISTINCT v.EmployeeId, v.DepartmentId, v.TeamId
INTO   #HrisActive
FROM   app.OperationEmployeeView v
WHERE  v.IsActive = 1 AND v.DepartmentId IS NOT NULL AND v.TeamId IS NOT NULL;

-- Names for the dry run only (the view can repeat an employee).
SELECT v.EmployeeId, MAX(CONCAT(v.LastName, N', ', v.FirstName)) AS EmployeeName
INTO   #People
FROM   app.OperationEmployeeView v
GROUP BY v.EmployeeId;

SELECT v.TeamId, MAX(v.TeamName) AS TeamName
INTO   #HrisTeamNames
FROM   app.OperationEmployeeView v
WHERE  v.TeamId IS NOT NULL
GROUP BY v.TeamId;

-- Current roster team per employee (ADR 0011 decision 6; mirrors RosterTeamNames.CurrentTeamNamesAsync).
SELECT x.EmployeeId, x.TeamId AS RosterTeamId
INTO   #RosterNow
FROM (
    SELECT r.EmployeeId, r.TeamId,
           ROW_NUMBER() OVER (PARTITION BY r.EmployeeId
                              ORDER BY COALESCE(r.UpdatedAt, r.CreatedAt) DESC, r.EmployeeRosterId DESC) AS Rn
    FROM   app.EmployeeRosters r
    JOIN   app.RosterTeams t ON t.TeamId = r.TeamId
    WHERE  r.IsActive = 1 AND t.IsActive = 1
) x
WHERE x.Rn = 1;
GO


/* =============================================================================
   3. PLAN + DRY RUN  (SELECT only; nothing is written)
   ============================================================================= */
DROP TABLE IF EXISTS #PlanState, #TeamRows, #Candidates, #EmpChanges, #DocsNoTarget;

-- The table as the dry run saw it. Step 5 locks the table and stops if this no longer matches.
SELECT COUNT(*) AS RowCnt,
       ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(PermissionId, DocumentId, DepartmentId, TeamId, EmployeeId)), 0) AS RowChecksum
INTO   #PlanState
FROM   pol.DocumentPermissions;

-- HRIS-team rows (ScopeLevel 'TEAM'), every document, deleted ones included.
SELECT PermissionId, DocumentId, DepartmentId, TeamId, CreatedBy, CreatedAt
INTO   #TeamRows
FROM   pol.DocumentPermissions
WHERE  TeamId IS NOT NULL AND EmployeeId IS NULL;

-- Every (team row, active member). Added = NotYetAssigned = 1 AND PairRank = 1:
--   NotYetAssigned = 0 -> the document already has an employee row for this person (skipped);
--   PairRank > 1       -> an earlier team row of the same document already adds them.
SELECT t.PermissionId AS SourcePermissionId, t.DocumentId, t.DepartmentId, t.TeamId AS HrisTeamId,
       a.EmployeeId, rn.RosterTeamId, t.CreatedBy, t.CreatedAt,
       CASE WHEN EXISTS (SELECT 1 FROM pol.DocumentPermissions e
                         WHERE e.DocumentId = t.DocumentId AND e.EmployeeId = a.EmployeeId)
            THEN 0 ELSE 1 END AS NotYetAssigned,
       ROW_NUMBER() OVER (PARTITION BY t.DocumentId, a.EmployeeId ORDER BY t.PermissionId) AS PairRank
INTO   #Candidates
FROM   #TeamRows t
JOIN   #HrisActive a ON a.DepartmentId = t.DepartmentId AND a.TeamId = t.TeamId
LEFT JOIN #RosterNow rn ON rn.EmployeeId = a.EmployeeId;

-- Existing employee rows whose TeamId changes to the current roster team (or NULL).
SELECT p.PermissionId, p.DocumentId, p.DepartmentId, p.EmployeeId, p.TeamId AS OldTeamId,
       rn.RosterTeamId AS NewTeamId, p.CreatedBy, p.CreatedAt
INTO   #EmpChanges
FROM   pol.DocumentPermissions p
LEFT JOIN #RosterNow rn ON rn.EmployeeId = p.EmployeeId
WHERE  p.EmployeeId IS NOT NULL
  AND  NOT EXISTS (SELECT p.TeamId INTERSECT SELECT rn.RosterTeamId);

-- Documents left with no target: only team rows today, and none of their teams has an active member.
SELECT DISTINCT t.DocumentId
INTO   #DocsNoTarget
FROM   #TeamRows t
WHERE  NOT EXISTS (SELECT 1 FROM pol.DocumentPermissions p
                   WHERE p.DocumentId = t.DocumentId AND (p.TeamId IS NULL OR p.EmployeeId IS NOT NULL))
  AND  NOT EXISTS (SELECT 1 FROM #Candidates c WHERE c.DocumentId = t.DocumentId);

-- D1 Summary
SELECT N'D1 Summary' AS [DryRun],
       (SELECT COUNT(*) FROM #TeamRows)                                                   AS TeamRowsToConvert,
       (SELECT COUNT(DISTINCT DocumentId) FROM #TeamRows)                                 AS DocumentsWithTeamRows,
       (SELECT COUNT(*) FROM #Candidates WHERE NotYetAssigned = 1 AND PairRank = 1)       AS EmployeeRowsToAdd,
       (SELECT COUNT(*) FROM #Candidates WHERE NotYetAssigned = 0)                        AS MembersAlreadyAssigned,
       (SELECT COUNT(*) FROM #TeamRows t
         WHERE NOT EXISTS (SELECT 1 FROM #Candidates c WHERE c.SourcePermissionId = t.PermissionId)) AS TeamRowsWithNoActiveMember,
       (SELECT COUNT(*) FROM #DocsNoTarget)                                               AS DocumentsLeftWithNoTarget,
       (SELECT COUNT(*) FROM #EmpChanges)                                                 AS EmployeeRowsTeamIdChanged,
       (SELECT COUNT(*) FROM #EmpChanges WHERE NewTeamId IS NULL)                         AS OfWhichUnrosteredToNull,
       (SELECT COUNT(*) FROM #Candidates
         WHERE NotYetAssigned = 1 AND PairRank = 1 AND RosterTeamId IS NULL)              AS AddedRowsUnrostered;

-- D2 Per document: each HRIS-team row and the employees it becomes.
SELECT N'D2 Team row -> employees' AS [DryRun],
       t.DocumentId, d.DocumentName, d.IsDeleted AS DocumentIsDeleted,
       t.PermissionId AS TeamPermissionId, t.DepartmentId, t.TeamId AS HrisTeamId, hn.TeamName AS HrisTeamName,
       c.EmployeeId, pe.EmployeeName, c.RosterTeamId, rt.TeamName AS RosterTeamName,
       CASE WHEN c.EmployeeId IS NULL  THEN N'No active member: team target removed, nobody added'
            WHEN c.NotYetAssigned = 0  THEN N'Skipped: already assigned on this document'
            WHEN c.PairRank > 1        THEN N'Skipped: added from an earlier team row of this document'
            ELSE N'Added as a specific employee' END AS Outcome
FROM   #TeamRows t
JOIN   pol.Documents d       ON d.DocumentId = t.DocumentId
LEFT JOIN #Candidates c      ON c.SourcePermissionId = t.PermissionId
LEFT JOIN #HrisTeamNames hn  ON hn.TeamId = t.TeamId
LEFT JOIN #People pe         ON pe.EmployeeId = c.EmployeeId
LEFT JOIN app.RosterTeams rt ON rt.TeamId = c.RosterTeamId
ORDER BY t.DocumentId, t.PermissionId, pe.EmployeeName, c.EmployeeId;

-- D3 Documents that would end with no target (nobody required, as today for those teams).
SELECT N'D3 Document left with no target' AS [DryRun], d.DocumentId, d.DocumentName, d.IsDeleted AS DocumentIsDeleted
FROM   #DocsNoTarget x
JOIN   pol.Documents d ON d.DocumentId = x.DocumentId
ORDER BY d.DocumentId;

-- D4 Existing employee rows whose TeamId changes (HRIS team id -> roster team id, or NULL).
SELECT N'D4 Employee row TeamId change' AS [DryRun],
       c.PermissionId, c.DocumentId, c.EmployeeId, pe.EmployeeName,
       c.OldTeamId, c.NewTeamId, rt.TeamName AS NewRosterTeamName
FROM   #EmpChanges c
LEFT JOIN #People pe         ON pe.EmployeeId = c.EmployeeId
LEFT JOIN app.RosterTeams rt ON rt.TeamId = c.NewTeamId
ORDER BY c.DocumentId, c.EmployeeId;
GO


/* =============================================================================
   4. DATA CHECKS  (stop before writing)
   ============================================================================= */
DROP TABLE IF EXISTS #Issues;
CREATE TABLE #Issues (Issue NVARCHAR(200), Detail NVARCHAR(400));

-- Step 5 gives every employee row of a person the same TeamId, so two employee rows for one person on one
-- document in one department would break UQ_DocumentPermissions_Document_Scope. Listed; Ralph decides.
INSERT INTO #Issues
SELECT N'Employee assigned twice on a document in the same department (same TeamId after conversion: UQ_DocumentPermissions_Document_Scope)',
       CONCAT(N'DocumentId ', DocumentId, N', DepartmentId ', DepartmentId, N', EmployeeId ', EmployeeId,
              N' (PermissionIds ', STRING_AGG(CAST(PermissionId AS NVARCHAR(20)), N', '), N')')
FROM   pol.DocumentPermissions
WHERE  EmployeeId IS NOT NULL
GROUP BY DocumentId, DepartmentId, EmployeeId
HAVING COUNT(*) > 1;

IF EXISTS (SELECT 1 FROM #Issues)
BEGIN
    SELECT * FROM #Issues ORDER BY Issue, Detail;
    RAISERROR (N'Data checks failed - nothing was changed. See the list above.', 16, 1);
    SET NOEXEC ON;
END
GO

-- Dry run only? (A missing setting - e.g. only part of the file was run - counts as dry run only.)
IF ISNULL(CAST(SESSION_CONTEXT(N'pol_align_2.DryRunOnly') AS BIT), 1) = 1
BEGIN
    PRINT N'Dry run only (@DryRunOnly = 1 in step 0): nothing was changed.';
    SET NOEXEC ON;
END
GO


/* =============================================================================
   5. CONVERT  (one transaction)
   ============================================================================= */
SET XACT_ABORT ON;

DECLARE @RowCnt INT, @RowChecksum INT, @Now DATETIME, @Expected INT,
        @Removed INT = 0, @Added INT = 0, @Changed INT = 0;
DECLARE @AddedRows TABLE (PermissionId INT NOT NULL, DocumentId INT NOT NULL, DepartmentId INT NOT NULL,
                          TeamId INT NULL, EmployeeId INT NOT NULL, CreatedBy INT NOT NULL, CreatedAt DATETIME NOT NULL);

BEGIN TRY
    BEGIN TRAN;

    -- Lock the table until COMMIT, then make sure it is what the dry run showed.
    SELECT @RowCnt = COUNT(*),
           @RowChecksum = ISNULL(CHECKSUM_AGG(BINARY_CHECKSUM(PermissionId, DocumentId, DepartmentId, TeamId, EmployeeId)), 0)
    FROM   pol.DocumentPermissions WITH (TABLOCKX, HOLDLOCK);

    IF EXISTS (SELECT 1 FROM sys.extended_properties
               WHERE class = 1 AND major_id = OBJECT_ID(N'pol.DocumentPermissions') AND minor_id = 0
                 AND name = N'TeamIdSource')
        RAISERROR (N'pol.DocumentPermissions was converted by another session meanwhile. This run changed nothing.', 16, 1);

    IF NOT EXISTS (SELECT 1 FROM #PlanState WHERE RowCnt = @RowCnt AND RowChecksum = @RowChecksum)
        RAISERROR (N'pol.DocumentPermissions changed after the dry run. Nothing was changed: run the script again.', 16, 1);

    SET @Now = CAST(SYSDATETIMEOFFSET() AT TIME ZONE N'Singapore Standard Time' AS DATETIME);   -- Manila (ADR 0009)

    IF EXISTS (SELECT 1 FROM #TeamRows) OR EXISTS (SELECT 1 FROM #EmpChanges)
    BEGIN
        -- 5.1 Backup / change log (one-time; not mapped by the app). Rolled back with the rest on failure.
        IF OBJECT_ID(N'pol.DocumentPermissions_HrisTeamBackup', N'U') IS NULL
            CREATE TABLE pol.DocumentPermissions_HrisTeamBackup
            (
                BackupId            INT IDENTITY(1,1) NOT NULL,
                ChangeKind          NVARCHAR(30)      NOT NULL,   -- TeamRowRemoved | EmployeeRowAdded | EmployeeTeamIdChanged

                -- The pol.DocumentPermissions row (TeamRowRemoved / EmployeeTeamIdChanged: as it was before;
                -- EmployeeRowAdded: as it was inserted)
                PermissionId        INT               NOT NULL,
                DocumentId          INT               NOT NULL,
                DepartmentId        INT               NOT NULL,
                TeamId              INT               NULL,       -- HRIS team id before (removed / changed rows)
                EmployeeId          INT               NULL,
                CreatedBy           INT               NOT NULL,
                CreatedAt           DATETIME          NOT NULL,

                -- The change
                NewTeamId           INT               NULL,       -- EmployeeTeamIdChanged: roster team written (NULL = unrostered)
                SourcePermissionId  INT               NULL,       -- EmployeeRowAdded: the team row it came from
                ConvertedAt         DATETIME          NOT NULL,   -- Manila time of the conversion

                CONSTRAINT PK_DocumentPermissions_HrisTeamBackup PRIMARY KEY (BackupId),
                CONSTRAINT CK_DocumentPermissions_HrisTeamBackup_ChangeKind
                    CHECK (ChangeKind IN (N'TeamRowRemoved', N'EmployeeRowAdded', N'EmployeeTeamIdChanged'))
            );

        INSERT INTO pol.DocumentPermissions_HrisTeamBackup
               (ChangeKind, PermissionId, DocumentId, DepartmentId, TeamId, EmployeeId, CreatedBy, CreatedAt,
                NewTeamId, SourcePermissionId, ConvertedAt)
        SELECT N'TeamRowRemoved', PermissionId, DocumentId, DepartmentId, TeamId, NULL, CreatedBy, CreatedAt,
               NULL, NULL, @Now
        FROM   #TeamRows;

        INSERT INTO pol.DocumentPermissions_HrisTeamBackup
               (ChangeKind, PermissionId, DocumentId, DepartmentId, TeamId, EmployeeId, CreatedBy, CreatedAt,
                NewTeamId, SourcePermissionId, ConvertedAt)
        SELECT N'EmployeeTeamIdChanged', PermissionId, DocumentId, DepartmentId, OldTeamId, EmployeeId, CreatedBy, CreatedAt,
               NewTeamId, NULL, @Now
        FROM   #EmpChanges;

        -- 5.2 Existing employee rows: TeamId = current roster team, or NULL.
        UPDATE p
        SET    p.TeamId = c.NewTeamId
        FROM   pol.DocumentPermissions p
        JOIN   #EmpChanges c ON c.PermissionId = p.PermissionId;
        SET @Changed = @@ROWCOUNT;

        -- 5.3 New employee rows, one per (document, active member) not yet assigned. ScopeLevel is computed.
        INSERT INTO pol.DocumentPermissions (DocumentId, DepartmentId, TeamId, EmployeeId, CreatedBy, CreatedAt)
        OUTPUT inserted.PermissionId, inserted.DocumentId, inserted.DepartmentId, inserted.TeamId,
               inserted.EmployeeId, inserted.CreatedBy, inserted.CreatedAt
        INTO   @AddedRows
        SELECT DocumentId, DepartmentId, RosterTeamId, EmployeeId, CreatedBy, CreatedAt
        FROM   #Candidates
        WHERE  NotYetAssigned = 1 AND PairRank = 1
        ORDER BY DocumentId, EmployeeId;
        SET @Added = @@ROWCOUNT;

        INSERT INTO pol.DocumentPermissions_HrisTeamBackup
               (ChangeKind, PermissionId, DocumentId, DepartmentId, TeamId, EmployeeId, CreatedBy, CreatedAt,
                NewTeamId, SourcePermissionId, ConvertedAt)
        SELECT N'EmployeeRowAdded', a.PermissionId, a.DocumentId, a.DepartmentId, a.TeamId, a.EmployeeId, a.CreatedBy, a.CreatedAt,
               NULL, c.SourcePermissionId, @Now
        FROM   @AddedRows a
        JOIN   #Candidates c ON c.DocumentId = a.DocumentId AND c.EmployeeId = a.EmployeeId
                            AND c.NotYetAssigned = 1 AND c.PairRank = 1;

        -- 5.4 Remove the converted team rows (their copies are in the backup above).
        DELETE p
        FROM   pol.DocumentPermissions p
        JOIN   #TeamRows t ON t.PermissionId = p.PermissionId
        WHERE  p.TeamId IS NOT NULL AND p.EmployeeId IS NULL;
        SET @Removed = @@ROWCOUNT;

        SET @Expected = (SELECT COUNT(*) FROM #TeamRows);
        IF @Removed <> @Expected
            RAISERROR (N'Removed %d team rows, expected %d. Nothing was changed.', 16, 1, @Removed, @Expected);
    END

    -- 5.5 The marker: TeamId now holds Team Roster ids.
    EXEC sys.sp_addextendedproperty @name = N'TeamIdSource', @value = N'Roster',
         @level0type = N'SCHEMA', @level0name = N'pol',
         @level1type = N'TABLE',  @level1name = N'DocumentPermissions';

    COMMIT;

    PRINT CONCAT(N'Converted at ', CONVERT(NVARCHAR(19), @Now, 120), N' (Manila).');
    PRINT CONCAT(N'  HRIS-team rows removed (backed up)     : ', @Removed);
    PRINT CONCAT(N'  Employee rows added                    : ', @Added);
    PRINT CONCAT(N'  Existing employee rows TeamId changed  : ', @Changed);
    PRINT N'  Marker TeamIdSource = Roster set on pol.DocumentPermissions.';
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK;
    SET NOEXEC ON;   -- nothing was written
    THROW;
END CATCH;
GO


/* =============================================================================
   6. STATE  (shown on every run)
   ============================================================================= */
SET NOEXEC OFF;   -- always last before the state
GO

IF OBJECT_ID(N'pol.DocumentPermissions', N'U') IS NOT NULL
BEGIN
    DECLARE @MarkerNow NVARCHAR(4000) =
        (SELECT CAST(value AS NVARCHAR(4000)) FROM sys.extended_properties
         WHERE class = 1 AND major_id = OBJECT_ID(N'pol.DocumentPermissions') AND minor_id = 0
           AND name = N'TeamIdSource');

    SELECT ISNULL(@MarkerNow, N'(none - not converted)')                                   AS TeamIdSource,
           COUNT(*)                                                                        AS PermissionRows,
           ISNULL(SUM(CASE WHEN ScopeLevel = N'DEPARTMENT' THEN 1 ELSE 0 END), 0)          AS DepartmentRows,
           ISNULL(SUM(CASE WHEN ScopeLevel = N'TEAM'       THEN 1 ELSE 0 END), 0)          AS TeamRows,
           ISNULL(SUM(CASE WHEN ScopeLevel = N'EMPLOYEE'   THEN 1 ELSE 0 END), 0)          AS EmployeeRows,
           ISNULL(SUM(CASE WHEN ScopeLevel = N'EMPLOYEE' AND TeamId IS NULL THEN 1 ELSE 0 END), 0) AS EmployeeRowsUnrostered,
           CASE WHEN OBJECT_ID(N'pol.DocumentPermissions_HrisTeamBackup', N'U') IS NULL
                THEN N'no' ELSE N'yes' END                                                 AS BackupTableExists
    FROM pol.DocumentPermissions;
END
GO


/* =============================================================================
   ROLLBACK  (commented out) - undoes ONE conversion from the backup table.
   Only before anyone has changed Policies assignments with the new code: rows added or removed since
   are not in the backup, and a new roster-id TEAM row would be mixed with restored HRIS-id rows.
   Check first:  SELECT ConvertedAt, ChangeKind, COUNT(*) FROM pol.DocumentPermissions_HrisTeamBackup
                 GROUP BY ConvertedAt, ChangeKind ORDER BY ConvertedAt;
   ============================================================================= */
/*
SET XACT_ABORT ON;
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
DECLARE @ConvertedAt DATETIME = (SELECT MAX(ConvertedAt) FROM pol.DocumentPermissions_HrisTeamBackup);
BEGIN TRAN;
    DELETE p FROM pol.DocumentPermissions p
    JOIN pol.DocumentPermissions_HrisTeamBackup b ON b.PermissionId = p.PermissionId
    WHERE b.ChangeKind = N'EmployeeRowAdded' AND b.ConvertedAt = @ConvertedAt;

    UPDATE p SET p.TeamId = b.TeamId
    FROM pol.DocumentPermissions p
    JOIN pol.DocumentPermissions_HrisTeamBackup b ON b.PermissionId = p.PermissionId
    WHERE b.ChangeKind = N'EmployeeTeamIdChanged' AND b.ConvertedAt = @ConvertedAt;

    SET IDENTITY_INSERT pol.DocumentPermissions ON;
    INSERT INTO pol.DocumentPermissions (PermissionId, DocumentId, DepartmentId, TeamId, EmployeeId, CreatedBy, CreatedAt)
    SELECT b.PermissionId, b.DocumentId, b.DepartmentId, b.TeamId, NULL, b.CreatedBy, b.CreatedAt
    FROM pol.DocumentPermissions_HrisTeamBackup b
    WHERE b.ChangeKind = N'TeamRowRemoved' AND b.ConvertedAt = @ConvertedAt
      AND NOT EXISTS (SELECT 1 FROM pol.DocumentPermissions p WHERE p.PermissionId = b.PermissionId);
    SET IDENTITY_INSERT pol.DocumentPermissions OFF;

    EXEC sys.sp_dropextendedproperty @name = N'TeamIdSource',
         @level0type = N'SCHEMA', @level0name = N'pol',
         @level1type = N'TABLE',  @level1name = N'DocumentPermissions';
COMMIT;
GO
*/

/* CLEAN-UP (commented out) - once the conversion is accepted and no rollback is wanted:
DROP TABLE IF EXISTS pol.DocumentPermissions_HrisTeamBackup;
GO
*/
