using System.Globalization;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Application.Tests.Scorecard;
using Microsoft.Extensions.DependencyInjection;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// <see cref="ScorecardDb"/> (real CurrentApplicationDbContext model, unit of work, audit interceptor, record scope; fake
/// caller, clock, directory and mail) plus the 15 <c>evr</c> tables of references/database/Current/evr_tables.sql with
/// their CHECKs and unique (filtered) indexes, <c>app.ShiftAttendanceLogsView</c>, rule set version 1 as seeded, and a
/// fake <see cref="IApplicationSettingsService"/>. The trainees are ScorecardDb's agents: <see cref="Trainee"/> and
/// <see cref="Trainee2"/> are on TlA's team (department 19), <see cref="OtherTeamTrainee"/> on TlB's (department 7).
/// The clock starts at <see cref="ScorecardDb.Now"/> (2026-12-03 10:00, Manila).
/// </summary>
public sealed class EvrDb : IDisposable
{
	public const int Admin = ScorecardDb.Admin, TlA = ScorecardDb.TlA, TlB = ScorecardDb.TlB, Hr = ScorecardDb.Hr;
	public const int Trainee = ScorecardDb.Agent10, Trainee2 = ScorecardDb.Agent11, OtherTeamTrainee = ScorecardDb.Agent20;

	/// <summary>The trainees' hire date: the window runs 2026-11-02 to 2027-01-30, and on 2026-12-03 the cutoff is 2026-12-01.</summary>
	public static readonly DateOnly Hired = new(2026, 11, 2);

	/// <summary>The clock as the services read it (moved by <see cref="SetNow"/>).</summary>
	public DateTime Now { get; private set; } = ScorecardDb.Now;

	public DateOnly Today => DateOnly.FromDateTime(Now);

	public EvrDb(Action<IServiceCollection>? configure = null)
	{
		Db = new ScorecardDb(services =>
		{
			services.AddSingleton<IApplicationSettingsService>(Settings);
			configure?.Invoke(services);
		});
		Db.Exec(Schema);
		// Rule set version 1 as seeded (BR-EVR-006): global, effective 2026-01-01.
		RuleSet(1, version: 1, effective: new DateOnly(2026, 1, 1), settlementDays: 2,
			(1, 1, 1, 0, "100.00", "Verbal Warning"),
			(2, 2, 4, 60, "90.00", "Written Warning"),
			(3, 3, 7, 120, "80.00", "Final Written Warning"),
			(4, 5, 10, 180, null, "End of Probationary Employment / Non-Certification"));
		// The HRIS directory rows as SQLite reads a DATE; the three agents are operations trainees hired on Hired.
		Db.Exec("UPDATE app.TraineeEmployeeView SET date_hired = substr(date_hired, 1, 10)");
		foreach (var id in new[] { Trainee, Trainee2, OtherTeamTrainee })
			Employee(id, status: "Trainee", hired: Hired);
	}

	public ScorecardDb Db { get; }

	public FakeSettings Settings { get; } = new();

	public void SetNow(DateTime now)
	{
		Now = now;
		Db.SetNow(now);
	}

	// ---- Seeding -------------------------------------------------------------------------------------------------

	/// <summary>A rule set with its levels: (level, absences, late count, late minutes, score text or null, sanction).</summary>
	public void RuleSet(int id, int version, DateOnly effective, int settlementDays,
		params (int Level, int? Absences, int? LateCount, int? LateMinutes, string? Score, string Sanction)[] levels)
	{
		Db.Exec("INSERT INTO evr.RuleSets (RuleSetId, Version, EffectiveDate, GraceMinutes, SettlementDays, ScoreWeightPercent, " +
			$"DraftOnSameLevelOccurrence, IsActive, CreatedBy, CreatedAt) VALUES ({id}, {version}, '{D(effective)}', 0, {settlementDays}, " +
			"'40.00', 0, 1, 1, '2026-01-01 00:00:00')");
		foreach (var l in levels)
			Db.Exec("INSERT INTO evr.RuleLevels (RuleSetId, Level, MinAbsences, MinLateCount, MinLateMinutesExclusive, ScorePercent, " +
				$"SanctionName) VALUES ({id}, {l.Level}, {N(l.Absences)}, {N(l.LateCount)}, {N(l.LateMinutes)}, " +
				$"{(l.Score is null ? "NULL" : $"'{l.Score}'")}, '{l.Sanction}')");
	}

	/// <summary>A row of evr.DepartmentRuleSetMap (a campaign's rule set, BR-EVR-006).</summary>
	public void MapRuleSet(int departmentId, int ruleSetId) =>
		Db.Exec($"INSERT INTO evr.DepartmentRuleSetMap (DepartmentId, RuleSetId) VALUES ({departmentId}, {ruleSetId})");

	/// <summary>Sets an employee's HRIS status, hire date, activity and operations flags in app.TraineeEmployeeView.</summary>
	public void Employee(int employeeId, string status = "Trainee", DateOnly? hired = null, bool active = true, int group = 2, int coreService = 2) =>
		Db.Exec($"UPDATE app.TraineeEmployeeView SET employment_status = '{status}', date_hired = '{D(hired ?? Hired)}', " +
			$"is_active = {(active ? 1 : 0)}, department_group_id = {group}, core_service_id = {coreService} WHERE employee_id = {employeeId}");

	private int _attendanceId;

	/// <summary>An Absent-tagged day (tag 13, group 5) with a 09:00 schedule.</summary>
	public int Absent(int employeeId, DateOnly date) => Attendance(employeeId, date, clockIn: null, tagId: 13, groupId: 5);

	/// <summary>A day clocked in <paramref name="minutes"/> after a 09:00 start.</summary>
	public int Late(int employeeId, DateOnly date, int minutes) =>
		Attendance(employeeId, date, clockIn: date.ToDateTime(new TimeOnly(9, 0)).AddMinutes(minutes), tagId: null, groupId: null);

	/// <summary>Re-tags a row as Leave (group 2): the day is Excused from now on (a correction).</summary>
	public void Excuse(int attendanceId) =>
		Db.Exec($"UPDATE app.ShiftAttendanceLogsView SET schedule_tag_id = 3, schedule_tag_group_id = 2 WHERE id = {attendanceId}");

	private int Attendance(int employeeId, DateOnly date, DateTime? clockIn, int? tagId, int? groupId)
	{
		var id = ++_attendanceId;
		Db.Exec("INSERT INTO app.ShiftAttendanceLogsView (id, employee_id, shift_date, mnl_shift_date, mnl_scheduled_start, " +
			"mnl_actual_clock_in, mnl_shift_change_start, schedule_tag_id, schedule_tag_name, schedule_tag_group_id, is_excuse) VALUES " +
			$"({id}, {employeeId}, '{D(date)}', '{D(date)}', '{D(date)} 09:00:00', {(clockIn is { } c ? $"'{T(c)}'" : "NULL")}, NULL, " +
			$"{N(tagId)}, NULL, {N(groupId)}, 0)");
		return id;
	}

	// ---- Requests ------------------------------------------------------------------------------------------------

	/// <summary>One request as <paramref name="caller"/> (their ScorecardDb codes unless <paramref name="codes"/> are given).</summary>
	public async Task<T> As<TService, T>(int caller, Func<TService, Task<T>> call, params string[] codes) where TService : notnull
	{
		await using var request = Db.Request(caller, codes);
		return await call(request.ServiceProvider.GetRequiredService<TService>());
	}

	public Task<EvrDetectionRunDto> RunAsync(int caller = Admin, DateOnly? from = null, DateOnly? to = null, int? departmentId = null) =>
		As<IEvrDetectionService, EvrDetectionRunDto>(caller, async s => (await s.RunAsync(new RunEvrDetectionRequest
		{
			RangeStart = from ?? Hired,
			RangeEnd = to ?? Today,
			DepartmentId = departmentId
		})).Data!);

	// ---- Reads past the scope ------------------------------------------------------------------------------------

	public long Count(string table, string where = "1 = 1") => Db.Scalar($"SELECT COUNT(*) FROM evr.{table} WHERE {where}");

	public long Scalar(string sql) => Db.Scalar(sql);

	public string? Text(string sql) => Db.Text(sql);

	public int EnrolmentOf(int employeeId) =>
		(int)Db.Scalar($"SELECT EnrolmentId FROM evr.Enrolments WHERE EmployeeId = {employeeId} ORDER BY EnrolmentId DESC LIMIT 1");

	public void Dispose() => Db.Dispose();

	private static string D(DateOnly d) => d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
	private static string T(DateTime t) => t.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
	private static string N(int? v) => v is { } x ? x.ToString(CultureInfo.InvariantCulture) : "NULL";

	/// <summary>
	/// references/database/Current/evr_tables.sql on SQLite: every column, the CHECKs and the (filtered) unique indexes.
	/// A rowversion is a random blob set on insert (SQLite cannot regenerate it on update).
	/// </summary>
	private const string Schema = """
		ATTACH DATABASE ':memory:' AS evr;
		CREATE TABLE app.ShiftAttendanceLogsView (id INTEGER, employee_id INTEGER, shift_date TEXT, mnl_shift_date TEXT,
			mnl_scheduled_start TEXT, mnl_actual_clock_in TEXT, mnl_shift_change_start TEXT, schedule_tag_id INTEGER,
			schedule_tag_name TEXT, schedule_tag_group_id INTEGER, is_excuse INTEGER);
		CREATE TABLE evr.RuleSets (RuleSetId INTEGER PRIMARY KEY AUTOINCREMENT, Version INTEGER NOT NULL,
			EffectiveDate TEXT NOT NULL, GraceMinutes INTEGER NOT NULL CHECK (GraceMinutes >= 0),
			SettlementDays INTEGER NOT NULL CHECK (SettlementDays >= 0), ScoreWeightPercent TEXT NOT NULL,
			DraftOnSameLevelOccurrence INTEGER NOT NULL DEFAULT 0, IsActive INTEGER NOT NULL DEFAULT 1,
			CreatedBy INTEGER NOT NULL, CreatedAt TEXT NOT NULL,
			CONSTRAINT UQ_RuleSets_Version UNIQUE (Version));
		CREATE TABLE evr.RuleLevels (RuleLevelId INTEGER PRIMARY KEY AUTOINCREMENT,
			RuleSetId INTEGER NOT NULL REFERENCES RuleSets (RuleSetId), Level INTEGER NOT NULL CHECK (Level >= 1),
			MinAbsences INTEGER, MinLateCount INTEGER, MinLateMinutesExclusive INTEGER, ScorePercent TEXT,
			SanctionName TEXT NOT NULL, CertificationEffectText TEXT,
			CONSTRAINT UQ_RuleLevels_RuleSet_Level UNIQUE (RuleSetId, Level));
		CREATE TABLE evr.DepartmentRuleSetMap (MapId INTEGER PRIMARY KEY AUTOINCREMENT, DepartmentId INTEGER NOT NULL,
			RuleSetId INTEGER NOT NULL REFERENCES RuleSets (RuleSetId),
			CONSTRAINT UQ_DepartmentRuleSetMap_Department_RuleSet UNIQUE (DepartmentId, RuleSetId));
		CREATE TABLE evr.DetectionRuns (DetectionRunId INTEGER PRIMARY KEY AUTOINCREMENT,
			TriggerType TEXT NOT NULL CHECK (TriggerType IN ('Manual', 'Scheduled')), RangeStart TEXT NOT NULL,
			RangeEnd TEXT NOT NULL, DepartmentId INTEGER, TeamId INTEGER,
			Status TEXT NOT NULL CHECK (Status IN ('Running', 'Completed', 'CompletedWithErrors', 'Failed')),
			StartedBy INTEGER, StartedAt TEXT NOT NULL, FinishedAt TEXT,
			TraineesProcessed INTEGER NOT NULL DEFAULT 0, TraineesFinalised INTEGER NOT NULL DEFAULT 0,
			EventsCreated INTEGER NOT NULL DEFAULT 0, EventsFlagged INTEGER NOT NULL DEFAULT 0,
			EventsWithdrawn INTEGER NOT NULL DEFAULT 0, DraftsCreated INTEGER NOT NULL DEFAULT 0,
			DraftsUpdated INTEGER NOT NULL DEFAULT 0, DraftsRemoved INTEGER NOT NULL DEFAULT 0,
			DraftsSuperseded INTEGER NOT NULL DEFAULT 0, ErrorsJson TEXT,
			CHECK (RangeEnd >= RangeStart));
		CREATE UNIQUE INDEX evr.UX_DetectionRuns_SingleRunning ON DetectionRuns (Status) WHERE Status = 'Running';
		CREATE TABLE evr.Enrolments (EnrolmentId INTEGER PRIMARY KEY AUTOINCREMENT, EmployeeId INTEGER NOT NULL,
			WindowStart TEXT NOT NULL, WindowEnd TEXT NOT NULL, PeriodEndDate TEXT, EndReason TEXT,
			RuleSetId INTEGER NOT NULL REFERENCES RuleSets (RuleSetId),
			Source TEXT NOT NULL CHECK (Source IN ('Auto', 'Manual')),
			Status TEXT NOT NULL CHECK (Status IN ('Active', 'Excluded', 'Completed')), Reason TEXT,
			CreatedBy INTEGER NOT NULL, CreatedAt TEXT NOT NULL, UpdatedBy INTEGER, UpdatedAt TEXT,
			CONSTRAINT UQ_Enrolments_Employee_WindowStart UNIQUE (EmployeeId, WindowStart),
			CHECK (WindowEnd >= WindowStart));
		CREATE TABLE evr.TraineeStatuses (EnrolmentId INTEGER PRIMARY KEY REFERENCES Enrolments (EnrolmentId),
			AbsenceCount INTEGER NOT NULL, LateCount INTEGER NOT NULL, LateMinutesTotal INTEGER NOT NULL,
			CurrentLevel INTEGER NOT NULL, HighestLevelReached INTEGER NOT NULL, ScorePercent TEXT, ScorePoints TEXT,
			EvaluatedThroughDate TEXT, LastRunId INTEGER REFERENCES DetectionRuns (DetectionRunId), LastEvaluatedAt TEXT,
			CHECK (AbsenceCount >= 0 AND LateCount >= 0 AND LateMinutesTotal >= 0));
		CREATE TABLE evr.TraineeRemarks (TraineeRemarkId INTEGER PRIMARY KEY AUTOINCREMENT,
			EnrolmentId INTEGER NOT NULL REFERENCES Enrolments (EnrolmentId), Remark TEXT NOT NULL,
			CreatedBy INTEGER NOT NULL, CreatedByName TEXT, CreatedAt TEXT NOT NULL);
		CREATE TABLE evr.Occurrences (OccurrenceId INTEGER PRIMARY KEY AUTOINCREMENT,
			EnrolmentId INTEGER NOT NULL REFERENCES Enrolments (EnrolmentId), ShiftDate TEXT NOT NULL, MnlShiftDate TEXT,
			SourceAttendanceLogId INTEGER NOT NULL, ScheduleTagId INTEGER,
			OccurrenceType TEXT NOT NULL CHECK (OccurrenceType IN ('Absence', 'Late')), EffectiveStart TEXT,
			ActualClockIn TEXT, MinutesLate INTEGER CHECK (MinutesLate IS NULL OR MinutesLate >= 0),
			CounterSequence INTEGER NOT NULL, LastDetectedRunId INTEGER NOT NULL REFERENCES DetectionRuns (DetectionRunId),
			CONSTRAINT UQ_Occurrences_Enrolment_ShiftDate UNIQUE (EnrolmentId, ShiftDate));
		CREATE TABLE evr.LevelEvents (LevelEventId INTEGER PRIMARY KEY AUTOINCREMENT,
			EnrolmentId INTEGER NOT NULL REFERENCES Enrolments (EnrolmentId), Level INTEGER NOT NULL,
			PreviousLevel INTEGER NOT NULL, SkippedLevels TEXT, TriggerCounters TEXT NOT NULL, AbsenceCount INTEGER NOT NULL,
			LateCount INTEGER NOT NULL, LateMinutesTotal INTEGER NOT NULL, OccurrenceDatesJson TEXT NOT NULL,
			Status TEXT NOT NULL CHECK (Status IN ('Pending', 'Consumed', 'NeedsReview', 'Withdrawn')),
			ConsumedByReportId INTEGER, DetectedRunId INTEGER NOT NULL REFERENCES DetectionRuns (DetectionRunId),
			AlertSentAt TEXT, CreatedAt TEXT NOT NULL, UpdatedAt TEXT);
		CREATE UNIQUE INDEX evr.UX_LevelEvents_Enrolment_Level_Live ON LevelEvents (EnrolmentId, Level) WHERE Status <> 'Withdrawn';
		CREATE TABLE evr.Reports (ReportId INTEGER PRIMARY KEY AUTOINCREMENT,
			EnrolmentId INTEGER NOT NULL REFERENCES Enrolments (EnrolmentId),
			LevelEventId INTEGER REFERENCES LevelEvents (LevelEventId), ReferenceCode TEXT NOT NULL, EmployeeId INTEGER NOT NULL,
			EmployeePosition TEXT, DepartmentName TEXT, TeamName TEXT, Level INTEGER NOT NULL, PreviousLevel INTEGER NOT NULL,
			SkippedLevels TEXT, SupersededLevels TEXT, TriggerCounters TEXT NOT NULL, AbsenceCount INTEGER NOT NULL,
			LateCount INTEGER NOT NULL, LateMinutesTotal INTEGER NOT NULL, ScorePercent TEXT, ScorePoints TEXT,
			OccurrenceDatesJson TEXT NOT NULL, SanctionName TEXT NOT NULL, PolicyBasis TEXT NOT NULL, SanctionOverride TEXT,
			PolicyBasisOverride TEXT, OverrideReason TEXT, IsManual INTEGER NOT NULL DEFAULT 0, ManualJustification TEXT,
			Status TEXT NOT NULL CHECK (Status IN ('Draft Ready', 'Approved', 'Issued', 'Signed', 'Cancelled')),
			NeedsReview INTEGER NOT NULL DEFAULT 0, ReviewedAt TEXT, IssuedDate TEXT, ApprovedBy INTEGER, ApprovedAt TEXT,
			CancelledBy INTEGER, CancelledAt TEXT, CancelReason TEXT,
			MemoStatus TEXT NOT NULL DEFAULT 'None' CHECK (MemoStatus IN ('None', 'Generated', 'Failed')),
			MemoPdfPath TEXT, MemoDocxPath TEXT, MemoError TEXT, CreatedBy INTEGER NOT NULL, CreatedAt TEXT NOT NULL,
			UpdatedBy INTEGER, UpdatedAt TEXT, RowVersion BLOB NOT NULL DEFAULT (randomblob(8)),
			CONSTRAINT UQ_Reports_ReferenceCode UNIQUE (ReferenceCode));
		CREATE UNIQUE INDEX evr.UX_Reports_LevelEventId ON Reports (LevelEventId) WHERE LevelEventId IS NOT NULL;
		CREATE TABLE evr.SigningRequests (SigningRequestId INTEGER PRIMARY KEY AUTOINCREMENT,
			ReportId INTEGER NOT NULL REFERENCES Reports (ReportId), HeadEmployeeId INTEGER NOT NULL, HeadName TEXT NOT NULL,
			HeadEmail TEXT NOT NULL, CcEmails TEXT,
			Status TEXT NOT NULL CHECK (Status IN ('Active', 'Completed', 'Voided')), SentBy INTEGER NOT NULL,
			SentAt TEXT NOT NULL, LastSentAt TEXT NOT NULL, CompletedAt TEXT, VoidedBy INTEGER, VoidedAt TEXT, VoidReason TEXT,
			RowVersion BLOB NOT NULL DEFAULT (randomblob(8)));
		CREATE UNIQUE INDEX evr.UX_SigningRequests_Report_Active ON SigningRequests (ReportId) WHERE Status = 'Active';
		CREATE TABLE evr.ReportSignatures (ReportSignatureId INTEGER PRIMARY KEY AUTOINCREMENT,
			ReportId INTEGER NOT NULL REFERENCES Reports (ReportId), SigningRequestId INTEGER REFERENCES SigningRequests (SigningRequestId),
			Role TEXT NOT NULL CHECK (Role IN ('Approver', 'Head', 'Trainee')), SignedBy INTEGER, SignerName TEXT NOT NULL,
			Signature TEXT NOT NULL, SignedAt TEXT NOT NULL, Comment TEXT,
			CONSTRAINT UQ_ReportSignatures_Report_Role UNIQUE (ReportId, Role));
		CREATE TABLE evr.ReportNotes (ReportNoteId INTEGER PRIMARY KEY AUTOINCREMENT,
			ReportId INTEGER NOT NULL REFERENCES Reports (ReportId), Note TEXT NOT NULL, CreatedBy INTEGER NOT NULL,
			CreatedAt TEXT NOT NULL);
		CREATE TABLE evr.CertificationSummaries (CertificationSummaryId INTEGER PRIMARY KEY AUTOINCREMENT,
			EnrolmentId INTEGER NOT NULL REFERENCES Enrolments (EnrolmentId), EmployeeId INTEGER NOT NULL, Eid TEXT,
			TraineeName TEXT NOT NULL, Position TEXT, DepartmentId INTEGER NOT NULL, DepartmentName TEXT, TeamId INTEGER,
			TeamName TEXT, WindowStart TEXT NOT NULL, WindowEnd TEXT NOT NULL, PeriodEnd TEXT NOT NULL,
			EndType TEXT NOT NULL CHECK (EndType IN ('Completed', 'Ended early')), EndReason TEXT,
			RuleSetId INTEGER NOT NULL REFERENCES RuleSets (RuleSetId), RuleSetVersion INTEGER NOT NULL,
			FinalLevel INTEGER NOT NULL, SanctionName TEXT, ScorePercent TEXT, ScorePoints TEXT,
			AbsenceCount INTEGER NOT NULL, LateCount INTEGER NOT NULL, LateMinutesTotal INTEGER NOT NULL, TriggerCounters TEXT,
			EvaluatedThrough TEXT NOT NULL, FinalisedAt TEXT NOT NULL, FinalisedRunId INTEGER REFERENCES DetectionRuns (DetectionRunId),
			RecomputeCount INTEGER NOT NULL DEFAULT 0, LastRecomputedBy INTEGER, LastRecomputedAt TEXT, LastRecomputeReason TEXT,
			RowVersion BLOB NOT NULL DEFAULT (randomblob(8)),
			CONSTRAINT UQ_CertificationSummaries_EnrolmentId UNIQUE (EnrolmentId));
		CREATE TABLE evr.Histories (HistoryId INTEGER PRIMARY KEY AUTOINCREMENT, EntityType TEXT NOT NULL,
			EntityId INTEGER NOT NULL, Action TEXT NOT NULL, Detail TEXT, PerformedBy INTEGER, PerformedAt TEXT NOT NULL);
		""";
}

/// <summary>The shared application settings as a dictionary (<c>EvrLevel4AlertRecipients</c>, ruling R4).</summary>
public sealed class FakeSettings : IApplicationSettingsService
{
	public Dictionary<string, string?> Values { get; } = new(StringComparer.OrdinalIgnoreCase);

	public string? GetValue(string name) => Values.GetValueOrDefault(name);

	public string GetRequiredValue(string name) =>
		GetValue(name) ?? throw new InvalidOperationException($"Setting {name} is missing.");
}
