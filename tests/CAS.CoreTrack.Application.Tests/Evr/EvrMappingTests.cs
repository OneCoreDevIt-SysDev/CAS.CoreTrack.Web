using System.Reflection;
using System.Text.RegularExpressions;
using CAS.CoreTrack.Domain.Common;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using CAS.CoreTrack.Infrastructure.Persistence.DbContexts;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// The evr mapping as the model sees it (no database), against references/database/Current/evr_tables.sql (ADR 0008):
/// tables, schema, explicit column names, the unique and filtered indexes, the CHECKs (and that each constants class
/// equals its CHECK's value set), the foreign keys, the concurrency tokens and the defaulted columns. Several tests
/// also read the deployed script itself, so a column, index, CHECK or FK added to one side only fails here.
/// </summary>
public class EvrMappingTests
{
	private static IModel Model()
	{
		var options = new DbContextOptionsBuilder<CurrentApplicationDbContext>()
			.UseSqlite("DataSource=:memory:").Options;
		using var context = new CurrentApplicationDbContext(options);
		return context.GetService<IDesignTimeModel>().Model;
	}

	private static IEntityType Type<T>() => Model().FindEntityType(typeof(T))!;
	private static IEntityType Type(Type t) => Model().FindEntityType(t)!;

	private static List<IEntityType> EvrTypes() => Model().GetEntityTypes().Where(t => t.GetSchema() == "evr").ToList();

	private static string SchemaFile()
	{
		var dir = new DirectoryInfo(AppContext.BaseDirectory);
		while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "references", "database", "Current", "evr_tables.sql")))
			dir = dir.Parent;
		Assert.NotNull(dir);
		return File.ReadAllText(Path.Combine(dir!.FullName, "references", "database", "Current", "evr_tables.sql"));
	}

	[Theory]
	[InlineData(typeof(EvrRuleSet), "RuleSets", "RuleSetId", "PK_RuleSets")]
	[InlineData(typeof(EvrRuleLevel), "RuleLevels", "RuleLevelId", "PK_RuleLevels")]
	[InlineData(typeof(EvrDepartmentRuleSetMap), "DepartmentRuleSetMap", "MapId", "PK_DepartmentRuleSetMap")]
	[InlineData(typeof(EvrDetectionRun), "DetectionRuns", "DetectionRunId", "PK_DetectionRuns")]
	[InlineData(typeof(EvrEnrolment), "Enrolments", "EnrolmentId", "PK_Enrolments")]
	[InlineData(typeof(EvrTraineeRemark), "TraineeRemarks", "TraineeRemarkId", "PK_TraineeRemarks")]
	[InlineData(typeof(EvrOccurrence), "Occurrences", "OccurrenceId", "PK_Occurrences")]
	[InlineData(typeof(EvrLevelEvent), "LevelEvents", "LevelEventId", "PK_LevelEvents")]
	[InlineData(typeof(EvrReport), "Reports", "ReportId", "PK_Reports")]
	[InlineData(typeof(EvrSigningRequest), "SigningRequests", "SigningRequestId", "PK_SigningRequests")]
	[InlineData(typeof(EvrReportSignature), "ReportSignatures", "ReportSignatureId", "PK_ReportSignatures")]
	[InlineData(typeof(EvrReportNote), "ReportNotes", "ReportNoteId", "PK_ReportNotes")]
	[InlineData(typeof(EvrCertificationSummary), "CertificationSummaries", "CertificationSummaryId", "PK_CertificationSummaries")]
	[InlineData(typeof(EvrHistory), "Histories", "HistoryId", "PK_Histories")]
	public void Tables_are_in_the_evr_schema_with_an_identity_key(Type entity, string table, string key, string pkName)
	{
		var type = Type(entity);
		Assert.Equal(table, type.GetTableName());
		Assert.Equal("evr", type.GetSchema());
		var pk = type.FindPrimaryKey()!;
		Assert.Equal([key], pk.Properties.Select(p => p.GetColumnName()));
		Assert.Equal(pkName, pk.GetName());
		Assert.Equal(ValueGenerated.OnAdd, pk.Properties.Single().ValueGenerated);
	}

	[Fact]
	public void Trainee_statuses_key_is_the_enrolment_id_and_not_generated()
	{
		var type = Type<EvrTraineeStatus>();
		Assert.Equal("TraineeStatuses", type.GetTableName());
		Assert.Equal("evr", type.GetSchema());
		var pk = type.FindPrimaryKey()!;
		Assert.Equal("PK_TraineeStatuses", pk.GetName());
		Assert.Equal(["EnrolmentId"], pk.Properties.Select(p => p.GetColumnName()));
		Assert.Equal(ValueGenerated.Never, pk.Properties.Single().ValueGenerated);
	}

	[Fact]
	public void All_fifteen_evr_tables_are_mapped_and_no_other_type_is_in_the_schema()
	{
		var tables = EvrTypes().Select(t => t.GetTableName()!).OrderBy(n => n).ToList();
		Assert.Equal(
			new[] { "CertificationSummaries", "DepartmentRuleSetMap", "DetectionRuns", "Enrolments", "Histories", "LevelEvents",
				"Occurrences", "ReportNotes", "ReportSignatures", "Reports", "RuleLevels", "RuleSets", "SigningRequests",
				"TraineeRemarks", "TraineeStatuses" }.OrderBy(n => n), tables);
	}

	[Fact]
	public void Every_property_column_name_equals_the_property_name()
	{
		foreach (var type in EvrTypes())
			foreach (var property in type.GetProperties())
				Assert.Equal(property.Name, property.GetColumnName());
	}

	[Fact]
	public void Every_table_has_exactly_the_columns_the_deployed_script_creates()
	{
		var sql = SchemaFile();
		var tables = Regex.Matches(sql, @"CREATE TABLE \[cas\.coretrack\]\.evr\.(\w+) \((.*?)\n\) ON", RegexOptions.Singleline);
		Assert.Equal(15, tables.Count);
		foreach (Match table in tables)
		{
			var expected = table.Groups[2].Value.Split('\n')
				.Select(l => l.Trim().TrimStart(',').Trim())
				.Where(l => !l.StartsWith("CONSTRAINT") && l.Length > 0)
				.Select(l => l.Split(' ')[0])
				.OrderBy(c => c, StringComparer.Ordinal).ToList();
			var mapped = EvrTypes().Single(t => t.GetTableName() == table.Groups[1].Value)
				.GetProperties().Select(p => p.GetColumnName()).OrderBy(c => c, StringComparer.Ordinal).ToList();
			Assert.Equal(expected, mapped);
		}
	}

	// entity, property, nullable, max length, column type (null = provider default)
	[Theory]
	[InlineData(typeof(EvrRuleSet), "Version", false, null, null)]
	[InlineData(typeof(EvrRuleSet), "EffectiveDate", false, null, "date")]
	[InlineData(typeof(EvrRuleSet), "ScoreWeightPercent", false, null, "decimal(5,2)")]
	[InlineData(typeof(EvrRuleSet), "CreatedBy", false, null, null)]
	[InlineData(typeof(EvrRuleSet), "CreatedAt", false, null, "datetime")]
	[InlineData(typeof(EvrRuleLevel), "MinAbsences", true, null, null)]
	[InlineData(typeof(EvrRuleLevel), "MinLateCount", true, null, null)]
	[InlineData(typeof(EvrRuleLevel), "MinLateMinutesExclusive", true, null, null)]
	[InlineData(typeof(EvrRuleLevel), "ScorePercent", true, null, "decimal(5,2)")]
	[InlineData(typeof(EvrRuleLevel), "SanctionName", false, 200, null)]
	[InlineData(typeof(EvrRuleLevel), "CertificationEffectText", true, 1000, null)]
	[InlineData(typeof(EvrDetectionRun), "TriggerType", false, 20, null)]
	[InlineData(typeof(EvrDetectionRun), "RangeStart", false, null, "date")]
	[InlineData(typeof(EvrDetectionRun), "DepartmentId", true, null, null)]
	[InlineData(typeof(EvrDetectionRun), "TeamId", true, null, null)]
	[InlineData(typeof(EvrDetectionRun), "Status", false, 30, null)]
	[InlineData(typeof(EvrDetectionRun), "StartedBy", true, null, null)]
	[InlineData(typeof(EvrDetectionRun), "StartedAt", false, null, "datetime")]
	[InlineData(typeof(EvrDetectionRun), "FinishedAt", true, null, "datetime")]
	[InlineData(typeof(EvrDetectionRun), "ErrorsJson", true, null, "nvarchar(max)")]
	[InlineData(typeof(EvrEnrolment), "WindowStart", false, null, "date")]
	[InlineData(typeof(EvrEnrolment), "PeriodEndDate", true, null, "date")]
	[InlineData(typeof(EvrEnrolment), "EndReason", true, 200, null)]
	[InlineData(typeof(EvrEnrolment), "Source", false, 20, null)]
	[InlineData(typeof(EvrEnrolment), "Status", false, 20, null)]
	[InlineData(typeof(EvrEnrolment), "Reason", true, 1000, null)]
	[InlineData(typeof(EvrEnrolment), "CreatedBy", false, null, null)]
	[InlineData(typeof(EvrEnrolment), "CreatedAt", false, null, "datetime")]
	[InlineData(typeof(EvrEnrolment), "UpdatedBy", true, null, null)]
	[InlineData(typeof(EvrEnrolment), "UpdatedAt", true, null, "datetime")]
	[InlineData(typeof(EvrTraineeStatus), "ScorePercent", true, null, "decimal(5,2)")]
	[InlineData(typeof(EvrTraineeStatus), "ScorePoints", true, null, "decimal(5,2)")]
	[InlineData(typeof(EvrTraineeStatus), "EvaluatedThroughDate", true, null, "date")]
	[InlineData(typeof(EvrTraineeStatus), "LastRunId", true, null, null)]
	[InlineData(typeof(EvrTraineeStatus), "LastEvaluatedAt", true, null, "datetime")]
	[InlineData(typeof(EvrTraineeRemark), "Remark", false, 2000, null)]
	[InlineData(typeof(EvrTraineeRemark), "CreatedBy", false, null, null)]
	[InlineData(typeof(EvrTraineeRemark), "CreatedByName", true, 200, null)]
	[InlineData(typeof(EvrOccurrence), "MnlShiftDate", true, null, "date")]
	[InlineData(typeof(EvrOccurrence), "ScheduleTagId", true, null, null)]
	[InlineData(typeof(EvrOccurrence), "OccurrenceType", false, 20, null)]
	[InlineData(typeof(EvrOccurrence), "EffectiveStart", true, null, "datetime")]
	[InlineData(typeof(EvrOccurrence), "ActualClockIn", true, null, "datetime")]
	[InlineData(typeof(EvrOccurrence), "MinutesLate", true, null, null)]
	[InlineData(typeof(EvrLevelEvent), "SkippedLevels", true, 20, null)]
	[InlineData(typeof(EvrLevelEvent), "TriggerCounters", false, 100, null)]
	[InlineData(typeof(EvrLevelEvent), "OccurrenceDatesJson", false, null, "nvarchar(max)")]
	[InlineData(typeof(EvrLevelEvent), "Status", false, 20, null)]
	[InlineData(typeof(EvrLevelEvent), "ConsumedByReportId", true, null, null)]
	[InlineData(typeof(EvrLevelEvent), "AlertSentAt", true, null, "datetime")]
	[InlineData(typeof(EvrLevelEvent), "CreatedAt", false, null, "datetime")]
	[InlineData(typeof(EvrLevelEvent), "UpdatedAt", true, null, "datetime")]
	[InlineData(typeof(EvrReport), "LevelEventId", true, null, null)]
	[InlineData(typeof(EvrReport), "ReferenceCode", false, 20, null)]
	[InlineData(typeof(EvrReport), "EmployeePosition", true, 200, null)]
	[InlineData(typeof(EvrReport), "DepartmentName", true, 200, null)]
	[InlineData(typeof(EvrReport), "TeamName", true, 200, null)]
	[InlineData(typeof(EvrReport), "SkippedLevels", true, 20, null)]
	[InlineData(typeof(EvrReport), "SupersededLevels", true, 20, null)]
	[InlineData(typeof(EvrReport), "TriggerCounters", false, 100, null)]
	[InlineData(typeof(EvrReport), "ScorePercent", true, null, "decimal(5,2)")]
	[InlineData(typeof(EvrReport), "ScorePoints", true, null, "decimal(5,2)")]
	[InlineData(typeof(EvrReport), "OccurrenceDatesJson", false, null, "nvarchar(max)")]
	[InlineData(typeof(EvrReport), "SanctionName", false, 200, null)]
	[InlineData(typeof(EvrReport), "PolicyBasis", false, 1000, null)]
	[InlineData(typeof(EvrReport), "SanctionOverride", true, 200, null)]
	[InlineData(typeof(EvrReport), "PolicyBasisOverride", true, 1000, null)]
	[InlineData(typeof(EvrReport), "OverrideReason", true, 1000, null)]
	[InlineData(typeof(EvrReport), "ManualJustification", true, 1000, null)]
	[InlineData(typeof(EvrReport), "Status", false, 20, null)]
	[InlineData(typeof(EvrReport), "ReviewedAt", true, null, "datetime")]
	[InlineData(typeof(EvrReport), "IssuedDate", true, null, "date")]
	[InlineData(typeof(EvrReport), "ApprovedBy", true, null, null)]
	[InlineData(typeof(EvrReport), "ApprovedAt", true, null, "datetime")]
	[InlineData(typeof(EvrReport), "CancelledBy", true, null, null)]
	[InlineData(typeof(EvrReport), "CancelledAt", true, null, "datetime")]
	[InlineData(typeof(EvrReport), "CancelReason", true, 1000, null)]
	[InlineData(typeof(EvrReport), "MemoStatus", false, 20, null)]
	[InlineData(typeof(EvrReport), "MemoPdfPath", true, 500, null)]
	[InlineData(typeof(EvrReport), "MemoDocxPath", true, 500, null)]
	[InlineData(typeof(EvrReport), "MemoError", true, 1000, null)]
	[InlineData(typeof(EvrReport), "CreatedBy", false, null, null)]
	[InlineData(typeof(EvrReport), "CreatedAt", false, null, "datetime")]
	[InlineData(typeof(EvrReport), "UpdatedBy", true, null, null)]
	[InlineData(typeof(EvrReport), "UpdatedAt", true, null, "datetime")]
	[InlineData(typeof(EvrSigningRequest), "HeadName", false, 200, null)]
	[InlineData(typeof(EvrSigningRequest), "HeadEmail", false, 200, null)]
	[InlineData(typeof(EvrSigningRequest), "CcEmails", true, 1000, null)]
	[InlineData(typeof(EvrSigningRequest), "Status", false, 20, null)]
	[InlineData(typeof(EvrSigningRequest), "SentBy", false, null, null)]
	[InlineData(typeof(EvrSigningRequest), "SentAt", false, null, "datetime")]
	[InlineData(typeof(EvrSigningRequest), "LastSentAt", false, null, "datetime")]
	[InlineData(typeof(EvrSigningRequest), "CompletedAt", true, null, "datetime")]
	[InlineData(typeof(EvrSigningRequest), "VoidedBy", true, null, null)]
	[InlineData(typeof(EvrSigningRequest), "VoidedAt", true, null, "datetime")]
	[InlineData(typeof(EvrSigningRequest), "VoidReason", true, 500, null)]
	[InlineData(typeof(EvrReportSignature), "SigningRequestId", true, null, null)]
	[InlineData(typeof(EvrReportSignature), "Role", false, 20, null)]
	[InlineData(typeof(EvrReportSignature), "SignedBy", true, null, null)]
	[InlineData(typeof(EvrReportSignature), "SignerName", false, 200, null)]
	[InlineData(typeof(EvrReportSignature), "Signature", false, null, "nvarchar(max)")]
	[InlineData(typeof(EvrReportSignature), "SignedAt", false, null, "datetime")]
	[InlineData(typeof(EvrReportSignature), "Comment", true, 2000, null)]
	[InlineData(typeof(EvrReportNote), "Note", false, 2000, null)]
	[InlineData(typeof(EvrReportNote), "CreatedBy", false, null, null)]
	[InlineData(typeof(EvrReportNote), "CreatedAt", false, null, "datetime")]
	[InlineData(typeof(EvrCertificationSummary), "Eid", true, 20, null)]
	[InlineData(typeof(EvrCertificationSummary), "TraineeName", false, 200, null)]
	[InlineData(typeof(EvrCertificationSummary), "Position", true, 200, null)]
	[InlineData(typeof(EvrCertificationSummary), "DepartmentName", true, 200, null)]
	[InlineData(typeof(EvrCertificationSummary), "TeamId", true, null, null)]
	[InlineData(typeof(EvrCertificationSummary), "TeamName", true, 200, null)]
	[InlineData(typeof(EvrCertificationSummary), "WindowStart", false, null, "date")]
	[InlineData(typeof(EvrCertificationSummary), "WindowEnd", false, null, "date")]
	[InlineData(typeof(EvrCertificationSummary), "PeriodEnd", false, null, "date")]
	[InlineData(typeof(EvrCertificationSummary), "EndType", false, 20, null)]
	[InlineData(typeof(EvrCertificationSummary), "EndReason", true, 200, null)]
	[InlineData(typeof(EvrCertificationSummary), "SanctionName", true, 200, null)]
	[InlineData(typeof(EvrCertificationSummary), "ScorePercent", true, null, "decimal(5,2)")]
	[InlineData(typeof(EvrCertificationSummary), "ScorePoints", true, null, "decimal(5,2)")]
	[InlineData(typeof(EvrCertificationSummary), "TriggerCounters", true, 100, null)]
	[InlineData(typeof(EvrCertificationSummary), "EvaluatedThrough", false, null, "date")]
	[InlineData(typeof(EvrCertificationSummary), "FinalisedAt", false, null, "datetime")]
	[InlineData(typeof(EvrCertificationSummary), "FinalisedRunId", true, null, null)]
	[InlineData(typeof(EvrCertificationSummary), "LastRecomputedBy", true, null, null)]
	[InlineData(typeof(EvrCertificationSummary), "LastRecomputedAt", true, null, "datetime")]
	[InlineData(typeof(EvrCertificationSummary), "LastRecomputeReason", true, 500, null)]
	[InlineData(typeof(EvrHistory), "EntityType", false, 50, null)]
	[InlineData(typeof(EvrHistory), "Action", false, 50, null)]
	[InlineData(typeof(EvrHistory), "Detail", true, null, "nvarchar(max)")]
	[InlineData(typeof(EvrHistory), "PerformedBy", true, null, null)]
	[InlineData(typeof(EvrHistory), "PerformedAt", false, null, "datetime")]
	public void Column_nullability_length_and_type_match_the_deployed_table(
		Type entity, string property, bool nullable, int? maxLength, string? columnType)
	{
		var p = Type(entity).FindProperty(property)!;
		Assert.Equal(nullable, p.IsNullable);
		Assert.Equal(maxLength, p.GetMaxLength());
		Assert.Equal(columnType, p.FindAnnotation("Relational:ColumnType")?.Value as string);
	}

	[Fact]
	public void Reference_code_is_a_non_unicode_varchar()
	{
		var p = Type<EvrReport>().FindProperty("ReferenceCode")!;
		Assert.False(p.IsUnicode());
		Assert.Equal(20, p.GetMaxLength());
	}

	[Fact]
	public void Defaulted_columns_are_never_database_filled_on_insert()
	{
		(Type Entity, string Column, object Default)[] defaults =
		[
			(typeof(EvrDetectionRun), "TraineesProcessed", 0), (typeof(EvrDetectionRun), "TraineesFinalised", 0),
			(typeof(EvrDetectionRun), "EventsCreated", 0), (typeof(EvrDetectionRun), "EventsFlagged", 0),
			(typeof(EvrDetectionRun), "EventsWithdrawn", 0), (typeof(EvrDetectionRun), "DraftsCreated", 0),
			(typeof(EvrDetectionRun), "DraftsUpdated", 0), (typeof(EvrDetectionRun), "DraftsRemoved", 0),
			(typeof(EvrDetectionRun), "DraftsSuperseded", 0), (typeof(EvrCertificationSummary), "RecomputeCount", 0),
			(typeof(EvrRuleSet), "DraftOnSameLevelOccurrence", false), (typeof(EvrRuleSet), "IsActive", true),
			(typeof(EvrReport), "IsManual", false), (typeof(EvrReport), "NeedsReview", false),
			(typeof(EvrReport), "MemoStatus", "None"),
		];
		foreach (var (entity, column, expected) in defaults)
		{
			var p = Type(entity).FindProperty(column)!;
			Assert.Equal(ValueGenerated.Never, p.ValueGenerated);
			Assert.Equal(expected, p.GetDefaultValue());
		}

		(Type Entity, string Column)[] now =
		[
			(typeof(EvrRuleSet), "CreatedAt"), (typeof(EvrDetectionRun), "StartedAt"), (typeof(EvrEnrolment), "CreatedAt"),
			(typeof(EvrHistory), "PerformedAt"), (typeof(EvrLevelEvent), "CreatedAt"), (typeof(EvrReportNote), "CreatedAt"),
			(typeof(EvrReport), "CreatedAt"), (typeof(EvrReportSignature), "SignedAt"), (typeof(EvrSigningRequest), "SentAt"),
			(typeof(EvrSigningRequest), "LastSentAt"), (typeof(EvrTraineeRemark), "CreatedAt"),
			(typeof(EvrCertificationSummary), "FinalisedAt"),
		];
		foreach (var (entity, column) in now)
		{
			var p = Type(entity).FindProperty(column)!;
			Assert.Equal(ValueGenerated.Never, p.ValueGenerated);
			Assert.Equal("(GETDATE())", p.GetDefaultValueSql());
		}
	}

	[Theory]
	[InlineData(typeof(EvrReport))]
	[InlineData(typeof(EvrSigningRequest))]
	[InlineData(typeof(EvrCertificationSummary))]
	public void Tables_with_a_timestamp_column_use_it_as_the_concurrency_token(Type entity)
	{
		var type = Type(entity);
		var rv = type.FindProperty("RowVersion")!;
		Assert.True(rv.IsConcurrencyToken);
		Assert.Equal(ValueGenerated.OnAddOrUpdate, rv.ValueGenerated);
		Assert.Equal(typeof(byte[]), rv.ClrType);
		Assert.Single(type.GetProperties(), p => p.IsConcurrencyToken);
	}

	[Fact]
	public void Other_tables_have_no_concurrency_token()
	{
		var withToken = new[] { typeof(EvrReport), typeof(EvrSigningRequest), typeof(EvrCertificationSummary) };
		foreach (var type in EvrTypes().Where(t => !withToken.Contains(t.ClrType)))
			Assert.DoesNotContain(type.GetProperties(), p => p.IsConcurrencyToken);
	}

	/// <summary>No evr table has IsDeleted (BR-EVR-008 / R10: records are never deleted).</summary>
	[Fact]
	public void No_evr_table_has_an_IsDeleted_column()
	{
		foreach (var type in EvrTypes())
			Assert.Null(type.FindProperty("IsDeleted"));
	}

	[Theory]
	[InlineData(typeof(EvrRuleSet), "CK_RuleSets_GraceMinutes", "[GraceMinutes] >= (0)")]
	[InlineData(typeof(EvrRuleSet), "CK_RuleSets_ScoreWeightPercent", "[ScoreWeightPercent] >= (0) AND [ScoreWeightPercent] <= (100)")]
	[InlineData(typeof(EvrRuleSet), "CK_RuleSets_SettlementDays", "[SettlementDays] >= (0)")]
	[InlineData(typeof(EvrRuleLevel), "CK_RuleLevels_Level", "[Level] >= (1)")]
	[InlineData(typeof(EvrRuleLevel), "CK_RuleLevels_ScorePercent", "[ScorePercent] IS NULL OR [ScorePercent] >= (0) AND [ScorePercent] <= (100)")]
	[InlineData(typeof(EvrDetectionRun), "CK_DetectionRuns_Range", "[RangeEnd] >= [RangeStart]")]
	[InlineData(typeof(EvrDetectionRun), "CK_DetectionRuns_Status", "[Status] = N'Failed' OR [Status] = N'CompletedWithErrors' OR [Status] = N'Completed' OR [Status] = N'Running'")]
	[InlineData(typeof(EvrDetectionRun), "CK_DetectionRuns_TriggerType", "[TriggerType] = N'Manual' OR [TriggerType] = N'Scheduled'")]
	[InlineData(typeof(EvrEnrolment), "CK_Enrolments_Source", "[Source] = N'Manual' OR [Source] = N'Auto'")]
	[InlineData(typeof(EvrEnrolment), "CK_Enrolments_Status", "[Status] = N'Completed' OR [Status] = N'Excluded' OR [Status] = N'Active'")]
	[InlineData(typeof(EvrEnrolment), "CK_Enrolments_Window", "[WindowEnd] >= [WindowStart]")]
	[InlineData(typeof(EvrTraineeStatus), "CK_TraineeStatuses_Counters", "[AbsenceCount] >= (0) AND [LateCount] >= (0) AND [LateMinutesTotal] >= (0)")]
	[InlineData(typeof(EvrOccurrence), "CK_Occurrences_MinutesLate", "[MinutesLate] IS NULL OR [MinutesLate] >= (0)")]
	[InlineData(typeof(EvrOccurrence), "CK_Occurrences_OccurrenceType", "[OccurrenceType] = N'Late' OR [OccurrenceType] = N'Absence'")]
	[InlineData(typeof(EvrLevelEvent), "CK_LevelEvents_Status", "[Status] = N'Withdrawn' OR [Status] = N'NeedsReview' OR [Status] = N'Consumed' OR [Status] = N'Pending'")]
	[InlineData(typeof(EvrReport), "CK_Reports_MemoStatus", "[MemoStatus] = N'Failed' OR [MemoStatus] = N'Generated' OR [MemoStatus] = N'None'")]
	[InlineData(typeof(EvrReport), "CK_Reports_Status", "[Status] = N'Cancelled' OR [Status] = N'Signed' OR [Status] = N'Issued' OR [Status] = N'Approved' OR [Status] = N'Draft Ready'")]
	[InlineData(typeof(EvrReportSignature), "CK_ReportSignatures_Role", "[Role] = N'Trainee' OR [Role] = N'Head' OR [Role] = N'Approver'")]
	[InlineData(typeof(EvrSigningRequest), "CK_SigningRequests_Status", "[Status] = N'Voided' OR [Status] = N'Completed' OR [Status] = N'Active'")]
	[InlineData(typeof(EvrCertificationSummary), "CK_CertificationSummaries_EndType", "[EndType] = N'Ended early' OR [EndType] = N'Completed'")]
	public void Check_constraints_have_the_deployed_text(Type entity, string name, string sql)
	{
		var checks = Type(entity).GetCheckConstraints().ToDictionary(c => c.Name!, c => c.Sql ?? "");
		Assert.Equal(sql, checks[name]);
		// the same constraint exists, with the same text, in the deployed script
		Assert.Contains($"CONSTRAINT {name} CHECK ({sql})", SchemaFile());
	}

	[Fact]
	public void Every_deployed_check_constraint_is_mapped_and_none_extra()
	{
		var deployed = Regex.Matches(SchemaFile(), @"CONSTRAINT (CK_\w+) CHECK").Select(m => m.Groups[1].Value).OrderBy(n => n).ToList();
		var mapped = EvrTypes().SelectMany(t => t.GetCheckConstraints()).Select(c => c.Name!).OrderBy(n => n).ToList();
		Assert.Equal(20, deployed.Count);
		Assert.Equal(deployed, mapped);
	}

	[Theory]
	[InlineData(typeof(EvrReportStatus), typeof(EvrReport), "CK_Reports_Status")]
	[InlineData(typeof(EvrMemoStatus), typeof(EvrReport), "CK_Reports_MemoStatus")]
	[InlineData(typeof(EvrSignatureRole), typeof(EvrReportSignature), "CK_ReportSignatures_Role")]
	[InlineData(typeof(EvrSigningRequestStatus), typeof(EvrSigningRequest), "CK_SigningRequests_Status")]
	[InlineData(typeof(EvrLevelEventStatus), typeof(EvrLevelEvent), "CK_LevelEvents_Status")]
	[InlineData(typeof(EvrOccurrenceType), typeof(EvrOccurrence), "CK_Occurrences_OccurrenceType")]
	[InlineData(typeof(EvrEnrolmentStatus), typeof(EvrEnrolment), "CK_Enrolments_Status")]
	[InlineData(typeof(EvrEnrolmentSource), typeof(EvrEnrolment), "CK_Enrolments_Source")]
	[InlineData(typeof(EvrDetectionRunStatus), typeof(EvrDetectionRun), "CK_DetectionRuns_Status")]
	[InlineData(typeof(EvrTriggerType), typeof(EvrDetectionRun), "CK_DetectionRuns_TriggerType")]
	[InlineData(typeof(EvrCertificationEndType), typeof(EvrCertificationSummary), "CK_CertificationSummaries_EndType")]
	public void Each_constants_class_equals_the_value_set_of_its_check(Type constants, Type entity, string check)
	{
		var values = constants.GetFields(BindingFlags.Public | BindingFlags.Static)
			.Where(f => f.IsLiteral).Select(f => (string)f.GetRawConstantValue()!).OrderBy(v => v).ToList();
		var sql = Type(entity).GetCheckConstraints().Single(c => c.Name == check).Sql!;
		var inCheck = Regex.Matches(sql, @"= N'([^']+)'").Select(m => m.Groups[1].Value).OrderBy(v => v).ToList();
		Assert.Equal(inCheck, values);
	}

	[Fact]
	public void Constants_use_the_schemas_spelling()
	{
		Assert.Equal("Draft Ready", EvrReportStatus.DraftReady);
		Assert.Equal("Ended early", EvrCertificationEndType.EndedEarly);
		Assert.Equal(EvrMemoStatus.None, Type<EvrReport>().FindProperty("MemoStatus")!.GetDefaultValue());
	}

	[Theory]
	[InlineData(typeof(EvrRuleSet), "UQ_RuleSets_Version", new[] { "Version" })]
	[InlineData(typeof(EvrRuleLevel), "UQ_RuleLevels_RuleSet_Level", new[] { "RuleSetId", "Level" })]
	[InlineData(typeof(EvrDepartmentRuleSetMap), "UQ_DepartmentRuleSetMap_Department_RuleSet", new[] { "DepartmentId", "RuleSetId" })]
	[InlineData(typeof(EvrEnrolment), "UQ_Enrolments_Employee_WindowStart", new[] { "EmployeeId", "WindowStart" })]
	[InlineData(typeof(EvrOccurrence), "UQ_Occurrences_Enrolment_ShiftDate", new[] { "EnrolmentId", "ShiftDate" })]
	[InlineData(typeof(EvrReport), "UQ_Reports_ReferenceCode", new[] { "ReferenceCode" })]
	[InlineData(typeof(EvrReportSignature), "UQ_ReportSignatures_Report_Role", new[] { "ReportId", "Role" })]
	[InlineData(typeof(EvrCertificationSummary), "UQ_CertificationSummaries_EnrolmentId", new[] { "EnrolmentId" })]
	public void Unique_constraints_are_unfiltered_unique_indexes(Type entity, string name, string[] columns)
	{
		var index = Type(entity).GetIndexes().Single(i => i.GetDatabaseName() == name);
		Assert.True(index.IsUnique);
		Assert.Null(index.GetFilter());
		Assert.Equal(columns, index.Properties.Select(p => p.Name));
	}

	[Theory]
	[InlineData(typeof(EvrDetectionRun), "UX_DetectionRuns_SingleRunning", "[Status] = N'Running'", new[] { "Status" })]
	[InlineData(typeof(EvrLevelEvent), "UX_LevelEvents_Enrolment_Level_Live", "[Status] <> N'Withdrawn'", new[] { "EnrolmentId", "Level" })]
	[InlineData(typeof(EvrReport), "UX_Reports_LevelEventId", "[LevelEventId] IS NOT NULL", new[] { "LevelEventId" })]
	[InlineData(typeof(EvrSigningRequest), "UX_SigningRequests_Report_Active", "[Status] = N'Active'", new[] { "ReportId" })]
	public void Filtered_unique_indexes_have_the_deployed_filter(Type entity, string name, string filter, string[] columns)
	{
		var index = Type(entity).GetIndexes().Single(i => i.GetDatabaseName() == name);
		Assert.True(index.IsUnique);
		Assert.Equal(filter, index.GetFilter());
		Assert.Equal(columns, index.Properties.Select(p => p.Name));
		// the script has the same predicate (it wraps it in parentheses)
		Assert.Contains($"WHERE ({filter})", SchemaFile());
	}

	[Theory]
	[InlineData(typeof(EvrDepartmentRuleSetMap), "IX_DepartmentRuleSetMap_RuleSetId", new[] { "RuleSetId" })]
	[InlineData(typeof(EvrEnrolment), "IX_Enrolments_RuleSetId", new[] { "RuleSetId" })]
	[InlineData(typeof(EvrEnrolment), "IX_Enrolments_Status", new[] { "Status", "WindowEnd" })]
	[InlineData(typeof(EvrHistory), "IX_Histories_Entity", new[] { "EntityType", "EntityId", "PerformedAt" })]
	[InlineData(typeof(EvrLevelEvent), "IX_LevelEvents_DetectedRunId", new[] { "DetectedRunId" })]
	[InlineData(typeof(EvrOccurrence), "IX_Occurrences_LastDetectedRunId", new[] { "LastDetectedRunId" })]
	[InlineData(typeof(EvrReportNote), "IX_ReportNotes_ReportId", new[] { "ReportId", "CreatedAt" })]
	[InlineData(typeof(EvrReport), "IX_Reports_Employee_Status", new[] { "EmployeeId", "Status" })]
	[InlineData(typeof(EvrReport), "IX_Reports_Enrolment_Status", new[] { "EnrolmentId", "Status" })]
	[InlineData(typeof(EvrReportSignature), "IX_ReportSignatures_SigningRequestId", new[] { "SigningRequestId" })]
	[InlineData(typeof(EvrSigningRequest), "IX_SigningRequests_Head_Status", new[] { "HeadEmployeeId", "Status" })]
	[InlineData(typeof(EvrCertificationSummary), "IX_CertificationSummaries_PeriodEnd_Department", new[] { "PeriodEnd", "DepartmentId" })]
	public void Plain_indexes_are_not_unique_and_not_filtered(Type entity, string name, string[] columns)
	{
		var index = Type(entity).GetIndexes().Single(i => i.GetDatabaseName() == name);
		Assert.False(index.IsUnique);
		Assert.Null(index.GetFilter());
		Assert.Equal(columns, index.Properties.Select(p => p.Name));
	}

	[Fact]
	public void Remarks_index_sorts_CreatedAt_descending()
	{
		var index = Type<EvrTraineeRemark>().GetIndexes().Single();
		Assert.Equal("IX_TraineeRemarks_EnrolmentId", index.GetDatabaseName());
		Assert.False(index.IsUnique);
		Assert.Equal(["EnrolmentId", "CreatedAt"], index.Properties.Select(p => p.Name));
		Assert.Equal([false, true], index.IsDescending!);
	}

	[Fact]
	public void Every_deployed_index_is_mapped_and_none_extra()
	{
		var sql = SchemaFile();
		var deployed = Regex.Matches(sql, @"CREATE (?:UNIQUE )?INDEX (\w+)").Select(m => m.Groups[1].Value)
			.Concat(Regex.Matches(sql, @"CONSTRAINT (UQ_\w+) UNIQUE").Select(m => m.Groups[1].Value))
			.OrderBy(n => n).ToList();
		var all = EvrTypes().SelectMany(t => t.GetIndexes()).ToList();
		var declared = all.Select(i => i.GetDatabaseName()!).Where(n => !n.StartsWith("IX_") || deployed.Contains(n))
			.OrderBy(n => n).ToList();
		Assert.Equal(deployed, declared);

		// EF adds an index for four foreign keys that have none in the deployed tables (removing it from the
		// model is undone by the FK-index convention). The database does not get them: migrations are
		// design-time only. Pinned so a new unlisted index cannot slip in.
		var conventional = all.Select(i => i.GetDatabaseName()!).Where(n => !deployed.Contains(n)).OrderBy(n => n).ToList();
		Assert.Equal(
			["IX_CertificationSummaries_FinalisedRunId", "IX_CertificationSummaries_RuleSetId",
				"IX_LevelEvents_ConsumedByReportId", "IX_TraineeStatuses_LastRunId"], conventional);
	}

	[Fact]
	public void Foreign_keys_have_the_deployed_names_targets_and_delete_behaviour()
	{
		var deployed = Regex.Matches(SchemaFile(),
				@"ADD CONSTRAINT (FK_\w+) FOREIGN KEY \((\w+)\) REFERENCES evr\.(\w+) \((\w+)\)( ON DELETE CASCADE)?")
			.Select(m => (Name: m.Groups[1].Value, Column: m.Groups[2].Value, Target: m.Groups[3].Value, Cascade: m.Groups[5].Success))
			.OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
		Assert.Equal(20, deployed.Count);

		var mapped = EvrTypes().SelectMany(t => t.GetForeignKeys())
			.Select(fk => (Name: fk.GetConstraintName()!, Column: fk.Properties.Single().GetColumnName(),
				Target: fk.PrincipalEntityType.GetTableName()!, Cascade: fk.DeleteBehavior == DeleteBehavior.Cascade))
			.OrderBy(f => f.Name, StringComparer.Ordinal).ToList();
		Assert.Equal(deployed, mapped);
		// only the three child tables of a report cascade
		Assert.Equal(["FK_ReportNotes_Reports", "FK_ReportSignatures_Reports", "FK_SigningRequests_Reports"],
			mapped.Where(f => f.Cascade).Select(f => f.Name));
	}

	[Fact]
	public void The_two_report_level_event_links_are_separate_relationships()
	{
		var reportToEvent = Type<EvrReport>().GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(EvrLevelEvent));
		Assert.Equal(["LevelEventId"], reportToEvent.Properties.Select(p => p.Name));
		var eventToReport = Type<EvrLevelEvent>().GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(EvrReport));
		Assert.Equal(["ConsumedByReportId"], eventToReport.Properties.Select(p => p.Name));
	}

	[Fact]
	public void Trainee_status_and_certification_summary_are_one_to_one_with_the_enrolment()
	{
		Assert.True(Type<EvrTraineeStatus>().GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(EvrEnrolment)).IsUnique);
		Assert.True(Type<EvrCertificationSummary>().GetForeignKeys().Single(f => f.PrincipalEntityType.ClrType == typeof(EvrEnrolment)).IsUnique);
	}

	[Fact]
	public void No_foreign_keys_to_employee_data_until_the_cross_schema_pass()
	{
		foreach (var fk in EvrTypes().SelectMany(t => t.GetForeignKeys()))
			Assert.Equal("evr", fk.PrincipalEntityType.GetSchema());
	}

	[Fact]
	public void Audited_tables_are_IAuditableRecord_and_the_others_carry_their_own_columns()
	{
		Assert.True(typeof(IAuditableRecord).IsAssignableFrom(typeof(EvrEnrolment)));
		Assert.True(typeof(IAuditableRecord).IsAssignableFrom(typeof(EvrReport)));
		foreach (var other in new[]
		{
			typeof(EvrRuleSet), typeof(EvrRuleLevel), typeof(EvrDepartmentRuleSetMap), typeof(EvrDetectionRun),
			typeof(EvrTraineeStatus), typeof(EvrTraineeRemark), typeof(EvrOccurrence), typeof(EvrLevelEvent),
			typeof(EvrSigningRequest), typeof(EvrReportSignature), typeof(EvrReportNote), typeof(EvrCertificationSummary),
			typeof(EvrHistory),
		})
			Assert.False(typeof(IAuditableRecord).IsAssignableFrom(other), other.Name);

		// CreatedBy is INT NOT NULL on the two audited tables even though the interface property is int?
		Assert.False(Type<EvrEnrolment>().FindProperty("CreatedBy")!.IsNullable);
		Assert.False(Type<EvrReport>().FindProperty("CreatedBy")!.IsNullable);
	}
}
