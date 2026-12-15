namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>evr.TraineeStatuses - the current counters and level of an enrolment (one row per enrolment; the key is EnrolmentId).</summary>
public class EvrTraineeStatus
{
	public int EnrolmentId { get; set; }

	// Counters
	public int AbsenceCount { get; set; }
	public int LateCount { get; set; }
	public int LateMinutesTotal { get; set; }

	// Level and score
	public int CurrentLevel { get; set; }
	public int HighestLevelReached { get; set; }
	public decimal? ScorePercent { get; set; }
	public decimal? ScorePoints { get; set; }

	// Last evaluation
	public DateOnly? EvaluatedThroughDate { get; set; }
	public int? LastRunId { get; set; }
	public DateTime? LastEvaluatedAt { get; set; }

	public EvrEnrolment Enrolment { get; set; } = null!;
	public EvrDetectionRun? LastRun { get; set; }
}
