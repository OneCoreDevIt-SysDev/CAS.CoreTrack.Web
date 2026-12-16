namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

// The values each evr CHECK constraint allows (references/database/Current/evr_tables.sql, ADR 0008).
// Every class below names its CHECK; add a value here and to that CHECK (and its EF configuration) together.

/// <summary>evr.Reports.Status - CK_Reports_Status. Note the first value has a space.</summary>
public static class EvrReportStatus
{
	public const string DraftReady = "Draft Ready";
	public const string Approved = "Approved";
	public const string Issued = "Issued";
	public const string Signed = "Signed";
	public const string Cancelled = "Cancelled";
}

/// <summary>evr.Reports.MemoStatus - CK_Reports_MemoStatus.</summary>
public static class EvrMemoStatus
{
	public const string None = "None";
	public const string Generated = "Generated";
	public const string Failed = "Failed";
}

/// <summary>evr.ReportSignatures.Role - CK_ReportSignatures_Role. One signature per role per report.</summary>
public static class EvrSignatureRole
{
	public const string Approver = "Approver";
	public const string Head = "Head";
	public const string Trainee = "Trainee";
}

/// <summary>evr.SigningRequests.Status - CK_SigningRequests_Status.</summary>
public static class EvrSigningRequestStatus
{
	public const string Active = "Active";
	public const string Completed = "Completed";
	public const string Voided = "Voided";
}

/// <summary>evr.LevelEvents.Status - CK_LevelEvents_Status.</summary>
public static class EvrLevelEventStatus
{
	public const string Pending = "Pending";
	public const string Consumed = "Consumed";
	public const string NeedsReview = "NeedsReview";
	public const string Withdrawn = "Withdrawn";
}

/// <summary>evr.Occurrences.OccurrenceType - CK_Occurrences_OccurrenceType.</summary>
public static class EvrOccurrenceType
{
	public const string Absence = "Absence";
	public const string Late = "Late";
}

/// <summary>evr.Enrolments.Status - CK_Enrolments_Status. Excluded is "removed from the tracker" (never a delete).</summary>
public static class EvrEnrolmentStatus
{
	public const string Active = "Active";
	public const string Excluded = "Excluded";
	public const string Completed = "Completed";
}

/// <summary>evr.Enrolments.Source - CK_Enrolments_Source.</summary>
public static class EvrEnrolmentSource
{
	public const string Auto = "Auto";
	public const string Manual = "Manual";
}

/// <summary>evr.DetectionRuns.Status - CK_DetectionRuns_Status. Only one run may be Running (UX_DetectionRuns_SingleRunning).</summary>
public static class EvrDetectionRunStatus
{
	public const string Running = "Running";
	public const string Completed = "Completed";
	public const string CompletedWithErrors = "CompletedWithErrors";
	public const string Failed = "Failed";
}

/// <summary>evr.DetectionRuns.TriggerType - CK_DetectionRuns_TriggerType.</summary>
public static class EvrTriggerType
{
	public const string Scheduled = "Scheduled";
	public const string Manual = "Manual";
}

/// <summary>evr.CertificationSummaries.EndType - CK_CertificationSummaries_EndType. Note the space.</summary>
public static class EvrCertificationEndType
{
	public const string Completed = "Completed";
	public const string EndedEarly = "Ended early";
}
