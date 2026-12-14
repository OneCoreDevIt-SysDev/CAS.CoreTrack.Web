using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Common.Interfaces;
using CAS.CoreTrack.Application.Features.Policies;
using CAS.CoreTrack.Application.Tests.Scorecard;
using CAS.CoreTrack.Infrastructure.Files;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NSubstitute;
using static CAS.CoreTrack.Application.Common.Access.AccessTypeCodes;

namespace CAS.CoreTrack.Application.Tests.Policies;

/// <summary>
/// <see cref="ScorecardDb"/> (SQLite, the real CurrentApplicationDbContext model, unit of work, audit interceptor,
/// <c>RecordScope</c> and the Application services) plus the pol tables (references/database/Current/pol_tables.sql +
/// pol_align_1's StoredFileName), the REAL <see cref="LocalFileStore"/> / <see cref="LocalFileReader"/> over a temporary
/// <c>Files:Root</c>, and a recording <see cref="IPolicyDocumentStamper"/>.
/// <para>The caller and the org chart are this class's own (a Department Lead, a Senior Team Lead, an OM and a login
/// with no HRIS id join the scorecard people). Departments 19 and 7; teams 100 (19: TlA leads Agent10, Agent11),
/// 300 (19: Dl19, Stl) and 200 (7). Stl leads TlA, so their sub-team is Agent10 and Agent11.</para>
/// <para>Roles: 1 Management {ManagementSignature} (order 2), 2 HR Manager {HRManagerSignature} (order 1), 3 Retired
/// {RetiredSignature} (inactive).</para>
/// </summary>
public sealed class PolicyDb : IDisposable
{
	public const int Admin = ScorecardDb.Admin, TlA = ScorecardDb.TlA, TlB = ScorecardDb.TlB, Hr = ScorecardDb.Hr;
	public const int Agent10 = ScorecardDb.Agent10, Agent11 = ScorecardDb.Agent11, Agent20 = ScorecardDb.Agent20;
	public const int Dl19 = 30, Dl7 = 31, Stl = 40, Om = 50;

	/// <summary>An active employee HRIS gives no department.</summary>
	public const int NoDepartment = 60;

	public const int Department19 = 19, Department7 = 7;
	public const int AlphaTeam = 100, BravoTeam = 200, LeadTeam = 300;

	/// <summary>
	/// Team Roster teams (ScorecardDb's seed, ISS-010): RosterAlpha (department 19) holds Agent10 and Agent11, RosterBravo
	/// (department 7) holds Agent20. The ids differ from the HRIS teams (100 / 200) so reading the wrong source fails.
	/// Nobody else is rostered (TlA, TlB, Dl19, Dl7, Stl, Om, Admin are not).
	/// </summary>
	public const int RosterAlpha = ScorecardDb.RosterAlpha, RosterBravo = ScorecardDb.RosterBravo;
	public const int ManagementRole = 1, HrManagerRole = 2, RetiredRole = 3;

	/// <summary>A minimal real Word package: passes the content check AND the package inspector (final fix wave).</summary>
	public static readonly byte[] DocxBytes = Documents.PolicyPackages.Minimal();

	private sealed record Person(string[] Codes, int? Department, int? Team);

	private readonly Dictionary<int, Person> _people = new()
	{
		[Admin] = new([AccessTypeCodes.Admin], Department7, BravoTeam),
		[TlA] = new([TeamLead], Department19, AlphaTeam),
		[TlB] = new([TeamLead], Department7, BravoTeam),
		[Hr] = new([HrPersonnel], Department7, BravoTeam),
		[Agent10] = new([Agent], Department19, AlphaTeam),
		[Agent11] = new([Agent], Department19, AlphaTeam),
		[Agent20] = new([Agent], Department7, BravoTeam),
		[Dl19] = new([DepartmentLead], Department19, LeadTeam),
		[Dl7] = new([DepartmentLead], Department7, BravoTeam),
		[Stl] = new([SeniorTeamLead], Department19, LeadTeam),
		[Om] = new([OperationsManager], Department7, BravoTeam),
		[NoDepartment] = new([Agent], null, null),
	};

	private static readonly Dictionary<int, HashSet<int>> Teams = new()
	{
		[TlA] = [Agent10, Agent11],
		[TlB] = [Agent20],
		[Stl] = [TlA],
	};

	public PolicyDb()
	{
		Directory.CreateDirectory(FilesRoot);
		Db = new ScorecardDb(services =>
		{
			var configuration = new ConfigurationBuilder()
				.AddInMemoryCollection(new Dictionary<string, string?> { ["Files:Root"] = FilesRoot }).Build();
			var environment = Substitute.For<IHostEnvironment>();
			environment.ContentRootPath.Returns(ContentRoot);
			services.AddScoped<IFileStore>(_ => new LocalFileStore(configuration, environment, new DenyAllFileTypePolicySource()));
			services.AddScoped<IFileReader>(_ => new LocalFileReader(configuration, environment));
			services.AddSingleton<IPolicyDocumentStamper>(Stamper);
			services.AddSingleton<IPolicyDocumentInspector, CAS.CoreTrack.Infrastructure.Documents.PolicyPackageInspector>();

			services.AddScoped<PolicySession>();
			services.AddScoped(sp =>
			{
				var session = sp.GetRequiredService<PolicySession>();
				var user = Substitute.For<ICurrentUser>();
				user.UserId.Returns(_ => session.UserId);
				user.IsAuthenticated.Returns(true);
				user.GetEmployeeIdAsync(Arg.Any<CancellationToken>()).Returns(_ => ValueTask.FromResult(session.EmployeeId));
				user.GetAccessTypeCodesAsync(Arg.Any<CancellationToken>())
					.Returns(_ => ValueTask.FromResult<IReadOnlyCollection<string>>(session.Codes));
				user.HasPermissionAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(c =>
					ValueTask.FromResult(session.Permissions is not { } granted || granted.Contains(c.Arg<string>())));
				return user;
			});
			services.AddScoped(sp =>
			{
				var session = sp.GetRequiredService<PolicySession>();
				var directory = Substitute.For<IEmployeeDirectory>();
				directory.CurrentEmployeeIdAsync(Arg.Any<CancellationToken>()).Returns(_ => session.EmployeeId);
				directory.IsRosteredAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(c => _people.ContainsKey(c.Arg<int>())); // BR-ACC-010: the seeded people are rostered
				directory.GetAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(c =>
					_people.TryGetValue(c.Arg<int>(), out var p)
						? new EmployeeInfo(c.Arg<int>(), "F", "L", null, p.Department, $"Department{p.Department}", null, true, p.Codes)
						: null);
				directory.TeamMemberIdsAsync(Arg.Any<int>(), Arg.Any<bool>(), Arg.Any<CancellationToken>()).Returns(c =>
				{
					var lead = c.Arg<int>();
					var own = Teams.TryGetValue(lead, out var team) ? team : [];
					if (!c.Arg<bool>()) return (IReadOnlySet<int>)own;
					return own.Concat(own.SelectMany(m => Teams.TryGetValue(m, out var sub) ? sub : [])).ToHashSet();
				});
				directory.DepartmentEmployeeIdsAsync(Arg.Any<int>(), Arg.Any<CancellationToken>()).Returns(c =>
					(IReadOnlySet<int>)_people.Where(p => p.Value.Department == c.Arg<int>()).Select(p => p.Key).ToHashSet());
				directory.SeniorStaffCodesAsync(Arg.Any<CancellationToken>()).Returns(new Dictionary<int, IReadOnlyList<string>>());
				return directory;
			});
		});

		Db.Exec("""
			ATTACH DATABASE ':memory:' AS pol;
			CREATE TABLE pol.Documents (DocumentId INTEGER PRIMARY KEY AUTOINCREMENT, DocumentName TEXT NOT NULL,
				FileName TEXT NOT NULL, StoredFileName TEXT UNIQUE, IsDeleted INTEGER NOT NULL DEFAULT 0,
				CreatedBy INTEGER NOT NULL, CreatedAt TEXT NOT NULL, UpdatedBy INTEGER, UpdatedAt TEXT);
			CREATE TABLE pol.DocumentPermissions (PermissionId INTEGER PRIMARY KEY AUTOINCREMENT,
				DocumentId INTEGER NOT NULL REFERENCES Documents (DocumentId), DepartmentId INTEGER NOT NULL, TeamId INTEGER,
				EmployeeId INTEGER,
				ScopeLevel TEXT GENERATED ALWAYS AS (CASE WHEN EmployeeId IS NOT NULL THEN 'EMPLOYEE'
					WHEN TeamId IS NOT NULL THEN 'TEAM' ELSE 'DEPARTMENT' END) VIRTUAL,
				CreatedBy INTEGER NOT NULL, CreatedAt TEXT NOT NULL,
				UNIQUE (DocumentId, DepartmentId, TeamId, EmployeeId));
			CREATE TABLE pol.Acknowledgments (AcknowledgmentId INTEGER PRIMARY KEY AUTOINCREMENT,
				DocumentId INTEGER NOT NULL REFERENCES Documents (DocumentId), EmployeeId INTEGER NOT NULL,
				EmployeeSignature TEXT NOT NULL, SignedAt TEXT NOT NULL, UNIQUE (DocumentId, EmployeeId));
			CREATE TABLE pol.ManagementRoles (ManagementRoleId INTEGER PRIMARY KEY, RoleCode TEXT NOT NULL UNIQUE,
				RoleLabel TEXT NOT NULL, TemplatePlaceholder TEXT NOT NULL UNIQUE, DisplayOrder INTEGER,
				IsActive INTEGER NOT NULL DEFAULT 1, CreatedBy INTEGER, CreatedAt TEXT NOT NULL DEFAULT '2026-01-01 00:00:00',
				UpdatedBy INTEGER, UpdatedAt TEXT);
			CREATE TABLE pol.DocumentManagementRoleMap (MapId INTEGER PRIMARY KEY AUTOINCREMENT,
				DocumentId INTEGER NOT NULL REFERENCES Documents (DocumentId),
				ManagementRoleId INTEGER NOT NULL REFERENCES ManagementRoles (ManagementRoleId),
				UNIQUE (DocumentId, ManagementRoleId));
			CREATE TABLE pol.ManagementSignatures (ManagementSignatureId INTEGER PRIMARY KEY AUTOINCREMENT,
				DocumentId INTEGER NOT NULL REFERENCES Documents (DocumentId),
				ManagementRoleId INTEGER NOT NULL REFERENCES ManagementRoles (ManagementRoleId), SignedByUserId INTEGER NOT NULL,
				SignedByEmployeeId INTEGER, SignedByName TEXT, Signature TEXT NOT NULL, SignedAt TEXT NOT NULL,
				IsDeleted INTEGER NOT NULL DEFAULT 0);
			CREATE UNIQUE INDEX pol.UX_ManagementSignatures_Document_Role_Active
				ON ManagementSignatures (DocumentId, ManagementRoleId) WHERE IsDeleted = 0;
			CREATE TABLE pol.EmployeeAdminSignatures (AdminSignatureId INTEGER PRIMARY KEY AUTOINCREMENT,
				DocumentId INTEGER NOT NULL REFERENCES Documents (DocumentId), EmployeeId INTEGER NOT NULL,
				SignedByUserId INTEGER NOT NULL, SignedByEmployeeId INTEGER, SignedByName TEXT, Signature TEXT NOT NULL,
				SignedAt TEXT NOT NULL, IsDeleted INTEGER NOT NULL DEFAULT 0);
			CREATE UNIQUE INDEX pol.UX_EmployeeAdminSignatures_Document_Employee_Active
				ON EmployeeAdminSignatures (DocumentId, EmployeeId) WHERE IsDeleted = 0;

			INSERT INTO pol.ManagementRoles (ManagementRoleId, RoleCode, RoleLabel, TemplatePlaceholder, DisplayOrder, IsActive) VALUES
				(1, 'Management', 'Management', '{ManagementSignature}', 2, 1),
				(2, 'HRManager', 'HR Manager', '{HRManagerSignature}', 1, 1),
				(3, 'Retired', 'Retired Role', '{RetiredSignature}', 3, 0);
			""");

		// The people ScorecardDb does not seed (the others are already in app.OperationEmployeeView).
		foreach (var id in new[] { Dl19, Dl7, Stl, Om, NoDepartment })
			Hire(id, _people[id].Department, _people[id].Team, active: true, register: false);
	}

	public ScorecardDb Db { get; }

	public RecordingStamper Stamper { get; } = new();

	public string FilesRoot { get; } = Path.Combine(Path.GetTempPath(), "ct-pol-files-" + Guid.NewGuid().ToString("N"));

	private string ContentRoot { get; } = Path.Combine(Path.GetTempPath(), "ct-pol-content-" + Guid.NewGuid().ToString("N"));

	/// <summary>
	/// One HTTP request as <paramref name="employeeId"/> (null = a login with no HRIS id) with their types (or the
	/// override) and, when given, only <paramref name="permissions"/>.
	/// </summary>
	/// <param name="withoutUserId">A session with an HRIS id but no login user id (3a M7).</param>
	public AsyncServiceScope Request(int? employeeId, string[]? codes = null, IReadOnlyCollection<string>? permissions = null,
		bool withoutUserId = false)
	{
		var scope = Db.Request(Admin, AccessTypeCodes.Admin);
		var session = scope.ServiceProvider.GetRequiredService<PolicySession>();
		session.EmployeeId = employeeId;
		session.UserId = withoutUserId ? null : (employeeId ?? 0) + 1000;
		session.Codes = codes ?? (employeeId is { } id && _people.TryGetValue(id, out var p) ? p.Codes : []);
		session.Permissions = permissions?.ToHashSet(StringComparer.OrdinalIgnoreCase);
		return scope;
	}

	/// <summary>Adds an employee to the directory (view row and org chart).</summary>
	public void Hire(int id, int? department, int? team, bool active = true, string[]? codes = null) =>
		Hire(id, department, team, active, register: true, codes);

	private void Hire(int id, int? department, int? team, bool active, bool register, string[]? codes = null)
	{
		if (register) _people[id] = new(codes ?? [Agent], department, team);
		Db.Exec($"INSERT INTO app.OperationEmployeeView VALUES ({(active ? 1 : 0)}, {id}, 'First{id}', 'Last{id}', 'Position{id}', " +
			$"NULL, {Sql(department)}, {Sql(team)}, 2, {(department is null ? "NULL" : $"'Department{department}'")}, " +
			$"{(team is null ? "NULL" : $"'Team{team}'")}, 'e{id}@corp.test', 2)");
	}

	/// <summary>Moves an employee to another department and team (HRIS and the org chart).</summary>
	public void Transfer(int id, int department, int team)
	{
		_people[id] = _people[id] with { Department = department, Team = team };
		Db.Exec($"UPDATE app.OperationEmployeeView SET DepartmentId = {department}, TeamId = {team}, " +
			$"DepartmentName = 'Department{department}', TeamName = 'Team{team}' WHERE EmployeeId = {id}");
	}

	public void Deactivate(int id) => Db.Exec($"UPDATE app.OperationEmployeeView SET IsActive = 0 WHERE EmployeeId = {id}");

	/// <summary>Moves an employee to another roster team (their active rows end, a new active row starts); HRIS is untouched.</summary>
	public void MoveOnRoster(int id, int rosterTeamId)
	{
		Unroster(id);
		Db.Roster(id, rosterTeamId, null);
	}

	/// <summary>Ends every active roster row of the employee (HRIS is untouched).</summary>
	public void Unroster(int id) => Db.Exec($"UPDATE app.EmployeeRosters SET IsActive = 0 WHERE EmployeeId = {id}");

	/// <summary>The files written under the policy purpose folder (the store's real disk).</summary>
	public string[] StoredFiles()
	{
		var folder = Path.Combine(FilesRoot, FilePurposes.Folder(FilePurpose.PolicyDocument));
		return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
	}

	public long Count(string table, string where = "1 = 1") => Db.Scalar($"SELECT COUNT(*) FROM pol.{table} WHERE {where}");

	public string? Column(string table, string column, string where) =>
		Db.Text($"SELECT CAST({column} AS TEXT) FROM pol.{table} WHERE {where}");

	private static string Sql(int? value) => value?.ToString() ?? "NULL";

	public void Dispose()
	{
		Db.Dispose();
		foreach (var dir in new[] { FilesRoot, ContentRoot })
			if (Directory.Exists(dir)) Directory.Delete(dir, true);
	}

	private sealed class PolicySession
	{
		public int? EmployeeId { get; set; }
		public int? UserId { get; set; }
		public IReadOnlyCollection<string> Codes { get; set; } = [];
		public IReadOnlySet<string>? Permissions { get; set; }
	}
}

/// <summary>
/// Records each fill model and returns the template unchanged (the 3a stub's behaviour), or, when <see cref="Real"/> is
/// set, what the real stamper returns (ISS-012: the service path end to end).
/// </summary>
public sealed class RecordingStamper : IPolicyDocumentStamper
{
	public List<PolicyStampModel> Models { get; } = [];

	public IPolicyDocumentStamper? Real { get; set; }

	public async Task<byte[]> StampAsync(Stream template, PolicyStampModel model, CancellationToken ct = default)
	{
		lock (Models) Models.Add(model);
		if (Real is not null) return await Real.StampAsync(template, model, ct);
		using var copy = new MemoryStream();
		await template.CopyToAsync(copy, ct);
		return copy.ToArray();
	}
}
