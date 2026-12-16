using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Evr;
using static CAS.CoreTrack.Application.Tests.Evr.EvrDb;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// The Tracker, Trainee Detail and the enrolment writes through <see cref="IEvrTraineeService"/>: record scope
/// (BR-EVR-001, ScopePolicies.Evr: out of scope = 404, ADR 0006), manual enrolment and reinstatement, removal as
/// Excluded (BR-EVR-008), extension and remarks.
/// </summary>
public sealed class EvrTraineeServiceTests : IDisposable
{
	private readonly EvrDb _db = new();

	public void Dispose() => _db.Dispose();

	private static DateOnly Nov(int day) => new(2026, 11, day);

	private Task<T> As<T>(int caller, Func<IEvrTraineeService, Task<T>> call, params string[] codes) =>
		_db.As(caller, call, codes);

	private async Task<int> DetectedAsync()
	{
		_db.Absent(Trainee, Nov(10));
		await _db.RunAsync();
		return _db.EnrolmentOf(Trainee);
	}

	// ---- BR-EVR-001: scope ------------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_001_Tracker_Admin_SeesEveryTrainee_WithLevelTiles()
	{
		await DetectedAsync();

		var tracker = (await As(Admin, s => s.GetTrackerAsync(new EvrTrackerFilter()))).Data!;

		Assert.Equal([Trainee, Trainee2, OtherTeamTrainee], tracker.Rows.Select(r => r.EmployeeId).Order());
		var row = tracker.Rows.Single(r => r.EmployeeId == Trainee);
		Assert.Equal((1, "Active", "RosterAlpha", "DRAFT-2026-0001", 32), (row.CurrentLevel, row.TrackerStatus, row.TeamName, row.LatestEvrReference, row.DayNumber));
		Assert.Equal(2, tracker.LevelTiles.Single(t => t.Level == 0).Count);
		Assert.Equal(1, tracker.LevelTiles.Single(t => t.Level == 1).Count);
	}

	[Fact]
	public async Task BR_EVR_001_Tracker_TeamLead_SeesTheirRosterTeamOnly()
	{
		await DetectedAsync();

		var rows = (await As(TlA, s => s.GetTrackerAsync(new EvrTrackerFilter()))).Data!.Rows;

		Assert.Equal([Trainee, Trainee2], rows.Select(r => r.EmployeeId).Order());
	}

	[Theory]
	[InlineData(Trainee)]
	[InlineData(OtherTeamTrainee)]
	public async Task BR_EVR_001_Agent_HasNoTracker_AndNoTraineeDetail(int agent)
	{
		var enrolment = await DetectedAsync();

		Assert.Empty((await As(agent, s => s.GetTrackerAsync(new EvrTrackerFilter()))).Data!.Rows);
		// Their own included: an Agent reads only their Issued/Signed EVRs (2c), never the Trainee Detail.
		await Assert.ThrowsAsync<NotFoundException>(() => As(agent, s => s.GetDetailAsync(enrolment)));
	}

	// R39 (SEC L2): a caller who reaches others does not see their own enrolment on the Tracker, Trainee Detail or
	// Certification Summary; their own EVRs reach them through My EVRs and the sign page once Issued.
	[Fact]
	public async Task BR_EVR_001_R39_ALeadDoesNotSeeTheirOwnEnrolment()
	{
		await DetectedAsync();
		var own = _db.Enrolment(TlA);

		var tracker = (await As(TlA, s => s.GetTrackerAsync(new EvrTrackerFilter { Status = EvrTrackerStatus.All }))).Data!.Rows;
		var certification = await _db.As<IEvrCertificationService, List<EvrCertificationRowDto>>(TlA, async s => (await s.ListAsync(new EvrCertificationFilter())).Data!);

		Assert.Equal([Trainee, Trainee2], tracker.Select(r => r.EmployeeId).Order());
		Assert.DoesNotContain(certification, r => r.EmployeeId == TlA);
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.GetDetailAsync(own)));
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlA, s => s.GetDaysAsync(own)));
		await Assert.ThrowsAsync<NotFoundException>(() =>
			_db.As<IEvrCertificationService, EvrCertificationDetailDto>(TlA, async s => (await s.GetAsync(own)).Data!));
		// Admin sees the lead's enrolment as any other.
		Assert.Contains((await As(Admin, s => s.GetTrackerAsync(new EvrTrackerFilter { Status = EvrTrackerStatus.All }))).Data!.Rows, r => r.EmployeeId == TlA);
		Assert.NotNull((await As(Admin, s => s.GetDetailAsync(own))).Data);
	}

	[Fact]
	public async Task BR_EVR_001_TeamLeadOutsideTheTeam_Gets404()
	{
		var enrolment = await DetectedAsync();

		await Assert.ThrowsAsync<NotFoundException>(() => As(TlB, s => s.GetDetailAsync(enrolment)));
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlB, s => s.GetDaysAsync(enrolment)));
		await Assert.ThrowsAsync<NotFoundException>(() => As(TlB, s => s.AddRemarkAsync(enrolment, new AddEvrRemarkRequest { Remark = "x" })));
		Assert.NotNull((await As(TlA, s => s.GetDetailAsync(enrolment))).Data);
	}

	// HR holds no evr.* grant (open question (bm)); ScopePolicies.Evr keeps HR at None and read-only, so even a
	// mis-granted HR caller sees nothing and writes nothing.
	[Fact]
	public async Task BR_EVR_001_Hr_IsReadOnly_AndOutOfScope()
	{
		var enrolment = await DetectedAsync();

		Assert.Empty((await As(Hr, s => s.GetTrackerAsync(new EvrTrackerFilter()))).Data!.Rows);
		await Assert.ThrowsAsync<NotFoundException>(() => As(Hr, s => s.GetDetailAsync(enrolment)));
		await Assert.ThrowsAsync<NotFoundException>(() => As(Hr, s => s.ExcludeAsync(enrolment, new ExcludeEvrTraineeRequest { Reason = "r" })));
		Assert.True(ScopePolicies.Evr.ReadOnlyTypes.Contains(AccessTypeCodes.HrPersonnel));
	}

	[Fact]
	public async Task BR_EVR_001_Detail_HasEventsReportsRemarksAndRules()
	{
		var enrolment = await DetectedAsync();
		await As(TlA, s => s.AddRemarkAsync(enrolment, new AddEvrRemarkRequest { Remark = "  Spoke with the trainee.  " }));

		var detail = (await As(Admin, s => s.GetDetailAsync(enrolment))).Data!;

		Assert.Equal(1, detail.RuleSetVersion);
		Assert.Equal(4, detail.Levels.Count);
		Assert.Equal(2, detail.NextAbsenceBound);
		var evt = Assert.Single(detail.Events);
		Assert.Equal((1, "Pending"), (evt.Level, evt.Status));
		var report = Assert.Single(detail.Reports);
		Assert.Equal(("DRAFT-2026-0001", "Verbal Warning", "Draft Ready"), (report.ReferenceCode, report.EffectiveSanction, report.Status));
		var remark = Assert.Single(detail.Remarks);
		Assert.Equal(("Spoke with the trainee.", TlA, "First2 Last2"), (remark.Remark, remark.CreatedBy, remark.CreatedByName));
		Assert.Null(detail.Certification);
	}

	[Fact]
	public async Task BR_EVR_003_Days_ClassifyTheWindowUpToToday()
	{
		var enrolment = await DetectedAsync();
		_db.Late(Trainee, new DateOnly(2026, 12, 2), 7);

		var days = (await As(Admin, s => s.GetDaysAsync(enrolment))).Data!;

		var absent = days.Single(d => d.ShiftDate == Nov(10));
		Assert.Equal(("Absence", true, true), (absent.Classification, absent.IsSettled, absent.Counted));
		// 2 December is after the cutoff (today minus 2 settlement days): shown, not settled, not counted.
		var late = days.Single(d => d.ShiftDate == new DateOnly(2026, 12, 2));
		Assert.Equal(("Late", false, false, 7), (late.Classification, late.IsSettled, late.Counted, late.MinutesLate));
	}

	// ---- Enrol (manual) and reinstate --------------------------------------------------------------------------

	[Fact]
	public async Task Enrol_Manual_CreatesAnActiveEnrolment()
	{
		var result = (await As(Admin, s => s.EnrolAsync(new EnrolEvrTraineeRequest { EmployeeId = Trainee, Reason = " Late hire " }))).Data!;

		Assert.False(result.Reinstated);
		Assert.Equal("Manual|Active|Late hire|2026-11-02|2027-01-30|1|1", _db.Text(
			"SELECT Source || '|' || Status || '|' || Reason || '|' || WindowStart || '|' || WindowEnd || '|' || RuleSetId || '|' || CreatedBy " +
			$"FROM evr.Enrolments WHERE EnrolmentId = {result.EnrolmentId}"));
		Assert.Equal(1, _db.Count("Histories", $"Action = 'Enrolled' AND EntityId = {result.EnrolmentId}"));
	}

	[Fact]
	public async Task BR_EVR_008_Enrol_AnExcludedStartDate_Reinstates()
	{
		var enrolment = await DetectedAsync();
		await As(Admin, s => s.ExcludeAsync(enrolment, new ExcludeEvrTraineeRequest { Reason = "Wrong person" }));

		var result = (await As(Admin, s => s.EnrolAsync(new EnrolEvrTraineeRequest { EmployeeId = Trainee, Reason = "Back" }))).Data!;

		Assert.Equal(new EvrEnrolmentResultDto(enrolment, true), result);
		Assert.Equal("Active|Manual", _db.Text($"SELECT Status || '|' || Source FROM evr.Enrolments WHERE EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Count("Histories", "Action = 'Reinstated'"));
	}

	[Fact]
	public async Task Enrol_AlreadyEnrolled_Answers409()
	{
		await DetectedAsync();

		var refused = await Assert.ThrowsAsync<ConflictException>(() =>
			As(Admin, s => s.EnrolAsync(new EnrolEvrTraineeRequest { EmployeeId = Trainee, Reason = "r" })));
		Assert.Equal("This employee already has an enrolment whose window overlaps that start date.", refused.Message);
	}

	[Fact]
	public async Task Enrol_NotAnOperationsEmployee_Answers409()
	{
		_db.Employee(Trainee, group: 9);

		await Assert.ThrowsAsync<ConflictException>(() =>
			As(Admin, s => s.EnrolAsync(new EnrolEvrTraineeRequest { EmployeeId = Trainee, Reason = "r" })));
		Assert.Equal(0, _db.Count("Enrolments"));
	}

	[Fact]
	public async Task Enrol_TheWindowHasEnded_Answers409()
	{
		await Assert.ThrowsAsync<ConflictException>(() => As(Admin, s => s.EnrolAsync(
			new EnrolEvrTraineeRequest { EmployeeId = Trainee, StartDate = new DateOnly(2026, 8, 1), Reason = "r" })));
	}

	[Fact]
	public async Task BR_ACC_004_Enrol_Yourself_Answers409()
	{
		await Assert.ThrowsAsync<ConflictException>(() =>
			As(Admin, s => s.EnrolAsync(new EnrolEvrTraineeRequest { EmployeeId = Admin, Reason = "r" })));
	}

	[Fact]
	public async Task BR_EVR_001_Enrol_TeamLead_InScopeButNoCreateRight_Answers409_OutOfTeam404()
	{
		await Assert.ThrowsAsync<ConflictException>(() =>
			As(TlA, s => s.EnrolAsync(new EnrolEvrTraineeRequest { EmployeeId = Trainee, Reason = "r" })));
		await Assert.ThrowsAsync<NotFoundException>(() =>
			As(TlA, s => s.EnrolAsync(new EnrolEvrTraineeRequest { EmployeeId = OtherTeamTrainee, Reason = "r" })));
	}

	// ---- BR-EVR-008: remove (Excluded) -------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_008_Exclude_SetsExcluded_AndWithdrawsPendingEvents()
	{
		var enrolment = await DetectedAsync();

		await As(Admin, s => s.ExcludeAsync(enrolment, new ExcludeEvrTraineeRequest { Reason = " Resigned " }));

		Assert.Equal("Excluded|Resigned", _db.Text($"SELECT Status || '|' || Reason FROM evr.Enrolments WHERE EnrolmentId = {enrolment}"));
		Assert.Equal("Withdrawn|2026-12-03 10:00:00", _db.Text($"SELECT Status || '|' || UpdatedAt FROM evr.LevelEvents WHERE EnrolmentId = {enrolment}"));
		Assert.Equal(1, _db.Count("Histories", $"Action = 'Excluded' AND EntityId = {enrolment}"));
		Assert.Equal(1, _db.Count("Enrolments", $"EnrolmentId = {enrolment}"));

		var again = await Assert.ThrowsAsync<ConflictException>(() =>
			As(Admin, s => s.ExcludeAsync(enrolment, new ExcludeEvrTraineeRequest { Reason = "r" })));
		Assert.Equal("Only an active trainee can be removed.", again.Message);
	}

	// ---- Extend ------------------------------------------------------------------------------------------------

	[Fact]
	public async Task Extend_MovesTheWindowEnd_AndRecordsWhoAndWhy()
	{
		var enrolment = await DetectedAsync();

		await As(Admin, s => s.ExtendAsync(enrolment, new ExtendEvrTraineeRequest { Days = 10, Reason = "Medical leave" }));

		Assert.Equal("2027-02-09", _db.Text($"SELECT WindowEnd FROM evr.Enrolments WHERE EnrolmentId = {enrolment}"));
		var extension = Assert.Single((await As(Admin, s => s.GetDetailAsync(enrolment))).Data!.Extensions);
		Assert.Equal((10, "Medical leave", new DateOnly(2027, 1, 30), new DateOnly(2027, 2, 9), Admin, "First1 Last1"),
			(extension.Days, extension.Reason, extension.PreviousEnd!.Value, extension.NewEnd!.Value, extension.PerformedBy!.Value, extension.PerformedByName));
	}

	[Fact]
	public async Task Extend_APeriodThatEndedEarly_Answers409()
	{
		var enrolment = await DetectedAsync();
		_db.Db.Exec($"UPDATE evr.Enrolments SET PeriodEndDate = '2026-12-01', EndReason = 'Inactive in HRIS' WHERE EnrolmentId = {enrolment}");

		var refused = await Assert.ThrowsAsync<ConflictException>(() =>
			As(Admin, s => s.ExtendAsync(enrolment, new ExtendEvrTraineeRequest { Days = 5, Reason = "r" })));
		Assert.Equal("This trainee's period ended early, so it cannot be extended.", refused.Message);
	}

	[Fact]
	public async Task Remark_CreatedAt_IsTheClock()
	{
		var enrolment = await DetectedAsync();

		var remark = (await As(TlA, s => s.AddRemarkAsync(enrolment, new AddEvrRemarkRequest { Remark = "Note" }))).Data!;

		Assert.Equal(ScorecardDbNow, remark.CreatedAt);
		Assert.Equal("2026-12-03 10:00:00", _db.Text("SELECT CreatedAt FROM evr.TraineeRemarks"));
	}

	private static readonly DateTime ScorecardDbNow = new(2026, 12, 3, 10, 0, 0);

	[Fact]
	public async Task Capabilities_FollowThePermissions()
	{
		await using var request = _db.Db.RequestWithPermissions(TlA, [EvrPermissions.View, EvrPermissions.Note]);
		var caps = (await Microsoft.Extensions.DependencyInjection.ServiceProviderServiceExtensions
			.GetRequiredService<IEvrTraineeService>(request.ServiceProvider).GetCapabilitiesAsync()).Data!;

		Assert.Equal((true, true, false, false), (caps.CanView, caps.CanNote, caps.CanEnrol, caps.CanDetect));
	}
}
