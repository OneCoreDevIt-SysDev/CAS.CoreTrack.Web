namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.TraineeRemarks - free-text remarks on an enrolment. Not IAuditableRecord (CreatedBy / CreatedAt only);
/// the interceptor stamps CreatedBy, the service sets CreatedAt.
/// </summary>
public class EvrTraineeRemark
{
	public int TraineeRemarkId { get; set; }
	public int EnrolmentId { get; set; }
	public string Remark { get; set; } = null!;

	// Who / when (CreatedBy is the HRIS employee id; CreatedByName is a frozen copy of the name)
	public int CreatedBy { get; set; }
	public string? CreatedByName { get; set; }
	public DateTime CreatedAt { get; set; }

	public EvrEnrolment Enrolment { get; set; } = null!;
}
