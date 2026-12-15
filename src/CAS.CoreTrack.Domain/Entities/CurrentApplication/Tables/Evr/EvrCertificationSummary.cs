namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.CertificationSummaries - the frozen end-of-window result of an enrolment (one per enrolment). Snapshot
/// columns (name, position, department, team, rule set version) are copies, not live data.
/// RowVersion is the optimistic-concurrency token.
/// </summary>
public class EvrCertificationSummary
{
	public int CertificationSummaryId { get; set; }
	public int EnrolmentId { get; set; }

	// Trainee snapshot (EmployeeId / DepartmentId / TeamId have no FK)
	public int EmployeeId { get; set; }
	public string? Eid { get; set; }
	public string TraineeName { get; set; } = null!;
	public string? Position { get; set; }
	public int DepartmentId { get; set; }
	public string? DepartmentName { get; set; }
	public int? TeamId { get; set; }
	public string? TeamName { get; set; }

	// Window and end
	public DateOnly WindowStart { get; set; }
	public DateOnly WindowEnd { get; set; }
	public DateOnly PeriodEnd { get; set; }
	/// <summary>One of <see cref="EvrCertificationEndType"/> (CK_CertificationSummaries_EndType).</summary>
	public string EndType { get; set; } = null!;
	public string? EndReason { get; set; }

	// Result
	public int RuleSetId { get; set; }
	public int RuleSetVersion { get; set; }
	public int FinalLevel { get; set; }
	public string? SanctionName { get; set; }
	public decimal? ScorePercent { get; set; }
	public decimal? ScorePoints { get; set; }
	public int AbsenceCount { get; set; }
	public int LateCount { get; set; }
	public int LateMinutesTotal { get; set; }
	public string? TriggerCounters { get; set; }
	public DateOnly EvaluatedThrough { get; set; }

	// Finalisation and recompute
	public DateTime FinalisedAt { get; set; }
	public int? FinalisedRunId { get; set; }
	public int RecomputeCount { get; set; }
	public int? LastRecomputedBy { get; set; }
	public DateTime? LastRecomputedAt { get; set; }
	public string? LastRecomputeReason { get; set; }

	// Concurrency
	public byte[] RowVersion { get; set; } = null!;

	public EvrEnrolment Enrolment { get; set; } = null!;
	public EvrRuleSet RuleSet { get; set; } = null!;
	public EvrDetectionRun? FinalisedRun { get; set; }
}
