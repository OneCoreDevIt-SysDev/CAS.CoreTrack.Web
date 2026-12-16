using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrCertificationSummaryConfiguration : IEntityTypeConfiguration<EvrCertificationSummary>
{
	public void Configure(EntityTypeBuilder<EvrCertificationSummary> builder)
	{
		builder.ToTable("CertificationSummaries", "evr", t =>
		{
			// Values of EvrCertificationEndType; text as SQL Server stores it (Current/evr_tables.sql).
			t.HasCheckConstraint("CK_CertificationSummaries_EndType", "[EndType] = N'Ended early' OR [EndType] = N'Completed'");
		});
		builder.HasKey(e => e.CertificationSummaryId).HasName("PK_CertificationSummaries");
		builder.Property(e => e.CertificationSummaryId).HasColumnName("CertificationSummaryId").ValueGeneratedOnAdd();
		builder.Property(e => e.EnrolmentId).HasColumnName("EnrolmentId");
		builder.Property(e => e.EmployeeId).HasColumnName("EmployeeId");
		builder.Property(e => e.Eid).HasColumnName("Eid").HasMaxLength(20);
		builder.Property(e => e.TraineeName).HasColumnName("TraineeName").HasMaxLength(200).IsRequired();
		builder.Property(e => e.Position).HasColumnName("Position").HasMaxLength(200);
		builder.Property(e => e.DepartmentId).HasColumnName("DepartmentId");
		builder.Property(e => e.DepartmentName).HasColumnName("DepartmentName").HasMaxLength(200);
		builder.Property(e => e.TeamId).HasColumnName("TeamId");
		builder.Property(e => e.TeamName).HasColumnName("TeamName").HasMaxLength(200);
		builder.Property(e => e.WindowStart).HasColumnName("WindowStart").HasColumnType("date");
		builder.Property(e => e.WindowEnd).HasColumnName("WindowEnd").HasColumnType("date");
		builder.Property(e => e.PeriodEnd).HasColumnName("PeriodEnd").HasColumnType("date");
		builder.Property(e => e.EndType).HasColumnName("EndType").HasMaxLength(20).IsRequired();
		builder.Property(e => e.EndReason).HasColumnName("EndReason").HasMaxLength(200);
		builder.Property(e => e.RuleSetId).HasColumnName("RuleSetId");
		builder.Property(e => e.RuleSetVersion).HasColumnName("RuleSetVersion");
		builder.Property(e => e.FinalLevel).HasColumnName("FinalLevel");
		builder.Property(e => e.SanctionName).HasColumnName("SanctionName").HasMaxLength(200);
		builder.Property(e => e.ScorePercent).HasColumnName("ScorePercent").HasColumnType("decimal(5,2)");
		builder.Property(e => e.ScorePoints).HasColumnName("ScorePoints").HasColumnType("decimal(5,2)");
		builder.Property(e => e.AbsenceCount).HasColumnName("AbsenceCount");
		builder.Property(e => e.LateCount).HasColumnName("LateCount");
		builder.Property(e => e.LateMinutesTotal).HasColumnName("LateMinutesTotal");
		builder.Property(e => e.TriggerCounters).HasColumnName("TriggerCounters").HasMaxLength(100);
		builder.Property(e => e.EvaluatedThrough).HasColumnName("EvaluatedThrough").HasColumnType("date");
		builder.Property(e => e.FinalisedAt).HasColumnName("FinalisedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();
		builder.Property(e => e.FinalisedRunId).HasColumnName("FinalisedRunId");
		builder.Property(e => e.RecomputeCount).HasColumnName("RecomputeCount").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.LastRecomputedBy).HasColumnName("LastRecomputedBy");
		builder.Property(e => e.LastRecomputedAt).HasColumnName("LastRecomputedAt").HasColumnType("datetime");
		builder.Property(e => e.LastRecomputeReason).HasColumnName("LastRecomputeReason").HasMaxLength(500);
		// TIMESTAMP: a recompute racing a detection run cannot both overwrite the summary (409).
		builder.Property(e => e.RowVersion).HasColumnName("RowVersion").IsRowVersion();

		// One summary per enrolment (also the FK to Enrolments).
		builder.HasIndex(e => e.EnrolmentId).IsUnique().HasDatabaseName("UQ_CertificationSummaries_EnrolmentId");
		// Serves the Certification Summary list (period end range, department filter).
		builder.HasIndex(e => new { e.PeriodEnd, e.DepartmentId }).HasDatabaseName("IX_CertificationSummaries_PeriodEnd_Department");

		builder.HasOne(d => d.FinalisedRun).WithMany()
			.HasForeignKey(d => d.FinalisedRunId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_CertificationSummaries_DetectionRuns");
		builder.HasOne(d => d.Enrolment).WithOne(p => p.CertificationSummary)
			.HasForeignKey<EvrCertificationSummary>(d => d.EnrolmentId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_CertificationSummaries_Enrolments");
		builder.HasOne(d => d.RuleSet).WithMany()
			.HasForeignKey(d => d.RuleSetId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_CertificationSummaries_RuleSets");
	}
}
