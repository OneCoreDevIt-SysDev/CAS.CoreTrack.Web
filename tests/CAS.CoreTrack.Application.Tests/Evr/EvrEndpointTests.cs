using System.Reflection;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using static CAS.CoreTrack.Application.Common.Access.AccessTypeCodes;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// The Trainee Attendance controllers of Task 2b: BR-EVR-001 (each action's permission, the 403 gate), BR-EVR-008 / R10
/// (no DELETE), ADR 0007 (no preview writes), the routes, and the reach of <see cref="ScopePolicies.Evr"/>.
/// </summary>
public sealed class EvrEndpointTests
{
	private static readonly Type[] Controllers =
		[typeof(EvrTraineesController), typeof(EvrDetectionController), typeof(EvrRuleSetsController), typeof(EvrCertificationsController),
			typeof(EvrReportsController), typeof(EvrSigningController), typeof(EvrTeamController)];

	// R14: the Team Roster controllers (Task 2d) are excluded BY NAME - they live under api/evr but belong to the roster,
	// and BR-EVR-007 lets a roster team be soft deleted (DELETE api/evr/roster-teams/{id}). EvrRosterEndpointTests owns them.
	private static readonly string[] RosterControllers =
		[nameof(EvrRosterController), nameof(EvrRosterTeamsController), nameof(EvrEmployeeRostersController)];

	/// <summary>Every Evr* controller of the Web.Server assembly except the roster's (R14).</summary>
	private static IEnumerable<Type> EvrControllers() =>
		typeof(EvrTraineesController).Assembly.GetTypes()
			.Where(t => t is { IsClass: true, IsAbstract: false } && t.Name.StartsWith("Evr", StringComparison.Ordinal)
				&& t.Name.EndsWith("Controller", StringComparison.Ordinal) && !RosterControllers.Contains(t.Name));

	private static IEnumerable<(Type Controller, MethodInfo Action)> Actions() =>
		Controllers.SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
			.Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any())
			.Select(m => (c, m)));

	private static string? PermissionOf(MethodInfo action) =>
		action.GetCustomAttributesData().SingleOrDefault(a => a.AttributeType == typeof(HasPermissionAttribute))?
			.ConstructorArguments.Single().Value as string;

	private static string Route((Type Controller, MethodInfo Action) a)
	{
		var http = a.Action.GetCustomAttributes<HttpMethodAttribute>().Single();
		var prefix = a.Controller.GetCustomAttribute<RouteAttribute>()!.Template;
		return $"{http.HttpMethods.Single()} {prefix}{(string.IsNullOrEmpty(http.Template) ? string.Empty : "/" + http.Template)}";
	}

	// BR-EVR-001: the grants of App_Menus_And_Grants.sql decide; a caller without the permission gets 403 at the gate.
	private static readonly Dictionary<string, string> Expected = new()
	{
		["GET api/evr/trainees"] = "evr.view",
		["GET api/evr/trainees/permissions"] = "evr.view",
		["GET api/evr/trainees/{id:int}"] = "evr.view",
		["GET api/evr/trainees/{id:int}/days"] = "evr.view",
		["POST api/evr/trainees"] = "evr.enrol",
		["PUT api/evr/trainees/{id:int}/exclude"] = "evr.enrol",
		["PUT api/evr/trainees/{id:int}/extend"] = "evr.enrol",
		["POST api/evr/trainees/{id:int}/remarks"] = "evr.note",
		["POST api/evr/detection/run"] = "evr.detect",
		["GET api/evr/detection/runs"] = "evr.detect",
		["GET api/evr/detection/runs/{id:int}"] = "evr.detect",
		["GET api/evr/rule-sets"] = "evr.view",
		["GET api/evr/rule-sets/active"] = "evr.view",
		["POST api/evr/rule-sets"] = "evr.settings",
		["GET api/evr/certifications"] = "evr.view",
		["GET api/evr/certifications/{enrolmentId:int}"] = "evr.view",
		["POST api/evr/certifications/{enrolmentId:int}/recompute"] = "evr.settings",
		// Task 2c: the Violation Reports page.
		["GET api/evr/reports"] = "evr.view",
		["GET api/evr/reports/{id:int}"] = "evr.view",
		["POST api/evr/reports"] = "evr.edit",
		["PUT api/evr/reports/{id:int}/override"] = "evr.edit",
		["POST api/evr/reports/{id:int}/notes"] = "evr.note",
		["POST api/evr/reports/{id:int}/approve"] = "evr.approve",
		["POST api/evr/reports/approve-many"] = "evr.approve",
		["POST api/evr/reports/{id:int}/issue"] = "evr.approve",
		["POST api/evr/reports/{id:int}/revert"] = "evr.approve",
		["POST api/evr/reports/{id:int}/cancel"] = "evr.approve",
		["POST api/evr/reports/{id:int}/mark-reviewed"] = "evr.edit",
		["GET api/evr/reports/{id:int}/memo"] = "evr.view",
		["POST api/evr/reports/{id:int}/memo/regenerate"] = "evr.edit",
		["POST api/evr/reports/{id:int}/signing/send"] = "evr.edit",
		["POST api/evr/reports/signing/send-many"] = "evr.edit",
		["POST api/evr/reports/signing/preview"] = "evr.edit",
		["GET api/evr/reports/{id:int}/signing/head-candidates"] = "evr.edit",
		["POST api/evr/reports/{id:int}/signing/resend"] = "evr.edit",
		["POST api/evr/reports/{id:int}/signing/void"] = "evr.edit",
		// My EVRs and the sign page.
		["GET api/evr/signing/my"] = "evr.acknowledge",
		["GET api/evr/signing/to-sign"] = "evr.acknowledge",
		["GET api/evr/signing/{id:int}"] = "evr.acknowledge",
		["GET api/evr/signing/{id:int}/memo"] = "evr.acknowledge",
		["POST api/evr/signing/{id:int}/sign-head"] = "evr.acknowledge",
		["POST api/evr/signing/{id:int}/sign-trainee"] = "evr.acknowledge",
		// Team Violation Reports.
		["GET api/evr/team/reports"] = "evr.team",
		["GET api/evr/team/{id:int}/memo"] = "evr.team",
		["POST api/evr/team/sign-many"] = "evr.team",
		["POST api/evr/team/cancel-many"] = "evr.team"
	};

	[Fact]
	public void BR_EVR_001_every_action_carries_its_granted_permission()
	{
		var actual = Actions().ToDictionary(Route, a => PermissionOf(a.Action));
		Assert.Equal(Expected.Keys.Order(StringComparer.Ordinal), actual.Keys.Order(StringComparer.Ordinal));
		foreach (var (route, permission) in Expected)
			Assert.True(actual[route] == permission, $"{route}: expected {permission}, found {actual[route]}");
	}

	[Fact]
	public void BR_EVR_001_the_permission_strings_are_the_granted_ones()
	{
		Assert.Equal(
			["evr.acknowledge", "evr.approve", "evr.detect", "evr.edit", "evr.enrol", "evr.note", "evr.roster", "evr.settings", "evr.team", "evr.view"],
			typeof(EvrPermissions).GetFields().Select(f => (string)f.GetRawConstantValue()!).Order(StringComparer.Ordinal));
	}

	[Fact]
	public void BR_EVR_008_no_delete()
	{
		// Every EVR controller, found by reflection, is in the list above (a new one cannot slip past the permission test),
		// and none has a DELETE or PATCH action. The source scan of Features/Evr is EvrReportServiceTests.BR_EVR_008_no_delete_InTheEvrServices.
		Assert.Equal(Controllers.Select(c => c.Name).Order(StringComparer.Ordinal), EvrControllers().Select(c => c.Name).Order(StringComparer.Ordinal));
		var actions = EvrControllers().SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly));
		Assert.DoesNotContain(actions, a => a.GetCustomAttributes<HttpDeleteAttribute>().Any() || a.GetCustomAttributes<HttpPatchAttribute>().Any());
	}

	[Fact]
	public void BR_EVR_008_no_delete_endpoint()
	{
		Assert.NotEmpty(Actions());
		Assert.DoesNotContain(Actions(), a => a.Action.GetCustomAttributes<HttpDeleteAttribute>().Any()
			|| a.Action.GetCustomAttributes<HttpPatchAttribute>().Any());
	}

	// R38 (SEC M2): every EVR write is held to 1 MB (the PIP acknowledge precedent, SEC I2): a signature image is at most
	// 500 KB, so the largest real body fits; the roster controllers under api/evr are included.
	[Fact]
	public void R38_every_evr_write_has_a_1MB_request_limit()
	{
		var writes = typeof(EvrTraineesController).Assembly.GetTypes()
			.Where(t => t is { IsClass: true, IsAbstract: false } && t.Name.StartsWith("Evr", StringComparison.Ordinal)
				&& t.Name.EndsWith("Controller", StringComparison.Ordinal))
			.SelectMany(c => c.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly))
			.Where(m => m.GetCustomAttributes<HttpMethodAttribute>().SelectMany(h => h.HttpMethods).Any(v => v is "POST" or "PUT"))
			.ToList();

		Assert.True(writes.Count >= 30, writes.Count.ToString(System.Globalization.CultureInfo.InvariantCulture));
		var unlimited = writes.Where(m => m.GetCustomAttribute<RequestSizeLimitAttribute>() is null).Select(m => $"{m.DeclaringType!.Name}.{m.Name}");
		Assert.Empty(unlimited);
		Assert.Equal(1_000_000, EvrReportsController.WriteRequestLimit);
	}

	[Fact]
	public void ADR_0007_no_action_writes_during_a_role_preview()
	{
		Assert.All(Actions(), a => Assert.Empty(a.Action.GetCustomAttributes<ReadDuringPreviewAttribute>()));
	}

	[Theory]
	[InlineData(Admin, RecordReach.All)]
	[InlineData(OperationsManager, RecordReach.All)]
	[InlineData(BusinessProcessManager, RecordReach.All)]
	[InlineData(DepartmentLead, RecordReach.Team)]
	[InlineData(SeniorTeamLead, RecordReach.Team)]
	[InlineData(TeamLead, RecordReach.Team)]
	[InlineData(Agent, RecordReach.Own)]
	[InlineData(HrPersonnel, RecordReach.None)]
	public void BR_EVR_001_scope_policy_reach(string code, RecordReach reach)
	{
		Assert.Equal(reach, ScopePolicies.Evr.ReachOf(code));
		Assert.True(ScopePolicies.Evr.NoSelfRecords);
		Assert.Equal([HrPersonnel], ScopePolicies.Evr.ReadOnlyTypes);
		Assert.Equal([Admin, BusinessProcessManager, OperationsManager], ScopePolicies.Evr.CreateTypes.Order(StringComparer.Ordinal));
	}
}
