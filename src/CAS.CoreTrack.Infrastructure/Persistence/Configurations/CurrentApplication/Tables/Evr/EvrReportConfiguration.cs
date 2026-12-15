using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrReportConfiguration : IEntityTypeConfiguration<EvrReport>
{
	public void Configure(EntityTypeBuilder<EvrReport> builder)
	{
		builder.ToTable("Reports", "evr", t =>
		{
			// Values of EvrMemoStatus / EvrReportStatus; text as SQL Server stores it (Current/evr_tables.sql).
			t.HasCheckConstraint("CK_Reports_MemoStatus", "[MemoStatus] = N'Failed' OR [MemoStatus] = N'Generated' OR [MemoStatus] = N'None'");
			t.HasCheckConstraint("CK_Reports_Status",
				"[Status] = N'Cancelled' OR [Status] = N'Signed' OR [Status] = N'Issued' OR [Status] = N'Approved' OR [Status] = N'Draft Ready'");
		});
		builder.HasKey(e => e.ReportId).HasName("PK_Reports");
		builder.Property(e => e.ReportId).HasColumnName("ReportId").ValueGeneratedOnAdd();
		builder.Property(e => e.EnrolmentId).HasColumnName("EnrolmentId");
		builder.Property(e => e.LevelEventId).HasColumnName("LevelEventId");
		builder.Property(e => e.ReferenceCode).HasColumnName("ReferenceCode").HasMaxLength(20).IsUnicode(false).IsRequired();
		builder.Property(e => e.EmployeeId).HasColumnName("EmployeeId");
		builder.Property(e => e.EmployeePosition).HasColumnName("EmployeePosition").HasMaxLength(200);
		builder.Property(e => e.DepartmentName).HasColumnName("DepartmentName").HasMaxLength(200);
		builder.Property(e => e.TeamName).HasColumnName("TeamName").HasMaxLength(200);
		builder.Property(e => e.Level).HasColumnName("Level");
		builder.Property(e => e.PreviousLevel).HasColumnName("PreviousLevel");
		builder.Property(e => e.SkippedLevels).HasColumnName("SkippedLevels").HasMaxLength(20);
		builder.Property(e => e.SupersededLevels).HasColumnName("SupersededLevels").HasMaxLength(20);
		builder.Property(e => e.TriggerCounters).HasColumnName("TriggerCounters").HasMaxLength(100).IsRequired();
		builder.Property(e => e.AbsenceCount).HasColumnName("AbsenceCount");
		builder.Property(e => e.LateCount).HasColumnName("LateCount");
		builder.Property(e => e.LateMinutesTotal).HasColumnName("LateMinutesTotal");
		builder.Property(e => e.ScorePercent).HasColumnName("ScorePercent").HasColumnType("decimal(5,2)");
		builder.Property(e => e.ScorePoints).HasColumnName("ScorePoints").HasColumnType("decimal(5,2)");
		builder.Property(e => e.OccurrenceDatesJson).HasColumnName("OccurrenceDatesJson").HasColumnType("nvarchar(max)").IsRequired();
		builder.Property(e => e.SanctionName).HasColumnName("SanctionName").HasMaxLength(200).IsRequired();
		builder.Property(e => e.PolicyBasis).HasColumnName("PolicyBasis").HasMaxLength(1000).IsRequired();
		builder.Property(e => e.SanctionOverride).HasColumnName("SanctionOverride").HasMaxLength(200);
		builder.Property(e => e.PolicyBasisOverride).HasColumnName("PolicyBasisOverride").HasMaxLength(1000);
		builder.Property(e => e.OverrideReason).HasColumnName("OverrideReason").HasMaxLength(1000);
		builder.Property(e => e.IsManual).HasColumnName("IsManual").HasDefaultValue(false).ValueGeneratedNever();
		builder.Property(e => e.ManualJustification).HasColumnName("ManualJustification").HasMaxLength(1000);
		builder.Property(e => e.Status).HasColumnName("Status").HasMaxLength(20).IsRequired();
		builder.Property(e => e.NeedsReview).HasColumnName("NeedsReview").HasDefaultValue(false).ValueGeneratedNever();
		builder.Property(e => e.ReviewedAt).HasColumnName("ReviewedAt").HasColumnType("datetime");
		builder.Property(e => e.IssuedDate).HasColumnName("IssuedDate").HasColumnType("date");
		builder.Property(e => e.ApprovedBy).HasColumnName("ApprovedBy");
		builder.Property(e => e.ApprovedAt).HasColumnName("ApprovedAt").HasColumnType("datetime");
		builder.Property(e => e.CancelledBy).HasColumnName("CancelledBy");
		builder.Property(e => e.CancelledAt).HasColumnName("CancelledAt").HasColumnType("datetime");
		builder.Property(e => e.CancelReason).HasColumnName("CancelReason").HasMaxLength(1000);
		builder.Property(e => e.MemoStatus).HasColumnName("MemoStatus").HasMaxLength(20).IsRequired()
			.HasDefaultValue("None").ValueGeneratedNever();
		builder.Property(e => e.MemoPdfPath).HasColumnName("MemoPdfPath").HasMaxLength(500);
		builder.Property(e => e.MemoDocxPath).HasColumnName("MemoDocxPath").HasMaxLength(500);
		builder.Property(e => e.MemoError).HasColumnName("MemoError").HasMaxLength(1000);
		// INT NOT NULL: IsRequired() makes the model non-nullable even though the property is int?
		// (IAuditableRecord); a save with no signed-in user is refused by AuditableEntityInterceptor.
		builder.Property(e => e.CreatedBy).HasColumnName("CreatedBy").IsRequired();
		builder.Property(e => e.CreatedAt).HasColumnName("CreatedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();
		builder.Property(e => e.UpdatedBy).HasColumnName("UpdatedBy");
		builder.Property(e => e.UpdatedAt).HasColumnName("UpdatedAt").HasColumnType("datetime");
		// TIMESTAMP: every update moves it, so a stale edit loses (409).
		builder.Property(e => e.RowVersion).HasColumnName("RowVersion").IsRowVersion();

		// The EVR number is unique (reference lookups, "next number" check).
		builder.HasIndex(e => e.ReferenceCode).IsUnique().HasDatabaseName("UQ_Reports_ReferenceCode");
		// Serves "EVRs of an employee by status" (My EVRs, the agent scope).
		builder.HasIndex(e => new { e.EmployeeId, e.Status }).HasDatabaseName("IX_Reports_Employee_Status");
		// Serves "EVRs of an enrolment by status" (tracker row, detection's open-draft lookup, the FK to Enrolments).
		builder.HasIndex(e => new { e.EnrolmentId, e.Status }).HasDatabaseName("IX_Reports_Enrolment_Status");
		// A level event has at most one report.
		builder.HasIndex(e => e.LevelEventId).IsUnique().HasDatabaseName("UX_Reports_LevelEventId")
			.HasFilter("[LevelEventId] IS NOT NULL");

		builder.HasOne(d => d.Enrolment).WithMany(p => p.Reports)
			.HasForeignKey(d => d.EnrolmentId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_Reports_Enrolments");
		builder.HasOne(d => d.LevelEvent).WithMany()
			.HasForeignKey(d => d.LevelEventId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_Reports_LevelEvents");
	}
}
