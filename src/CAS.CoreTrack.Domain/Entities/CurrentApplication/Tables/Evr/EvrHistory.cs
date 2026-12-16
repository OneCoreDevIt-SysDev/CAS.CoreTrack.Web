namespace CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

/// <summary>
/// evr.Histories - the append-only action log of every evr record (EntityType + EntityId, no FK).
/// Not IAuditableRecord (PerformedBy / PerformedAt are the table's own names).
/// </summary>
public class EvrHistory
{
	public int HistoryId { get; set; }
	public string EntityType { get; set; } = null!;
	public int EntityId { get; set; }
	public string Action { get; set; } = null!;
	public string? Detail { get; set; }
	/// <summary>HRIS employee id; NULL = system.</summary>
	public int? PerformedBy { get; set; }
	public DateTime PerformedAt { get; set; }
}
