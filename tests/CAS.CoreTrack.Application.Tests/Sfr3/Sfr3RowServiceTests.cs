using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Application.Tests.Scorecard;
using static CAS.CoreTrack.Application.Common.Access.AccessTypeCodes;
using static CAS.CoreTrack.Application.Tests.Sfr3.Sfr3Xlsx;

namespace CAS.CoreTrack.Application.Tests.Sfr3;

/// <summary>The read-only lists (ruling R6, BR-SFR3-005/007), the unmatched list and the per-row link (BR-SFR3-004, R11).</summary>
public sealed class Sfr3RowServiceTests : IDisposable
{
	private readonly Sfr3Db _sfr3 = new();

	public void Dispose() => _sfr3.Dispose();

	private Task<T> Rows<T>(Func<ISfr3RowService, Task<T>> call, params string[] codes) => _sfr3.Rows(ScorecardDb.Admin, call, codes);

	// ---- link ----------------------------------------------------------------------------------

	[Fact]
	public async Task BR_SFR3_004_link_sets_the_employee_on_that_row_only_and_never_writes_the_roster()
	{
		await _sfr3.ImportAggregatesAsync(Aggregates(
			Aggregate("Unknown Person", "2026-05-01", 70m),
			Aggregate("Unknown Person", "2026-06-01", 72m)));
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Unknown Person", "2026-06-01", 72m)));
		var may = (int)_sfr3.Db.Scalar("SELECT AggregateId FROM sfr3.ScorecardAggregates WHERE Month = '2026-05-01'");
		var rosterBefore = _sfr3.Db.Scalar("SELECT COUNT(*) FROM app.EmployeeRosters WHERE UpdatedAt IS NULL");

		await Rows(s => s.LinkAsync(may, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Aggregates, EmployeeId = Sfr3Db.Linkable }));

		Assert.Equal(Sfr3Db.Linkable, _sfr3.Db.Scalar($"SELECT EmployeeId FROM sfr3.ScorecardAggregates WHERE AggregateId = {may}"));
		Assert.Equal(1, _sfr3.Count("ScorecardAggregates", "EmployeeId IS NULL"));
		Assert.Equal(1, _sfr3.Count("PerformanceMetrics", "EmployeeId IS NULL"));
		Assert.Equal(rosterBefore, _sfr3.Db.Scalar("SELECT COUNT(*) FROM app.EmployeeRosters WHERE UpdatedAt IS NULL"));
		Assert.Equal(0, _sfr3.Db.Scalar("SELECT COUNT(*) FROM app.EmployeeRosters WHERE EmployeeSystemName = 'Unknown Person'"));
	}

	[Fact]
	public async Task BR_SFR3_004_linking_a_row_to_yourself_is_refused_with_409()
	{
		// BR-ACC-004 spirit (ruling R25): the picker never lists the caller, and the endpoint now refuses it too.
		_sfr3.RosterName(ScorecardDb.Admin, "The Admin");
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Unknown Person", "2026-06-01", 72m)));
		var id = (int)_sfr3.Db.Scalar("SELECT MetricId FROM sfr3.PerformanceMetrics");

		var refused = await Assert.ThrowsAsync<ConflictException>(() => Rows(s =>
			s.LinkAsync(id, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Metrics, EmployeeId = ScorecardDb.Admin })));

		Assert.Equal(Sfr3RowService.SelfLinkMessage, refused.Message);
		Assert.Equal(1, _sfr3.Count("PerformanceMetrics", "EmployeeId IS NULL"));
	}

	[Fact]
	public async Task BR_SFR3_004_link_refuses_an_employee_not_on_the_active_roster_a_linked_row_and_an_unknown_id()
	{
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Unknown Person", "2026-06-01", 72m), Metric("Jane Doe", "2026-06-01", 80m)));
		var unknown = (int)_sfr3.Db.Scalar("SELECT MetricId FROM sfr3.PerformanceMetrics WHERE SystemName = 'Unknown Person'");
		var jane = (int)_sfr3.Db.Scalar("SELECT MetricId FROM sfr3.PerformanceMetrics WHERE SystemName = 'Jane Doe'");

		await Assert.ThrowsAsync<ConflictException>(() => Rows(s =>
			s.LinkAsync(unknown, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Metrics, EmployeeId = Sfr3Db.Retired })));
		await Assert.ThrowsAsync<ConflictException>(() => Rows(s =>
			s.LinkAsync(unknown, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Metrics, EmployeeId = 4242 })));
		await Assert.ThrowsAsync<ConflictException>(() => Rows(s =>
			s.LinkAsync(jane, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Metrics, EmployeeId = Sfr3Db.Linkable })));
		await Assert.ThrowsAsync<NotFoundException>(() => Rows(s =>
			s.LinkAsync(9999, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Metrics, EmployeeId = Sfr3Db.Linkable })));
		// The id names a metric row; as an aggregate it does not exist.
		await Assert.ThrowsAsync<NotFoundException>(() => Rows(s =>
			s.LinkAsync(unknown, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Aggregates, EmployeeId = Sfr3Db.Linkable })));

		Assert.Equal(1, _sfr3.Count("PerformanceMetrics", "EmployeeId IS NULL"));
	}

	[Fact]
	public async Task BR_SFR3_004_a_retired_copy_cannot_be_linked()
	{
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Unknown Person", "2026-06-01", 72m)));
		var old = (int)_sfr3.Db.Scalar("SELECT MetricId FROM sfr3.PerformanceMetrics");
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Unknown Person", "2026-06-01", 75m)));

		await Assert.ThrowsAsync<NotFoundException>(() => Rows(s =>
			s.LinkAsync(old, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Metrics, EmployeeId = Sfr3Db.Linkable })));
	}

	[Theory]
	[InlineData(TeamLead)]
	[InlineData(HrPersonnel)]
	public async Task BR_SFR3_001_a_caller_outside_admin_om_bpm_cannot_link_or_read(string code)
	{
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Unknown Person", "2026-06-01", 72m)));
		var id = (int)_sfr3.Db.Scalar("SELECT MetricId FROM sfr3.PerformanceMetrics");

		await Assert.ThrowsAsync<ForbiddenException>(() => Rows(s =>
			s.LinkAsync(id, new LinkSfr3RowRequest { Type = Sfr3RowTypes.Metrics, EmployeeId = Sfr3Db.Linkable }), code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rows(s => s.GetMetricsAsync(new Sfr3MetricTableRequest()), code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rows(s => s.GetAggregatesAsync(new Sfr3AggregateTableRequest()), code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rows(s => s.GetUnmatchedAsync(new Sfr3UnmatchedTableRequest()), code));
		Assert.Equal(1, _sfr3.Count("PerformanceMetrics", "EmployeeId IS NULL"));
	}

	// ---- the link's employee picker (ruling R18) ------------------------------------------------

	[Fact]
	public async Task R18_admin_gets_the_roster_cascade_for_the_link_never_themselves()
	{
		// The Admin is also rostered on RosterAlpha: the picker still never offers them (BR-ACC-004).
		_sfr3.Db.Roster(ScorecardDb.Admin, ScorecardDb.RosterAlpha, ScorecardDb.TlA);

		var departments = await Rows(async s => (await s.GetLinkDepartmentsAsync()).Data!);
		Assert.Equal([ScorecardDb.OtherDepartment, ScorecardDb.Sfr3Department], departments.Select(d => d.Id).Order());

		var units = await Rows(async s => (await s.GetLinkBusinessUnitsAsync(ScorecardDb.Sfr3Department)).Data!);
		Assert.Equal([ScorecardDb.RosterAlpha], units.Select(u => u.Id));

		// Every active roster member of the team the HRIS directory holds as active; the caller left out.
		var employees = await Rows(async s =>
			(await s.GetLinkEmployeesAsync(ScorecardDb.Sfr3Department, ScorecardDb.RosterAlpha)).Data!);
		Assert.Equal([ScorecardDb.Agent10, ScorecardDb.Agent11], employees.Select(e => e.Id));
		Assert.DoesNotContain(ScorecardDb.Admin, employees.Select(e => e.Id));
	}

	[Theory]
	[InlineData(OperationsManager)]
	[InlineData(BusinessProcessManager)]
	public async Task R18_om_and_bpm_reach_every_roster_team(string code)
	{
		var units = await _sfr3.Rows(ScorecardDb.TlA, async s => (await s.GetLinkBusinessUnitsAsync(ScorecardDb.OtherDepartment)).Data!, code);
		Assert.Equal([ScorecardDb.RosterBravo], units.Select(u => u.Id));
	}

	[Theory]
	[InlineData(TeamLead)]
	[InlineData(HrPersonnel)]
	[InlineData(Agent)]
	public async Task BR_SFR3_001_the_link_pickers_refuse_a_caller_outside_admin_om_bpm(string code)
	{
		// A Team Lead reaches RosterAlpha under every record policy; under SFR3 they are refused, not given an empty list.
		await Assert.ThrowsAsync<ForbiddenException>(() => _sfr3.Rows(ScorecardDb.TlA, s => s.GetLinkDepartmentsAsync(), code));
		await Assert.ThrowsAsync<ForbiddenException>(() =>
			_sfr3.Rows(ScorecardDb.TlA, s => s.GetLinkBusinessUnitsAsync(ScorecardDb.Sfr3Department), code));
		await Assert.ThrowsAsync<ForbiddenException>(() =>
			_sfr3.Rows(ScorecardDb.TlA, s => s.GetLinkEmployeesAsync(ScorecardDb.Sfr3Department, ScorecardDb.RosterAlpha), code));
	}

	// ---- unmatched -----------------------------------------------------------------------------

	[Fact]
	public async Task BR_SFR3_004_unmatched_lists_current_rows_without_an_employee_from_both_tables_with_their_type()
	{
		await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("Unknown A", "2026-05-01", 70m), Aggregate("Jane Doe", "2026-05-01", 70m)));
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Unknown M", "2026-06-01", 72m)));
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Unknown M", "2026-06-01", 73m))); // the 72 copy is retired

		var all = await Rows(async s => (await s.GetUnmatchedAsync(new Sfr3UnmatchedTableRequest())).Data!);

		Assert.Equal(2, all.RecordsTotal);
		Assert.Equal(
			[(Sfr3RowTypes.Metrics, "Unknown M", new DateOnly(2026, 6, 1), 73m), (Sfr3RowTypes.Aggregates, "Unknown A", new DateOnly(2026, 5, 1), 70m)],
			all.Data.Select(r => (r.Type, r.SystemName, r.Period, r.PerformanceScore!.Value)));

		var aggregatesOnly = await Rows(async s =>
			(await s.GetUnmatchedAsync(new Sfr3UnmatchedTableRequest { Type = Sfr3RowTypes.Aggregates })).Data!);
		Assert.Equal(["Unknown A"], aggregatesOnly.Data.Select(r => r.SystemName));

		var searched = await Rows(async s => (await s.GetUnmatchedAsync(new Sfr3UnmatchedTableRequest { Search = "Unknown M" })).Data!);
		Assert.Equal(["Unknown M"], searched.Data.Select(r => r.SystemName));
	}

	// ---- read-only lists -----------------------------------------------------------------------

	[Fact]
	public async Task BR_SFR3_005_the_metrics_list_shows_current_rows_only_with_its_filters()
	{
		await _sfr3.ImportMetricsAsync(Metrics(
			Metric("Jane Doe", "2026-05-04", 70m, cadence: "Weekly", team: "Alpha"),
			Metric("Jane Doe", "2026-06-01", 80m, cadence: "Monthly", team: "Alpha"),
			Metric("Other Person", "2026-06-08", 60m, cadence: "Weekly", team: "Bravo", subTeam: "B2")));
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Jane Doe", "2026-05-04", 75m, cadence: "Weekly", team: "Alpha")));

		var all = await Rows(async s => (await s.GetMetricsAsync(new Sfr3MetricTableRequest())).Data!);
		Assert.Equal(3, all.RecordsTotal);
		Assert.Equal([new DateOnly(2026, 6, 8), new DateOnly(2026, 6, 1), new DateOnly(2026, 5, 4)], all.Data.Select(r => r.StartOfPeriod));
		Assert.Equal(75m, all.Data.Single(r => r.StartOfPeriod == new DateOnly(2026, 5, 4)).PerformanceScore);
		var jane = all.Data.First(r => r.SystemName == "Jane Doe");
		Assert.Equal((Sfr3Db.Jane, "PPH: 12.0"), (jane.EmployeeId!.Value, jane.Notes));

		var june = await Rows(async s => (await s.GetMetricsAsync(new Sfr3MetricTableRequest
			{ From = new DateOnly(2026, 6, 1), To = new DateOnly(2026, 6, 30) })).Data!);
		Assert.Equal(2, june.RecordsTotal);

		var weekly = await Rows(async s => (await s.GetMetricsAsync(new Sfr3MetricTableRequest { Cadence = "Weekly", Team = "Bravo" })).Data!);
		Assert.Equal(["Other Person"], weekly.Data.Select(r => r.SystemName));

		var searched = await Rows(async s => (await s.GetMetricsAsync(new Sfr3MetricTableRequest { Search = "B2" })).Data!);
		Assert.Equal(["Other Person"], searched.Data.Select(r => r.SystemName));
	}

	[Fact]
	public async Task BR_SFR3_002_the_aggregates_list_shows_current_rows_with_their_color()
	{
		await _sfr3.ImportAggregatesAsync(Aggregates(
			Aggregate("Jane Doe", "2026-05-01", 55m, color: "green"),
			Aggregate("Other Person", "2026-06-01", 85m, color: "red", cadence: "Quarterly")));
		await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-05-01", 58m, color: "yellow")));

		var all = await Rows(async s => (await s.GetAggregatesAsync(new Sfr3AggregateTableRequest())).Data!);

		Assert.Equal(
			[("Other Person", new DateOnly(2026, 6, 1), "red", "Quarterly"), ("Jane Doe", new DateOnly(2026, 5, 1), "yellow", "Monthly")],
			all.Data.Select(r => (r.SystemName, r.Month, r.Color!, r.ScorecardCadence)));

		var quarterly = await Rows(async s => (await s.GetAggregatesAsync(new Sfr3AggregateTableRequest { Cadence = "Quarterly" })).Data!);
		Assert.Equal(["Other Person"], quarterly.Data.Select(r => r.SystemName));
	}
}
