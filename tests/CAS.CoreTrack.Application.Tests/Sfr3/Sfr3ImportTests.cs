using System.Text.Json;
using CAS.CoreTrack.Application.Common.Exceptions;
using CAS.CoreTrack.Application.Common.Files;
using CAS.CoreTrack.Application.Features.Sfr3;
using CAS.CoreTrack.Application.Tests.Scorecard;
using static CAS.CoreTrack.Application.Common.Access.AccessTypeCodes;
using static CAS.CoreTrack.Application.Tests.Sfr3.Sfr3Xlsx;

namespace CAS.CoreTrack.Application.Tests.Sfr3;

/// <summary>
/// The two imports end to end (real workbook, real parser, SQLite with the filtered unique indexes): BR-SFR3-004 matching,
/// BR-SFR3-005 versioning in one transaction, BR-SFR3-006 batches and rejected rows, BR-SFR3-001 access.
/// </summary>
public sealed class Sfr3ImportTests : IDisposable
{
	private readonly Sfr3Db _sfr3 = new();

	public void Dispose() => _sfr3.Dispose();

	// ---- BR-SFR3-005 ---------------------------------------------------------------------------

	[Fact]
	public async Task BR_SFR3_005_reupload_flips_current_in_one_transaction()
	{
		var first = await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-06-01", 70m)));
		var later = ScorecardDb.Now.AddHours(2);
		_sfr3.Db.SetNow(later);

		var second = await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-06-01", 82m)));

		// The old copy is kept, retired and stamped; the new one is current and carries the new batch.
		Assert.Equal(2, _sfr3.Count("ScorecardAggregates"));
		Assert.Equal(1, _sfr3.Count("ScorecardAggregates", $"IsCurrent = 0 AND ImportBatchId = {first.Id} AND PerformanceScore = '70.0'"));
		Assert.Equal(later, DateTime.Parse(_sfr3.Text($"SELECT UpdatedAt FROM sfr3.ScorecardAggregates WHERE ImportBatchId = {first.Id}")!));
		Assert.Equal(ScorecardDb.Admin, _sfr3.Db.Scalar($"SELECT UpdatedBy FROM sfr3.ScorecardAggregates WHERE ImportBatchId = {first.Id}"));
		Assert.Equal(1, _sfr3.Count("ScorecardAggregates", $"IsCurrent = 1 AND ImportBatchId = {second.Id} AND PerformanceScore = '82.0'"));
		Assert.Equal((1, 1, 1, 0, 0), (second.RowsRead, second.RowsImported, second.RowsUpdated, second.RowsUnmatched, second.RowsRejected));
		Assert.Equal((1, 1, 0), (first.RowsRead, first.RowsImported, first.RowsUpdated));

		// One transaction: a file whose LAST row fails its insert keeps nothing, not even the flip of the first row.
		_sfr3.Db.Exec("""
			CREATE TRIGGER sfr3.FailBoom BEFORE INSERT ON ScorecardAggregates WHEN NEW.SystemName = 'Boom Row'
			BEGIN SELECT RAISE(ABORT, 'boom'); END;
			""");
		_sfr3.Db.SetNow(later.AddHours(1));

		await Assert.ThrowsAnyAsync<Exception>(() => _sfr3.ImportAggregatesAsync(Aggregates(
			Aggregate("Jane Doe", "2026-06-01", 95m),
			Aggregate("Boom Row", "2026-06-01", 50m))));

		Assert.Equal(2, _sfr3.Count("ImportBatches"));
		Assert.Equal(2, _sfr3.Count("ScorecardAggregates"));
		Assert.Equal(1, _sfr3.Count("ScorecardAggregates", $"IsCurrent = 1 AND ImportBatchId = {second.Id} AND UpdatedAt IS NULL"));
	}

	[Fact]
	public void BR_SFR3_005_the_harness_index_refuses_two_current_copies_of_a_row()
	{
		// Guards the test database itself: without the filtered index the flip tests would pass vacuously.
		_sfr3.Db.Exec("INSERT INTO sfr3.ScorecardAggregates (SystemName, Team, Month, ScorecardCadence, IsCurrent) " +
			"VALUES ('Jane Doe', 'Alpha', '2026-06-01', 'Monthly', 1)");
		_sfr3.Db.Exec("INSERT INTO sfr3.ScorecardAggregates (SystemName, Team, Month, ScorecardCadence, IsCurrent) " +
			"VALUES ('Jane Doe', 'Alpha', '2026-06-01', 'Monthly', 0)");

		Assert.ThrowsAny<Exception>(() => _sfr3.Db.Exec("INSERT INTO sfr3.ScorecardAggregates " +
			"(SystemName, Team, Month, ScorecardCadence, IsCurrent) VALUES ('JANE DOE', 'Alpha', '2026-06-01', 'monthly', 1)"));
	}

	[Fact]
	public async Task BR_SFR3_005_an_import_that_loses_a_race_for_the_same_row_keeps_nothing_and_answers_409()
	{
		// Another import commits a current copy of the same row after this one read the current copies.
		_sfr3.BeforeNextTransaction = () => _sfr3.Db.Exec(
			"INSERT INTO sfr3.ScorecardAggregates (SystemName, Team, Month, ScorecardCadence, IsCurrent) " +
			"VALUES ('Jane Doe', 'Alpha', '2026-06-01', 'Monthly', 1)");

		var refused = await Assert.ThrowsAsync<ConflictException>(() => _sfr3.ImportAggregatesAsync(Aggregates(
			Aggregate("Other Person", "2026-06-01", 70m),
			Aggregate("Jane Doe", "2026-06-01", 82m))));

		Assert.Equal(Sfr3ImportService.ImportedConcurrentlyMessage, refused.Message);
		Assert.Equal(0, _sfr3.Count("ImportBatches"));
		Assert.Equal(1, _sfr3.Count("ScorecardAggregates"));
	}

	[Fact]
	public async Task BR_SFR3_005_reupload_matches_the_name_trimmed_and_case_insensitively()
	{
		await _sfr3.ImportMetricsAsync(Metrics(Metric("Jane Doe", "2026-06-01", 70m)));

		var second = await _sfr3.ImportMetricsAsync(Metrics(Metric("  JANE DOE ", "2026-06-01", 75m)));

		Assert.Equal(1, second.RowsUpdated);
		Assert.Equal(1, _sfr3.Count("PerformanceMetrics", "IsCurrent = 1"));
		Assert.Equal("JANE DOE", _sfr3.Text("SELECT SystemName FROM sfr3.PerformanceMetrics WHERE IsCurrent = 1"));
	}

	[Fact]
	public async Task BR_SFR3_005_the_key_includes_the_cadence_so_weekly_and_monthly_are_both_current()
	{
		var batch = await _sfr3.ImportMetricsAsync(Metrics(
			Metric("Jane Doe", "2026-06-01", 70m, cadence: "Weekly"),
			Metric("Jane Doe", "2026-06-01", 80m, cadence: "Monthly")));
		var again = await _sfr3.ImportMetricsAsync(Metrics(Metric("Jane Doe", "2026-06-01", 72m, cadence: "Weekly")));

		Assert.Equal((2, 0), (batch.RowsImported, batch.RowsRejected));
		Assert.Equal(1, again.RowsUpdated);
		Assert.Equal(2, _sfr3.Count("PerformanceMetrics", "IsCurrent = 1"));
		Assert.Equal(1, _sfr3.Count("PerformanceMetrics", "IsCurrent = 1 AND Cadence = 'Monthly' AND PerformanceScore = '80.0'"));
		Assert.Equal(1, _sfr3.Count("PerformanceMetrics", "IsCurrent = 1 AND Cadence = 'Weekly' AND PerformanceScore = '72.0'"));
	}

	[Fact]
	public async Task BR_SFR3_005_a_duplicate_within_one_file_keeps_the_later_row_and_rejects_the_earlier()
	{
		var batch = await _sfr3.ImportAggregatesAsync(Aggregates(
			Aggregate("Jane Doe", "2026-06-01", 61m),
			Aggregate("Other Person", "2026-06-01", 90m),
			Aggregate("jane doe ", "2026-06-01", 64m)));

		Assert.Equal((3, 2, 1), (batch.RowsRead, batch.RowsImported, batch.RowsRejected));
		var issue = Assert.Single(batch.Issues);
		Assert.Equal((2, Sfr3IssueKinds.Duplicate), (issue.Row, issue.Kind));
		Assert.Contains("row 4", issue.Message);
		Assert.Equal(1, _sfr3.Count("ScorecardAggregates", "SystemName = 'jane doe' AND PerformanceScore = '64.0' AND IsCurrent = 1"));
		Assert.Equal(0, _sfr3.Count("ScorecardAggregates", "PerformanceScore = '61.0'"));
	}

	// ---- BR-SFR3-006 ---------------------------------------------------------------------------

	[Fact]
	public async Task BR_SFR3_006_bad_rows_listed()
	{
		// 10 data rows (sheet rows 2-11): sheet row 4 has TEAM blank, sheet row 8 has START_OF_PERIOD "abc".
		var rows = Enumerable.Range(1, 10).Select(i => Metric($"Person {i}", "2026-06-01", 70m + i)).ToArray();
		rows[2] = Metric("Person 3", "2026-06-01", 73m, team: null);
		rows[6] = Metric("Person 7", "abc", 77m);

		var batch = await _sfr3.ImportMetricsAsync(Metrics(rows));

		Assert.Equal((10, 8, 2, 0), (batch.RowsRead, batch.RowsImported, batch.RowsRejected, batch.RowsUpdated));
		Assert.Equal(8, _sfr3.Count("PerformanceMetrics", $"ImportBatchId = {batch.Id}"));
		Assert.Equal(
			[(4, "TEAM", Sfr3IssueKinds.Rejected), (8, "START_OF_PERIOD", Sfr3IssueKinds.Rejected)],
			batch.Issues.Select(i => (i.Row, i.Field, i.Kind)));
		Assert.Contains("abc", batch.Issues[1].Message);

		// The same list is stored on the batch (ErrorsJson), so it survives the response.
		var stored = JsonSerializer.Deserialize<List<Sfr3ImportIssueDto>>(
			_sfr3.Text($"SELECT ErrorsJson FROM sfr3.ImportBatches WHERE ImportBatchId = {batch.Id}")!,
			new JsonSerializerOptions(JsonSerializerDefaults.Web))!;
		Assert.Equal(batch.Issues, stored);
		Assert.Equal((10, 8, 2), (
			_sfr3.Db.Scalar($"SELECT RowsRead FROM sfr3.ImportBatches WHERE ImportBatchId = {batch.Id}"),
			_sfr3.Db.Scalar($"SELECT RowsImported FROM sfr3.ImportBatches WHERE ImportBatchId = {batch.Id}"),
			_sfr3.Db.Scalar($"SELECT RowsRejected FROM sfr3.ImportBatches WHERE ImportBatchId = {batch.Id}")));
		Assert.Equal(Sfr3ImportTypesForTest.Metrics, _sfr3.Text($"SELECT ImportType FROM sfr3.ImportBatches WHERE ImportBatchId = {batch.Id}"));
		Assert.Equal(ScorecardDb.Admin, _sfr3.Db.Scalar($"SELECT ImportedBy FROM sfr3.ImportBatches WHERE ImportBatchId = {batch.Id}"));
		Assert.Equal("metrics.xlsx", batch.FileName);
	}

	[Fact]
	public async Task BR_SFR3_006_blank_name_and_cadence_and_bad_scores_are_rejected_with_their_field()
	{
		var batch = await _sfr3.ImportMetricsAsync(Metrics(
			Metric("", "2026-06-01", 70m, notes: "only notes"),
			Metric("No Cadence", "2026-06-01", 70m, cadence: " "),
			Metric("Text Score", "2026-06-01", "abc"),
			Metric("Huge Score", "2026-06-01", 1000m),
			Metric("Negative Score", "2026-06-01", -1m),
			Metric("No Date", null, 70m),
			Metric("Fine", "2026-06-01", 99.5m)));

		Assert.Equal((7, 1, 6), (batch.RowsRead, batch.RowsImported, batch.RowsRejected));
		Assert.Equal(
			[(2, "NAME"), (3, "CADENCE"), (4, "PERFORMANCE_SCORE"), (5, "PERFORMANCE_SCORE"), (6, "PERFORMANCE_SCORE"), (7, "START_OF_PERIOD")],
			batch.Issues.Select(i => (i.Row, i.Field)));
		Assert.All(batch.Issues, i => Assert.Equal(Sfr3IssueKinds.Rejected, i.Kind));
	}

	[Fact]
	public async Task BR_SFR3_006_an_empty_score_is_stored_as_no_score_and_imported()
	{
		var batch = await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-06-01", null)));

		Assert.Equal((1, 0), (batch.RowsImported, batch.RowsRejected));
		Assert.Equal(1, _sfr3.Count("ScorecardAggregates", "PerformanceScore IS NULL"));
	}

	[Fact]
	public async Task BR_SFR3_006_lower_case_headers_are_found_and_fully_blank_rows_are_skipped_uncounted()
	{
		var headers = AggregatesHeaders.Select(h => h.ToLowerInvariant()).ToArray();
		var file = Upload("lower.xlsx", headers,
			Aggregate("Jane Doe", "2026-06-01", 85m),
			[null, null, null, null, null, null, null],
			Aggregate("Other Person", "2026-06-01", 55m));

		var batch = await _sfr3.ImportAggregatesAsync(file);

		Assert.Equal((2, 2, 0), (batch.RowsRead, batch.RowsImported, batch.RowsRejected));
		Assert.Empty(batch.Issues);
	}

	[Fact]
	public async Task BR_SFR3_006_a_missing_required_column_refuses_the_whole_file_naming_it()
	{
		var headers = AggregatesHeaders.Where(h => h != "MONTH").ToArray();
		var file = Upload("no-month.xlsx", headers, ["Jane Doe", "Alpha", "Monthly", 80, "A1", "green"]);

		var refused = await Assert.ThrowsAsync<ValidationException>(() => _sfr3.ImportAggregatesAsync(file));

		Assert.Contains("MONTH", string.Join(" ", refused.Errors.SelectMany(e => e.Value)));
		Assert.Equal(0, _sfr3.Count("ImportBatches"));
		Assert.Equal(0, _sfr3.Count("ScorecardAggregates"));
	}

	[Theory]
	[InlineData("aggregates.csv")]
	[InlineData("aggregates.xls")]
	[InlineData("aggregates.txt")]
	public async Task BR_SFR3_006_only_xlsx_is_accepted(string fileName)
	{
		var bytes = Bytes(AggregatesHeaders, Aggregate("Jane Doe", "2026-06-01", 80m));

		await Assert.ThrowsAsync<ValidationException>(() =>
			_sfr3.ImportAggregatesAsync(new FileUpload(fileName, () => new MemoryStream(bytes))));

		Assert.Equal(0, _sfr3.Count("ImportBatches"));
	}

	[Fact]
	public async Task BR_SFR3_006_a_file_that_is_not_a_workbook_or_no_file_is_a_400()
	{
		await Assert.ThrowsAsync<ValidationException>(() =>
			_sfr3.ImportAggregatesAsync(new FileUpload("fake.xlsx", () => new MemoryStream("not a zip"u8.ToArray()))));
		await Assert.ThrowsAsync<ValidationException>(() =>
			_sfr3.ImportAggregatesAsync(new FileUpload("broken.xlsx", () => new MemoryStream([0x50, 0x4B, 0x03, 0x04, 1, 2, 3]))));
		await Assert.ThrowsAsync<ValidationException>(() =>
			_sfr3.Imports(ScorecardDb.Admin, s => s.ImportMetricsAsync(null)));
		Assert.Equal(0, _sfr3.Count("ImportBatches"));
	}

	// ---- BR-SFR3-004 ---------------------------------------------------------------------------

	[Fact]
	public async Task BR_SFR3_004_unmatched_kept_with_null_employee()
	{
		var batch = await _sfr3.ImportAggregatesAsync(Aggregates(
			Aggregate("  jane DOE ", "2026-06-01", 85m),
			Aggregate("Retired Person", "2026-06-01", 70m),
			Aggregate("Nobody Known", "2026-06-01", 60m),
			Aggregate("Twin Name", "2026-06-01", 50m)));

		Assert.Equal((4, 4, 3, 0), (batch.RowsRead, batch.RowsImported, batch.RowsUnmatched, batch.RowsRejected));
		Assert.Equal(Sfr3Db.Jane, _sfr3.Db.Scalar("SELECT EmployeeId FROM sfr3.ScorecardAggregates WHERE SystemName = 'jane DOE'"));
		Assert.Equal(3, _sfr3.Count("ScorecardAggregates", "EmployeeId IS NULL AND IsCurrent = 1"));

		// Two active roster rows trim and compare equal to "Twin Name": not guessed, noted on the batch (ruling R11).
		var note = Assert.Single(batch.Issues);
		Assert.Equal((5, "NAME", Sfr3IssueKinds.Ambiguous), (note.Row, note.Field, note.Kind));
		Assert.Contains("Twin Name", note.Message);
	}

	[Fact]
	public async Task BR_SFR3_004_the_same_employee_on_two_active_roster_rows_is_still_a_match()
	{
		_sfr3.RosterName(Sfr3Db.Jane, "JANE DOE");

		var batch = await _sfr3.ImportMetricsAsync(Metrics(Metric("Jane Doe", "2026-06-01", 85m)));

		Assert.Equal(0, batch.RowsUnmatched);
		Assert.Empty(batch.Issues);
	}

	// ---- BR-SFR3-001 ---------------------------------------------------------------------------

	[Theory]
	[InlineData(Admin)]
	[InlineData(OperationsManager)]
	[InlineData(BusinessProcessManager)]
	public async Task BR_SFR3_001_admin_om_and_bpm_import(string code)
	{
		var batch = await _sfr3.Imports(ScorecardDb.TlA,
			async s => (await s.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-06-01", 85m)))).Data!, code);

		Assert.Equal(ScorecardDb.TlA, batch.ImportedBy);
	}

	[Theory]
	[InlineData(TeamLead)]
	[InlineData(SeniorTeamLead)]
	[InlineData(DepartmentLead)]
	[InlineData(HrPersonnel)]
	[InlineData(Agent)]
	public async Task BR_SFR3_001_anyone_else_holding_the_permission_gets_403_and_nothing_is_stored(string code)
	{
		await Assert.ThrowsAsync<ForbiddenException>(() => _sfr3.Imports(ScorecardDb.TlA,
			s => s.ImportAggregatesAsync(Aggregates(Aggregate("Jane Doe", "2026-06-01", 85m))), code));
		await Assert.ThrowsAsync<ForbiddenException>(() => _sfr3.Imports(ScorecardDb.TlA,
			s => s.GetBatchesAsync(new Sfr3ImportBatchTableRequest()), code));

		Assert.Equal(0, _sfr3.Count("ImportBatches"));
	}

	// ---- batches -------------------------------------------------------------------------------

	[Fact]
	public async Task BR_SFR3_006_batches_list_newest_first_and_one_batch_shows_its_issues()
	{
		var first = await _sfr3.ImportMetricsAsync(Metrics(Metric("Jane Doe", "2026-06-01", 70m)));
		_sfr3.Db.SetNow(ScorecardDb.Now.AddHours(1));
		var second = await _sfr3.ImportAggregatesAsync(Aggregates(Aggregate("", "2026-06-01", 70m)));

		var list = await _sfr3.Imports(ScorecardDb.Admin, async s => (await s.GetBatchesAsync(new Sfr3ImportBatchTableRequest())).Data!);
		Assert.Equal([second.Id, first.Id], list.Data.Select(b => b.Id));
		Assert.Equal(2, list.RecordsTotal);

		var onlyMetrics = await _sfr3.Imports(ScorecardDb.Admin, async s => (await s.GetBatchesAsync(
			new Sfr3ImportBatchTableRequest { ImportType = Sfr3ImportTypesForTest.Metrics })).Data!);
		Assert.Equal([first.Id], onlyMetrics.Data.Select(b => b.Id));

		var detail = await _sfr3.Imports(ScorecardDb.Admin, async s => (await s.GetBatchAsync(second.Id)).Data!);
		Assert.Equal((Sfr3ImportTypesForTest.Aggregates, 1, 0, 1), (detail.ImportType, detail.RowsRead, detail.RowsImported, detail.RowsRejected));
		Assert.Equal((2, "NAME"), (detail.Issues.Single().Row, detail.Issues.Single().Field));

		await Assert.ThrowsAsync<NotFoundException>(() => _sfr3.Imports(ScorecardDb.Admin, s => s.GetBatchAsync(999)));
	}
}

/// <summary>The stored ImportType values (Sfr3ImportTypes), spelled out so a renamed constant fails here.</summary>
internal static class Sfr3ImportTypesForTest
{
	public const string Metrics = "PERFORMANCE_METRICS";
	public const string Aggregates = "SCORECARD_AGGREGATES";
}
