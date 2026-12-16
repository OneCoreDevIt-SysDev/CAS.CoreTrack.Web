using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Views.Hris;
using CAS.CoreTrack.Application.Common.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using static CAS.CoreTrack.Application.Common.Access.AccessTypeCodes;
using static CAS.CoreTrack.Application.Tests.Evr.EvrRosterDb;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-007: the Roster page and the Team Roster teams and assignments on the shared app.RosterTeams /
/// app.EmployeeRosters, judged by the production team reach (<see cref="EvrRosterDb"/>).
/// </summary>
public sealed class EvrRosterServiceTests : IDisposable
{
	private readonly EvrRosterDb _db = new();

	public void Dispose() => _db.Dispose();

	private Task<T> Teams<T>(Func<IEvrRosterTeamService, Task<T>> call, int caller = EvrRosterDb.Admin, params string[] codes) =>
		_db.As(caller, call, codes);

	private Task<T> Rosters<T>(Func<IEvrEmployeeRosterService, Task<T>> call, int caller = EvrRosterDb.Admin, params string[] codes) =>
		_db.As(caller, call, codes);

	private async Task<int> NewTeam(string name, int? department = Sfr3Department, int? defaultLead = null) =>
		(await Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest { TeamName = name, DepartmentId = department, DefaultTeamLeadId = defaultLead }))).Data!.TeamId;

	// ---- Teams --------------------------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_007_create_team_trims_the_name_and_writes_app_RosterTeams()
	{
		var team = (await Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest
		{
			TeamName = " Alpha ", DepartmentId = OtherDepartment, DefaultTeamLeadId = TlB
		}))).Data!;

		Assert.Equal("Alpha", team.TeamName);
		Assert.Equal("Department7", team.DepartmentName);
		Assert.Equal("First3 Last3", team.DefaultTeamLeadName);
		Assert.Equal(0, team.MemberCount);
		Assert.Equal("Alpha|7|3|1|1",
			_db.Text($"SELECT TeamName || '|' || DepartmentId || '|' || DefaultTeamLeadId || '|' || IsActive || '|' || CreatedBy FROM app.RosterTeams WHERE TeamId = {team.TeamId}"));
		Assert.StartsWith("2026-12-03 10:00:00", _db.Text($"SELECT CreatedAt FROM app.RosterTeams WHERE TeamId = {team.TeamId}"));
	}

	[Fact]
	public async Task BR_EVR_007_an_active_team_of_the_same_name_is_409()
	{
		await NewTeam("Alpha");
		var e = await Assert.ThrowsAsync<ConflictException>(() => Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest { TeamName = "Alpha" })));
		Assert.Equal("A team named \"Alpha\" already exists.", e.Message);
		// The collation is case-insensitive on SQL Server; the check is too.
		e = await Assert.ThrowsAsync<ConflictException>(() => Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest { TeamName = " alpha" })));
		Assert.Equal("A team named \"alpha\" already exists.", e.Message);
	}

	[Fact]
	public async Task BR_EVR_007_a_deleted_teams_name_can_be_reused()
	{
		var gone = await NewTeam("Gone");
		await Teams(s => s.DeleteAsync(gone));
		var again = await NewTeam("Gone");
		Assert.NotEqual(gone, again);
		Assert.Equal(2, _db.Scalar("SELECT COUNT(*) FROM app.RosterTeams WHERE TeamName = 'Gone'"));
	}

	[Fact]
	public async Task BR_EVR_007_a_team_name_race_is_409_from_the_unique_index()
	{
		_db.Db.BeforeNextSave = () =>
		{
			_db.Db.Exec("INSERT INTO app.RosterTeams (TeamName, IsActive, CreatedBy) VALUES ('Race', 1, 1)");
			return Task.CompletedTask;
		};
		var e = await Assert.ThrowsAsync<ConflictException>(() => Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest { TeamName = "Race" })));
		Assert.Equal("A team with that name already exists.", e.Message);
		Assert.IsType<UniqueConstraintException>(e.InnerException);
		Assert.Equal(1, _db.Scalar("SELECT COUNT(*) FROM app.RosterTeams WHERE TeamName = 'Race'"));
	}

	[Theory]
	[InlineData(null, "Team name is required.")]
	[InlineData("   ", "Team name is required.")]
	public void BR_EVR_007_team_name_blank_is_400(string? name, string message)
	{
		var result = new SaveEvrRosterTeamRequestValidator().Validate(new SaveEvrRosterTeamRequest { TeamName = name });
		Assert.Equal([message], result.Errors.Select(e => e.ErrorMessage));
	}

	[Fact]
	public void BR_EVR_007_team_name_of_101_characters_is_400_and_100_is_fine()
	{
		var validator = new SaveEvrRosterTeamRequestValidator();
		Assert.Equal(["Team name must be 100 characters or fewer."],
			validator.Validate(new SaveEvrRosterTeamRequest { TeamName = new string('a', 101) }).Errors.Select(e => e.ErrorMessage));
		Assert.True(validator.Validate(new SaveEvrRosterTeamRequest { TeamName = " " + new string('a', 100) + " " }).IsValid);
	}

	[Fact]
	public async Task BR_EVR_007_edit_team_changes_name_department_and_default_lead()
	{
		var id = await NewTeam("Alpha", Sfr3Department);
		var team = (await Teams(s => s.UpdateAsync(id, new SaveEvrRosterTeamRequest
		{
			TeamName = "Alpha Two", DepartmentId = OtherDepartment, DefaultTeamLeadId = TlA
		}))).Data!;
		Assert.Equal(("Alpha Two", OtherDepartment, (int?)TlA), (team.TeamName, team.DepartmentId!.Value, team.DefaultTeamLeadId));
		Assert.Equal(1, _db.Scalar($"SELECT UpdatedBy FROM app.RosterTeams WHERE TeamId = {id}"));

		// Keeping its own name is not a clash with itself.
		await Teams(s => s.UpdateAsync(id, new SaveEvrRosterTeamRequest { TeamName = "alpha two", DepartmentId = OtherDepartment }));
		Assert.Equal("alpha two", _db.Text($"SELECT TeamName FROM app.RosterTeams WHERE TeamId = {id}"));
	}

	[Fact]
	public async Task BR_EVR_007_edit_team_to_another_active_teams_name_is_409()
	{
		var id = await NewTeam("Alpha");
		var e = await Assert.ThrowsAsync<ConflictException>(() =>
			Teams(s => s.UpdateAsync(id, new SaveEvrRosterTeamRequest { TeamName = "RosterBravo" })));
		Assert.Equal("A team named \"RosterBravo\" already exists.", e.Message);
	}

	[Fact]
	public async Task BR_EVR_007_delete_team_with_active_members_is_409()
	{
		var e = await Assert.ThrowsAsync<ConflictException>(() => Teams(s => s.DeleteAsync(RosterAlpha)));
		Assert.Equal("This team still has 2 member(s). Move or remove them before deleting the team.", e.Message);
		Assert.Equal(1, _db.Scalar($"SELECT IsActive FROM app.RosterTeams WHERE TeamId = {RosterAlpha}"));
	}

	[Fact]
	public async Task BR_EVR_007_delete_team_is_soft_and_a_deleted_team_is_404()
	{
		var id = await NewTeam("Empty");
		await Teams(s => s.DeleteAsync(id));

		Assert.Equal("0|1", _db.Text($"SELECT IsActive || '|' || UpdatedBy FROM app.RosterTeams WHERE TeamId = {id}"));
		await Assert.ThrowsAsync<NotFoundException>(() => Teams(s => s.GetByIdAsync(id)));
		await Assert.ThrowsAsync<NotFoundException>(() => Teams(s => s.UpdateAsync(id, new SaveEvrRosterTeamRequest { TeamName = "Back" })));
		await Assert.ThrowsAsync<NotFoundException>(() => Teams(s => s.DeleteAsync(id)));
		Assert.DoesNotContain((await Teams(s => s.GetAllAsync())).Data!, t => t.TeamId == id);
	}

	[Fact]
	public async Task BR_EVR_007_a_team_whose_members_were_all_removed_can_be_deleted()
	{
		await Rosters(s => s.RemoveAsync(_db.RosterIdOf(Agent20)));
		await Teams(s => s.DeleteAsync(RosterBravo));
		Assert.Equal(0, _db.Scalar($"SELECT IsActive FROM app.RosterTeams WHERE TeamId = {RosterBravo}"));
	}

	[Fact]
	public async Task BR_EVR_007_teams_list_active_teams_by_name_with_member_counts()
	{
		_db.Db.RosterTeam(700, "Retired", OtherDepartment, active: false);
		var teams = (await Teams(s => s.GetAllAsync())).Data!;
		Assert.Equal(["RosterAlpha", "RosterBravo"], teams.Select(t => t.TeamName));
		Assert.Equal([2, 1], teams.Select(t => t.MemberCount));
		Assert.Equal(["Department19", "Department7"], teams.Select(t => t.DepartmentName!));
	}

	[Fact]
	public async Task BR_EVR_007_team_references_must_be_active_409_but_an_unchanged_one_is_kept()
	{
		var e = await Assert.ThrowsAsync<ConflictException>(() =>
			Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest { TeamName = "X", DepartmentId = 4040 })));
		Assert.Equal(EvrRosterRules.DepartmentMissing, e.Message);
		e = await Assert.ThrowsAsync<ConflictException>(() =>
			Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest { TeamName = "X", DefaultTeamLeadId = Leaver })));
		Assert.Equal(EvrRosterRules.TeamLeadNotActive, e.Message);

		// A team already pointing at a retired department and a leaver is renamed without touching them.
		_db.Db.RosterTeam(700, "Legacy", 4040, defaultLeadId: Leaver);
		var team = (await Teams(s => s.UpdateAsync(700, new SaveEvrRosterTeamRequest
		{
			TeamName = "Legacy 2", DepartmentId = 4040, DefaultTeamLeadId = Leaver
		}))).Data!;
		Assert.Equal(("Legacy 2", (int?)4040, (int?)Leaver), (team.TeamName, team.DepartmentId, team.DefaultTeamLeadId));
	}

	[Fact]
	public async Task BR_EVR_007_department_picker_lists_active_hris_departments()
	{
		var departments = (await Teams(s => s.GetDepartmentsAsync())).Data!;
		Assert.Equal([(19, "Department19"), (7, "Department7")], departments.Select(d => (d.Id, d.Name)));
	}

	// ---- Assignments --------------------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_007_assign_writes_one_active_app_EmployeeRosters_row()
	{
		var row = (await Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Newcomer, TeamId = RosterBravo }))).Data!;

		Assert.Equal((Newcomer, (int?)RosterBravo, "RosterBravo", (int?)null), (row.EmployeeId, row.TeamId, row.TeamName, row.TeamLeadId));
		Assert.Equal("First30 Last30|600||1|1|0", _db.Text("SELECT EmployeeName || '|' || TeamId || '|' || IFNULL(TeamLeadId, '') || '|' || " +
			$"IsActive || '|' || CreatedBy || '|' || (EmployeeSystemName IS NOT NULL) FROM app.EmployeeRosters WHERE EmployeeId = {Newcomer}"));
	}

	[Fact]
	public async Task BR_EVR_007_assigning_an_already_assigned_employee_is_409()
	{
		var e = await Assert.ThrowsAsync<ConflictException>(() =>
			Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Agent10, TeamId = RosterBravo })));
		Assert.Equal("This employee is already assigned to a team. Edit their existing assignment instead.", e.Message);
		Assert.Equal(1, _db.Scalar($"SELECT COUNT(*) FROM app.EmployeeRosters WHERE EmployeeId = {Agent10}"));
	}

	[Fact]
	public async Task BR_EVR_007_an_assignment_race_is_409_from_the_unique_index()
	{
		_db.Db.BeforeNextSave = () =>
		{
			_db.Db.Roster(Newcomer, RosterAlpha, TlA);
			return Task.CompletedTask;
		};
		var e = await Assert.ThrowsAsync<ConflictException>(() =>
			Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Newcomer, TeamId = RosterBravo })));
		Assert.Equal("This employee is already assigned to a team. Edit their existing assignment instead.", e.Message);
		// The unique index answered, not the service's own check (which ran before the racing insert).
		Assert.Equal("UX_EmployeeRosters_EmployeeId_Active", Assert.IsType<UniqueConstraintException>(e.InnerException).ConstraintName);
		Assert.Equal(1, _db.Scalar($"SELECT COUNT(*) FROM app.EmployeeRosters WHERE EmployeeId = {Newcomer}"));
	}

	[Fact]
	public async Task BR_EVR_007_a_removed_employee_can_be_assigned_again()
	{
		await Rosters(s => s.RemoveAsync(_db.RosterIdOf(Agent20)));
		await Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Agent20, TeamId = RosterAlpha, TeamLeadId = TlA }));
		Assert.Equal("0,1", _db.Text($"SELECT GROUP_CONCAT(IsActive) FROM (SELECT IsActive FROM app.EmployeeRosters WHERE EmployeeId = {Agent20} ORDER BY EmployeeRosterId)"));
	}

	[Fact]
	public async Task BR_EVR_007_reassign_after_remove_carries_EmployeeSystemName()
	{
		// R28: the SFR3 name link survives Remove from Team then Assign. The most recent removed row wins.
		_db.Db.Exec("INSERT INTO app.EmployeeRosters (EmployeeId, EmployeeName, EmployeeSystemName, TeamId, IsActive, CreatedBy, CreatedAt) " +
			$"VALUES ({Agent20}, 'Old', 'old20', {RosterBravo}, 0, 1, '2025-01-01 00:00:00')");
		await Rosters(s => s.RemoveAsync(_db.RosterIdOf(Agent20)));
		await Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Agent20, TeamId = RosterAlpha, TeamLeadId = TlA }));

		Assert.Equal("sys20", _db.Text($"SELECT EmployeeSystemName FROM app.EmployeeRosters WHERE EmployeeId = {Agent20} AND IsActive = 1"));
		// The removed rows keep theirs.
		Assert.Equal(2, _db.Scalar($"SELECT COUNT(*) FROM app.EmployeeRosters WHERE EmployeeId = {Agent20} AND IsActive = 0 AND EmployeeSystemName IS NOT NULL"));
	}

	[Fact]
	public async Task BR_EVR_007_reassign_leaves_EmployeeSystemName_empty_when_an_active_row_now_holds_it()
	{
		// R28 guard: UX_EmployeeRosters_EmployeeSystemName_Active (one active row per name, case-insensitive).
		await Rosters(s => s.RemoveAsync(_db.RosterIdOf(Agent20)));
		_db.Db.Exec($"UPDATE app.EmployeeRosters SET EmployeeSystemName = 'SYS20' WHERE EmployeeId = {Agent11} AND IsActive = 1");

		await Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Agent20, TeamId = RosterAlpha }));

		Assert.Equal(1, _db.Scalar($"SELECT COUNT(*) FROM app.EmployeeRosters WHERE EmployeeId = {Agent20} AND IsActive = 1 AND EmployeeSystemName IS NULL"));
		Assert.Equal("SYS20", _db.Text($"SELECT EmployeeSystemName FROM app.EmployeeRosters WHERE EmployeeId = {Agent11} AND IsActive = 1"));
	}

	[Fact]
	public async Task BR_EVR_007_assigning_to_a_deleted_team_is_409()
	{
		_db.Db.RosterTeam(700, "Retired", OtherDepartment, active: false);
		foreach (var teamId in new[] { 700, 4242 })
		{
			var e = await Assert.ThrowsAsync<ConflictException>(() =>
				Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Newcomer, TeamId = teamId })));
			Assert.Equal("The selected team does not exist or has been deleted.", e.Message);
		}
		var edit = await Assert.ThrowsAsync<ConflictException>(() =>
			Rosters(s => s.UpdateAsync(_db.RosterIdOf(Agent10), new UpdateEvrEmployeeRosterRequest { TeamId = 700 })));
		Assert.Equal("The selected team does not exist or has been deleted.", edit.Message);
	}

	[Fact]
	public void BR_EVR_007_assign_request_shape_is_400()
	{
		var validator = new AssignEvrEmployeeRosterRequestValidator();
		Assert.Equal(["An employee cannot be their own team lead."],
			validator.Validate(new AssignEvrEmployeeRosterRequest { EmployeeId = 30, TeamId = 1, TeamLeadId = 30 }).Errors.Select(e => e.ErrorMessage));
		Assert.Equal(["Employee is required.", "Team is required."],
			validator.Validate(new AssignEvrEmployeeRosterRequest()).Errors.Select(e => e.ErrorMessage));
		Assert.True(validator.Validate(new AssignEvrEmployeeRosterRequest { EmployeeId = 30, TeamId = 1 }).IsValid);
		Assert.Equal(["Team is required."],
			new UpdateEvrEmployeeRosterRequestValidator().Validate(new UpdateEvrEmployeeRosterRequest()).Errors.Select(e => e.ErrorMessage));
	}

	[Fact]
	public async Task BR_EVR_007_editing_to_be_your_own_team_lead_is_400()
	{
		var e = await Assert.ThrowsAsync<ValidationException>(() => Rosters(s => s.UpdateAsync(_db.RosterIdOf(Agent10),
			new UpdateEvrEmployeeRosterRequest { TeamId = RosterAlpha, TeamLeadId = Agent10 })));
		Assert.Equal(["An employee cannot be their own team lead."], e.Errors.Values.SelectMany(v => v));
	}

	[Theory]
	[InlineData(NonOps)]
	[InlineData(Leaver)]
	[InlineData(4242)]
	public async Task BR_EVR_007_only_active_operations_employees_are_assigned_409(int employeeId)
	{
		var e = await Assert.ThrowsAsync<ConflictException>(() =>
			Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = employeeId, TeamId = RosterAlpha })));
		Assert.Equal(EvrRosterRules.EmployeeNotEligible, e.Message);
	}

	[Fact]
	public async Task BR_EVR_007_department_15_counts_as_operations()
	{
		await Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Dept15Employee, TeamId = RosterAlpha }));
		Assert.Equal(1, _db.Scalar($"SELECT COUNT(*) FROM app.EmployeeRosters WHERE EmployeeId = {Dept15Employee} AND IsActive = 1"));
	}

	[Fact]
	public async Task BR_EVR_007_a_new_team_lead_must_be_an_active_employee_409()
	{
		var e = await Assert.ThrowsAsync<ConflictException>(() =>
			Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Newcomer, TeamId = RosterAlpha, TeamLeadId = Leaver })));
		Assert.Equal(EvrRosterRules.TeamLeadNotActive, e.Message);
		e = await Assert.ThrowsAsync<ConflictException>(() => Rosters(s => s.UpdateAsync(_db.RosterIdOf(Agent10),
			new UpdateEvrEmployeeRosterRequest { TeamId = RosterAlpha, TeamLeadId = 4242 })));
		Assert.Equal(EvrRosterRules.TeamLeadNotActive, e.Message);
	}

	[Fact]
	public async Task BR_EVR_007_edit_changes_team_and_lead_only_and_keeps_the_employee_and_EmployeeSystemName()
	{
		var id = _db.RosterIdOf(Agent10);
		var row = (await Rosters(s => s.UpdateAsync(id, new UpdateEvrEmployeeRosterRequest
		{
			EmployeeId = Agent20, TeamId = RosterBravo, TeamLeadId = TlB
		}))).Data!;

		Assert.Equal((Agent10, (int?)RosterBravo, (int?)TlB), (row.EmployeeId, row.TeamId, row.TeamLeadId));
		Assert.Equal("10|Last10, First10|sys10|600|3|1|1", _db.Text("SELECT EmployeeId || '|' || EmployeeName || '|' || EmployeeSystemName || '|' || " +
			$"TeamId || '|' || TeamLeadId || '|' || IsActive || '|' || UpdatedBy FROM app.EmployeeRosters WHERE EmployeeRosterId = {id}"));
		Assert.Equal(1, _db.Scalar($"SELECT COUNT(*) FROM app.EmployeeRosters WHERE EmployeeId = {Agent20} AND IsActive = 1"));
	}

	[Fact]
	public async Task BR_EVR_007_edit_clearing_the_lead_falls_back_to_the_team_default()
	{
		_db.Db.Exec($"UPDATE app.RosterTeams SET DefaultTeamLeadId = {TlB} WHERE TeamId = {RosterBravo}");
		var row = (await Rosters(s => s.UpdateAsync(_db.RosterIdOf(Agent20), new UpdateEvrEmployeeRosterRequest { TeamId = RosterBravo }))).Data!;
		Assert.Null(row.TeamLeadId);
		Assert.Equal((int?)TlB, row.EffectiveTeamLeadId);
		Assert.Equal("First3 Last3", row.EffectiveTeamLeadName);
	}

	[Fact]
	public async Task BR_EVR_007_remove_is_soft_and_keeps_EmployeeSystemName()
	{
		var id = _db.RosterIdOf(Agent11);
		var before = _db.Scalar("SELECT COUNT(*) FROM app.EmployeeRosters");
		await Rosters(s => s.RemoveAsync(id));

		Assert.Equal(before, _db.Scalar("SELECT COUNT(*) FROM app.EmployeeRosters"));
		Assert.Equal("0|sys11|1", _db.Text($"SELECT IsActive || '|' || EmployeeSystemName || '|' || UpdatedBy FROM app.EmployeeRosters WHERE EmployeeRosterId = {id}"));
		await Assert.ThrowsAsync<NotFoundException>(() => Rosters(s => s.GetByIdAsync(id)));
		await Assert.ThrowsAsync<NotFoundException>(() => Rosters(s => s.RemoveAsync(id)));
		await Assert.ThrowsAsync<NotFoundException>(() => Rosters(s => s.UpdateAsync(id, new UpdateEvrEmployeeRosterRequest { TeamId = RosterAlpha })));
	}

	// ---- Team reach sees the writes (BR-ACC-001, BR-ACC-010) ----------------------------------------------------

	[Fact]
	public async Task BR_EVR_007_writes_land_in_team_reach_through_the_production_directory()
	{
		Assert.Equal([Agent10, Agent11], (await _db.TeamOf(TlA)).Order());

		// Edit: agent 20 moves to TlA.
		await Rosters(s => s.UpdateAsync(_db.RosterIdOf(Agent20), new UpdateEvrEmployeeRosterRequest { TeamId = RosterAlpha, TeamLeadId = TlA }));
		Assert.Equal([Agent10, Agent11, Agent20], (await _db.TeamOf(TlA)).Order());
		Assert.Empty(await _db.TeamOf(TlB));

		// Assign with no own lead: the team's default lead reaches them (effective lead).
		var team = await NewTeam("Charlie", OtherDepartment, defaultLead: TlB);
		await Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Newcomer, TeamId = team }));
		Assert.Equal([Newcomer], await _db.TeamOf(TlB));

		// Remove: out of reach.
		await Rosters(s => s.RemoveAsync(_db.RosterIdOf(Agent10)));
		Assert.Equal([Agent11, Agent20], (await _db.TeamOf(TlA)).Order());
	}

	[Fact]
	public async Task BR_EVR_007_record_scope_reach_follows_the_roster_write()
	{
		async Task<List<int>> VisibleToTlA()
		{
			await using var request = _db.Db.Request(TlA);
			var sp = request.ServiceProvider;
			var query = await sp.GetRequiredService<IRecordScope>().ApplyAsync(
				sp.GetRequiredService<IUnitOfWork>().Repository<VwEvrTraineeEmployee>().Query(), ScopePolicies.Evr, e => e.EmployeeId);
			return (await sp.GetRequiredService<IQueryExecutor>().ToListAsync(query.Select(e => e.EmployeeId))).Order().ToList();
		}

		// Self-reach keeps TlA in their own list (IRecordScope); the team is the roster's.
		Assert.Equal([TlA, Agent10, Agent11], await VisibleToTlA());
		await Rosters(s => s.UpdateAsync(_db.RosterIdOf(Agent20), new UpdateEvrEmployeeRosterRequest { TeamId = RosterAlpha, TeamLeadId = TlA }));
		Assert.Equal([TlA, Agent10, Agent11, Agent20], await VisibleToTlA());
	}

	[Fact]
	public async Task BR_EVR_007_a_removed_employee_has_no_record_created_about_them_BR_ACC_010()
	{
		await Rosters(s => s.RemoveAsync(_db.RosterIdOf(Agent10)));

		await using var request = _db.Db.Request(EvrRosterDb.Admin);
		var e = await Assert.ThrowsAsync<ConflictException>(() => request.ServiceProvider.GetRequiredService<IRecordScope>()
			.EnsureCanCreateAboutAsync(ScopePolicies.EmployeeRecord, Agent10));
		Assert.Equal("This employee is not on the Team Roster. Add them to a team before creating a record about them.", e.Message);
	}

	// ---- Employees tab ------------------------------------------------------------------------------------------

	[Fact]
	public async Task BR_EVR_007_employees_tab_lists_operations_employees_assigned_or_not()
	{
		// A leaver still holding an active assignment is listed, so the assignment can be removed.
		_db.Db.Roster(Leaver, RosterBravo, TlB);
		var rows = (await Rosters(s => s.ListAsync(new EvrEmployeeRosterFilter()))).Data!;

		Assert.Equal([Agent10, Agent11, Agent20, Newcomer, Dept15Employee, Leaver], rows.Select(r => r.EmployeeId).Where(id => id >= 10));
		var newcomer = rows.Single(r => r.EmployeeId == Newcomer);
		Assert.Equal(((int?)null, (int?)null, "First30 Last30", true), (newcomer.EmployeeRosterId, newcomer.TeamId, newcomer.EmployeeName, newcomer.IsActiveEmployee));
		var agent = rows.Single(r => r.EmployeeId == Agent10);
		Assert.Equal(((int?)_db.RosterIdOf(Agent10), "RosterAlpha", (int?)TlA, "First2 Last2", (int?)TlA),
			(agent.EmployeeRosterId, agent.TeamName, agent.TeamLeadId, agent.TeamLeadName, agent.EffectiveTeamLeadId));
		Assert.False(rows.Single(r => r.EmployeeId == Leaver).IsActiveEmployee);
		Assert.DoesNotContain(rows, r => r.EmployeeId == NonOps);
	}

	[Fact]
	public async Task BR_EVR_007_employees_tab_filters()
	{
		Assert.Equal([Agent10, Agent11], (await Rosters(s => s.ListAsync(new EvrEmployeeRosterFilter { TeamId = RosterAlpha }))).Data!.Select(r => r.EmployeeId));
		Assert.Equal([Agent20], (await Rosters(s => s.ListAsync(new EvrEmployeeRosterFilter { TeamLeadId = TlB }))).Data!.Select(r => r.EmployeeId));
		Assert.DoesNotContain((await Rosters(s => s.ListAsync(new EvrEmployeeRosterFilter { Unassigned = true }))).Data!, r => r.EmployeeRosterId is not null);
		Assert.Equal([Agent11], (await Rosters(s => s.ListAsync(new EvrEmployeeRosterFilter { Search = "last11" }))).Data!.Select(r => r.EmployeeId));
		Assert.All((await Rosters(s => s.ListAsync(new EvrEmployeeRosterFilter { DepartmentId = Sfr3Department }))).Data!,
			r => Assert.Equal(Sfr3Department, r.DepartmentId));
	}

	[Fact]
	public async Task BR_EVR_007_team_lead_picker_is_the_active_employees()
	{
		var leads = (await Rosters(s => s.GetTeamLeadCandidatesAsync())).Data!;
		Assert.Contains(leads, l => l.Id == TlA && l.Name == "First2 Last2");
		Assert.Contains(leads, l => l.Id == NonOps);
		Assert.DoesNotContain(leads, l => l.Id == Leaver);
	}

	// ---- Access (BR-EVR-001) ------------------------------------------------------------------------------------

	[Theory]
	[InlineData(TeamLead)]
	[InlineData(SeniorTeamLead)]
	[InlineData(DepartmentLead)]
	[InlineData(Agent)]
	[InlineData(HrPersonnel)]
	public async Task BR_EVR_007_only_a_type_that_reaches_every_trainee_reads_or_changes_the_team_roster(string code)
	{
		var id = _db.RosterIdOf(Agent10);
		await Assert.ThrowsAsync<ForbiddenException>(() => Teams(s => s.GetAllAsync(), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Teams(s => s.GetByIdAsync(RosterAlpha), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Teams(s => s.GetDepartmentsAsync(), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest { TeamName = "T" }), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Teams(s => s.UpdateAsync(RosterAlpha, new SaveEvrRosterTeamRequest { TeamName = "T" }), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Teams(s => s.DeleteAsync(RosterAlpha), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rosters(s => s.ListAsync(new EvrEmployeeRosterFilter()), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rosters(s => s.GetByIdAsync(id), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rosters(s => s.GetTeamLeadCandidatesAsync(), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Newcomer, TeamId = RosterAlpha }), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rosters(s => s.UpdateAsync(id, new UpdateEvrEmployeeRosterRequest { TeamId = RosterBravo }), TlA, code));
		await Assert.ThrowsAsync<ForbiddenException>(() => Rosters(s => s.RemoveAsync(id), TlA, code));
		Assert.Equal(1, _db.Scalar($"SELECT IsActive FROM app.EmployeeRosters WHERE EmployeeRosterId = {id}"));
	}

	[Theory]
	[InlineData(OperationsManager)]
	[InlineData(BusinessProcessManager)]
	public async Task BR_EVR_007_operations_and_business_process_managers_maintain_the_roster(string code)
	{
		await Rosters(s => s.AssignAsync(new AssignEvrEmployeeRosterRequest { EmployeeId = Newcomer, TeamId = RosterAlpha }), TlA, code);
		var team = (await Teams(s => s.CreateAsync(new SaveEvrRosterTeamRequest { TeamName = "By " + code }), TlA, code)).Data!;
		Assert.Equal(TlA, _db.Scalar($"SELECT CreatedBy FROM app.RosterTeams WHERE TeamId = {team.TeamId}"));
	}

	// ---- Roster page --------------------------------------------------------------------------------------------

	private Task<ApiResponseList> Roster(EvrRosterFilter? filter = null, int caller = EvrRosterDb.Admin, params string[] codes) =>
		_db.As<IEvrRosterService, ApiResponseList>(caller, async s => new((await s.ListAsync(filter ?? new EvrRosterFilter())).Data!), codes);

	private sealed record ApiResponseList(List<EvrRosterRowDto> Rows);

	[Fact]
	public async Task BR_EVR_007_roster_page_lists_active_operations_employees_with_their_roster_team()
	{
		var rows = (await Roster()).Rows;

		// ScorecardDb's people are all operations (group 2, core service 2); 31 is department 15 but core service 1,
		// 32 is not operations, 33 has left.
		Assert.DoesNotContain(rows, r => r.EmployeeId is Dept15Employee or NonOps or Leaver);
		var agent = rows.Single(r => r.EmployeeId == Agent20);
		Assert.Equal(("E20", "First20 Last20", "Last20, First20", (int?)RosterBravo, "RosterBravo"),
			(agent.Eid, agent.Name, agent.SortName, agent.TeamId, agent.TeamName));
		Assert.Null(rows.Single(r => r.EmployeeId == Newcomer).TeamId);
		// Ordered by last name, then first name.
		Assert.Equal(rows.OrderBy(r => r.SortName, StringComparer.Ordinal).Select(r => r.EmployeeId), rows.Select(r => r.EmployeeId));
	}

	[Fact]
	public async Task BR_EVR_007_roster_page_filters_by_department_roster_team_and_search()
	{
		Assert.Equal([Agent10, Agent11], (await Roster(new EvrRosterFilter { TeamId = RosterAlpha })).Rows.Select(r => r.EmployeeId).Order());
		Assert.All((await Roster(new EvrRosterFilter { DepartmentId = OtherDepartment })).Rows, r => Assert.Equal(OtherDepartment, r.DepartmentId));
		Assert.Equal([Agent20], (await Roster(new EvrRosterFilter { Search = "E20" })).Rows.Select(r => r.EmployeeId));
		Assert.Equal([Agent11], (await Roster(new EvrRosterFilter { Search = "first11 last" })).Rows.Select(r => r.EmployeeId));
	}

	[Fact]
	public async Task BR_EVR_007_roster_page_shows_a_regularisation_date_only_when_it_is_real()
	{
		_db.Hris(40, OtherDepartment, regularized: "1900-01-01 00:00:00");
		_db.Hris(41, OtherDepartment, regularized: "2026-06-30 00:00:00");
		var rows = (await Roster()).Rows;
		Assert.Null(rows.Single(r => r.EmployeeId == 40).RegularizationDate);
		Assert.Equal(new DateOnly(2026, 6, 30), rows.Single(r => r.EmployeeId == 41).RegularizationDate);
	}

	[Fact]
	public async Task BR_EVR_007_roster_page_needs_a_type_that_reaches_every_trainee()
	{
		// Ruling R27: Roster reads, like every Team Roster call, need reach All under ScopePolicies.Evr (403 otherwise).
		await Assert.ThrowsAsync<ForbiddenException>(() => Roster(caller: TlA, codes: TeamLead));
		await Assert.ThrowsAsync<ForbiddenException>(() => Roster(caller: Agent10, codes: Agent));
		await Assert.ThrowsAsync<ForbiddenException>(() => Roster(caller: Hr, codes: HrPersonnel));
		Assert.Contains((await Roster(caller: TlA, codes: OperationsManager)).Rows, r => r.EmployeeId == Agent20);
	}

	[Theory]
	[InlineData("2026-01-01", null, null)]
	[InlineData("2026-01-01", "1900-01-01", null)]
	[InlineData("2026-01-01", "2025-12-31", null)]
	[InlineData("2026-01-01", "2026-01-01", "2026-01-01")]
	[InlineData("2026-01-01", "2026-07-01", "2026-07-01")]
	public void BR_EVR_007_regularisation_date_placeholder_rule(string hired, string? regularized, string? shown) =>
		Assert.Equal(shown is null ? null : DateOnly.Parse(shown, System.Globalization.CultureInfo.InvariantCulture),
			EvrRosterRules.DisplayRegularizationDate(DateOnly.Parse(hired, System.Globalization.CultureInfo.InvariantCulture),
				regularized is null ? null : DateTime.Parse(regularized, System.Globalization.CultureInfo.InvariantCulture)));
}
