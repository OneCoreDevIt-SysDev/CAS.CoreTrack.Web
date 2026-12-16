using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.App;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Cch;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Fmg;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Ovr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Pev;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Pip;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Pol;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Scr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;
using Microsoft.EntityFrameworkCore;

namespace CAS.CoreTrack.Infrastructure.Persistence.DbContexts;

public class CurrentApplicationDbContext(DbContextOptions<CurrentApplicationDbContext> options)
	: DbContext(options)
{
	// Logins (super application + HRIS), app.CombinedUserInformationView. The template's
	// system_settings / audit_logs tables are not deployed in [cas.coretrack] and are not mapped;
	// a SystemSettings table comes with the System Settings phase, under CoreTrack's naming.
	public DbSet<VwCombinedUserInformation> VwCombinedUserInformations => Set<VwCombinedUserInformation>();

	// CoreTrack app schema (deployed: references/database/Current/app_tables.sql). Access control and menus
	// live here, not in the template's dbo tables (ADR 0005).
	public DbSet<UserAccessType> UserAccessTypes => Set<UserAccessType>();
	public DbSet<Permission> Permissions => Set<Permission>();
	public DbSet<UserAccessTypePermission> UserAccessTypePermissions => Set<UserAccessTypePermission>();
	public DbSet<UserAccess> UserAccesses => Set<UserAccess>();
	public DbSet<SystemMenu> SystemMenus => Set<SystemMenu>();
	public DbSet<UserAccessTypeMenu> UserAccessTypeMenus => Set<UserAccessTypeMenu>();
	public DbSet<EmployeeSavedSignature> EmployeeSavedSignatures => Set<EmployeeSavedSignature>();
	public DbSet<RosterTeam> RosterTeams => Set<RosterTeam>();
	public DbSet<EmployeeRoster> EmployeeRosters => Set<EmployeeRoster>();
	public DbSet<HrAccessEmail> HrAccessEmails => Set<HrAccessEmail>();

	// Scorecard (scr schema, references/database/Current/scr_tables.sql).
	public DbSet<ScoreSource> ScoreSources => Set<ScoreSource>();
	public DbSet<DepartmentScoreSourceMap> DepartmentScoreSourceMaps => Set<DepartmentScoreSourceMap>();
	public DbSet<Scorecard> Scorecards => Set<Scorecard>();
	public DbSet<ScorecardSignature> ScorecardSignatures => Set<ScorecardSignature>();
	public DbSet<ScorecardAttendanceRecord> ScorecardAttendanceRecords => Set<ScorecardAttendanceRecord>();
	public DbSet<ScorecardScoreRecord> ScorecardScoreRecords => Set<ScorecardScoreRecord>();

	// Performance Evaluation (pev schema, references/database/Current/pev_tables.sql). Reuses scr.ScoreSources.
	public DbSet<EvaluationTemplate> EvaluationTemplates => Set<EvaluationTemplate>();
	public DbSet<EvaluationSection> EvaluationSections => Set<EvaluationSection>();
	public DbSet<EvaluationCriterion> EvaluationCriteria => Set<EvaluationCriterion>();
	public DbSet<EvaluationRatingScale> EvaluationRatingScales => Set<EvaluationRatingScale>();
	public DbSet<DepartmentTemplateMap> DepartmentTemplateMaps => Set<DepartmentTemplateMap>();
	public DbSet<Evaluation> Evaluations => Set<Evaluation>();
	public DbSet<EvaluationResponse> EvaluationResponses => Set<EvaluationResponse>();
	public DbSet<EvaluationSignature> EvaluationSignatures => Set<EvaluationSignature>();
	public DbSet<EvaluationAttendanceRecord> EvaluationAttendanceRecords => Set<EvaluationAttendanceRecord>();
	public DbSet<EvaluationScoreRecord> EvaluationScoreRecords => Set<EvaluationScoreRecord>();

	// Coaching (cch schema, references/database/Current/cch_tables.sql).
	public DbSet<CoachingCategory> CoachingCategories => Set<CoachingCategory>();
	public DbSet<CoachingItem> CoachingItems => Set<CoachingItem>();
	public DbSet<CoachingCategoryItemMap> CoachingCategoryItemMaps => Set<CoachingCategoryItemMap>();
	public DbSet<CoachingDepartmentItemMap> CoachingDepartmentItemMaps => Set<CoachingDepartmentItemMap>();
	public DbSet<CoachingSession> CoachingSessions => Set<CoachingSession>();
	public DbSet<CoachingItemRecord> CoachingItemRecords => Set<CoachingItemRecord>();
	public DbSet<CoachingSignature> CoachingSignatures => Set<CoachingSignature>();
	public DbSet<CoachingAttachment> CoachingAttachments => Set<CoachingAttachment>();
	public DbSet<CoachingTemplate> CoachingTemplates => Set<CoachingTemplate>();

	// PIP (pip schema, references/database/Current/pip_tables.sql).
	public DbSet<PipStatus> PipStatuses => Set<PipStatus>();
	public DbSet<PipReviewObjective> PipReviewObjectives => Set<PipReviewObjective>();
	public DbSet<PipTemplate> PipTemplates => Set<PipTemplate>();
	public DbSet<PipSession> PipSessions => Set<PipSession>();
	public DbSet<PipIssue> PipIssues => Set<PipIssue>();
	public DbSet<PipSignature> PipSignatures => Set<PipSignature>();
	public DbSet<PipWeeklyCheckIn> PipWeeklyCheckIns => Set<PipWeeklyCheckIn>();
	public DbSet<PipCheckInSignature> PipCheckInSignatures => Set<PipCheckInSignature>();
	public DbSet<PipObjectiveRecord> PipObjectiveRecords => Set<PipObjectiveRecord>();

	// OVR (ovr schema, references/database/Current/ovr_tables.sql).
	public DbSet<OvrViolationType> OvrViolationTypes => Set<OvrViolationType>();
	public DbSet<OvrOffenseLevel> OvrOffenseLevels => Set<OvrOffenseLevel>();
	public DbSet<OvrViolationOffenseLevelMap> OvrViolationOffenseLevelMaps => Set<OvrViolationOffenseLevelMap>();
	public DbSet<OvrOffenseItem> OvrOffenseItems => Set<OvrOffenseItem>();
	public DbSet<OvrSanctionType> OvrSanctionTypes => Set<OvrSanctionType>();
	public DbSet<OvrViolationOffenseLevelSanctionMap> OvrViolationOffenseLevelSanctionMaps => Set<OvrViolationOffenseLevelSanctionMap>();
	public DbSet<OvrTemplate> OvrTemplates => Set<OvrTemplate>();
	public DbSet<OvrViolationReport> OvrViolationReports => Set<OvrViolationReport>();
	public DbSet<OvrViolationRecord> OvrViolationRecords => Set<OvrViolationRecord>();
	public DbSet<OvrOffenseRecord> OvrOffenseRecords => Set<OvrOffenseRecord>();
	public DbSet<OvrSanctionRecord> OvrSanctionRecords => Set<OvrSanctionRecord>();
	public DbSet<OvrSignature> OvrSignatures => Set<OvrSignature>();
	// Policies (pol schema, references/database/Current/pol_tables.sql + Manual/pol_align_1_StoredFileName.sql).
	public DbSet<PolicyManagementRole> PolicyManagementRoles => Set<PolicyManagementRole>();
	public DbSet<PolicyDocument> PolicyDocuments => Set<PolicyDocument>();
	public DbSet<PolicyDocumentRoleMap> PolicyDocumentRoleMaps => Set<PolicyDocumentRoleMap>();
	public DbSet<PolicyDocumentPermission> PolicyDocumentPermissions => Set<PolicyDocumentPermission>();
	public DbSet<PolicyAcknowledgment> PolicyAcknowledgments => Set<PolicyAcknowledgment>();
	public DbSet<PolicyManagementSignature> PolicyManagementSignatures => Set<PolicyManagementSignature>();
	public DbSet<PolicyEmployeeAdminSignature> PolicyEmployeeAdminSignatures => Set<PolicyEmployeeAdminSignature>();

	// File Manager (fmg schema, references/database/Current/fmg_tables.sql).
	public DbSet<FileManagerAllowedFileType> FileManagerAllowedFileTypes => Set<FileManagerAllowedFileType>();
	public DbSet<FileManagerFolder> FileManagerFolders => Set<FileManagerFolder>();
	public DbSet<FileManagerFile> FileManagerFiles => Set<FileManagerFile>();
	public DbSet<FileManagerFolderPermission> FileManagerFolderPermissions => Set<FileManagerFolderPermission>();
	public DbSet<FileManagerActivity> FileManagerActivities => Set<FileManagerActivity>();

	// SFR3 score tables the summary report reads (sfr3 schema, references/database/Current/sfr3_tables.sql).
	// Plan 08 (SFR3 module) extends these.
	public DbSet<Sfr3ImportBatch> Sfr3ImportBatches => Set<Sfr3ImportBatch>();
	public DbSet<PerformanceMetric> PerformanceMetrics => Set<PerformanceMetric>();
	public DbSet<ScorecardAggregate> ScorecardAggregates => Set<ScorecardAggregate>();

	// Trainee attendance (evr schema, references/database/Current/evr_tables.sql).
	public DbSet<EvrRuleSet> EvrRuleSets => Set<EvrRuleSet>();
	public DbSet<EvrRuleLevel> EvrRuleLevels => Set<EvrRuleLevel>();
	public DbSet<EvrDepartmentRuleSetMap> EvrDepartmentRuleSetMaps => Set<EvrDepartmentRuleSetMap>();
	public DbSet<EvrDetectionRun> EvrDetectionRuns => Set<EvrDetectionRun>();
	public DbSet<EvrEnrolment> EvrEnrolments => Set<EvrEnrolment>();
	public DbSet<EvrTraineeStatus> EvrTraineeStatuses => Set<EvrTraineeStatus>();
	public DbSet<EvrTraineeRemark> EvrTraineeRemarks => Set<EvrTraineeRemark>();
	public DbSet<EvrOccurrence> EvrOccurrences => Set<EvrOccurrence>();
	public DbSet<EvrLevelEvent> EvrLevelEvents => Set<EvrLevelEvent>();
	public DbSet<EvrReport> EvrReports => Set<EvrReport>();
	public DbSet<EvrSigningRequest> EvrSigningRequests => Set<EvrSigningRequest>();
	public DbSet<EvrReportSignature> EvrReportSignatures => Set<EvrReportSignature>();
	public DbSet<EvrReportNote> EvrReportNotes => Set<EvrReportNote>();
	public DbSet<EvrCertificationSummary> EvrCertificationSummaries => Set<EvrCertificationSummary>();
	public DbSet<EvrHistory> EvrHistories => Set<EvrHistory>();

	// Read-only HRIS views as deployed on the dev server (references/database/Current/app_views.sql).
	public DbSet<VwEvrTraineeEmployee> VwEvrTraineeEmployees => Set<VwEvrTraineeEmployee>();
	public DbSet<VwDepartment> VwDepartments => Set<VwDepartment>();
	public DbSet<VwEvrShiftAttendanceLog> VwEvrShiftAttendanceLogs => Set<VwEvrShiftAttendanceLog>();
	public DbSet<VwOperationEmployee> VwOperationEmployees => Set<VwOperationEmployee>();
	public DbSet<VwStaffing> VwStaffings => Set<VwStaffing>();

	protected override void OnModelCreating(ModelBuilder modelBuilder)
	{
		modelBuilder.ApplyConfigurationsFromAssembly(
			typeof(CurrentApplicationDbContext).Assembly,
			t => t.Namespace!.Contains("Configurations.CurrentApplication"));
	}
}
