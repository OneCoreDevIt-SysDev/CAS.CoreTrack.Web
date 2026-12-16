using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Infrastructure.Identity;
using CAS.CoreTrack.Application.Tests.Scorecard;
using Microsoft.Extensions.DependencyInjection;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// <see cref="EvrDb"/> for the Team Roster (Plan 09 Task 2d, BR-EVR-007), with two changes so the roster writes are
/// judged by the real machinery:
/// <list type="bullet">
/// <item>The production <see cref="EmployeeDirectory"/> over <see cref="EmployeeDirectorySource"/> replaces the
/// harness's fixed org chart, so team reach (BR-ACC-001) and the roster gate (BR-ACC-010) are read from the very
/// <c>app.EmployeeRosters</c> / <c>app.RosterTeams</c> rows the services write. The logins it needs
/// (<c>app.CombinedUserInformationView</c>, user id = employee id + 1000 as the fake caller says) are added.</item>
/// <item>The filtered unique indexes of references/database/Current/app_tables.sql are added to the two tables
/// (case-insensitive, like the SQL Server collation), so a race reaches the real 409 mapping.</item>
/// </list>
/// The seeded roster (ScorecardDb): RosterAlpha (500, department 19) holds agents 10 and 11 under TlA; RosterBravo
/// (600, department 7) holds agent 20 under TlB. <see cref="Newcomer"/> is an active operations employee on no team.
/// </summary>
public sealed class EvrRosterDb : IDisposable
{
	public const int Admin = ScorecardDb.Admin, TlA = ScorecardDb.TlA, TlB = ScorecardDb.TlB, Hr = ScorecardDb.Hr;
	public const int Agent10 = ScorecardDb.Agent10, Agent11 = ScorecardDb.Agent11, Agent20 = ScorecardDb.Agent20;
	public const int RosterAlpha = ScorecardDb.RosterAlpha, RosterBravo = ScorecardDb.RosterBravo;
	public const int Sfr3Department = ScorecardDb.Sfr3Department, OtherDepartment = ScorecardDb.OtherDepartment;

	/// <summary>Active, operations (group 2, core service 2), department 7, not on the roster.</summary>
	public const int Newcomer = 30;

	/// <summary>Active, department 15 (the extra operations department), core service 1, not on the roster.</summary>
	public const int Dept15Employee = 31;

	/// <summary>Active but not operations (group 1, core service 1, department 40).</summary>
	public const int NonOps = 32;

	/// <summary>Operations but inactive in HRIS.</summary>
	public const int Leaver = 33;

	public EvrRosterDb()
	{
		Evr = new EvrDb(services =>
		{
			services.AddScoped<IEmployeeDirectorySource, EmployeeDirectorySource>();
			services.AddScoped<IEmployeeDirectory, EmployeeDirectory>();
		});
		Db.Exec("""
			CREATE TABLE app.CombinedUserInformationView (user_id INTEGER, user_email TEXT, user_type INTEGER,
				is_active INTEGER, is_lock_out INTEGER, login_attemps INTEGER, user_reference_id INTEGER,
				first_name TEXT, last_name TEXT, DepartmentId INTEGER);
			CREATE TABLE app.UserAccessTypes (UserAccessTypeId INTEGER PRIMARY KEY, AccessTypeCode TEXT,
				AccessTypeName TEXT, DisplayOrder INTEGER, IsActive INTEGER);
			CREATE TABLE app.UserAccess (UserAccessId INTEGER PRIMARY KEY, UserId INTEGER,
				UserAccessTypeId INTEGER, IsActive INTEGER);
			CREATE UNIQUE INDEX app.UX_RosterTeams_TeamName_Active ON RosterTeams (TeamName COLLATE NOCASE) WHERE IsActive = 1;
			CREATE UNIQUE INDEX app.UX_EmployeeRosters_EmployeeId_Active ON EmployeeRosters (EmployeeId) WHERE IsActive = 1;
			CREATE UNIQUE INDEX app.UX_EmployeeRosters_EmployeeSystemName_Active ON EmployeeRosters (EmployeeSystemName COLLATE NOCASE)
				WHERE IsActive = 1 AND EmployeeSystemName IS NOT NULL;
			""");
		foreach (var id in new[] { Admin, TlA, TlB, Hr, Agent10, Agent11, Agent20, Newcomer })
			Db.Exec($"INSERT INTO app.CombinedUserInformationView VALUES ({id + 1000}, 'u{id}@corp.test', 1, 1, 0, 0, {id}, 'F', 'L', NULL)");

		Hris(Newcomer, department: OtherDepartment);
		Hris(Dept15Employee, department: 15, group: 1, coreService: 1);
		Hris(NonOps, department: 40, group: 1, coreService: 1);
		Hris(Leaver, department: OtherDepartment, active: false);
	}

	public EvrDb Evr { get; }

	public ScorecardDb Db => Evr.Db;

	public DateTime Now => Evr.Now;

	/// <summary>An app.TraineeEmployeeView row: "First{id} Last{id}", EID "E{id}", hired 2026-01-01.</summary>
	public void Hris(int id, int department, int group = 2, int coreService = 2, bool active = true, string? regularized = null) =>
		Db.Exec("INSERT INTO app.TraineeEmployeeView VALUES " +
			$"({id}, 'E{id}', 'First{id}', 'Last{id}', 'Regular', '2026-01-01', {department}, 'Department{department}', {group}, " +
			$"{coreService}, 999, 'HrisTeam999', NULL, 'e{id}@corp.test', {(active ? 1 : 0)}, 'Position{id}', " +
			$"{(regularized is null ? "NULL" : $"'{regularized}'")})");

	public Task<T> As<TService, T>(int caller, Func<TService, Task<T>> call, params string[] codes) where TService : notnull =>
		Evr.As(caller, call, codes);

	public long Scalar(string sql) => Db.Scalar(sql);

	public string? Text(string sql) => Db.Text(sql);

	/// <summary>The active assignment of an employee, read past the services.</summary>
	public int RosterIdOf(int employeeId) =>
		(int)Db.Scalar($"SELECT EmployeeRosterId FROM app.EmployeeRosters WHERE EmployeeId = {employeeId} AND IsActive = 1");

	/// <summary>Team reach as the record scope sees it: the employees <paramref name="lead"/> leads (BR-ACC-001).</summary>
	public async Task<IReadOnlySet<int>> TeamOf(int lead)
	{
		await using var request = Db.Request(lead);
		return await request.ServiceProvider.GetRequiredService<IEmployeeDirectory>().TeamMemberIdsAsync(lead, includeSubTeams: false);
	}

	public void Dispose() => Evr.Dispose();
}
