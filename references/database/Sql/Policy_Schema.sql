/* =============================================================================
   CORETRACK - POLICY MODULE
   -----------------------------------------------------------------------------
   Database   : [cas.coretrack]
   Schema     : pol
   Convention : PascalCase tables and columns; no "Policy" prefix on table names
                because the pol schema already says it
   Prepared   : 2026-11-05
   Basis      : core-ops-portal @ e795ed3 (policy_* tables, DocumentPolicyServices,
                PolicyDocumentHelper, document_policy/constants/managementRoles.js)

   Old DB                                   pol (new DB)
   ---------------------------------------  -------------------------------
   policy_document_templates                pol.Documents
   policy_document_permissions              pol.DocumentPermissions
   policy_employee_acknowledgments          pol.Acknowledgments
   policy_management_signatures             pol.ManagementSignatures
   policy_employee_admin_signatures         pol.EmployeeAdminSignatures
   (hard-coded in React: MANAGEMENT_ROLES)  pol.ManagementRoles            NEW lookup
   (none - every document uses all roles)   pol.DocumentManagementRoleMap  NEW map

   The File Manager (folders/files) is file-system based and has no tables.

   Run order (this file, top to bottom):
     1  Schema
     2  Lookup                 ManagementRoles
     3  Document tables        Documents, DocumentManagementRoleMap, DocumentPermissions
                               (+ marker TeamIdSource = 'Roster' on an EMPTY DocumentPermissions)
     4  Signing tables        Acknowledgments, ManagementSignatures, EmployeeAdminSignatures
     5  Seed data              'Management' role

   Re-runnable: every CREATE and seed INSERT is guarded.

   Cross-database note: DepartmentId, TeamId, EmployeeId, the SignedBy* and
   *By columns point to employee/department/user data outside this schema
   (no FK).
   ============================================================================= */

/* =============================================================================
   DESIGN NOTES - NEW TABLES / COLUMNS: WHAT THEY ARE FOR AND WHAT THEY IMPROVE
   -----------------------------------------------------------------------------
   1) pol.ManagementRoles   (lookup: the possible signers)
      Before : The signer list was hard-coded in managementRoles.js (only
               "Management"). The server accepted any non-blank role text, so a
               typo like "Managment" saved a signature that never stamped. The
               Word placeholder was built from the role name by removing spaces,
               so renaming a label broke the link to the template.
      Use    : One row per signer slot: RoleCode, RoleLabel (shown on screen)
               and TemplatePlaceholder (the Word token), e.g.
                   Management  | Management          | {ManagementSignature}
                   HRManager   | HR Manager          | {HRManagerSignature}
                   OpsDirector | Operations Director | {OpsDirectorSignature}
               ManagementSignatures points to it by ManagementRoleId.
      Improves:
               - New signer = one INSERT (e.g. from System Settings), no deploy.
               - Only existing roles can be signed (FK), so no typo roles.
               - Labels can change without breaking templates or old signatures.
               - IsActive = 0 retires a role and keeps its history.

   2) pol.DocumentManagementRoleMap   ("just in case": who must sign each document)
      Before : Every document showed every role.
      Use    : When a policy is uploaded, the admin picks its required signers.
               No ACTIVE mapped rows for a document = the Management role (RoleCode 'Management'), as today (R6).
               Signatures panel:
                   SELECT r.RoleLabel, s.SignedByName, s.SignedAt
                   FROM pol.DocumentManagementRoleMap m
                   JOIN pol.ManagementRoles r ON r.ManagementRoleId = m.ManagementRoleId
                   LEFT JOIN pol.ManagementSignatures s
                          ON s.DocumentId = m.DocumentId
                         AND s.ManagementRoleId = m.ManagementRoleId
                         AND s.IsDeleted = 0
                   WHERE m.DocumentId = @DocumentId;
      Improves:
               - The panel shows only the signers that document needs.
               - "Fully signed" = every mapped role has an active signature, so
                 the dashboard can show "Pending management signature" or hold
                 the document back from employees until it is signed.
               - The PDF stamps only the mapped roles' placeholders.
      If not needed yet: with one signer the benefit is small; leave it empty.

   3) pol.DocumentPermissions.ScopeLevel   (computed column)
      Before : Every query repeated the null checks on TeamId / EmployeeId to
               tell a department, team or employee audience row apart.
      Use    : Read ScopeLevel ('DEPARTMENT', 'TEAM', 'EMPLOYEE') directly.
      Improves: Simpler reports; the unique constraint also stops the same
               department/team/employee being added twice to one document.

   4) Rules the database now enforces (filtered unique indexes / constraints)
      - One acknowledgment per employee per document.
      - One active management signature per role per document.
      - One active admin countersignature per employee per document.
      Before, these depended on the code alone.

   5) pol.Documents.StoredFileName   (added 2026-12-02, Plan 06 R7; Manual/pol_align_1_StoredFileName.sql)
      Before : One FileName column held the name the old portal used on disk
               (ops_portal/policies/{DocumentId}/{FileName}).
      Use    : FileName = original upload name (display, download base);
               StoredFileName = the GUID name the file store gave the file
               (<Files:Root>/policy-documents/<32 hex>.docx). NULL = a migrated
               document whose file has not been copied yet (08_Policy_Files_Copy.ps1).
      Improves:
               - Two uploads with the same name can no longer collide on disk.
               - The original name is never used to build a path.
               - A filtered unique index keeps one stored file per document.
      If not needed yet: n/a - the new upload flow needs it.
      Note   : with NO DocumentManagementRoleMap rows the app uses only the
               'Management' role (Plan 06 R6), which is "all active roles" with
               today's single seeded role.

   6) pol.DocumentPermissions.TeamId = a Team Roster team   (ISS-010, 2026-12-15;
      Manual/pol_align_2_TeamTargetsToEmployees.sql; ADR 0011 decision 8)
      Before : TeamId held HRIS team ids (core.hris DepartmentTeams), as the old
               portal wrote them. The record modules moved to the Team Roster
               (ADR 0011), and the two id ranges are unrelated numbers (roster
               team 11 is not HRIS team 11).
      Use    : Business Unit row (TeamId set, EmployeeId NULL): TeamId is an
               app.RosterTeams id; it requires the HRIS-active employees with an
               active roster row on that active team.
               Employee row: DepartmentId = the employee's HRIS department and
               TeamId = their current active roster team (NULL when unrostered)
               at the time of writing; the EmployeeId alone decides who is required.
               Existing HRIS-team rows were FROZEN to specific-employee rows (the
               team's active members at conversion time, Ralph 2026-12-15) by
               pol_align_2 (dev / an existing database; the removed rows are kept
               in pol.DocumentPermissions_HrisTeamBackup) and by
               Migration/08_Policy_Migration.sql (old portal data).
               Marker: the extended property TeamIdSource = 'Roster' on the table
               says "TeamId holds roster ids". pol_align_2 and 08 set it; a fresh
               build sets it below when the table is empty. pol_align_2 does
               nothing when it is present, so 08 and pol_align_2 run in either order.
      Improves:
               - One meaning of "Business Unit" across CoreTrack: pickers, labels
                 and the required set read the roster the Team Leads maintain.
               - The conversion runs once; re-runs change nothing.
      If not needed yet: n/a - the Policies pickers (ISS-010) store roster ids.

   Possible later: an AllowsEmployeeOverride flag on pol.ManagementRoles, to
   move the hard-coded rule "a per-employee admin countersignature replaces the
   Management slot" into data.
   ============================================================================= */

USE [cas.coretrack];
GO

-- Required for the filtered unique indexes and the persisted computed column.
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

/* =============================================================================
   1. SCHEMA
   ============================================================================= */
IF SCHEMA_ID(N'pol') IS NULL
    EXEC (N'CREATE SCHEMA pol AUTHORIZATION dbo;');
GO


/* =============================================================================
   2. LOOKUP
   ============================================================================= */

/* -----------------------------------------------------------------------------
   2.1 pol.ManagementRoles
   Signatory roles for a policy document. Today only "Management", hard-coded
   in managementRoles.js. TemplatePlaceholder is the Word token the role's
   signature is stamped into (PolicyDocumentHelper builds it today as
   "{" + Role without spaces + "Signature}").
   ----------------------------------------------------------------------------- */
IF OBJECT_ID(N'pol.ManagementRoles', N'U') IS NULL
BEGIN
    CREATE TABLE pol.ManagementRoles
    (
        ManagementRoleId     INT IDENTITY(1,1) NOT NULL,

        -- Identity
        RoleCode             NVARCHAR(100)     NOT NULL,   -- value the API receives, e.g. 'Management'
        RoleLabel            NVARCHAR(300)     NOT NULL,   -- text shown in the signatures panel
        TemplatePlaceholder  NVARCHAR(150)     NOT NULL,   -- e.g. '{ManagementSignature}'

        -- Display
        DisplayOrder         INT               NULL,
        IsActive             BIT               NOT NULL CONSTRAINT DF_ManagementRoles_IsActive  DEFAULT (1),

        -- Audit
        CreatedBy            INT               NULL,
        CreatedAt            DATETIME          NOT NULL CONSTRAINT DF_ManagementRoles_CreatedAt DEFAULT (GETDATE()),
        UpdatedBy            INT               NULL,
        UpdatedAt            DATETIME          NULL,

        CONSTRAINT PK_ManagementRoles                     PRIMARY KEY (ManagementRoleId),
        CONSTRAINT UQ_ManagementRoles_RoleCode            UNIQUE (RoleCode),
        CONSTRAINT UQ_ManagementRoles_TemplatePlaceholder UNIQUE (TemplatePlaceholder)
    );
END
GO


/* =============================================================================
   3. DOCUMENT TABLES
   ============================================================================= */

/* -----------------------------------------------------------------------------
   3.1 pol.Documents  (was policy_document_templates)
   The uploaded policy (Word template). Files live under
   ops_portal/policies/{DocumentId}/ on the file server.
   ----------------------------------------------------------------------------- */
IF OBJECT_ID(N'pol.Documents', N'U') IS NULL
BEGIN
    CREATE TABLE pol.Documents
    (
        DocumentId      INT IDENTITY(1,1) NOT NULL,      -- was document_template_id

        -- Document
        DocumentName    NVARCHAR(550)     NOT NULL,      -- was document_template_name
        FileName        NVARCHAR(500)     NOT NULL,      -- was document_template_file; original upload name
        StoredFileName  NVARCHAR(100)     NULL,          -- NEW: GUID name in the file store; NULL = migrated, not copied yet

        -- Audit
        IsDeleted       BIT               NOT NULL CONSTRAINT DF_Documents_IsDeleted DEFAULT (0),
        CreatedBy       INT               NOT NULL,      -- was mapped with max length 50; now a plain INT
        CreatedAt       DATETIME          NOT NULL CONSTRAINT DF_Documents_CreatedAt DEFAULT (GETDATE()),
        UpdatedBy       INT               NULL,          -- NEW: e.g. who removed the document
        UpdatedAt       DATETIME          NULL,

        CONSTRAINT PK_Documents PRIMARY KEY (DocumentId)
    );
END
GO

-- Serves: one stored file per document / lookup by stored name (Plan 06 R7). Filtered: migrated rows are NULL.
-- Dynamic SQL so a database that has the table without the column (before Manual/pol_align_1) does not fail here.
IF COL_LENGTH(N'pol.Documents', N'StoredFileName') IS NOT NULL
   AND NOT EXISTS (SELECT 1 FROM sys.indexes WHERE object_id = OBJECT_ID(N'pol.Documents')
                                              AND name = N'UX_Documents_StoredFileName')
    EXEC sp_executesql N'CREATE UNIQUE INDEX UX_Documents_StoredFileName
                             ON pol.Documents (StoredFileName) WHERE StoredFileName IS NOT NULL;';
GO

/* -----------------------------------------------------------------------------
   3.2 pol.DocumentManagementRoleMap  ("just in case")
   Which signatory roles a document needs. No rows for a document -> app
   falls back to every active role (today's behaviour).
   ----------------------------------------------------------------------------- */
IF OBJECT_ID(N'pol.DocumentManagementRoleMap', N'U') IS NULL
BEGIN
    CREATE TABLE pol.DocumentManagementRoleMap
    (
        MapId             INT IDENTITY(1,1) NOT NULL,
        DocumentId        INT               NOT NULL,
        ManagementRoleId  INT               NOT NULL,

        CONSTRAINT PK_DocumentManagementRoleMap               PRIMARY KEY (MapId),
        CONSTRAINT UQ_DocumentManagementRoleMap_Document_Role UNIQUE (DocumentId, ManagementRoleId),
        CONSTRAINT FK_DocumentManagementRoleMap_Documents
            FOREIGN KEY (DocumentId)       REFERENCES pol.Documents       (DocumentId),
        CONSTRAINT FK_DocumentManagementRoleMap_ManagementRoles
            FOREIGN KEY (ManagementRoleId) REFERENCES pol.ManagementRoles (ManagementRoleId)
    );

    CREATE INDEX IX_DocumentManagementRoleMap_ManagementRoleId ON pol.DocumentManagementRoleMap (ManagementRoleId);
END
GO

/* -----------------------------------------------------------------------------
   3.3 pol.DocumentPermissions  (was policy_document_permissions)
   Who must acknowledge a document. One row per audience entry:
     Department-level : DepartmentId only (HRIS department)
     Team-level       : DepartmentId + TeamId (an app.RosterTeams id, DESIGN NOTES 6)
     Employee-level   : DepartmentId + EmployeeId; TeamId = their roster team when
                        written, or NULL (display only)
   ScopeLevel is computed from those columns so reports don't need to repeat
   the null checks.
   ----------------------------------------------------------------------------- */
IF OBJECT_ID(N'pol.DocumentPermissions', N'U') IS NULL
BEGIN
    CREATE TABLE pol.DocumentPermissions
    (
        PermissionId    INT IDENTITY(1,1) NOT NULL,
        DocumentId      INT               NOT NULL,

        -- Audience scope
        DepartmentId    INT               NOT NULL,
        TeamId          INT               NULL,
        EmployeeId      INT               NULL,
        ScopeLevel      AS (CASE WHEN EmployeeId IS NOT NULL THEN N'EMPLOYEE'
                                 WHEN TeamId     IS NOT NULL THEN N'TEAM'
                                 ELSE N'DEPARTMENT' END) PERSISTED,   -- NEW (computed)

        -- Audit
        CreatedBy       INT               NOT NULL,
        CreatedAt       DATETIME          NOT NULL CONSTRAINT DF_DocumentPermissions_CreatedAt DEFAULT (GETDATE()),   -- was created_date

        CONSTRAINT PK_DocumentPermissions PRIMARY KEY (PermissionId),
        CONSTRAINT UQ_DocumentPermissions_Document_Scope UNIQUE (DocumentId, DepartmentId, TeamId, EmployeeId),
        CONSTRAINT FK_DocumentPermissions_Documents
            FOREIGN KEY (DocumentId) REFERENCES pol.Documents (DocumentId)
    );

    CREATE INDEX IX_DocumentPermissions_DepartmentId_TeamId ON pol.DocumentPermissions (DepartmentId, TeamId);
    CREATE INDEX IX_DocumentPermissions_EmployeeId          ON pol.DocumentPermissions (EmployeeId);
END
GO

-- ISS-010 marker (DESIGN NOTES 6): TeamId holds Team Roster ids. Only an EMPTY table is marked here; an existing
-- table with rows is converted by Manual/pol_align_2_TeamTargetsToEmployees.sql, which sets the marker itself.
IF NOT EXISTS (SELECT 1 FROM sys.extended_properties
               WHERE class = 1 AND major_id = OBJECT_ID(N'pol.DocumentPermissions') AND minor_id = 0
                 AND name = N'TeamIdSource')
BEGIN
    IF NOT EXISTS (SELECT 1 FROM pol.DocumentPermissions)
        EXEC sys.sp_addextendedproperty @name = N'TeamIdSource', @value = N'Roster',
             @level0type = N'SCHEMA', @level0name = N'pol',
             @level1type = N'TABLE',  @level1name = N'DocumentPermissions';
    ELSE
        PRINT N'pol.DocumentPermissions has rows and no TeamIdSource marker: run Manual/pol_align_2_TeamTargetsToEmployees.sql.';
END
GO


/* =============================================================================
   4. SIGNING TABLES
   ============================================================================= */

/* -----------------------------------------------------------------------------
   4.1 pol.Acknowledgments  (was policy_employee_acknowledgments)
   One acknowledgment per employee per document.
   ----------------------------------------------------------------------------- */
IF OBJECT_ID(N'pol.Acknowledgments', N'U') IS NULL
BEGIN
    CREATE TABLE pol.Acknowledgments
    (
        AcknowledgmentId   INT IDENTITY(1,1) NOT NULL,   -- was employee_acknowledgement_id
        DocumentId         INT               NOT NULL,

        -- Employee + signature
        EmployeeId         INT               NOT NULL,
        EmployeeSignature  NVARCHAR(MAX)     NOT NULL,
        SignedAt           DATETIME          NOT NULL CONSTRAINT DF_Acknowledgments_SignedAt DEFAULT (GETDATE()),   -- was sign_at

        CONSTRAINT PK_Acknowledgments PRIMARY KEY (AcknowledgmentId),
        CONSTRAINT UQ_Acknowledgments_Document_Employee UNIQUE (DocumentId, EmployeeId),
        CONSTRAINT FK_Acknowledgments_Documents
            FOREIGN KEY (DocumentId) REFERENCES pol.Documents (DocumentId)
    );

    CREATE INDEX IX_Acknowledgments_EmployeeId ON pol.Acknowledgments (EmployeeId);
END
GO

/* -----------------------------------------------------------------------------
   4.2 pol.ManagementSignatures  (was policy_management_signatures)
   One active signature per role per document; re-signing soft-deletes the
   old row (or updates it) - enforced by the filtered unique index.
   ----------------------------------------------------------------------------- */
IF OBJECT_ID(N'pol.ManagementSignatures', N'U') IS NULL
BEGIN
    CREATE TABLE pol.ManagementSignatures
    (
        ManagementSignatureId  INT IDENTITY(1,1) NOT NULL,
        DocumentId             INT               NOT NULL,

        -- Role
        ManagementRoleId       INT               NOT NULL,   -- was role (free text)

        -- Signer + signature
        SignedByUserId         INT               NOT NULL,
        SignedByEmployeeId     INT               NULL,
        SignedByName           NVARCHAR(300)     NULL,
        Signature              NVARCHAR(MAX)     NOT NULL,
        SignedAt               DATETIME          NOT NULL CONSTRAINT DF_ManagementSignatures_SignedAt  DEFAULT (GETDATE()),

        -- Audit
        IsDeleted              BIT               NOT NULL CONSTRAINT DF_ManagementSignatures_IsDeleted DEFAULT (0),

        CONSTRAINT PK_ManagementSignatures PRIMARY KEY (ManagementSignatureId),
        CONSTRAINT FK_ManagementSignatures_Documents
            FOREIGN KEY (DocumentId)       REFERENCES pol.Documents       (DocumentId),
        CONSTRAINT FK_ManagementSignatures_ManagementRoles
            FOREIGN KEY (ManagementRoleId) REFERENCES pol.ManagementRoles (ManagementRoleId)
    );

    CREATE UNIQUE INDEX UX_ManagementSignatures_Document_Role_Active
        ON pol.ManagementSignatures (DocumentId, ManagementRoleId)
        WHERE IsDeleted = 0;
    CREATE INDEX IX_ManagementSignatures_ManagementRoleId ON pol.ManagementSignatures (ManagementRoleId);
END
GO

/* -----------------------------------------------------------------------------
   4.3 pol.EmployeeAdminSignatures  (was policy_employee_admin_signatures)
   Per-employee countersignature that replaces the Management signature on that
   employee's PDF. One active row per document per employee.
   ----------------------------------------------------------------------------- */
IF OBJECT_ID(N'pol.EmployeeAdminSignatures', N'U') IS NULL
BEGIN
    CREATE TABLE pol.EmployeeAdminSignatures
    (
        AdminSignatureId     INT IDENTITY(1,1) NOT NULL,
        DocumentId           INT               NOT NULL,

        -- Employee being countersigned
        EmployeeId           INT               NOT NULL,

        -- Signer + signature
        SignedByUserId       INT               NOT NULL,
        SignedByEmployeeId   INT               NULL,
        SignedByName         NVARCHAR(300)     NULL,
        Signature            NVARCHAR(MAX)     NOT NULL,
        SignedAt             DATETIME          NOT NULL CONSTRAINT DF_EmployeeAdminSignatures_SignedAt  DEFAULT (GETDATE()),

        -- Audit
        IsDeleted            BIT               NOT NULL CONSTRAINT DF_EmployeeAdminSignatures_IsDeleted DEFAULT (0),

        CONSTRAINT PK_EmployeeAdminSignatures PRIMARY KEY (AdminSignatureId),
        CONSTRAINT FK_EmployeeAdminSignatures_Documents
            FOREIGN KEY (DocumentId) REFERENCES pol.Documents (DocumentId)
    );

    CREATE UNIQUE INDEX UX_EmployeeAdminSignatures_Document_Employee_Active
        ON pol.EmployeeAdminSignatures (DocumentId, EmployeeId)
        WHERE IsDeleted = 0;
    CREATE INDEX IX_EmployeeAdminSignatures_EmployeeId ON pol.EmployeeAdminSignatures (EmployeeId);
END
GO


/* =============================================================================
   5. SEED DATA
   ============================================================================= */

-- 5.1 The one signatory role used today (managementRoles.js)
INSERT INTO pol.ManagementRoles (RoleCode, RoleLabel, TemplatePlaceholder, DisplayOrder)
SELECT v.RoleCode, v.RoleLabel, v.TemplatePlaceholder, v.DisplayOrder
FROM (VALUES
    (N'Management', N'Management', N'{ManagementSignature}', 1)
) AS v (RoleCode, RoleLabel, TemplatePlaceholder, DisplayOrder)
WHERE NOT EXISTS (SELECT 1 FROM pol.ManagementRoles r WHERE r.RoleCode = v.RoleCode);
GO


/* =============================================================================
   QUICK CHECK  (expect 7 tables, 1 role, TeamIdSource = Roster)
   ============================================================================= */
SELECT t.name AS TableName
FROM sys.tables t
WHERE t.schema_id = SCHEMA_ID(N'pol')
ORDER BY t.name;

SELECT RoleCode, RoleLabel, TemplatePlaceholder FROM pol.ManagementRoles;

SELECT CAST(value AS NVARCHAR(100)) AS TeamIdSource
FROM sys.extended_properties
WHERE class = 1 AND major_id = OBJECT_ID(N'pol.DocumentPermissions') AND minor_id = 0 AND name = N'TeamIdSource';
GO
