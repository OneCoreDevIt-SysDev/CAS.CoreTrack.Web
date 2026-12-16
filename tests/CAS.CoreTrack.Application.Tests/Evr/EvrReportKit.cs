using System.Globalization;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Application.Tests.Documents;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// Task 2c seeding on top of <see cref="EvrDb"/>: EVRs in any state written straight to evr.Reports (with their
/// enrolment, level event, signatures and signing requests), and CoreTrack logins (app.CombinedUserInformationView +
/// app.UserAccess) for everyone, so a send's head and trainee pass the precheck.
/// </summary>
public static class EvrReportKit
{
	public const string Om = AccessTypeCodes.OperationsManager;
	public const string Bpm = AccessTypeCodes.BusinessProcessManager;

	/// <summary>A valid signature image (a 1x1 PNG data URL).</summary>
	public static readonly string Signature = SignatureImageTestData();

	private static string SignatureData => Signature;

	public static EvrDb Create()
	{
		var db = new EvrDb();
		db.Db.Exec("""
			CREATE TABLE app.CombinedUserInformationView (user_id INTEGER, user_email TEXT, user_type INTEGER,
				is_active INTEGER, is_lock_out INTEGER, login_attemps INTEGER, user_reference_id INTEGER,
				first_name TEXT, last_name TEXT, DepartmentId INTEGER);
			CREATE TABLE app.UserAccessTypes (UserAccessTypeId INTEGER PRIMARY KEY, AccessTypeCode TEXT NOT NULL UNIQUE,
				AccessTypeName TEXT NOT NULL, DisplayOrder INTEGER, IsActive INTEGER NOT NULL DEFAULT 1,
				CreatedBy INTEGER, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, UpdatedBy INTEGER, UpdatedAt TEXT);
			CREATE TABLE app.UserAccess (UserAccessId INTEGER PRIMARY KEY, UserId INTEGER NOT NULL,
				UserAccessTypeId INTEGER NOT NULL, IsActive INTEGER NOT NULL DEFAULT 1,
				CreatedBy INTEGER, CreatedAt TEXT NOT NULL DEFAULT CURRENT_TIMESTAMP, UpdatedBy INTEGER, UpdatedAt TEXT,
				UNIQUE (UserId, UserAccessTypeId));
			INSERT INTO app.UserAccessTypes (UserAccessTypeId, AccessTypeCode, AccessTypeName) VALUES (1, 'AGENT', 'Agent');
			""");
		foreach (var id in new[] { EvrDb.Admin, EvrDb.TlA, EvrDb.TlB, EvrDb.Hr, EvrDb.Trainee, EvrDb.Trainee2, EvrDb.OtherTeamTrainee })
			db.Login(id);
		return db;
	}

	/// <summary>An active employee login (user id = 1000 + employee id) with one active grant.</summary>
	public static void Login(this EvrDb db, int employeeId, bool active = true)
	{
		var userId = 1000 + employeeId;
		db.Db.Exec($"INSERT INTO app.CombinedUserInformationView VALUES ({userId}, 'u{employeeId}@login.test', 1, {(active ? 1 : 0)}, 0, 0, " +
			$"{employeeId}, 'First{employeeId}', 'Last{employeeId}', NULL)");
		db.Db.Exec($"INSERT INTO app.UserAccess (UserId, UserAccessTypeId) VALUES ({userId}, 1)");
	}

	/// <summary>The trainee's enrolment (created once: window 2026-11-02 to 2027-01-30, rule set 1, Active).</summary>
	public static int Enrolment(this EvrDb db, int employeeId, string status = "Active")
	{
		if (db.Scalar($"SELECT COUNT(*) FROM evr.Enrolments WHERE EmployeeId = {employeeId}") == 0)
			db.Db.Exec("INSERT INTO evr.Enrolments (EmployeeId, WindowStart, WindowEnd, RuleSetId, Source, Status, CreatedBy, CreatedAt) " +
				$"VALUES ({employeeId}, '2026-11-02', '2027-01-30', 1, 'Auto', '{status}', 1, '2026-11-02 00:00:00')");
		return db.EnrolmentOf(employeeId);
	}

	private static int _sequence;

	/// <summary>
	/// An EVR in <paramref name="status"/> about <paramref name="employeeId"/>. Approved and later carry the Approver
	/// signature and an EVR- code; Issued carries the issue date and memo Generated; Signed adds a Completed request with
	/// the head (TlA) and trainee signatures; Cancelled from Issued.
	/// </summary>
	public static int Report(this EvrDb db, int employeeId, string status, string? code = null, bool needsReview = false,
		string? memoStatus = null, int? levelEventId = null, int level = 1)
	{
		var enrolmentId = db.Enrolment(employeeId);
		var seq = Interlocked.Increment(ref _sequence) + 100;
		code ??= status == EvrReportStatus.DraftReady ? $"DRAFT-2026-{seq:D4}" : $"EVR-2026-{seq:D4}";
		var approved = status != EvrReportStatus.DraftReady;
		var issued = status is EvrReportStatus.Issued or EvrReportStatus.Signed or EvrReportStatus.Cancelled;
		memoStatus ??= approved ? EvrMemoStatus.Generated : EvrMemoStatus.None;
		db.Db.Exec("INSERT INTO evr.Reports (EnrolmentId, LevelEventId, ReferenceCode, EmployeeId, EmployeePosition, DepartmentName, TeamName, " +
			"Level, PreviousLevel, TriggerCounters, AbsenceCount, LateCount, LateMinutesTotal, OccurrenceDatesJson, SanctionName, PolicyBasis, " +
			"Status, NeedsReview, IssuedDate, ApprovedBy, ApprovedAt, CancelledBy, CancelledAt, CancelReason, MemoStatus, CreatedBy, CreatedAt) VALUES " +
			$"({enrolmentId}, {N(levelEventId)}, '{code}', {employeeId}, 'Position{employeeId}', 'Department', 'RosterAlpha', {level}, {level - 1}, " +
			"'Absences', 1, 0, 0, '[{\"date\":\"2026-11-20\",\"type\":\"Absence\"}]', 'Verbal Warning', 'OPS Training EVR Policy — Level 1', " +
			$"'{status}', {(needsReview ? 1 : 0)}, {(issued ? "'2026-12-01'" : "NULL")}, {(approved ? "1" : "NULL")}, " +
			$"{(approved ? "'2026-12-01 09:00:00'" : "NULL")}, {(status == EvrReportStatus.Cancelled ? "1, '2026-12-02 09:00:00', 'Seeded'" : "NULL, NULL, NULL")}, " +
			$"'{memoStatus}', 1, '2026-12-01 08:00:00')");
		var reportId = (int)db.Scalar("SELECT MAX(ReportId) FROM evr.Reports");
		if (approved) db.Sign(reportId, EvrSignatureRole.Approver, EvrDb.Admin);
		if (status == EvrReportStatus.Signed)
		{
			var requestId = db.Request(reportId, EvrDb.TlA, EvrSigningRequestStatus.Completed);
			db.Sign(reportId, EvrSignatureRole.Head, EvrDb.TlA, requestId);
			db.Sign(reportId, EvrSignatureRole.Trainee, employeeId, requestId);
		}
		return reportId;
	}

	/// <summary>A level event of the trainee's enrolment.</summary>
	public static int LevelEvent(this EvrDb db, int employeeId, int level, string status)
	{
		var enrolmentId = db.Enrolment(employeeId);
		if (db.Scalar("SELECT COUNT(*) FROM evr.DetectionRuns") == 0)
			db.Db.Exec("INSERT INTO evr.DetectionRuns (TriggerType, RangeStart, RangeEnd, Status, StartedAt) VALUES " +
				"('Manual', '2026-11-02', '2026-12-01', 'Completed', '2026-12-02 00:00:00')");
		db.Db.Exec("INSERT INTO evr.LevelEvents (EnrolmentId, Level, PreviousLevel, TriggerCounters, AbsenceCount, LateCount, LateMinutesTotal, " +
			$"OccurrenceDatesJson, Status, DetectedRunId, CreatedAt) VALUES ({enrolmentId}, {level}, {level - 1}, 'Absences', 1, 0, 0, '[]', " +
			$"'{status}', (SELECT MIN(DetectionRunId) FROM evr.DetectionRuns), '2026-12-02 00:00:00')");
		return (int)db.Scalar("SELECT MAX(LevelEventId) FROM evr.LevelEvents");
	}

	/// <summary>A signing request naming <paramref name="headId"/>.</summary>
	public static int Request(this EvrDb db, int reportId, int headId, string status = EvrSigningRequestStatus.Active)
	{
		db.Db.Exec("INSERT INTO evr.SigningRequests (ReportId, HeadEmployeeId, HeadName, HeadEmail, Status, SentBy, SentAt, LastSentAt) VALUES " +
			$"({reportId}, {headId}, 'First{headId} Last{headId}', 'e{headId}@corp.test', '{status}', 1, '2026-12-02 09:00:00', '2026-12-02 09:00:00')");
		return (int)db.Scalar("SELECT MAX(SigningRequestId) FROM evr.SigningRequests");
	}

	public static void Sign(this EvrDb db, int reportId, string role, int signedBy, int? requestId = null) =>
		db.Db.Exec("INSERT INTO evr.ReportSignatures (ReportId, SigningRequestId, Role, SignedBy, SignerName, Signature, SignedAt) VALUES " +
			$"({reportId}, {N(requestId)}, '{role}', {signedBy}, 'First{signedBy} Last{signedBy}', '{SignatureData}', '2026-12-02 10:00:00')");

	public static string? Status(this EvrDb db, int reportId) => db.Text($"SELECT Status FROM evr.Reports WHERE ReportId = {reportId}");

	public static string? Code(this EvrDb db, int reportId) => db.Text($"SELECT ReferenceCode FROM evr.Reports WHERE ReportId = {reportId}");

	private static string N(int? v) => v is { } x ? x.ToString(CultureInfo.InvariantCulture) : "NULL";

	private static string SignatureImageTestData() => QuestPdfRendererTests.Png;
}
