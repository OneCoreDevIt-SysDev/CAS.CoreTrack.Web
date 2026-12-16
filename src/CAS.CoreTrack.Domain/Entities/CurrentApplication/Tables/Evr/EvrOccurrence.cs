namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>evr.Occurrences - one counted absence or late arrival (one per enrolment and shift date).</summary>
public class EvrOccurrence
{
	public int OccurrenceId { get; set; }
	public int EnrolmentId { get; set; }

	// The shift
	public DateOnly ShiftDate { get; set; }
	public DateOnly? MnlShiftDate { get; set; }
	public int SourceAttendanceLogId { get; set; }
	public int? ScheduleTagId { get; set; }

	// What happened
	/// <summary>One of <see cref="EvrOccurrenceType"/> (CK_Occurrences_OccurrenceType).</summary>
	public string OccurrenceType { get; set; } = null!;
	public DateTime? EffectiveStart { get; set; }
	public DateTime? ActualClockIn { get; set; }
	public int? MinutesLate { get; set; }
	public int CounterSequence { get; set; }

	public int LastDetectedRunId { get; set; }

	public EvrEnrolment Enrolment { get; set; } = null!;
	public EvrDetectionRun LastDetectedRun { get; set; } = null!;
}
