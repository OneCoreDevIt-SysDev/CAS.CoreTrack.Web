using CAS.CoreTrack.Application.Features.Scorecards;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// Who is a trainee and who is auto-enrolled (module doc "Detection overview" step 2). Pure: "today" is the Manila
/// date the caller passes. Ported from the old portal's Core/Helpers/EvrAttendance/EvrEnrolmentRules.cs:3-29; the
/// operations-department ids are the shared <see cref="OperationsEmployees"/> constants (the old OpsDepartment,
/// EvrConstants.cs:60-65).
/// </summary>
public static class EvrEnrolmentRules
{
	// EvrEnrolmentRules.cs:5-6: EmploymentStatus is free text in HRIS; compare trimmed and case-insensitive.
	private static readonly string[] TraineeStatuses = ["Trainee", "Probationary"];

	/// <summary>Trainee or Probationary, trimmed, any case (EvrEnrolmentRules.cs:8-9).</summary>
	public static bool IsTraineeStatus(string? status) =>
		status is not null && TraineeStatuses.Any(s => string.Equals(s, status.Trim(), StringComparison.OrdinalIgnoreCase));

	/// <summary>Department group 2 and core service 2 (EvrEnrolmentRules.cs:11-12).</summary>
	public static bool IsOpsDepartment(int departmentGroupId, int coreServiceId) =>
		departmentGroupId == OperationsEmployees.DepartmentGroupId && coreServiceId == OperationsEmployees.CoreServiceId;

	/// <summary>Inclusive windows overlap when each starts on or before the other ends (EvrEnrolmentRules.cs:14-16).</summary>
	public static bool WindowsOverlap(DateOnly aStart, DateOnly aEnd, DateOnly bStart, DateOnly bEnd) =>
		aStart <= bEnd && bStart <= aEnd;

	/// <summary>Active, trainee or probationary, in an operations department, with today inside the hire-date window (EvrEnrolmentRules.cs:18-28).</summary>
	public static bool IsAutoEligible(
		bool isActive, string? employmentStatus, int departmentGroupId, int coreServiceId, DateOnly dateHired, DateOnly manilaToday)
	{
		var (start, end) = EvrDetection.Window(dateHired);
		return isActive
			&& IsTraineeStatus(employmentStatus)
			&& IsOpsDepartment(departmentGroupId, coreServiceId)
			&& manilaToday >= start
			&& manilaToday <= end;
	}
}
