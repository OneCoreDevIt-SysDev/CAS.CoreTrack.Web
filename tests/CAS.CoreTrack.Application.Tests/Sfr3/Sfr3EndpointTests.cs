using System.Reflection;
using CAS.CoreTrack.Application.Common.Access;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Web.Server.Authorization;
using CAS.CoreTrack.Web.Server.Controllers;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;

namespace CAS.CoreTrack.Application.Tests.Sfr3;

/// <summary>The SFR3 controller's surface: BR-SFR3-007 (no edit or delete), BR-SFR3-001 (permissions), ADR 0007 (no preview writes).</summary>
public sealed class Sfr3EndpointTests
{
	private static IEnumerable<MethodInfo> Actions() =>
		typeof(Sfr3Controller).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
			.Where(m => m.GetCustomAttributes<HttpMethodAttribute>().Any());

	private static string? PermissionOf(MethodInfo action) =>
		action.GetCustomAttributesData().SingleOrDefault(a => a.AttributeType == typeof(HasPermissionAttribute))?
			.ConstructorArguments.Single().Value as string;

	private static IEnumerable<(string Verb, string Template)> Routes() =>
		Actions().SelectMany(a => a.GetCustomAttributes<HttpMethodAttribute>())
			.SelectMany(h => h.HttpMethods.Select(verb => (verb, h.Template ?? string.Empty)));

	[Fact]
	public void BR_SFR3_007_no_edit_or_delete_endpoints()
	{
		Assert.NotEmpty(Actions()); // the scan found the controller's actions

		var verbs = Routes().Select(r => r.Verb).Distinct().Order().ToList();
		Assert.Equal(["GET", "POST"], verbs);

		// The only writes are the two imports and the link (it sets EmployeeId; the figures are never edited).
		Assert.Equal(
			["imports/aggregates", "imports/metrics", "unmatched/{id:int}/link"],
			Routes().Where(r => r.Verb == "POST").Select(r => r.Template).Order());
		Assert.DoesNotContain(Actions(), a => a.GetCustomAttributes<HttpPutAttribute>().Any()
			|| a.GetCustomAttributes<HttpPatchAttribute>().Any()
			|| a.GetCustomAttributes<HttpDeleteAttribute>().Any());
	}

	[Fact]
	public void BR_SFR3_001_reads_need_sfr3_view_and_writes_need_sfr3_create()
	{
		foreach (var action in Actions())
		{
			var http = action.GetCustomAttributes<HttpMethodAttribute>().Single();
			var verb = http.HttpMethods.Single();
			// Ruling R18: the link's employee pickers are GETs only the link uses, so they need sfr3.create like the link.
			var linkPicker = (http.Template ?? string.Empty).StartsWith("dropdowns/", StringComparison.Ordinal);
			var expected = verb == "GET" && !linkPicker ? "sfr3.view" : "sfr3.create";
			Assert.True(PermissionOf(action) == expected, $"{action.Name}: expected {expected}, found {PermissionOf(action)}");
		}
		Assert.Equal(("sfr3.view", "sfr3.create"), (Sfr3Permissions.View, Sfr3Permissions.Create));
	}

	[Fact]
	public void BR_SFR3_001_no_action_is_allowed_to_write_during_a_role_preview()
	{
		Assert.All(Actions(), a => Assert.Empty(a.GetCustomAttributes<ReadDuringPreviewAttribute>()));
	}

	[Fact]
	public void The_controller_has_the_plan_routes_under_api_sfr3()
	{
		Assert.Equal("api/sfr3", typeof(Sfr3Controller).GetCustomAttribute<RouteAttribute>()!.Template);
		Assert.Equal(
			[("GET", "aggregates"), ("GET", "dashboard"), ("GET", "dropdowns/business-units"), ("GET", "dropdowns/departments"),
			 ("GET", "dropdowns/employees"), ("GET", "imports"), ("GET", "imports/{id:int}"), ("GET", "metrics"),
			 ("GET", "unmatched"), ("POST", "imports/aggregates"), ("POST", "imports/metrics"), ("POST", "unmatched/{id:int}/link")],
			Routes().OrderBy(r => r.Verb).ThenBy(r => r.Template, StringComparer.Ordinal));
	}

	[Fact]
	public void The_import_actions_cap_the_request_at_the_import_limit()
	{
		foreach (var action in Actions().Where(a => a.Name.StartsWith("Import", StringComparison.Ordinal)))
		{
			Assert.Equal(Sfr3Controller.ImportRequestLimit,
				((Microsoft.AspNetCore.Http.Metadata.IRequestSizeLimitMetadata)action.GetCustomAttribute<RequestSizeLimitAttribute>()!)
				.MaxRequestBodySize);
			Assert.Equal(Sfr3Controller.ImportRequestLimit, action.GetCustomAttribute<RequestFormLimitsAttribute>()!.MultipartBodyLengthLimit);
		}
	}

	[Theory]
	[InlineData(AccessTypeCodes.Admin, RecordReach.All)]
	[InlineData(AccessTypeCodes.OperationsManager, RecordReach.All)]
	[InlineData(AccessTypeCodes.BusinessProcessManager, RecordReach.All)]
	[InlineData(AccessTypeCodes.HrPersonnel, RecordReach.None)]
	[InlineData(AccessTypeCodes.DepartmentLead, RecordReach.None)]
	[InlineData(AccessTypeCodes.SeniorTeamLead, RecordReach.None)]
	[InlineData(AccessTypeCodes.TeamLead, RecordReach.None)]
	[InlineData(AccessTypeCodes.Agent, RecordReach.None)]
	public void BR_SFR3_001_the_sfr3_policy_is_admin_om_and_bpm_only(string code, RecordReach reach) =>
		Assert.Equal(reach, ScopePolicies.Sfr3.ReachOf(code));
}
