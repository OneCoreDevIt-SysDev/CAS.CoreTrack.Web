using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Application.Tests.Scorecard;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using static CAS.CoreTrack.Application.Common.Access.AccessTypeCodes;
using static CAS.CoreTrack.Application.Tests.Sfr3.Sfr3Xlsx;

namespace CAS.CoreTrack.Application.Tests.Sfr3;

/// <summary><c>GET api/sfr3/dashboard</c>: who may read it (BR-SFR3-001), the request rules (400) and the rows it reads.</summary>
public sealed class Sfr3DashboardServiceTests : IDisposable
{
	private readonly Sfr3Db _sfr3 = new();

	public void Dispose() => _sfr3.Dispose();

	private async Task<Sfr3DashboardDto> Dashboard(Sfr3DashboardRequest request, params string[] codes)
	{
		await using var scope = _sfr3.Db.Request(ScorecardDb.Admin, codes);
		return (await scope.ServiceProvider.GetRequiredService<ISfr3DashboardService>().GetDashboardAsync(request)).Data!;
	}

	[Theory]
	[InlineData(TeamLead)]
	[InlineData(HrPersonnel)]
	[InlineData(Agent)]
	public async Task BR_SFR3_001_a_team_lead_and_other_non_managers_get_403_on_the_dashboard(string code)
	{
		await Assert.ThrowsAsync<ForbiddenException>(() => Dashboard(new Sfr3DashboardRequest(), code));
	}

	[Theory]
	[InlineData(Admin)]
	[InlineData(OperationsManager)]
	[InlineData(BusinessProcessManager)]
	public async Task BR_SFR3_001_admin_om_and_bpm_read_the_dashboard(string code)
	{
		await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-06-01", 70m)));

		var dashboard = await Dashboard(new Sfr3DashboardRequest(), code);

		Assert.Equal(("Month", "2026-06"), (dashboard.Grain, dashboard.Period));
	}

	[Fact]
	public async Task BR_SFR3_005_the_dashboard_shows_the_re_uploaded_score_only()
	{
		await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-06-01", 70m)));
		await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-06-01", 82m)));
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Jane Doe", "2026-06-01", 80m, notes: "PPH: 10")));
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Jane Doe", "2026-06-01", 80m, notes: "PPH: 12")));

		var dashboard = await Dashboard(new Sfr3DashboardRequest { Grain = "month", Period = "2026-06" });

		var jane = Assert.Single(dashboard.Employees.People);
		Assert.Equal((82m, Sfr3Bands.Green, Sfr3Db.Jane), (jane.Score!.Value, jane.Band, jane.EmployeeId!.Value));
		Assert.Equal((1, 1), (dashboard.Summary.ScorecardRowCount, dashboard.Summary.MetricRowCount));
		Assert.Equal(12m, dashboard.DeepDives.Teams.Single().Kpis.Single().Latest);
	}

	[Fact]
	public async Task The_default_period_follows_the_clock_and_a_month_anchors_its_quarter()
	{
		await _sfr3.ImportAggregatesAsync(Aggregates(
			Aggregate("Jane Doe", "2026-10-01", 70m), Aggregate("Jane Doe", "2026-11-01", 75m), Aggregate("Jane Doe", "2027-02-01", 80m)));

		_sfr3.Db.SetNow(new DateTime(2026, 12, 15, 9, 0, 0));
		Assert.Equal("2026-11", (await Dashboard(new Sfr3DashboardRequest())).Period);
		_sfr3.Db.SetNow(new DateTime(2027, 3, 1, 9, 0, 0));
		Assert.Equal("2027-02", (await Dashboard(new Sfr3DashboardRequest())).Period);

		var quarter = await Dashboard(new Sfr3DashboardRequest { Grain = "Quarter", Period = "2026-10" });
		Assert.Equal(("Quarter", "2026-Q4", "2 of 3 months"), (quarter.Grain, quarter.Period, quarter.Coverage!.Note));
	}

	[Theory]
	[InlineData("Week", null, "Grain")]
	[InlineData("Month", "2026-13", "Period")]
	[InlineData("Month", "2026-Q2", "Period")]
	[InlineData("Quarter", "2026-Q5", "Period")]
	[InlineData("Year", "26", "Period")]
	[InlineData(null, "June", "Period")]
	public async Task A_bad_grain_or_period_is_a_400(string? grain, string? period, string field)
	{
		var request = new Sfr3DashboardRequest { Grain = grain, Period = period };

		// The service refuses it (ValidationException = 400) ...
		var thrown = await Assert.ThrowsAsync<ValidationException>(() => Dashboard(request));
		Assert.Equal([field], thrown.Errors.Keys);

		// ... and so does the API's validation pipeline, before the action runs.
		var filtered = await Assert.ThrowsAsync<ValidationException>(() => RunValidationFilter(request));
		Assert.Equal([field], filtered.Errors.Keys);
	}

	[Theory]
	[InlineData(null, null)]
	[InlineData("month", "2026-06")]
	[InlineData("QUARTER", "2026-q2")]
	[InlineData("Quarter", "2026-06")]
	[InlineData("Year", "2026")]
	[InlineData("Year", "2026-06")]
	public async Task A_good_grain_and_period_pass_the_validation_pipeline(string? grain, string? period)
	{
		Assert.True(await RunValidationFilter(new Sfr3DashboardRequest { Grain = grain, Period = period }));
	}

	/// <summary>The real ValidationFilter over the validators the Application registers by convention; true when the action ran.</summary>
	private static async Task<bool> RunValidationFilter(Sfr3DashboardRequest request)
	{
		await using var provider = new ServiceCollection().AddApplication().BuildServiceProvider();
		var context = new ActionExecutingContext(
			new ActionContext(new DefaultHttpContext(), new RouteData(), new ActionDescriptor()),
			[], new Dictionary<string, object?> { ["request"] = request }, controller: new object());
		var ran = false;
		await new ValidationFilter(provider).OnActionExecutionAsync(context, () =>
		{
			ran = true;
			return Task.FromResult(new ActionExecutedContext(context, [], controller: new object()));
		});
		return ran;
	}
}
