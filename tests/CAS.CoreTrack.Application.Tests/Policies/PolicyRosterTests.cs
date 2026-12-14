using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using Microsoft.Extensions.DependencyInjection;
using static CAS.CoreTrack.Application.Tests.Policies.PolicyDb;

namespace CAS.CoreTrack.Application.Tests.Policies;

/// <summary>
/// ISS-010 (ADR 0011 decision 8): Policies' Business Unit is a Team Roster team. The pickers, the Business Unit
/// targets, the required set, the labels, the summary's Business Unit and the employee rows' TeamId all read
/// <c>app.RosterTeams</c> / <c>app.EmployeeRosters</c>. Roster ids (500 / 600) differ from the HRIS team ids (100 / 200),
/// so reading the HRIS team anywhere fails these tests.
/// </summary>
public sealed class PolicyRosterTests : PolicyTestBase
{
	private const int AdminId = PolicyDb.Admin;

	/// <summary>Extra roster teams seeded per test.</summary>
	private const int RosterCharlie = 700, ClosedTeam = 710, NoDepartmentTeam = 720, EmptyTeam = 730, MixedTeam = 740;

	private async Task<T> Pickers<T>(int caller, Func<IRosterPickerService, Task<ApiResponse<T>>> call)
	{
		await using var request = Pol.Request(caller);
		return (await call(request.ServiceProvider.GetRequiredService<IRosterPickerService>())).Data!;
	}

	private static int[] Ids(IEnumerable<DropDownDto> items) => items.Select(i => i.Id).Order().ToArray();

	private async Task<int[]> RequiredAsync(int id) =>
		(await SummaryAsync(AdminId, id)).Employees.Where(e => e.IsRequired).Select(e => e.EmployeeId).Order().ToArray();

	private long Rows(int id, string where) => Pol.Count("DocumentPermissions", $"DocumentId = {id} AND {where}");

	// ---- BR-ACC-010 / ISS-010: the pickers -----------------------------------------------------

	[Fact]
	public async Task BR_ACC_010_policy_pickers_read_the_roster_under_the_policy_scope()
	{
		// An Admin reaches every roster team; the HRIS teams (100, 200, 300) are never offered.
		Assert.Equal(new[] { Department7, Department19 }, Ids(await Pickers(AdminId, s => s.GetDepartmentsAsync(ScopePolicies.Policy))));
		Assert.Equal(new[] { RosterAlpha }, Ids(await Pickers(AdminId, s => s.GetBusinessUnitsAsync(ScopePolicies.Policy, Department19))));
		Assert.Equal(new[] { RosterBravo }, Ids(await Pickers(AdminId, s => s.GetBusinessUnitsAsync(ScopePolicies.Policy, Department7))));
		Assert.Equal(new[] { Agent10, Agent11 },
			Ids(await Pickers(AdminId, s => s.GetEmployeesAsync(ScopePolicies.Policy, Department19, RosterAlpha))));
		Assert.Empty(await Pickers(AdminId, s => s.GetEmployeesAsync(ScopePolicies.Policy, Department19, AlphaTeam)));

		// A Department Lead (ruling R2): the roster teams holding someone from their HRIS department.
		Assert.Equal(new[] { Department19 }, Ids(await Pickers(Dl19, s => s.GetDepartmentsAsync(ScopePolicies.Policy))));
		Assert.Equal(new[] { RosterAlpha }, Ids(await Pickers(Dl19, s => s.GetBusinessUnitsAsync(ScopePolicies.Policy, Department19))));
		Assert.Empty(await Pickers(Dl19, s => s.GetBusinessUnitsAsync(ScopePolicies.Policy, Department7)));
		Assert.Equal(new[] { Agent10, Agent11 },
			Ids(await Pickers(Dl19, s => s.GetEmployeesAsync(ScopePolicies.Policy, Department19, RosterAlpha))));
	}

	// ---- BR-POL-002: Business Unit targets -----------------------------------------------------

	[Fact]
	public async Task BR_POL_002_business_unit_target_stores_the_roster_team()
	{
		var id = await CreateIdAsync(ToBusinessUnits(RosterAlpha));

		Assert.Equal(1, Rows(id, $"DepartmentId = {Department19} AND TeamId = {RosterAlpha} AND EmployeeId IS NULL"));
		Assert.Equal(1, Rows(id, "1 = 1"));
		Assert.Equal(PolicyAssignmentLevels.BusinessUnit, (await TableAsync(AdminId)).Data.Single().AssignmentLevel);
	}

	[Fact]
	public async Task BR_POL_002_business_unit_row_takes_the_roster_teams_department()
	{
		// Agent11 is in HRIS department 19 but rostered on a department 7 team: the row is department 7.
		Pol.Db.RosterTeam(RosterCharlie, "RosterCharlie", Department7);
		Pol.MoveOnRoster(Agent11, RosterCharlie);

		var id = await CreateIdAsync(ToBusinessUnits(RosterCharlie));

		Assert.Equal(1, Rows(id, $"DepartmentId = {Department7} AND TeamId = {RosterCharlie} AND EmployeeId IS NULL"));
		Assert.Equal(new[] { Agent11 }, await RequiredAsync(id));
	}

	[Fact]
	public async Task BR_POL_002_business_unit_must_be_an_active_roster_team_offered_to_the_caller()
	{
		Pol.Db.RosterTeam(ClosedTeam, "Closed", Department19, active: false);
		Pol.Db.Roster(Agent20, ClosedTeam, null);
		Pol.Db.RosterTeam(NoDepartmentTeam, "Nowhere", null);
		Pol.Db.Roster(Agent20, NoDepartmentTeam, null);
		Pol.Db.RosterTeam(EmptyTeam, "Empty", Department19);
		// Department 19's team holding only Agent20 (HRIS department 7): never offered to the department 19 lead.
		Pol.Db.RosterTeam(MixedTeam, "Mixed", Department19);
		Pol.Db.Roster(Agent20, MixedTeam, null);

		async Task RefusedAsync(int caller, int team, string message)
		{
			var refused = await Assert.ThrowsAsync<ValidationException>(() => CreateAsync(caller, ToBusinessUnits(team)));
			Assert.Equal(new[] { message }, refused.Errors[nameof(CreatePolicyRequest.BusinessUnitIds)]);
		}

		await RefusedAsync(AdminId, AlphaTeam, PolicyMessages.BusinessUnitUnknown);       // an HRIS-only team id
		await RefusedAsync(AdminId, ClosedTeam, PolicyMessages.BusinessUnitUnknown);      // inactive roster team
		await RefusedAsync(AdminId, NoDepartmentTeam, PolicyMessages.BusinessUnitUnknown); // offered under no department
		await RefusedAsync(AdminId, EmptyTeam, PolicyMessages.BusinessUnitUnknown);       // nobody on it to reach
		await RefusedAsync(Dl19, RosterBravo, PolicyMessages.BusinessUnitOutsideOwn);     // another department's team
		await RefusedAsync(Dl19, MixedTeam, PolicyMessages.BusinessUnitUnknown);          // not offered to this lead

		Assert.Equal(0, Pol.Count("Documents"));
		Assert.Empty(Pol.StoredFiles()); // every lookup runs before the upload

		Assert.NotNull((await CreateAsync(Dl19, ToBusinessUnits(RosterAlpha))).Data);
		Assert.NotNull((await CreateAsync(AdminId, ToBusinessUnits(MixedTeam))).Data);
	}

	// ---- BR-POL-004: the required set of a Business Unit row ------------------------------------

	[Fact]
	public async Task BR_POL_004_business_unit_row_requires_the_roster_members_not_the_hris_team()
	{
		var id = await CreateIdAsync(ToBusinessUnits(RosterAlpha));

		// TlA is in HRIS team 100 of department 19 but not on the roster team: not required.
		Assert.Equal(new[] { Agent10, Agent11 }, await RequiredAsync(id));

		// Membership only: an HRIS transfer does not move Agent10 out, an HRIS team-100 hire does not come in.
		Pol.Transfer(Agent10, Department7, BravoTeam);
		Pol.Hire(70, Department19, AlphaTeam);
		Assert.Equal(new[] { Agent10, Agent11 }, await RequiredAsync(id));

		// HRIS-inactive members drop out.
		Pol.Deactivate(Agent11);
		Assert.Equal(new[] { Agent10 }, await RequiredAsync(id));
	}

	[Fact]
	public async Task BR_POL_004_moving_on_the_roster_moves_the_employee_between_business_unit_documents()
	{
		var alpha = await CreateIdAsync(ToBusinessUnits(RosterAlpha));
		var bravo = await CreateIdAsync(ToBusinessUnits(RosterBravo));
		Assert.Equal(new[] { alpha }, (await MineAsync(Agent10)).Select(m => m.DocumentId));

		Pol.MoveOnRoster(Agent10, RosterBravo);

		Assert.Equal(new[] { Agent11 }, await RequiredAsync(alpha));
		Assert.Equal(new[] { Agent10, Agent20 }, await RequiredAsync(bravo));
		Assert.Equal(new[] { bravo }, (await MineAsync(Agent10)).Select(m => m.DocumentId));

		// An inactive roster team requires nobody.
		Pol.Db.Exec($"UPDATE app.RosterTeams SET IsActive = 0 WHERE TeamId = {RosterBravo}");
		Assert.Empty(await RequiredAsync(bravo));
	}

	// ---- BR-POL-002 / BR-ACC-010: display ------------------------------------------------------

	[Fact]
	public async Task BR_POL_002_business_unit_label_names_the_roster_team()
	{
		var id = await CreateIdAsync(ToBusinessUnits(RosterAlpha));
		// A row whose team id is no roster team (HRIS team 100 is "Team100" in HRIS): the fallback, never the HRIS name.
		Pol.Db.Exec("INSERT INTO pol.DocumentPermissions (DocumentId, DepartmentId, TeamId, EmployeeId, CreatedBy, CreatedAt) " +
			$"VALUES ({id}, {Department19}, {AlphaTeam}, NULL, 1, '2026-12-03 10:00:00')");

		Assert.Equal(new[] { $"Business Unit {AlphaTeam}", "RosterAlpha" }, (await TableAsync(AdminId)).Data.Single().Targets);
		Assert.Equal(new[] { $"Business Unit {AlphaTeam}", "RosterAlpha" }, (await SummaryAsync(AdminId, id)).Targets);
	}

	[Fact]
	public async Task BR_ACC_010_summary_business_unit_is_the_current_roster_team()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));

		var employees = (await SummaryAsync(AdminId, id)).Employees.ToDictionary(e => e.EmployeeId);
		Assert.Equal("RosterAlpha", employees[Agent10].BusinessUnit);
		Assert.Null(employees[TlA].BusinessUnit); // unrostered: blank, never the HRIS team

		Pol.MoveOnRoster(Agent10, RosterBravo);
		Assert.Equal("RosterBravo", (await SummaryAsync(AdminId, id)).Employees.Single(e => e.EmployeeId == Agent10).BusinessUnit);
	}

	// ---- Ruling R3: employee rows ----------------------------------------------------------------

	[Fact]
	public async Task BR_POL_002_employee_row_stores_the_current_roster_team_or_null()
	{
		var id = await CreateIdAsync(ToEmployees(Agent10, Stl));

		// The HRIS department (NOT NULL) and the current roster team; Stl is not rostered.
		Assert.Equal(1, Rows(id, $"EmployeeId = {Agent10} AND DepartmentId = {Department19} AND TeamId = {RosterAlpha}"));
		Assert.Equal(1, Rows(id, $"EmployeeId = {Stl} AND DepartmentId = {Department19} AND TeamId IS NULL"));
	}

	[Fact]
	public async Task BR_POL_002_employee_row_takes_the_most_recently_updated_active_roster_row()
	{
		// ADR 0011 decision 6: two active rows (a guard; production allows one): the latest UpdatedAt ?? CreatedAt wins.
		Pol.Db.Roster(Agent11, RosterBravo, null);
		Pol.Db.Exec($"UPDATE app.EmployeeRosters SET UpdatedAt = '2026-06-01 00:00:00' WHERE EmployeeId = {Agent11} AND TeamId = {RosterBravo}");

		var id = await CreateIdAsync(ToEmployees(Agent11));

		Assert.Equal(1, Rows(id, $"EmployeeId = {Agent11} AND DepartmentId = {Department19} AND TeamId = {RosterBravo}"));
	}

	[Fact]
	public async Task BR_POL_004_add_employees_needs_no_roster_row_and_stores_the_roster_team()
	{
		var id = await CreateIdAsync(ToBusinessUnits(RosterBravo));
		Pol.Unroster(Agent11);

		var result = (await As(AdminId, s => s.AddEmployeesAsync(id,
			new AddPolicyEmployeesRequest { EmployeeIds = [Stl, Agent11, Agent10] }))).Data!;

		// Policies are not records about the employee: BR-ACC-010's roster gate does not apply.
		Assert.Equal(new[] { Stl, Agent11, Agent10 }, result.Added);
		Assert.Empty(result.Skipped);
		Assert.Equal(1, Rows(id, $"EmployeeId = {Stl} AND DepartmentId = {Department19} AND TeamId IS NULL"));
		Assert.Equal(1, Rows(id, $"EmployeeId = {Agent11} AND DepartmentId = {Department19} AND TeamId IS NULL"));
		Assert.Equal(1, Rows(id, $"EmployeeId = {Agent10} AND DepartmentId = {Department19} AND TeamId = {RosterAlpha}"));
		Assert.Equal(new[] { Agent10, Agent11, Agent20, Stl }, await RequiredAsync(id));
	}
}
