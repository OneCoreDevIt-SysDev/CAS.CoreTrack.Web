using System.Reflection;
using CAS.CoreTrack.Web.Server.Controllers;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace CAS.CoreTrack.Application.Tests.Access;

/// <summary>
/// ADR 0011, Ruling R6: the employees picker route needs a business unit. A plain <c>[FromQuery] int</c> would bind a
/// missing value to 0 and answer an empty list; <c>[BindRequired]</c> makes it a 400 through <c>[ApiController]</c>'s
/// model-state handling. Add a controller to <see cref="Controllers"/> when it moves to the roster pickers.
/// </summary>
public sealed class RosterPickerEndpointTests
{
	public static TheoryData<Type> Controllers => new()
	{
		typeof(ScorecardsController),
		typeof(CoachingController),
		typeof(PipsController),
		typeof(PerformanceEvaluationsController),
		typeof(ViolationReportsController),
		typeof(PoliciesController), // ISS-010
	};

	[Theory]
	[MemberData(nameof(Controllers))]
	public void The_employees_picker_requires_a_business_unit(Type controller)
	{
		var action = controller.GetMethod("GetEmployees", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
		Assert.NotNull(action);

		var parameter = Assert.Single(action.GetParameters(), p => p.Name == "businessUnitId");

		Assert.Equal(typeof(int), parameter.ParameterType);
		Assert.NotNull(parameter.GetCustomAttribute<BindRequiredAttribute>());
	}

	[Fact]
	public void The_ovr_employees_picker_requires_a_department_too()
	{
		// BR-OVR-002 as amended by ADR 0011: OVR's department used to be an optional int?; pin it so it cannot regress.
		var action = typeof(ViolationReportsController).GetMethod("GetEmployees", BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly);
		Assert.NotNull(action);

		var parameter = Assert.Single(action.GetParameters(), p => p.Name == "departmentId");

		Assert.Equal(typeof(int), parameter.ParameterType);
		Assert.NotNull(parameter.GetCustomAttribute<BindRequiredAttribute>());
	}
}
