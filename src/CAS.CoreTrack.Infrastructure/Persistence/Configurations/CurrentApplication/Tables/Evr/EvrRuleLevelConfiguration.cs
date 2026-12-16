using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrRuleLevelConfiguration : IEntityTypeConfiguration<EvrRuleLevel>
{
	public void Configure(EntityTypeBuilder<EvrRuleLevel> builder)
	{
		builder.ToTable("RuleLevels", "evr", t =>
		{
			t.HasCheckConstraint("CK_RuleLevels_Level", "[Level] >= (1)");
			t.HasCheckConstraint("CK_RuleLevels_ScorePercent",
				"[ScorePercent] IS NULL OR [ScorePercent] >= (0) AND [ScorePercent] <= (100)");
		});
		builder.HasKey(e => e.RuleLevelId).HasName("PK_RuleLevels");
		builder.Property(e => e.RuleLevelId).HasColumnName("RuleLevelId").ValueGeneratedOnAdd();
		builder.Property(e => e.RuleSetId).HasColumnName("RuleSetId");
		builder.Property(e => e.Level).HasColumnName("Level");
		builder.Property(e => e.MinAbsences).HasColumnName("MinAbsences");
		builder.Property(e => e.MinLateCount).HasColumnName("MinLateCount");
		builder.Property(e => e.MinLateMinutesExclusive).HasColumnName("MinLateMinutesExclusive");
		builder.Property(e => e.ScorePercent).HasColumnName("ScorePercent").HasColumnType("decimal(5,2)");
		builder.Property(e => e.SanctionName).HasColumnName("SanctionName").HasMaxLength(200).IsRequired();
		builder.Property(e => e.CertificationEffectText).HasColumnName("CertificationEffectText").HasMaxLength(1000);

		// One row per level of a rule set (also serves "levels of a rule set").
		builder.HasIndex(e => new { e.RuleSetId, e.Level }).IsUnique().HasDatabaseName("UQ_RuleLevels_RuleSet_Level");

		builder.HasOne(d => d.RuleSet).WithMany(p => p.Levels)
			.HasForeignKey(d => d.RuleSetId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_RuleLevels_RuleSets");
	}
}
