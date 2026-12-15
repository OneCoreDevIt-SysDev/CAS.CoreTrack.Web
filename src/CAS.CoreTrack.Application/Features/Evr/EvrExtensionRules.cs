using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// Extending a trainee's training moves WindowEnd out; the extra days count like any other and the certification
/// result freezes at the new end. Ported from the old portal's Core/Helpers/EvrAttendance/EvrPeriodRules.cs:99-117.
/// </summary>
public static class EvrExtensionRules
{
	/// <summary>The <c>evr.Histories</c> action of an extension (EvrPeriodRules.cs:103).</summary>
	public const string HistoryAction = "Extended";

	/// <summary>Per extension; a trainee can be extended again (EvrPeriodRules.cs:104-105).</summary>
	public const int MaxDays = 90;

	/// <summary>
	/// Why this enrolment cannot be extended by <paramref name="days"/>, or null when it can (EvrPeriodRules.cs:107-116).
	/// Finalising (past its end, not frozen yet) is still Active, so it can be extended; a Completed one cannot.
	/// </summary>
	public static string? Blocker(string enrolmentStatus, DateOnly? periodEndDate, int days)
	{
		if (days < 1 || days > MaxDays) return $"Extend by 1 to {MaxDays} days.";
		if (!string.Equals(enrolmentStatus, EvrEnrolmentStatus.Active, StringComparison.OrdinalIgnoreCase))
			return "Only a trainee who is still in training can be extended.";
		if (periodEndDate is not null) return "This trainee's period ended early, so it cannot be extended.";
		return null;
	}
}
