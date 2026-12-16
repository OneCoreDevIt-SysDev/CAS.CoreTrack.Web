using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The certification summary's end type. <see cref="Completed"/> and <see cref="EndedEarly"/> are stored
/// (CK_CertificationSummaries_EndType); <see cref="InTraining"/> and <see cref="Finalising"/> are never stored: they
/// label an Active enrolment that has no frozen summary yet. Ported from the old portal's
/// Core/Helpers/EvrAttendance/EvrPeriodRules.cs:3-17.
/// </summary>
public static class EvrEndType
{
	public const string Completed = EvrCertificationEndType.Completed;
	public const string EndedEarly = EvrCertificationEndType.EndedEarly;
	public const string InTraining = "In training";
	public const string Finalising = "Finalising";

	/// <summary>A live (not frozen) end type, any case (EvrPeriodRules.cs:11-13).</summary>
	public static bool IsLive(string? endType) =>
		string.Equals(endType, InTraining, StringComparison.OrdinalIgnoreCase)
		|| string.Equals(endType, Finalising, StringComparison.OrdinalIgnoreCase);

	/// <summary>Finalising once the period end has passed, the same cut-off as <see cref="EvrPeriodRules.TrackerStatus"/> (EvrPeriodRules.cs:15-16).</summary>
	public static string Live(DateOnly effectiveEnd, DateOnly today) => effectiveEnd < today ? Finalising : InTraining;
}

/// <summary>
/// What the Tracker shows (EvrPeriodRules.cs:19-27). Finalising is derived (Active past its period end), never stored;
/// All is the filter value for every status.
/// </summary>
public static class EvrTrackerStatus
{
	public const string Active = EvrEnrolmentStatus.Active;
	public const string Finalising = "Finalising";
	public const string Completed = EvrEnrolmentStatus.Completed;
	public const string Excluded = EvrEnrolmentStatus.Excluded;
	public const string All = "All";
}

/// <summary>
/// When a certification period ends and when it is frozen (module doc "Window, cutoff and finalisation"). Pure:
/// "today" is the Manila date the caller passes (IDateTimeProvider). Ported from the old portal's
/// Core/Helpers/EvrAttendance/EvrPeriodRules.cs:29-76.
/// </summary>
public static class EvrPeriodRules
{
	/// <summary>The earlier of the window end and an early period end (EvrPeriodRules.cs:32-33).</summary>
	public static DateOnly EffectiveEnd(DateOnly windowEnd, DateOnly? periodEndDate) =>
		periodEndDate is { } end && end < windowEnd ? end : windowEnd;

	/// <summary>
	/// Why the period ends early, or null: "Inactive in HRIS" or "Employment status changed to {status}". Only inside
	/// the window; after the window end the normal end applies (EvrPeriodRules.cs:35-43).
	/// </summary>
	public static string? EarlyEndReason(bool isActive, string? employmentStatus, DateOnly windowEnd, DateOnly today)
	{
		if (today > windowEnd) return null;
		if (!isActive) return "Inactive in HRIS";
		if (!EvrEnrolmentRules.IsTraineeStatus(employmentStatus))
			return $"Employment status changed to {(string.IsNullOrWhiteSpace(employmentStatus) ? "(blank)" : employmentStatus.Trim())}";
		return null;
	}

	/// <summary>The last day of an early-ended period: yesterday, never before the window starts (EvrPeriodRules.cs:45-50).</summary>
	public static DateOnly EarlyEndDate(DateOnly windowStart, DateOnly today)
	{
		var yesterday = today.AddDays(-1);
		return yesterday < windowStart ? windowStart : yesterday;
	}

	/// <summary>
	/// An Active enrolment is finalised once today minus max(SettlementDays, 1) reaches the effective end, so never on
	/// the end day itself and the last day can still be worked (EvrPeriodRules.cs:52-55).
	/// </summary>
	public static bool ShouldFinalise(string enrolmentStatus, DateOnly effectiveEnd, DateOnly today, int settlementDays) =>
		string.Equals(enrolmentStatus, EvrEnrolmentStatus.Active, StringComparison.OrdinalIgnoreCase)
		&& today.AddDays(-Math.Max(settlementDays, 1)) >= effectiveEnd;

	/// <summary>The first Manila date on which <see cref="ShouldFinalise"/> is true (EvrPeriodRules.cs:57-58).</summary>
	public static DateOnly FinaliseOn(DateOnly effectiveEnd, int settlementDays) => effectiveEnd.AddDays(Math.Max(settlementDays, 1));

	/// <summary>The window's length in days: 90, more once the training is extended (EvrPeriodRules.cs:60-61).</summary>
	public static int WindowDays(DateOnly windowStart, DateOnly windowEnd) => windowEnd.DayNumber - windowStart.DayNumber + 1;

	/// <summary>
	/// Day n of the window as of a date, clamped to the window's length; 0 before the window starts. The Tracker passes
	/// today; the Certification Summary passes the earlier of today and the period end (EvrPeriodRules.cs:63-70).
	/// </summary>
	public static int DayNumber(DateOnly windowStart, DateOnly windowEnd, DateOnly asOf)
	{
		var day = asOf.DayNumber - windowStart.DayNumber + 1;
		return day < 1 ? 0 : Math.Min(day, WindowDays(windowStart, windowEnd));
	}

	/// <summary>Active, or Finalising once past the effective end; other statuses pass through (EvrPeriodRules.cs:72-75).</summary>
	public static string TrackerStatus(string enrolmentStatus, DateOnly effectiveEnd, DateOnly today) =>
		string.Equals(enrolmentStatus, EvrEnrolmentStatus.Active, StringComparison.OrdinalIgnoreCase)
			? (effectiveEnd < today ? EvrTrackerStatus.Finalising : EvrTrackerStatus.Active)
			: enrolmentStatus;
}
