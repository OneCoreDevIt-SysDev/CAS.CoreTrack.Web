using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// BR-EVR-003: "Mark reviewed" and when detection flags an EVR again. Pure. Ported from the old portal's
/// Core/Helpers/EvrAttendance/EvrReviewRules.cs:3-20.
/// </summary>
public static class EvrReviewRules
{
	/// <summary>Only an EVR already acted on (Approved, Issued, Signed) can be marked reviewed; a flagged draft is cancelled instead (EvrReviewRules.cs:6-8).</summary>
	public static bool IsReviewable(string? reportStatus) =>
		Is(reportStatus, EvrReportStatus.Approved) || Is(reportStatus, EvrReportStatus.Issued) || Is(reportStatus, EvrReportStatus.Signed);

	/// <summary>
	/// Whether detection may set the needs-review flag again on an EVR the planner flags. A review sticks while the EVR
	/// is still reviewable and its level event has not changed since; pass the event's <c>UpdatedAt</c> as
	/// <paramref name="eventChangedDate"/> (the old ModifiedDate: every write is a status or snapshot change, never a
	/// plain re-run) and the report's <c>ReviewedAt</c> as <paramref name="reviewedDate"/> (EvrReviewRules.cs:10-17).
	/// </summary>
	public static bool ShouldReflag(string? reportStatus, DateTime? reviewedDate, DateTime? eventChangedDate)
	{
		if (reviewedDate is null || !IsReviewable(reportStatus)) return true;
		return eventChangedDate is null || eventChangedDate > reviewedDate;
	}

	private static bool Is(string? a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
