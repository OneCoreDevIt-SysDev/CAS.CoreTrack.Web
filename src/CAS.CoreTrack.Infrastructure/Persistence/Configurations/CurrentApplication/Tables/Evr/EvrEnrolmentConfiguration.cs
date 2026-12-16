using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrEnrolmentConfiguration : IEntityTypeConfiguration<EvrEnrolment>
{
	public void Configure(EntityTypeBuilder<EvrEnrolment> builder)
	{
		builder.ToTable("Enrolments", "evr", t =>
		{
			t.HasCheckConstraint("CK_Enrolments_Source", "[Source] = N'Manual' OR [Source] = N'Auto'");
			t.HasCheckConstraint("CK_Enrolments_Status", "[Status] = N'Completed' OR [Status] = N'Excluded' OR [Status] = N'Active'");
			t.HasCheckConstraint("CK_Enrolments_Window", "[WindowEnd] >= [WindowStart]");
		});
		builder.HasKey(e => e.EnrolmentId).HasName("PK_Enrolments");
		builder.Property(e => e.EnrolmentId).HasColumnName("EnrolmentId").ValueGeneratedOnAdd();
		builder.Property(e => e.EmployeeId).HasColumnName("EmployeeId");
		builder.Property(e => e.WindowStart).HasColumnName("WindowStart").HasColumnType("date");
		builder.Property(e => e.WindowEnd).HasColumnName("WindowEnd").HasColumnType("date");
		builder.Property(e => e.PeriodEndDate).HasColumnName("PeriodEndDate").HasColumnType("date");
		builder.Property(e => e.EndReason).HasColumnName("EndReason").HasMaxLength(200);
		builder.Property(e => e.RuleSetId).HasColumnName("RuleSetId");
		builder.Property(e => e.Source).HasColumnName("Source").HasMaxLength(20).IsRequired();
		builder.Property(e => e.Status).HasColumnName("Status").HasMaxLength(20).IsRequired();
		builder.Property(e => e.Reason).HasColumnName("Reason").HasMaxLength(1000);
		// INT NOT NULL: IsRequired() makes the model non-nullable even though the property is int?
		// (IAuditableRecord); a save with no signed-in user is refused by AuditableEntityInterceptor.
		builder.Property(e => e.CreatedBy).HasColumnName("CreatedBy").IsRequired();
		builder.Property(e => e.CreatedAt).HasColumnName("CreatedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();
		builder.Property(e => e.UpdatedBy).HasColumnName("UpdatedBy");
		builder.Property(e => e.UpdatedAt).HasColumnName("UpdatedAt").HasColumnType("datetime");

		// One enrolment per employee and window start (the "already enrolled" check).
		builder.HasIndex(e => new { e.EmployeeId, e.WindowStart }).IsUnique().HasDatabaseName("UQ_Enrolments_Employee_WindowStart");
		// Serves the FK to RuleSets.
		builder.HasIndex(e => e.RuleSetId).HasDatabaseName("IX_Enrolments_RuleSetId");
		// Serves the detection run's "active enrolments whose window has not ended" and the tracker's status filter.
		builder.HasIndex(e => new { e.Status, e.WindowEnd }).HasDatabaseName("IX_Enrolments_Status");

		builder.HasOne(d => d.RuleSet).WithMany()
			.HasForeignKey(d => d.RuleSetId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_Enrolments_RuleSets");
	}
}
