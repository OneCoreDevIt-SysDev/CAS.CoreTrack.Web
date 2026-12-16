namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The 30/60/90-day stage filter on the Tracker and the Certification Summary, over the Day column
/// (<see cref="EvrPeriodRules.DayNumber"/>). Day 0 (not started yet) is in no stage. Ported from the old portal's
/// Core/Helpers/EvrAttendance/EvrPeriodRules.cs:78-97.
/// </summary>
public static class EvrDayStage
{
	public const string First = "1-30";
	public const string Second = "31-60";
	public const string Third = "61-90";
	/// <summary>Only an extended window gets past day 90.</summary>
	public const string Beyond = "91+";

	/// <summary>No stage = every day; an unknown stage matches nothing (EvrPeriodRules.cs:88-96).</summary>
	public static bool Matches(string? stage, int dayNumber) => string.IsNullOrWhiteSpace(stage) || stage.Trim() switch
	{
		First => dayNumber is >= 1 and <= 30,
		Second => dayNumber is >= 31 and <= 60,
		Third => dayNumber is >= 61 and <= EvrDetection.WindowDays,
		Beyond => dayNumber > EvrDetection.WindowDays,
		_ => false,
	};
}
