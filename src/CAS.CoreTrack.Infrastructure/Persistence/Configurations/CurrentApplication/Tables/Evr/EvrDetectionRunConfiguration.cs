using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrDetectionRunConfiguration : IEntityTypeConfiguration<EvrDetectionRun>
{
	public void Configure(EntityTypeBuilder<EvrDetectionRun> builder)
	{
		builder.ToTable("DetectionRuns", "evr", t =>
		{
			// Values of EvrDetectionRunStatus / EvrTriggerType; text as SQL Server stores it (Current/evr_tables.sql).
			t.HasCheckConstraint("CK_DetectionRuns_Range", "[RangeEnd] >= [RangeStart]");
			t.HasCheckConstraint("CK_DetectionRuns_Status",
				"[Status] = N'Failed' OR [Status] = N'CompletedWithErrors' OR [Status] = N'Completed' OR [Status] = N'Running'");
			t.HasCheckConstraint("CK_DetectionRuns_TriggerType", "[TriggerType] = N'Manual' OR [TriggerType] = N'Scheduled'");
		});
		builder.HasKey(e => e.DetectionRunId).HasName("PK_DetectionRuns");
		builder.Property(e => e.DetectionRunId).HasColumnName("DetectionRunId").ValueGeneratedOnAdd();
		builder.Property(e => e.TriggerType).HasColumnName("TriggerType").HasMaxLength(20).IsRequired();
		builder.Property(e => e.RangeStart).HasColumnName("RangeStart").HasColumnType("date");
		builder.Property(e => e.RangeEnd).HasColumnName("RangeEnd").HasColumnType("date");
		builder.Property(e => e.DepartmentId).HasColumnName("DepartmentId");
		builder.Property(e => e.TeamId).HasColumnName("TeamId");
		builder.Property(e => e.Status).HasColumnName("Status").HasMaxLength(30).IsRequired();
		builder.Property(e => e.StartedBy).HasColumnName("StartedBy");
		builder.Property(e => e.StartedAt).HasColumnName("StartedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();
		builder.Property(e => e.FinishedAt).HasColumnName("FinishedAt").HasColumnType("datetime");
		builder.Property(e => e.TraineesProcessed).HasColumnName("TraineesProcessed").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.TraineesFinalised).HasColumnName("TraineesFinalised").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.EventsCreated).HasColumnName("EventsCreated").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.EventsFlagged).HasColumnName("EventsFlagged").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.EventsWithdrawn).HasColumnName("EventsWithdrawn").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.DraftsCreated).HasColumnName("DraftsCreated").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.DraftsUpdated).HasColumnName("DraftsUpdated").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.DraftsRemoved).HasColumnName("DraftsRemoved").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.DraftsSuperseded).HasColumnName("DraftsSuperseded").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.ErrorsJson).HasColumnName("ErrorsJson").HasColumnType("nvarchar(max)");

		// At most one run is Running at a time: the "a run is already in progress" guard (409).
		builder.HasIndex(e => e.Status).IsUnique().HasDatabaseName("UX_DetectionRuns_SingleRunning")
			.HasFilter("[Status] = N'Running'");
	}
}
