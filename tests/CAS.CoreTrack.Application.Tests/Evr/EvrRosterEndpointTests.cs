using System.Reflection;
using System.Text.RegularExpressions;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Controllers;
using CAS.CoreTrack.Web.Server.Filters;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// The Roster and Team Roster controllers of Task 2d (BR-EVR-007): each action's permission (the 403 gate), the grants
/// behind it, ADR 0007, and ruling R14 (their soft DELETEs are the only DELETE routes of the module).
/// </summary>
public sealed class EvrRosterEndpointTests
{
	/// <summary>
	/// Ruling R14: the roster controllers act on the shared app.RosterTeams / app.EmployeeRosters and soft delete, so
	/// the BR-EVR-008 no-DELETE rule (which covers every evr record) excludes them BY NAME here and nowhere else.
	/// </summary>
	private static readonly Type[] RosterControllers =
		[typeof(EvrRosterController), typeof(EvrRosterTeamsController), typeof(EvrEmployeeRostersController)];

	private static IEnumerable<(Type Controller, MethodInfo Action)> ActionsOf(IEnumerable<Type> controllers) =>
		controllers.SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
			.Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
			.Select(m => (c, m)));

	private static string Route((Type Controller, MethodInfo Action) a)
	{
		var http = a.Action.GetCustomAttributes<HttpMethodAttribute>().Single();
		var prefix = a.Controller.GetCustomAttribute<RouteAttribute>()!.Template;
		return $"{http.HttpMethods.Single()} {prefix}{(string.IsNullOrEmpty(http.Template) ? string.Empty : "/" + http.Template)}";
	}

	private static string? PermissionOf(MethodInfo action) =>
		action.GetCustomAttributesData().SingleOrDefault(a => a.AttributeType == typeof(HasPermissionAttribute))?
			.ConstructorArguments.Single().Value as string;

	// BR-EVR-001 / BR-EVR-007: reads and writes alike need evr.roster (Admin, OM, BPM), the grant of exactly the
	// Roster and Team Roster menu holders. A caller with evr.view only gets 403 on every route.
	private static readonly string[] Expected =
	[
		"GET api/evr/roster",
		"GET api/evr/roster-teams",
		"GET api/evr/roster-teams/departments",
		"GET api/evr/roster-teams/{id:int}",
		"POST api/evr/roster-teams",
		"PUT api/evr/roster-teams/{id:int}",
		"DELETE api/evr/roster-teams/{id:int}",
		"GET api/evr/employee-rosters",
		"GET api/evr/employee-rosters/team-lead-candidates",
		"GET api/evr/employee-rosters/{id:int}",
		"POST api/evr/employee-rosters",
		"PUT api/evr/employee-rosters/{id:int}",
		"DELETE api/evr/employee-rosters/{id:int}"
	];

	[Fact]
	public void BR_EVR_007_every_roster_action_needs_evr_roster_so_evr_view_alone_is_403()
	{
		var actions = ActionsOf(RosterControllers).ToList();
		Assert.Equal(Expected.Order(StringComparer.Ordinal), actions.Select(Route).Order(StringComparer.Ordinal));
		Assert.All(actions, a => Assert.Equal(EvrPermissions.Roster, PermissionOf(a.Action)));
	}

	[Fact]
	public void BR_EVR_007_evr_roster_is_granted_to_exactly_the_roster_menu_holders()
	{
		var sql = StripComments(File.ReadAllText(GrantsScript()));
		IReadOnlyList<string> Holders(string target) =>
			Regex.Matches(sql, $@"\(N'(?<code>[A-Z_]+)',\s*N'{Regex.Escape(target)}'\)")
				.Select(m => m.Groups["code"].Value).Distinct().Order(StringComparer.Ordinal).ToList();

		string[] managers = ["ADMIN", "BUSINESS_PROCESS_MANAGER", "OPERATIONS_MANAGER"];
		Assert.Equal(managers, Holders("evr.roster"));
		Assert.Equal(managers, Holders("/trainee-attendance/roster"));
		Assert.Equal(managers, Holders("/trainee-attendance/team-roster"));
		// evr.view reaches further (DL, STL, TL, Agent), which is why it is not the roster's read permission.
		Assert.Contains("TEAM_LEAD", Holders("evr.view"));
	}

	[Fact]
	public void BR_EVR_008_R14_only_the_roster_controllers_have_DELETE_and_each_is_a_soft_delete_route()
	{
		var evrControllers = typeof(EvrTraineesController).Assembly.GetTypes()
			.Where(t => t.IsSubclassOf(typeof(ControllerBase)) && t.Name.StartsWith("Evr", StringComparison.Ordinal))
			.ToList();
		Assert.Superset(RosterControllers.ToHashSet(), evrControllers.ToHashSet());

		Assert.DoesNotContain(ActionsOf(evrControllers.Except(RosterControllers)),
			a => a.Action.GetCustomAttributes<HttpDeleteAttribute>().Any() || a.Action.GetCustomAttributes<HttpPatchAttribute>().Any());
		Assert.Equal(
			["DELETE api/evr/employee-rosters/{id:int}", "DELETE api/evr/roster-teams/{id:int}"],
			ActionsOf(RosterControllers).Where(a => a.Action.GetCustomAttributes<HttpDeleteAttribute>().Any()).Select(Route)
				.Order(StringComparer.Ordinal));
	}

	[Fact]
	public void ADR_0007_no_roster_write_runs_during_a_role_preview_and_reads_are_no_store()
	{
		var actions = ActionsOf(RosterControllers).ToList();
		Assert.All(actions, a => Assert.Empty(a.Action.GetCustomAttributes<ReadDuringPreviewAttribute>()));
		Assert.All(actions.Where(a => a.Action.GetCustomAttributes<HttpGetAttribute>().Any()),
			a => Assert.NotNull(a.Action.GetCustomAttribute<NoStoreAttribute>()));
	}

	private static string StripComments(string sql) =>
		Regex.Replace(Regex.Replace(sql, @"/\*.*?\*/", string.Empty, RegexOptions.Singleline), @"--[^\r\n]*", string.Empty);

	private static string GrantsScript()
	{
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		static string Of(DirectoryInfo d) => Path.Combine(d.FullName, "references", "database", "Sql", "App_Menus_And_Grants.sql");
		while (dir is not null && !File.Exists(Of(dir))) dir = dir.Parent;
		return Of(dir!);
	}
}
