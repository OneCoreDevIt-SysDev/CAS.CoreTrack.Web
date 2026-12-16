using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrRuleSetConfiguration : IEntityTypeConfiguration<EvrRuleSet>
{
	public void Configure(EntityTypeBuilder<EvrRuleSet> builder)
	{
		builder.ToTable("RuleSets", "evr", t =>
		{
			t.HasCheckConstraint("CK_RuleSets_GraceMinutes", "[GraceMinutes] >= (0)");
			t.HasCheckConstraint("CK_RuleSets_ScoreWeightPercent", "[ScoreWeightPercent] >= (0) AND [ScoreWeightPercent] <= (100)");
			t.HasCheckConstraint("CK_RuleSets_SettlementDays", "[SettlementDays] >= (0)");
		});
		builder.HasKey(e => e.RuleSetId).HasName("PK_RuleSets");
		builder.Property(e => e.RuleSetId).HasColumnName("RuleSetId").ValueGeneratedOnAdd();
		builder.Property(e => e.Version).HasColumnName("Version");
		builder.Property(e => e.EffectiveDate).HasColumnName("EffectiveDate").HasColumnType("date");
		builder.Property(e => e.GraceMinutes).HasColumnName("GraceMinutes");
		builder.Property(e => e.SettlementDays).HasColumnName("SettlementDays");
		builder.Property(e => e.ScoreWeightPercent).HasColumnName("ScoreWeightPercent").HasColumnType("decimal(5,2)");
		builder.Property(e => e.DraftOnSameLevelOccurrence).HasColumnName("DraftOnSameLevelOccurrence")
			.HasDefaultValue(false).ValueGeneratedNever();
		builder.Property(e => e.IsActive).HasColumnName("IsActive").HasDefaultValue(true).ValueGeneratedNever();
		builder.Property(e => e.CreatedBy).HasColumnName("CreatedBy");
		builder.Property(e => e.CreatedAt).HasColumnName("CreatedAt").HasColumnType("datetime")
			.HasDefaultValueSql("(GETDATE())").ValueGeneratedNever();

		// One row per version number (UQ_RuleSets_Version): the "next version" check and the rule-set picker.
		builder.HasIndex(e => e.Version).IsUnique().HasDatabaseName("UQ_RuleSets_Version");
	}
}
