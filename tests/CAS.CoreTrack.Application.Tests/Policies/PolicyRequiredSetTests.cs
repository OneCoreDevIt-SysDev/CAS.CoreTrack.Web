using CAS.CoreTrack.Application.Features.Policies;
using static CAS.CoreTrack.Application.Tests.Policies.PolicyDb;

namespace CAS.CoreTrack.Application.Tests.Policies;

/// <summary>
/// BR-POL-004 / ruling R4: the required set is computed at query time against ACTIVE employees, in SQL (SQLite is
/// relational and throws on anything it cannot translate), and every consumer reads the same set.
/// </summary>
public sealed class PolicyRequiredSetTests : PolicyTestBase
{
	private async Task<PolicyListItemDto> RowAsync(int id) =>
		(await TableAsync(Admin)).Data.Single(r => r.Id == id);

	private async Task<Dictionary<int, PolicyEmployeeStatusDto>> EmployeesAsync(int id) =>
		(await SummaryAsync(Admin, id)).Employees.ToDictionary(e => e.EmployeeId);

	[Fact]
	public async Task BR_POL_004_department_row_requires_its_active_employees_and_progress_follows()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await AcknowledgeAsync(Agent10, id);

		// Department 19, active: TlA, Agent10, Agent11, Dl19, Stl.
		var row = await RowAsync(id);
		Assert.Equal((5, 1, 4, 20), (row.Required, row.Acknowledged, row.Pending, row.Progress));
		Assert.Equal(PolicyAssignmentLevels.Department, row.AssignmentLevel);
		Assert.Equal(["Department19"], row.Targets);

		// The SQL of the required set: one UNION query, not a loop over the directory.
		Assert.Contains(Pol.Db.Executor.Sql, sql => sql.Contains("UNION"));
	}

	[Fact]
	public async Task BR_POL_004_new_hire_in_an_assigned_department_is_pending_and_inactive_drops_out()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		await AcknowledgeAsync(Agent10, id);

		Pol.Hire(70, Department19, AlphaTeam);
		var employees = await EmployeesAsync(id);
		Assert.Equal(PolicyStatuses.Pending, employees[70].Status);
		Assert.Equal(6, (await RowAsync(id)).Required);

		Pol.Deactivate(Agent11);
		employees = await EmployeesAsync(id);
		Assert.False(employees.ContainsKey(Agent11));
		Assert.Equal((5, 1, 20), ((await RowAsync(id)).Required, (await RowAsync(id)).Acknowledged, (await RowAsync(id)).Progress));
	}

	[Fact]
	public async Task BR_POL_004_business_unit_row_requires_its_roster_members()
	{
		var id = await CreateIdAsync(ToBusinessUnits(RosterAlpha));

		// ISS-010: roster team 500 holds Agent10 and Agent11; TlA (HRIS team 100), Dl19 and Stl are not on it.
		Assert.Equal([Agent10, Agent11], (await EmployeesAsync(id)).Keys.Order());
		Assert.Equal(PolicyAssignmentLevels.BusinessUnit, (await RowAsync(id)).AssignmentLevel);
		Assert.Equal(1, Pol.Count("DocumentPermissions", $"DocumentId = {id} AND DepartmentId = 19 AND TeamId = 500 AND EmployeeId IS NULL"));
	}

	[Fact]
	public async Task BR_POL_004_specifically_assigned_transferee_stays_required()
	{
		var id = await CreateIdAsync(ToEmployees(Agent10));
		Assert.Equal(1, Pol.Count("DocumentPermissions", $"DocumentId = {id} AND DepartmentId = 19 AND TeamId = 500 AND EmployeeId = {Agent10}"));

		Pol.Transfer(Agent10, Department7, BravoTeam);

		Assert.Equal([Agent10], (await EmployeesAsync(id)).Keys);
		Assert.Single(await MineAsync(Agent10));
	}

	[Fact]
	public async Task BR_POL_004_progress_ignores_acknowledgements_by_employees_no_longer_required()
	{
		var id = await CreateIdAsync(ToBusinessUnits(RosterAlpha));
		await AcknowledgeAsync(Agent10, id);
		await AcknowledgeAsync(Agent11, id);

		Pol.MoveOnRoster(Agent10, RosterBravo); // ISS-010: Agent10 leaves roster team 500

		var summary = await SummaryAsync(Admin, id);
		// Listed as Acknowledged, never counted: required Agent11 only, acknowledged (2 of 2 if it counted).
		var left = summary.Employees.Single(e => e.EmployeeId == Agent10);
		Assert.Equal((PolicyStatuses.Acknowledged, false), (left.Status, left.IsRequired));
		Assert.Equal((1, 1, 0, 100), (summary.Required, summary.Acknowledged, summary.Pending, summary.Progress));
	}

	[Fact]
	public async Task BR_POL_004_a_repeated_directory_row_counts_once()
	{
		var id = await CreateIdAsync(ToDepartments(Department19));
		// The view may repeat an employee (VwOperationEmployeeConfiguration); the UNION keeps one pair.
		Pol.Db.Exec("INSERT INTO app.OperationEmployeeView SELECT * FROM app.OperationEmployeeView WHERE EmployeeId = 10");

		Assert.Equal(5, (await RowAsync(id)).Required);
	}
}
