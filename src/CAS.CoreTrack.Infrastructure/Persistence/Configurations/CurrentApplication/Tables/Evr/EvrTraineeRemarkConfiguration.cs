using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrTraineeRemarkConfiguration : IEntityTypeConfiguration<EvrTraineeRemark>
{
	public void Configure(EntityTypeBuilder<EvrTraineeRemark> builder)
	{
		builder.ToTable("TraineeRemarks", "evr");
		builder.HasKey(e => e.TraineeRemarkId).HasName("PK_TraineeRemarks");
		builder.Property(e => e.TraineeRemarkId).HasColumnName("TraineeRemarkId").ValueGeneratedOnAdd();
		builder.Property(e => e.EnrolmentId).HasColumnName("EnrolmentId");
		builder.Property(e => e.Remark).HasColumnName("Remark").HasMaxLength(2000).IsRequired();
		builder.Property(e => e.CreatedBy).HasColumnName("CreatedBy");
		builder.Property(e => e.CreatedByName).HasColumnName("CreatedByName").HasMaxLength(200);
		builder.Property(e => e.CreatedAt).HasColumnName("CreatedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();

		// Serves "remarks of a trainee, newest first" (the tracker remarks panel).
		builder.HasIndex(e => new { e.EnrolmentId, e.CreatedAt }).IsDescending(false, true)
			.HasDatabaseName("IX_TraineeRemarks_EnrolmentId");

		builder.HasOne(d => d.Enrolment).WithMany(p => p.Remarks)
			.HasForeignKey(d => d.EnrolmentId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_TraineeRemarks_Enrolments");
	}
}
