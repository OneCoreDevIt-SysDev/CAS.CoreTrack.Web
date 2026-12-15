using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrHistoryConfiguration : IEntityTypeConfiguration<EvrHistory>
{
	public void Configure(EntityTypeBuilder<EvrHistory> builder)
	{
		builder.ToTable("Histories", "evr");
		builder.HasKey(e => e.HistoryId).HasName("PK_Histories");
		builder.Property(e => e.HistoryId).HasColumnName("HistoryId").ValueGeneratedOnAdd();
		builder.Property(e => e.EntityType).HasColumnName("EntityType").HasMaxLength(50).IsRequired();
		builder.Property(e => e.EntityId).HasColumnName("EntityId");
		builder.Property(e => e.Action).HasColumnName("Action").HasMaxLength(50).IsRequired();
		builder.Property(e => e.Detail).HasColumnName("Detail").HasColumnType("nvarchar(max)");
		builder.Property(e => e.PerformedBy).HasColumnName("PerformedBy");
		builder.Property(e => e.PerformedAt).HasColumnName("PerformedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();

		// Serves "history of one record, in time order" (the report / enrolment history panels).
		builder.HasIndex(e => new { e.EntityType, e.EntityId, e.PerformedAt }).HasDatabaseName("IX_Histories_Entity");
	}
}
