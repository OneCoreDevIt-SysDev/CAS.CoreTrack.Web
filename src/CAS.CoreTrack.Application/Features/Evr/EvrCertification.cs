using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>
/// The values a certification summary freezes. <see cref="SanctionName"/> is null at level 0; <see cref="TriggerCounters"/>
/// is the flag names (as <see cref="TriggerCounter"/>.ToString()) or null when no level was reached.
/// </summary>
public sealed record CertificationValues(
	int FinalLevel, string? SanctionName, decimal? ScorePercent, decimal? ScorePoints,
	int AbsenceCount, int LateCount, int LateMinutesTotal, string? TriggerCounters);

/// <summary>
/// The live EVR counts on the Certification Summary: Issued counts Issued and Signed; Open counts Draft Ready and
/// Approved; <see cref="HighestLevelIssued"/> is over Issued and Signed, null when none.
/// </summary>
public sealed record EvrCounts(int Issued, int Signed, int Open, int Cancelled, int? HighestLevelIssued);

/// <summary>
/// The certification summary's frozen numbers and the live EVR counts. Pure. Ported from the old portal's
/// Core/Helpers/EvrAttendance/EvrCertification.cs:3-42.
/// </summary>
public static class EvrCertification
{
	/// <summary>Level, sanction, score and triggers from the counters (EvrCertification.cs:12-21).</summary>
	public static CertificationValues FromCounters(Counters counters, RuleSetSnapshot rules)
	{
		var level = EvrDetection.ComputeLevel(counters, rules);
		var score = EvrDetection.ComputeScore(level.Level, rules);
		var sanction = level.Level == 0 ? null : rules.Levels.Single(l => l.Level == level.Level).SanctionName;
		return new CertificationValues(
			level.Level, sanction, score.Percent, score.Points,
			counters.Absences, counters.LateCount, counters.LateMinutes,
			level.Triggers == TriggerCounter.None ? null : level.Triggers.ToString());
	}

	/// <summary>Recompute: the same classification detection uses, read-only (EvrCertification.cs:23-28). Pass the rows up to the cutoff.</summary>
	public static CertificationValues Evaluate(IEnumerable<AttendanceRow> rows, RuleSetSnapshot rules) =>
		FromCounters(EvrDetection.Count(EvrDetection.ClassifyDays(rows, rules.GraceMinutes)), rules);

	/// <summary>Counts EVRs by status, case-insensitively (EvrCertification.cs:30-41).</summary>
	public static EvrCounts CountEvrs(IEnumerable<(string Status, int Level)> evrs)
	{
		var list = evrs.ToList();
		static bool Is(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
		var issued = list.Where(e => Is(e.Status, EvrReportStatus.Issued) || Is(e.Status, EvrReportStatus.Signed)).ToList();
		return new EvrCounts(
			issued.Count,
			list.Count(e => Is(e.Status, EvrReportStatus.Signed)),
			list.Count(e => Is(e.Status, EvrReportStatus.DraftReady) || Is(e.Status, EvrReportStatus.Approved)),
			list.Count(e => Is(e.Status, EvrReportStatus.Cancelled)),
			issued.Count == 0 ? null : issued.Max(e => e.Level));
	}
}
