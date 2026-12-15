using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrTraineeStatusConfiguration : IEntityTypeConfiguration<EvrTraineeStatus>
{
	public void Configure(EntityTypeBuilder<EvrTraineeStatus> builder)
	{
		builder.ToTable("TraineeStatuses", "evr", t =>
		{
			t.HasCheckConstraint("CK_TraineeStatuses_Counters",
				"[AbsenceCount] >= (0) AND [LateCount] >= (0) AND [LateMinutesTotal] >= (0)");
		});
		// The key is also the FK to Enrolments: one status row per enrolment, not database-generated.
		builder.HasKey(e => e.EnrolmentId).HasName("PK_TraineeStatuses");
		builder.Property(e => e.EnrolmentId).HasColumnName("EnrolmentId").ValueGeneratedNever();
		builder.Property(e => e.AbsenceCount).HasColumnName("AbsenceCount");
		builder.Property(e => e.LateCount).HasColumnName("LateCount");
		builder.Property(e => e.LateMinutesTotal).HasColumnName("LateMinutesTotal");
		builder.Property(e => e.CurrentLevel).HasColumnName("CurrentLevel");
		builder.Property(e => e.HighestLevelReached).HasColumnName("HighestLevelReached");
		builder.Property(e => e.ScorePercent).HasColumnName("ScorePercent").HasColumnType("decimal(5,2)");
		builder.Property(e => e.ScorePoints).HasColumnName("ScorePoints").HasColumnType("decimal(5,2)");
		builder.Property(e => e.EvaluatedThroughDate).HasColumnName("EvaluatedThroughDate").HasColumnType("date");
		builder.Property(e => e.LastRunId).HasColumnName("LastRunId");
		builder.Property(e => e.LastEvaluatedAt).HasColumnName("LastEvaluatedAt").HasColumnType("datetime");

		builder.HasOne(d => d.LastRun).WithMany()
			.HasForeignKey(d => d.LastRunId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_TraineeStatuses_DetectionRuns");
		builder.HasOne(d => d.Enrolment).WithOne(p => p.TraineeStatus)
			.HasForeignKey<EvrTraineeStatus>(d => d.EnrolmentId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_TraineeStatuses_Enrolments");
	}
}
