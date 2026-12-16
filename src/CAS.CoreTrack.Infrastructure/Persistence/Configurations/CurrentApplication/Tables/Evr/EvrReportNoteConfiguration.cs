using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrReportNoteConfiguration : IEntityTypeConfiguration<EvrReportNote>
{
	public void Configure(EntityTypeBuilder<EvrReportNote> builder)
	{
		builder.ToTable("ReportNotes", "evr");
		builder.HasKey(e => e.ReportNoteId).HasName("PK_ReportNotes");
		builder.Property(e => e.ReportNoteId).HasColumnName("ReportNoteId").ValueGeneratedOnAdd();
		builder.Property(e => e.ReportId).HasColumnName("ReportId");
		builder.Property(e => e.Note).HasColumnName("Note").HasMaxLength(2000).IsRequired();
		builder.Property(e => e.CreatedBy).HasColumnName("CreatedBy");
		builder.Property(e => e.CreatedAt).HasColumnName("CreatedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();

		// Serves "notes of a report, in time order" (the report detail).
		builder.HasIndex(e => new { e.ReportId, e.CreatedAt }).HasDatabaseName("IX_ReportNotes_ReportId");

		builder.HasOne(d => d.Report).WithMany(p => p.Notes)
			.HasForeignKey(d => d.ReportId)
			.OnDelete(DeleteBehavior.Cascade)
			.HasConstraintName("FK_ReportNotes_Reports");
	}
}
