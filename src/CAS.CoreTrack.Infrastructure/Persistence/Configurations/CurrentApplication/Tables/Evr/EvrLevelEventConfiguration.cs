using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrLevelEventConfiguration : IEntityTypeConfiguration<EvrLevelEvent>
{
	public void Configure(EntityTypeBuilder<EvrLevelEvent> builder)
	{
		builder.ToTable("LevelEvents", "evr", t =>
		{
			t.HasCheckConstraint("CK_LevelEvents_Status",
				"[Status] = N'Withdrawn' OR [Status] = N'NeedsReview' OR [Status] = N'Consumed' OR [Status] = N'Pending'");
		});
		builder.HasKey(e => e.LevelEventId).HasName("PK_LevelEvents");
		builder.Property(e => e.LevelEventId).HasColumnName("LevelEventId").ValueGeneratedOnAdd();
		builder.Property(e => e.EnrolmentId).HasColumnName("EnrolmentId");
		builder.Property(e => e.Level).HasColumnName("Level");
		builder.Property(e => e.PreviousLevel).HasColumnName("PreviousLevel");
		builder.Property(e => e.SkippedLevels).HasColumnName("SkippedLevels").HasMaxLength(20);
		builder.Property(e => e.TriggerCounters).HasColumnName("TriggerCounters").HasMaxLength(100).IsRequired();
		builder.Property(e => e.AbsenceCount).HasColumnName("AbsenceCount");
		builder.Property(e => e.LateCount).HasColumnName("LateCount");
		builder.Property(e => e.LateMinutesTotal).HasColumnName("LateMinutesTotal");
		builder.Property(e => e.OccurrenceDatesJson).HasColumnName("OccurrenceDatesJson").HasColumnType("nvarchar(max)").IsRequired();
		builder.Property(e => e.Status).HasColumnName("Status").HasMaxLength(20).IsRequired();
		builder.Property(e => e.ConsumedByReportId).HasColumnName("ConsumedByReportId");
		builder.Property(e => e.DetectedRunId).HasColumnName("DetectedRunId");
		builder.Property(e => e.AlertSentAt).HasColumnName("AlertSentAt").HasColumnType("datetime");
		builder.Property(e => e.CreatedAt).HasColumnName("CreatedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();
		builder.Property(e => e.UpdatedAt).HasColumnName("UpdatedAt").HasColumnType("datetime");

		// Serves the FK to DetectionRuns ("events a run raised").
		builder.HasIndex(e => e.DetectedRunId).HasDatabaseName("IX_LevelEvents_DetectedRunId");
		// One live (not Withdrawn) event per enrolment and level; a Withdrawn one may be raised again.
		builder.HasIndex(e => new { e.EnrolmentId, e.Level }).IsUnique().HasDatabaseName("UX_LevelEvents_Enrolment_Level_Live")
			.HasFilter("[Status] <> N'Withdrawn'");

		builder.HasOne(d => d.DetectedRun).WithMany()
			.HasForeignKey(d => d.DetectedRunId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_LevelEvents_DetectionRuns");
		builder.HasOne(d => d.Enrolment).WithMany(p => p.LevelEvents)
			.HasForeignKey(d => d.EnrolmentId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_LevelEvents_Enrolments");
		// The report that used this event. (Reports.LevelEventId is the other direction: EvrReport.LevelEvent.)
		builder.HasOne(d => d.ConsumedByReport).WithMany()
			.HasForeignKey(d => d.ConsumedByReportId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_LevelEvents_Reports");
	}
}
