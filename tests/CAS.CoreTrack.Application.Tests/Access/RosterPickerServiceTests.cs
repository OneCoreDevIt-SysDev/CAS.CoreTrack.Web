using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Models;
using CAS.CoreTrack.Application.Features.Shared.Roster;
using Microsoft.Extensions.DependencyInjection;
using static CAS.CoreTrack.Application.Tests.Scorecard.ScorecardDb;
using Db = CAS.CoreTrack.Application.Tests.Scorecard.ScorecardDb;

namespace CAS.CoreTrack.Application.Tests.Access;

/// <summary>
/// RosterPickerService on SQLite (<see cref="Db"/>): the Department, Business Unit and Employee pickers come
/// from the Team Roster (ADR 0011), limited to the caller's record scope (ADR 0006), never the caller (BR-ACC-004).
/// </summary>
public sealed class RosterPickerServiceTests : IDisposable
{
	private static readonly ScopePolicy Policy = ScopePolicies.EmployeeRecord;
	private static string Dept19 => $"Department{Sfr3Department}";

	private readonly Db _db = new();

	public void Dispose() => _db.Dispose();

	private async Task<T> Pickers<T>(int caller, string[] codes, Func<IRosterPickerService, Task<T>> call)
	{
		await using var request = _db.Request(caller, codes);
		return await call(request.ServiceProvider.GetRequiredService<IRosterPickerService>());
	}

	private Task<List<DropDownDto>> Departments(int caller, params string[] codes) =>
		Pickers(caller, codes, async s => (await s.GetDepartmentsAsync(Policy)).Data!);

	private Task<List<DropDownDto>> Units(int caller, int department, params string[] codes) =>
		Pickers(caller, codes, async s => (await s.GetBusinessUnitsAsync(Policy, department)).Data!);

	private Task<List<DropDownDto>> Employees(int caller, int department, int unit, params string[] codes) =>
		Pickers(caller, codes, async s => (await s.GetEmployeesAsync(Policy, department, unit)).Data!);

	private static int[] Ids(IEnumerable<DropDownDto> items) => items.Select(i => i.Id).ToArray();

	[Fact]
	public async Task Team_lead_gets_their_roster_team_not_the_HRIS_team()
	{
		Assert.Equal(new[] { new DropDownDto(Sfr3Department, Dept19) }, await Departments(TlA));

		var units = await Units(TlA, Sfr3Department);
		Assert.Equal(new[] { new DropDownDto(RosterAlpha, "RosterAlpha") }, units);
		Assert.DoesNotContain(AlphaTeam, Ids(units));
	}

	[Fact]
	public async Task Team_lead_employees_are_their_roster_members_never_themselves()
	{
		// TlA is also rostered on RosterAlpha (as a member), yet is never offered to themselves.
		_db.Roster(TlA, RosterAlpha, TlB);

		Assert.Equal(new[] { Agent10, Agent11 }, Ids(await Employees(TlA, Sfr3Department, RosterAlpha)));
	}

	[Fact]
	public async Task Team_lead_rostered_on_another_team_does_not_see_that_team()
	{
		// Review Focus 2: being a member of a roster team is not reach over it.
		_db.Roster(TlA, RosterBravo, TlB);

		Assert.Empty(await Units(TlA, OtherDepartment));
		Assert.DoesNotContain(OtherDepartment, Ids(await Departments(TlA)));
	}

	[Fact]
	public async Task Admin_sees_every_roster_team_in_the_department()
	{
		Assert.Equal(new[] { RosterAlpha }, Ids(await Units(Admin, Sfr3Department, AccessTypeCodes.Admin)));
		Assert.Equal(new[] { RosterBravo }, Ids(await Units(Admin, OtherDepartment, AccessTypeCodes.Admin)));
	}

	[Fact]
	public async Task Department_lead_departments_come_from_the_roster_team()
	{
		// TlA acts as a Department Lead: reach is HRIS department 19 (Agent10, Agent11).
		Assert.Equal(new[] { Sfr3Department }, Ids(await Departments(TlA, AccessTypeCodes.DepartmentLead)));

		// Agent10 moves onto a roster team filed under department 7: Review Focus 5.
		const int sevenTeam = 700;
		_db.RosterTeam(sevenTeam, "RosterSeven", OtherDepartment);
		_db.Exec($"UPDATE app.EmployeeRosters SET IsActive = 0 WHERE EmployeeId = {Agent10} AND TeamId = {RosterAlpha}");
		_db.Roster(Agent10, sevenTeam, null);

		Assert.Contains(OtherDepartment, Ids(await Departments(TlA, AccessTypeCodes.DepartmentLead)));
		Assert.Equal(new[] { sevenTeam }, Ids(await Units(TlA, OtherDepartment, AccessTypeCodes.DepartmentLead)));
	}

	[Fact]
	public async Task Inactive_roster_rows_teams_and_HRIS_employees_are_not_offered()
	{
		// Roster row inactive.
		_db.Exec($"UPDATE app.EmployeeRosters SET IsActive = 0 WHERE EmployeeId = {Agent11}");
		Assert.Equal(new[] { Agent10 }, Ids(await Employees(TlA, Sfr3Department, RosterAlpha)));

		// HRIS employee inactive.
		_db.Exec($"UPDATE app.TraineeEmployeeView SET is_active = 0 WHERE employee_id = {Agent10}");
		Assert.Empty(await Employees(TlA, Sfr3Department, RosterAlpha));
		_db.Exec($"UPDATE app.TraineeEmployeeView SET is_active = 1 WHERE employee_id = {Agent10}");

		// Roster team inactive.
		_db.Exec($"UPDATE app.RosterTeams SET IsActive = 0 WHERE TeamId = {RosterAlpha}");
		Assert.Empty(await Units(TlA, Sfr3Department));
		Assert.Empty(await Departments(TlA));
	}

	[Fact]
	public async Task Employee_on_two_teams_is_offered_under_each()
	{
		_db.Roster(Agent10, RosterBravo, TlB);

		Assert.Contains(Agent10, Ids(await Employees(Admin, OtherDepartment, RosterBravo, AccessTypeCodes.Admin)));
		Assert.Contains(Agent10, Ids(await Employees(Admin, Sfr3Department, RosterAlpha, AccessTypeCodes.Admin)));
	}

	[Fact]
	public async Task Team_with_no_department_is_offered_under_none()
	{
		const int noDept = 700;
		_db.RosterTeam(noDept, "NoDept", null);
		_db.Roster(Agent20, noDept, null);

		var departments = await Departments(Admin, AccessTypeCodes.Admin);
		Assert.Equal(new[] { OtherDepartment, Sfr3Department }, Ids(departments).OrderBy(i => i));
		Assert.DoesNotContain(noDept, Ids(await Units(Admin, Sfr3Department, AccessTypeCodes.Admin)));
		Assert.DoesNotContain(noDept, Ids(await Units(Admin, OtherDepartment, AccessTypeCodes.Admin)));
	}

	[Fact]
	public async Task Hr_gets_nothing_under_EmployeeRecord()
	{
		Assert.Empty(await Departments(Hr));
	}

	[Fact]
	public async Task Offered_business_units_are_the_ones_the_picker_offers_under_any_department()
	{
		// ISS-010: the server-side check of a submitted Business Unit (Policies create).
		const int noDept = 700;
		_db.RosterTeam(noDept, "NoDept", null);
		_db.Roster(Agent20, noDept, null);
		int[] asked = [RosterAlpha, RosterBravo, noDept, AlphaTeam, BravoTeam];

		Task<IReadOnlySet<int>> Offered(int caller, params string[] codes) =>
			Pickers(caller, codes, s => s.OfferedBusinessUnitIdsAsync(Policy, asked));

		Assert.Equal(new[] { RosterAlpha, RosterBravo }, (await Offered(Admin, AccessTypeCodes.Admin)).Order());
		Assert.Equal(new[] { RosterAlpha }, (await Offered(TlA)).Order());   // their own team only; HRIS ids never
		Assert.Empty(await Offered(Hr));
	}
}
