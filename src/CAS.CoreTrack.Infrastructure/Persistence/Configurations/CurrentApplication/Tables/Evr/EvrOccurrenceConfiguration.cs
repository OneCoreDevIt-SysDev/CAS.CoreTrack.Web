using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrOccurrenceConfiguration : IEntityTypeConfiguration<EvrOccurrence>
{
	public void Configure(EntityTypeBuilder<EvrOccurrence> builder)
	{
		builder.ToTable("Occurrences", "evr", t =>
		{
			t.HasCheckConstraint("CK_Occurrences_MinutesLate", "[MinutesLate] IS NULL OR [MinutesLate] >= (0)");
			t.HasCheckConstraint("CK_Occurrences_OccurrenceType", "[OccurrenceType] = N'Late' OR [OccurrenceType] = N'Absence'");
		});
		builder.HasKey(e => e.OccurrenceId).HasName("PK_Occurrences");
		builder.Property(e => e.OccurrenceId).HasColumnName("OccurrenceId").ValueGeneratedOnAdd();
		builder.Property(e => e.EnrolmentId).HasColumnName("EnrolmentId");
		builder.Property(e => e.ShiftDate).HasColumnName("ShiftDate").HasColumnType("date");
		builder.Property(e => e.MnlShiftDate).HasColumnName("MnlShiftDate").HasColumnType("date");
		builder.Property(e => e.SourceAttendanceLogId).HasColumnName("SourceAttendanceLogId");
		builder.Property(e => e.ScheduleTagId).HasColumnName("ScheduleTagId");
		builder.Property(e => e.OccurrenceType).HasColumnName("OccurrenceType").HasMaxLength(20).IsRequired();
		builder.Property(e => e.EffectiveStart).HasColumnName("EffectiveStart").HasColumnType("datetime");
		builder.Property(e => e.ActualClockIn).HasColumnName("ActualClockIn").HasColumnType("datetime");
		builder.Property(e => e.MinutesLate).HasColumnName("MinutesLate");
		builder.Property(e => e.CounterSequence).HasColumnName("CounterSequence");
		builder.Property(e => e.LastDetectedRunId).HasColumnName("LastDetectedRunId");

		// One occurrence per enrolment and shift date (detection upserts on this key).
		builder.HasIndex(e => new { e.EnrolmentId, e.ShiftDate }).IsUnique().HasDatabaseName("UQ_Occurrences_Enrolment_ShiftDate");
		// Serves the FK to DetectionRuns (stale-occurrence sweep: "not seen in the last run").
		builder.HasIndex(e => e.LastDetectedRunId).HasDatabaseName("IX_Occurrences_LastDetectedRunId");

		builder.HasOne(d => d.LastDetectedRun).WithMany()
			.HasForeignKey(d => d.LastDetectedRunId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_Occurrences_DetectionRuns");
		builder.HasOne(d => d.Enrolment).WithMany(p => p.Occurrences)
			.HasForeignKey(d => d.EnrolmentId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_Occurrences_Enrolments");
	}
}
