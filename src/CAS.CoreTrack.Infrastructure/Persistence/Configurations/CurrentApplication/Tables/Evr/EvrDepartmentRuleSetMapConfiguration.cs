using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;

namespace CAS.CoreTrack.Infrastructure.Persistence.Configurations.CurrentApplication.Tables.Evr;

public class EvrDepartmentRuleSetMapConfiguration : IEntityTypeConfiguration<EvrDepartmentRuleSetMap>
{
	public void Configure(EntityTypeBuilder<EvrDepartmentRuleSetMap> builder)
	{
		builder.ToTable("DepartmentRuleSetMap", "evr");
		builder.HasKey(e => e.MapId).HasName("PK_DepartmentRuleSetMap");
		builder.Property(e => e.MapId).HasColumnName("MapId").ValueGeneratedOnAdd();
		builder.Property(e => e.DepartmentId).HasColumnName("DepartmentId");
		builder.Property(e => e.RuleSetId).HasColumnName("RuleSetId");

		// A department maps to a rule set once; serves "rule sets of a department" (R12).
		builder.HasIndex(e => new { e.DepartmentId, e.RuleSetId }).IsUnique()
			.HasDatabaseName("UQ_DepartmentRuleSetMap_Department_RuleSet");
		// Serves the FK to RuleSets ("departments using a rule set").
		builder.HasIndex(e => e.RuleSetId).HasDatabaseName("IX_DepartmentRuleSetMap_RuleSetId");

		builder.HasOne(d => d.RuleSet).WithMany(p => p.DepartmentMaps)
			.HasForeignKey(d => d.RuleSetId)
			.OnDelete(DeleteBehavior.ClientSetNull)
			.HasConstraintName("FK_DepartmentRuleSetMap_RuleSets");
	}
}
