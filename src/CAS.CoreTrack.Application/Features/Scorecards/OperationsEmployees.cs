namespace CAS.CoreTrack.Application.Features.Scorecards;

/// <summary>
/// The Ops Portal's operations employees, as its pickers selected them. Kept as the old constants until
/// a setting replaces them.
/// </summary>
public static class OperationsEmployees
{
	/// <summary>Operations departments: group 2 and core service 2 (old <c>OpsDepartment</c>, EvrConstants.cs:45-49; DepartmentRepository.cs:15).</summary>
	public const int DepartmentGroupId = 2;
	public const int CoreServiceId = 2;

	/// <summary>Also offered as an operations employee's department (old EmployeeRepository.cs:17).</summary>
	public const int ExtraDepartmentId = 15;
}
