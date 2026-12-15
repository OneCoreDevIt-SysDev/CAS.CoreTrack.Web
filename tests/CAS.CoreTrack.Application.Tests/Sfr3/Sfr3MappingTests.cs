using CAS.CoreTrack.Domain.Common;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Sfr3;
using CAS.CoreTrack.Infrastructure.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace CAS.CoreTrack.Application.Tests.Sfr3;

/// <summary>
/// The sfr3 mapping as the model sees it (no database), against references/database/Current/sfr3_tables.sql
/// (ADR 0008): tables, schema, explicit column names, types, lengths, the two filtered unique indexes, the
/// CHECKs, the foreign keys and the defaulted columns.
/// </summary>
public class Sfr3MappingTests
{
	private static IModel Model()
	{
		var options = new DbContextOptionsBuilder<CurrentApplicationDbContext>()
			.UseSqlite("DataSource=:memory:").Options;
		using var context = new CurrentApplicationDbContext(options);
		return context.GetService<IDesignTimeModel>().Model;
	}

	private static IEntityType Type<T>() => Model().FindEntityType(typeof(T))!;

	[Theory]
	[InlineData(typeof(Sfr3ImportBatch), "ImportBatches", "ImportBatchId", "PK_ImportBatches")]
	[InlineData(typeof(PerformanceMetric), "PerformanceMetrics", "MetricId", "PK_PerformanceMetrics")]
	[InlineData(typeof(ScorecardAggregate), "ScorecardAggregates", "AggregateId", "PK_ScorecardAggregates")]
	public void Tables_are_in_the_sfr3_schema_with_an_identity_key(Type entity, string table, string key, string pkName)
	{
		var type = Model().FindEntityType(entity)!;
		Assert.Equal(table, type.GetTableName());
		Assert.Equal("sfr3", type.GetSchema());
		var pk = type.FindPrimaryKey()!;
		Assert.Equal([key], pk.Properties.Select(p => p.GetColumnName()));
		Assert.Equal(pkName, pk.GetName());
		Assert.Equal(ValueGenerated.OnAdd, pk.Properties.Single().ValueGenerated);
	}

	[Fact]
	public void Every_property_column_name_equals_the_property_name()
	{
		var types = Model().GetEntityTypes().Where(t => t.GetSchema() == "sfr3").ToList();
		Assert.Equal(3, types.Count);
		foreach (var type in types)
			foreach (var property in type.GetProperties())
				Assert.Equal(property.Name, property.GetColumnName());
	}

	[Fact]
	public void Every_sfr3_table_has_exactly_the_deployed_columns()
	{
		AssertColumns<Sfr3ImportBatch>("ImportBatchId", "ImportType", "FileName", "RowsRead", "RowsImported",
			"RowsUpdated", "RowsUnmatched", "RowsRejected", "ErrorsJson", "ImportedBy", "ImportedAt");
		AssertColumns<PerformanceMetric>("MetricId", "EmployeeId", "SystemName", "Team", "SubTeam", "StartOfPeriod",
			"Cadence", "PerformanceScore", "Notes", "CreatedBy", "CreatedAt", "ImportBatchId", "UpdatedBy", "UpdatedAt",
			"IsCurrent");
		AssertColumns<ScorecardAggregate>("AggregateId", "EmployeeId", "SystemName", "Team", "SubTeam", "Month",
			"ScorecardCadence", "PerformanceScore", "Color", "CreatedBy", "CreatedAt", "ImportBatchId", "UpdatedBy",
			"UpdatedAt", "IsCurrent");
	}

	private static void AssertColumns<T>(params string[] columns) =>
		Assert.Equal(columns.OrderBy(c => c), Type<T>().GetProperties().Select(p => p.GetColumnName()).OrderBy(c => c));

	// property, nullable, max length, column type (null = provider default)
	[Theory]
	[InlineData(typeof(Sfr3ImportBatch), "ImportType", false, 50, null)]
	[InlineData(typeof(Sfr3ImportBatch), "FileName", false, 500, null)]
	[InlineData(typeof(Sfr3ImportBatch), "ErrorsJson", true, null, "nvarchar(max)")]
	[InlineData(typeof(Sfr3ImportBatch), "ImportedBy", false, null, null)]
	[InlineData(typeof(Sfr3ImportBatch), "ImportedAt", false, null, "datetime")]
	[InlineData(typeof(PerformanceMetric), "EmployeeId", true, null, null)]
	[InlineData(typeof(PerformanceMetric), "ImportBatchId", true, null, null)]
	[InlineData(typeof(PerformanceMetric), "SystemName", false, 300, null)]
	[InlineData(typeof(PerformanceMetric), "Team", false, 500, null)]
	[InlineData(typeof(PerformanceMetric), "SubTeam", true, 500, null)]
	[InlineData(typeof(PerformanceMetric), "StartOfPeriod", false, null, "date")]
	[InlineData(typeof(PerformanceMetric), "Cadence", false, 100, null)]
	[InlineData(typeof(PerformanceMetric), "PerformanceScore", true, null, "decimal(6,3)")]
	[InlineData(typeof(PerformanceMetric), "Notes", true, null, "nvarchar(max)")]
	[InlineData(typeof(PerformanceMetric), "CreatedBy", true, null, null)]
	[InlineData(typeof(PerformanceMetric), "CreatedAt", false, null, "datetime")]
	[InlineData(typeof(PerformanceMetric), "UpdatedBy", true, null, null)]
	[InlineData(typeof(PerformanceMetric), "UpdatedAt", true, null, "datetime")]
	[InlineData(typeof(PerformanceMetric), "IsCurrent", false, null, null)]
	[InlineData(typeof(ScorecardAggregate), "EmployeeId", true, null, null)]
	[InlineData(typeof(ScorecardAggregate), "ImportBatchId", true, null, null)]
	[InlineData(typeof(ScorecardAggregate), "SystemName", false, 300, null)]
	[InlineData(typeof(ScorecardAggregate), "Team", false, 500, null)]
	[InlineData(typeof(ScorecardAggregate), "SubTeam", true, 500, null)]
	[InlineData(typeof(ScorecardAggregate), "Month", false, null, "date")]
	[InlineData(typeof(ScorecardAggregate), "ScorecardCadence", false, 100, null)]
	[InlineData(typeof(ScorecardAggregate), "PerformanceScore", true, null, "decimal(6,3)")]
	[InlineData(typeof(ScorecardAggregate), "Color", true, 50, null)]
	[InlineData(typeof(ScorecardAggregate), "CreatedBy", true, null, null)]
	[InlineData(typeof(ScorecardAggregate), "CreatedAt", false, null, "datetime")]
	[InlineData(typeof(ScorecardAggregate), "UpdatedBy", true, null, null)]
	[InlineData(typeof(ScorecardAggregate), "UpdatedAt", true, null, "datetime")]
	[InlineData(typeof(ScorecardAggregate), "IsCurrent", false, null, null)]
	public void Column_nullability_length_and_type_match_the_deployed_table(
		Type entity, string property, bool nullable, int? maxLength, string? columnType)
	{
		var p = Model().FindEntityType(entity)!.FindProperty(property)!;
		Assert.Equal(nullable, p.IsNullable);
		Assert.Equal(maxLength, p.GetMaxLength());
		Assert.Equal(columnType, p.FindAnnotation("Relational:ColumnType")?.Value as string);
	}

	[Fact]
	public void Defaulted_columns_are_never_database_filled_on_insert()
	{
		foreach (var column in new[] { "RowsRead", "RowsImported", "RowsUpdated", "RowsUnmatched", "RowsRejected" })
		{
			var p = Type<Sfr3ImportBatch>().FindProperty(column)!;
			Assert.Equal(ValueGenerated.Never, p.ValueGenerated);
			Assert.Equal(0, p.GetDefaultValue());
		}
		var importedAt = Type<Sfr3ImportBatch>().FindProperty(nameof(Sfr3ImportBatch.ImportedAt))!;
		Assert.Equal(ValueGenerated.Never, importedAt.ValueGenerated);
		Assert.Equal("(GETDATE())", importedAt.GetDefaultValueSql());

		foreach (var entity in new[] { typeof(PerformanceMetric), typeof(ScorecardAggregate) })
		{
			var type = Model().FindEntityType(entity)!;
			var current = type.FindProperty("IsCurrent")!;
			Assert.Equal(ValueGenerated.Never, current.ValueGenerated);
			Assert.Equal(true, current.GetDefaultValue());
			var createdAt = type.FindProperty("CreatedAt")!;
			Assert.Equal(ValueGenerated.Never, createdAt.ValueGenerated);
			Assert.Equal("(GETDATE())", createdAt.GetDefaultValueSql());
		}
	}

	[Fact]
	public void Import_type_and_counts_checks_match_the_deployed_text_and_the_code_constants()
	{
		var type = Type<Sfr3ImportBatch>();
		var checks = type.GetCheckConstraints().ToDictionary(c => c.Name!, c => c.Sql ?? "");
		Assert.Equal(2, checks.Count);
		Assert.Equal("[ImportType] = N'SCORECARD_AGGREGATES' OR [ImportType] = N'PERFORMANCE_METRICS'",
			checks["CK_ImportBatches_ImportType"]);
		Assert.Contains($"N'{Sfr3ImportTypes.PerformanceMetrics}'", checks["CK_ImportBatches_ImportType"]);
		Assert.Contains($"N'{Sfr3ImportTypes.ScorecardAggregates}'", checks["CK_ImportBatches_ImportType"]);
		Assert.Equal("[RowsRead] >= (0) AND [RowsImported] >= (0) AND [RowsUpdated] >= (0) AND [RowsUnmatched] >= (0) AND [RowsRejected] >= (0)",
			checks["CK_ImportBatches_Counts"]);
	}

	[Theory]
	[InlineData(typeof(PerformanceMetric), "UX_PerformanceMetrics_Current_SystemName_Period_Cadence", new[] { "SystemName", "StartOfPeriod", "Cadence" })]
	[InlineData(typeof(ScorecardAggregate), "UX_ScorecardAggregates_Current_SystemName_Month_Cadence", new[] { "SystemName", "Month", "ScorecardCadence" })]
	public void Current_copy_unique_indexes_are_filtered_to_IsCurrent(Type entity, string name, string[] columns)
	{
		var index = Model().FindEntityType(entity)!.GetIndexes().Single(i => i.GetDatabaseName() == name);
		Assert.True(index.IsUnique);
		Assert.Equal("[IsCurrent] = 1", index.GetFilter());
		Assert.Equal(columns, index.Properties.Select(p => p.Name));
	}

	[Theory]
	[InlineData(typeof(PerformanceMetric), "IX_PerformanceMetrics_EmployeeId_Period", new[] { "EmployeeId", "StartOfPeriod" })]
	[InlineData(typeof(PerformanceMetric), "IX_PerformanceMetrics_Period_Cadence", new[] { "StartOfPeriod", "Cadence" })]
	[InlineData(typeof(PerformanceMetric), "IX_PerformanceMetrics_ImportBatchId", new[] { "ImportBatchId" })]
	[InlineData(typeof(ScorecardAggregate), "IX_ScorecardAggregates_EmployeeId_Month", new[] { "EmployeeId", "Month" })]
	[InlineData(typeof(ScorecardAggregate), "IX_ScorecardAggregates_Month_Cadence", new[] { "Month", "ScorecardCadence" })]
	[InlineData(typeof(ScorecardAggregate), "IX_ScorecardAggregates_ImportBatchId", new[] { "ImportBatchId" })]
	public void Plain_indexes_are_not_unique_and_not_filtered(Type entity, string name, string[] columns)
	{
		var type = Model().FindEntityType(entity)!;
		var index = type.GetIndexes().Single(i => i.GetDatabaseName() == name);
		Assert.False(index.IsUnique);
		Assert.Null(index.GetFilter());
		Assert.Equal(columns, index.Properties.Select(p => p.Name));
		// only the five declared indexes besides the unique one - no stray index the SQL does not have
		Assert.Equal(4, type.GetIndexes().Count());
	}

	[Fact]
	public void Import_history_index_sorts_ImportedAt_descending()
	{
		var index = Type<Sfr3ImportBatch>().GetIndexes().Single();
		Assert.Equal("IX_ImportBatches_Type_ImportedAt", index.GetDatabaseName());
		Assert.False(index.IsUnique);
		Assert.Equal(["ImportType", "ImportedAt"], index.Properties.Select(p => p.Name));
		Assert.Equal([false, true], index.IsDescending!);
	}

	[Theory]
	[InlineData(typeof(PerformanceMetric), "FK_PerformanceMetrics_ImportBatches")]
	[InlineData(typeof(ScorecardAggregate), "FK_ScorecardAggregates_ImportBatches")]
	public void Score_tables_reference_import_batches_optionally_with_no_cascade(Type entity, string fkName)
	{
		var fk = Model().FindEntityType(entity)!.GetForeignKeys().Single();
		Assert.Equal(fkName, fk.GetConstraintName());
		Assert.Equal(typeof(Sfr3ImportBatch), fk.PrincipalEntityType.ClrType);
		Assert.Equal(["ImportBatchId"], fk.Properties.Select(p => p.GetColumnName()));
		Assert.False(fk.IsRequired);
		Assert.NotEqual(DeleteBehavior.Cascade, fk.DeleteBehavior);
		Assert.Empty(Type<Sfr3ImportBatch>().GetForeignKeys());
	}

	[Fact]
	public void No_foreign_keys_to_employee_data_until_the_cross_schema_pass()
	{
		foreach (var type in Model().GetEntityTypes().Where(t => t.GetSchema() == "sfr3"))
			foreach (var fk in type.GetForeignKeys())
				Assert.Equal("sfr3", fk.PrincipalEntityType.GetSchema());
	}

	[Fact]
	public void Score_rows_are_audited_records_and_import_batches_carry_their_own_columns()
	{
		Assert.True(typeof(IAuditableRecord).IsAssignableFrom(typeof(PerformanceMetric)));
		Assert.True(typeof(IAuditableRecord).IsAssignableFrom(typeof(ScorecardAggregate)));
		Assert.False(typeof(IAuditableRecord).IsAssignableFrom(typeof(Sfr3ImportBatch)));
	}

	/// <summary>
	/// The filtered unique indexes need QUOTED_IDENTIFIER and ANSI_NULLS ON on every writing session. Sqlite cannot
	/// observe SQL Server SET options (R4), so this asserts what can be asserted offline: nothing under src/ turns
	/// either option off. The live proof is a manual step against the dev server.
	/// </summary>
	[Fact]
	public void Sfr3_writes_keep_filtered_index_session_options()
	{
		var root = new DirectoryInfo(AppContext.BaseDirectory);
		while (root is not null && !Directory.Exists(Path.Combine(root.FullName, "src"))) root = root.Parent;
		Assert.NotNull(root);
		var files = Directory.EnumerateFiles(Path.Combine(root!.FullName, "src"), "*.cs", SearchOption.AllDirectories)
			.Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
				&& !f.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
			.ToList();
		Assert.Contains(files, f => f.EndsWith("DependencyInjection.cs")); // the scan really reaches the SQL Server setup

		var off = new System.Text.RegularExpressions.Regex(@"SET\s+(QUOTED_IDENTIFIER|ANSI_NULLS)\s+OFF",
			System.Text.RegularExpressions.RegexOptions.IgnoreCase);
		var offenders = files.Where(f => off.IsMatch(File.ReadAllText(f))).ToList();
		Assert.Empty(offenders);

		var setup = File.ReadAllText(files.Single(f => f.EndsWith("Infrastructure" + Path.DirectorySeparatorChar + "DependencyInjection.cs")));
		Assert.Contains("UseSqlServer", setup);
	}
}
