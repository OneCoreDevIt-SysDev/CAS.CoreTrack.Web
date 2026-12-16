using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrReportSignatureConfiguration : IEntityTypeConfiguration<EvrReportSignature>
{
	public void Configure(EntityTypeBuilder<EvrReportSignature> builder)
	{
		builder.ToTable("ReportSignatures", "evr", t =>
		{
			t.HasCheckConstraint("CK_ReportSignatures_Role", "[Role] = N'Trainee' OR [Role] = N'Head' OR [Role] = N'Approver'");
		});
		builder.HasKey(e => e.ReportSignatureId).HasName("PK_ReportSignatures");
		builder.Property(e => e.ReportSignatureId).HasColumnName("ReportSignatureId").ValueGeneratedOnAdd();
		builder.Property(e => e.ReportId).HasColumnName("ReportId");
		builder.Property(e => e.SigningRequestId).HasColumnName("SigningRequestId");
		builder.Property(e => e.Role).HasColumnName("Role").HasMaxLength(20).IsRequired();
		builder.Property(e => e.SignedBy).HasColumnName("SignedBy");
		builder.Property(e => e.SignerName).HasColumnName("SignerName").HasMaxLength(200).IsRequired();
		builder.Property(e => e.Signature).HasColumnName("Signature").HasColumnType("nvarchar(max)").IsRequired();
		builder.Property(e => e.SignedAt).HasColumnName("SignedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();
		builder.Property(e => e.Comment).HasColumnName("Comment").HasMaxLength(2000);

		// One signature per role per report (also serves "signatures of a report").
		builder.HasIndex(e => new { e.ReportId, e.Role }).IsUnique().HasDatabaseName("UQ_ReportSignatures_Report_Role");
		// Serves the FK to SigningRequests ("signatures a request collected").
		builder.HasIndex(e => e.SigningRequestId).HasDatabaseName("IX_ReportSignatures_SigningRequestId");

		builder.HasOne(d => d.Report).WithMany(p => p.Signatures)
			.HasForeignKey(d => d.ReportId)
			.OnDelete(DeleteBehavior.Cascade)
			.HasConstraintName("FK_ReportSignatures_Reports");
		builder.HasOne(d => d.SigningRequest).WithMany(p => p.Signatures)
			.HasForeignKey(d => d.SigningRequestId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_ReportSignatures_SigningRequests");
	}
}
