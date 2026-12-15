using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrSigningRequestConfiguration : IEntityTypeConfiguration<EvrSigningRequest>
{
	public void Configure(EntityTypeBuilder<EvrSigningRequest> builder)
	{
		builder.ToTable("SigningRequests", "evr", t =>
		{
			t.HasCheckConstraint("CK_SigningRequests_Status", "[Status] = N'Voided' OR [Status] = N'Completed' OR [Status] = N'Active'");
		});
		builder.HasKey(e => e.SigningRequestId).HasName("PK_SigningRequests");
		builder.Property(e => e.SigningRequestId).HasColumnName("SigningRequestId").ValueGeneratedOnAdd();
		builder.Property(e => e.ReportId).HasColumnName("ReportId");
		builder.Property(e => e.HeadEmployeeId).HasColumnName("HeadEmployeeId");
		builder.Property(e => e.HeadName).HasColumnName("HeadName").HasMaxLength(200).IsRequired();
		builder.Property(e => e.HeadEmail).HasColumnName("HeadEmail").HasMaxLength(200).IsRequired();
		builder.Property(e => e.CcEmails).HasColumnName("CcEmails").HasMaxLength(1000);
		builder.Property(e => e.Status).HasColumnName("Status").HasMaxLength(20).IsRequired();
		builder.Property(e => e.SentBy).HasColumnName("SentBy");
		builder.Property(e => e.SentAt).HasColumnName("SentAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();
		builder.Property(e => e.LastSentAt).HasColumnName("LastSentAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();
		builder.Property(e => e.CompletedAt).HasColumnName("CompletedAt").HasColumnType("datetime");
		builder.Property(e => e.VoidedBy).HasColumnName("VoidedBy");
		builder.Property(e => e.VoidedAt).HasColumnName("VoidedAt").HasColumnType("datetime");
		builder.Property(e => e.VoidReason).HasColumnName("VoidReason").HasMaxLength(500);
		// TIMESTAMP: every update moves it, so two heads signing at once cannot both win (409).
		builder.Property(e => e.RowVersion).HasColumnName("RowVersion").IsRowVersion();

		// Serves "requests waiting on a head" (the head's signing inbox).
		builder.HasIndex(e => new { e.HeadEmployeeId, e.Status }).HasDatabaseName("IX_SigningRequests_Head_Status");
		// One Active request per report (the "already sent" guard); also serves "requests of a report".
		builder.HasIndex(e => e.ReportId).IsUnique().HasDatabaseName("UX_SigningRequests_Report_Active")
			.HasFilter("[Status] = N'Active'");

		builder.HasOne(d => d.Report).WithMany(p => p.SigningRequests)
			.HasForeignKey(d => d.ReportId)
			.OnDelete(DeleteBehavior.Cascade)
			.HasConstraintName("FK_SigningRequests_Reports");
	}
}
