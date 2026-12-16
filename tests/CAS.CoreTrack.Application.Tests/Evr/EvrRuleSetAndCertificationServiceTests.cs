using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Evr;
using static CAS.CoreTrack.Application.Tests.Evr.EvrDb;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>Rule set versions (BR-EVR-006) and the Certification Summary (list, detail, recompute) through their services.</summary>
public sealed class EvrRuleSetAndCertificationServiceTests : IDisposable
{
	private readonly EvrDb _db = new();

	public void Dispose() => _db.Dispose();

	private static CreateEvrRuleSetRequest V2(DateOnly effective) => new()
	{
		EffectiveDate = effective,
		GraceMinutes = 5,
		SettlementDays = 3,
		ScoreWeightPercent = 40m,
		Levels =
		[
			new() { Level = 1, MinAbsences = 1, MinLateCount = 2, MinLateMinutesExclusive = 10, ScorePercent = 100m, SanctionName = "Verbal Warning" },
			new() { Level = 2, MinAbsences = 2, MinLateCount = 4, MinLateMinutesExclusive = 60, ScorePercent = 90m, SanctionName = "Written Warning" },
			new() { Level = 3, MinAbsences = 3, MinLateCount = 7, MinLateMinutesExclusive = 120, ScorePercent = 80m, SanctionName = "Final Written Warning" },
			new() { Level = 4, MinAbsences = 5, MinLateCount = 10, MinLateMinutesExclusive = 180, SanctionName = "End of Probationary Employment / Non-Certification" }
		]
	};

	// ---- BR-EVR-006 ----------------------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_006_Create_AddsTheNextVersion_AndNeverTouchesAnEnrolment()
	{
		_db.Absent(Trainee, new DateOnly(2026, 11, 10));
		await _db.RunAsync();

		var created = (await _db.As<IEvrRuleSetService, EvrRuleSetDto>(Admin, async s => (await s.CreateAsync(V2(_db.Today))).Data!));

		Assert.Equal((2, 5, 3, 4), (created.Version, created.GraceMinutes, created.SettlementDays, created.Levels.Count));
		Assert.Equal("2026-12-03 10:00:00|1", _db.Text($"SELECT CreatedAt || '|' || CreatedBy FROM evr.RuleSets WHERE RuleSetId = {created.RuleSetId}"));
		Assert.Equal(1, _db.Scalar($"SELECT RuleSetId FROM evr.Enrolments WHERE EmployeeId = {Trainee}"));
		var all = await _db.As<IEvrRuleSetService, List<EvrRuleSetDto>>(Hr, async s => (await s.GetAllAsync()).Data!);
		Assert.Equal([2, 1], all.Select(r => r.Version));
		// Effective today and global: the active set is now version 2.
		Assert.Equal(2, (await _db.As<IEvrRuleSetService, EvrRuleSetDto>(Admin, async s => (await s.GetActiveAsync()).Data!)).Version);
	}

	[Fact]
	public async Task BR_EVR_006_Create_InvalidSet_IsA400_WithEveryError()
	{
		var invalid = V2(_db.Today.AddDays(-1)) with { ScoreWeightPercent = 0m };

		var refused = await Assert.ThrowsAsync<ValidationException>(() =>
			_db.As<IEvrRuleSetService, EvrRuleSetDto>(Admin, async s => (await s.CreateAsync(invalid)).Data!));

		var errors = refused.Errors.Single().Value;
		Assert.Contains("Effective date cannot be in the past.", errors);
		Assert.Contains("Score weight must be above 0 and at most 100.", errors);
		Assert.Equal(1, _db.Count("RuleSets"));
	}

	[Fact]
	public async Task BR_EVR_006_Create_TeamLead_Is403()
	{
		await Assert.ThrowsAsync<ForbiddenException>(() =>
			_db.As<IEvrRuleSetService, EvrRuleSetDto>(TlA, async s => (await s.CreateAsync(V2(_db.Today))).Data!));
	}

	[Fact]
	public async Task BR_EVR_006_GetAll_ShowsTheCampaignMap()
	{
		_db.RuleSet(2, version: 2, effective: new DateOnly(2026, 7, 1), settlementDays: 2, (1, 2, 1, 0, "100.00", "Coaching"));
		_db.MapRuleSet(19, 2);

		var all = await _db.As<IEvrRuleSetService, List<EvrRuleSetDto>>(Admin, async s => (await s.GetAllAsync()).Data!);

		Assert.Equal([19], all.Single(r => r.Version == 2).DepartmentIds);
		Assert.Empty(all.Single(r => r.Version == 1).DepartmentIds);
	}

	// ---- Certification summary -------------------------------------------------------------------------------------

	private async Task<int> FinalisedAsync()
	{
		_db.Absent(Trainee, new DateOnly(2026, 11, 10));
		await _db.RunAsync();
		_db.SetNow(new DateTime(2027, 2, 1, 8, 0, 0));
		await _db.RunAsync(to: new DateOnly(2027, 2, 1));
		return _db.EnrolmentOf(Trainee);
	}

	[Fact]
	public async Task Certification_List_ScopesByTeam_AndShowsFrozenRows()
	{
		var enrolment = await FinalisedAsync();

		var admin = await _db.As<IEvrCertificationService, List<EvrCertificationRowDto>>(Admin, async s => (await s.ListAsync(new EvrCertificationFilter())).Data!);
		var tlB = await _db.As<IEvrCertificationService, List<EvrCertificationRowDto>>(TlB, async s => (await s.ListAsync(new EvrCertificationFilter())).Data!);
		var agent = await _db.As<IEvrCertificationService, List<EvrCertificationRowDto>>(Trainee, async s => (await s.ListAsync(new EvrCertificationFilter())).Data!);

		Assert.Equal(3, admin.Count);
		var row = admin.Single(r => r.EnrolmentId == enrolment);
		Assert.Equal((true, "Completed", 1, "Verbal Warning", 0, 1), (row.IsFinalised, row.EndType, row.FinalLevel, row.SanctionName, row.EvrsIssued, row.EvrsOpen));
		Assert.Equal([OtherTeamTrainee], tlB.Select(r => r.EmployeeId));
		Assert.Empty(agent);
	}

	[Fact]
	public async Task Certification_Get_OutOfScope404_AndNotFinalised404()
	{
		_db.Absent(Trainee, new DateOnly(2026, 11, 10));
		await _db.RunAsync();
		var enrolment = _db.EnrolmentOf(Trainee);

		await Assert.ThrowsAsync<NotFoundException>(() =>
			_db.As<IEvrCertificationService, EvrCertificationDetailDto>(Admin, async s => (await s.GetAsync(enrolment)).Data!));
		await Assert.ThrowsAsync<NotFoundException>(() =>
			_db.As<IEvrCertificationService, EvrCertificationDetailDto>(TlB, async s => (await s.GetAsync(enrolment)).Data!));
	}

	[Fact]
	public async Task BR_EVR_006_Recompute_ReevaluatesWithTheEnrolmentsRuleSet_AndRecordsWhy()
	{
		var enrolment = await FinalisedAsync();
		_db.Absent(Trainee, new DateOnly(2026, 11, 20)); // a late HRIS correction

		var detail = await _db.As<IEvrCertificationService, EvrCertificationDetailDto>(Admin,
			async s => (await s.RecomputeAsync(enrolment, new RecomputeEvrCertificationRequest { Reason = " HRIS correction " })).Data!);

		Assert.Equal((2, 2, "Written Warning", 1, "HRIS correction"), (detail.FinalLevel, detail.AbsenceCount, detail.SanctionName, detail.RecomputeCount, detail.LastRecomputeReason));
		Assert.Equal("2027-02-01 08:00:00|1", _db.Text($"SELECT LastRecomputedAt || '|' || LastRecomputedBy FROM evr.CertificationSummaries WHERE EnrolmentId = {enrolment}"));
		Assert.Contains(detail.History, h => h.Action == "SummaryRecomputed");
		Assert.Contains(detail.History, h => h.Action == "Finalised");
	}

	[Fact]
	public async Task BR_EVR_006_Recompute_TeamLead_Is403()
	{
		var enrolment = await FinalisedAsync();

		await Assert.ThrowsAsync<ForbiddenException>(() => _db.As<IEvrCertificationService, EvrCertificationDetailDto>(TlA,
			async s => (await s.RecomputeAsync(enrolment, new RecomputeEvrCertificationRequest { Reason = "r" })).Data!));
	}

	// BR-EVR-006 (Task 2b fix round 1): the level texts are bounded by their columns, a 400 on the field.
	[Fact]
	public void BR_EVR_006_Create_OverlongLevelTexts_AreRefusedOnTheField()
	{
		var request = V2(_db.Today);
		var levels = request.Levels!.ToList();
		levels[0] = levels[0] with { SanctionName = new string('s', 201) };
		levels[1] = levels[1] with { CertificationEffectText = new string('c', 1001) };

		var result = new CreateEvrRuleSetRequestValidator().Validate(request with { Levels = levels });

		Assert.Equal(
			["Levels[0].SanctionName", "Levels[1].CertificationEffectText"],
			result.Errors.Select(e => e.PropertyName).Order(StringComparer.Ordinal));
		Assert.True(new CreateEvrRuleSetRequestValidator().Validate(V2(_db.Today) with
		{
			Levels = [.. V2(_db.Today).Levels!.Select(l => l with { SanctionName = new string('s', 200), CertificationEffectText = new string('c', 1000) })]
		}).IsValid);
	}
}
