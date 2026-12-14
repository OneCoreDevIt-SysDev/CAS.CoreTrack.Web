using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Sfr3;

public class Sfr3ImportBatchConfiguration : IEntityTypeConfiguration<Sfr3ImportBatch>
{
	public void Configure(EntityTypeBuilder<Sfr3ImportBatch> builder)
	{
		builder.ToTable("ImportBatches", "sfr3", t =>
		{
			// Values of Sfr3ImportTypes; text as SQL Server stores it (Current/sfr3_tables.sql).
			t.HasCheckConstraint("CK_ImportBatches_ImportType",
				"[ImportType] = N'SCORECARD_AGGREGATES' OR [ImportType] = N'PERFORMANCE_METRICS'");
			t.HasCheckConstraint("CK_ImportBatches_Counts",
				"[RowsRead] >= (0) AND [RowsImported] >= (0) AND [RowsUpdated] >= (0) AND [RowsUnmatched] >= (0) AND [RowsRejected] >= (0)");
		});
		builder.HasKey(e => e.ImportBatchId).HasName("PK_ImportBatches");
		builder.Property(e => e.ImportBatchId).HasColumnName("ImportBatchId").ValueGeneratedOnAdd();
		builder.Property(e => e.ImportType).HasColumnName("ImportType").HasMaxLength(50).IsRequired();
		builder.Property(e => e.FileName).HasColumnName("FileName").HasMaxLength(500).IsRequired();
		builder.Property(e => e.RowsRead).HasColumnName("RowsRead").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.RowsImported).HasColumnName("RowsImported").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.RowsUpdated).HasColumnName("RowsUpdated").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.RowsUnmatched).HasColumnName("RowsUnmatched").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.RowsRejected).HasColumnName("RowsRejected").HasDefaultValue(0).ValueGeneratedNever();
		builder.Property(e => e.ErrorsJson).HasColumnName("ErrorsJson").HasColumnType("nvarchar(max)");
		builder.Property(e => e.ImportedBy).HasColumnName("ImportedBy");
		builder.Property(e => e.ImportedAt).HasColumnName("ImportedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();

		// Serves "latest uploads of a type" (import history list).
		builder.HasIndex(e => new { e.ImportType, e.ImportedAt }).IsDescending(false, true)
			.HasDatabaseName("IX_ImportBatches_Type_ImportedAt");
	}
}
