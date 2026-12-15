using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// Ruling R6: the memo's text, from the EVR's stored snapshot. Ported from the old portal's EvrMemoContentTests.cs
/// (the CWD cases, :120-182, dropped by ruling R2).
/// </summary>
public class EvrMemoContentTests
{
	internal static EvrMemoModel Model(
		string status = EvrReportStatus.Approved, string? sanctionOverride = null, string? policyOverride = null,
		decimal? percent = 90m, decimal? points = 36m, string? superseded = null) => new(
		ReferenceCode: "EVR-2026-0001", Status: status, DateIssued: new DateOnly(2026, 10, 21),
		TraineeName: "Ana Cruz", Position: "Trainee Agent", Department: "SFR3", Team: "Team A",
		WindowStart: new DateOnly(2026, 10, 1), WindowEnd: new DateOnly(2026, 12, 29),
		Level: 2, SanctionName: "Written Warning", SanctionOverride: sanctionOverride,
		PolicyBasis: "OPS Training EVR Policy — Level 2", PolicyBasisOverride: policyOverride,
		OverrideReason: null, ManualJustification: null,
		SkippedLevels: null, SupersededLevels: superseded, TriggerCounters: "Absence, LateMinutes",
		AbsenceCount: 2, LateCount: 1, LateMinutesTotal: 15, ScorePercent: percent, ScorePoints: points,
		OccurrenceDates: [new DateOnly(2026, 10, 7), new DateOnly(2026, 10, 5)]);

	[Fact]
	public void Build_ProducesEveryTemplatePlaceholder()
	{
		var values = EvrMemoContent.Build(Model());
		foreach (var key in EvrMemoTemplateKeys.Text) Assert.True(values.Text.ContainsKey(key), key);
		Assert.All(values.Text.Values, v => Assert.NotNull(v));
	}

	[Fact]
	public void Build_OverrideWinsOverDefault()
	{
		var values = EvrMemoContent.Build(Model(sanctionOverride: "Final Written Warning", policyOverride: "Per OPS manager"));
		Assert.Equal("Final Written Warning", values.Text["PENALTY"]);
		Assert.Equal("Per OPS manager", values.Text["PROVISION"]);
	}

	[Fact]
	public void Build_WhitespaceOverride_FallsBackToDefault() =>
		Assert.Equal("Written Warning", EvrMemoContent.Build(Model(sanctionOverride: "   ")).Text["PENALTY"]);

	[Fact]
	public void Build_DraftIsMarkedOnTheReference_ApprovedIsNot()
	{
		Assert.Equal("EVR-2026-0001 (DRAFT — NOT YET ISSUED)", EvrMemoContent.Build(Model(status: EvrReportStatus.DraftReady)).Text["REF"]);
		Assert.Equal("EVR-2026-0001", EvrMemoContent.Build(Model()).Text["REF"]);
	}

	[Fact]
	public void Build_MapsTheViolation()
	{
		var values = EvrMemoContent.Build(Model());
		Assert.Equal("Ana Cruz", values.Text["NAME"]);
		Assert.Equal("21 October 2026", values.Text["DATE"]);
		Assert.Equal("Trainee Agent", values.Text["POSITION"]);
		Assert.Equal("SFR3 / Team A", values.Text["DEPARTMENT"]);
		Assert.Equal("Attendance — Absences, Late minutes", values.Text["VIOLATION"]);
		Assert.Equal("Level 2", values.Text["OFFENSE"]);
		Assert.Equal("5 Oct 2026, 7 Oct 2026", values.Text["DATECOMMITTED"]);
	}

	[Fact]
	public void Build_NoTriggersOrDates_ReadsAttendanceAndNone()
	{
		var values = EvrMemoContent.Build(Model() with { TriggerCounters = string.Empty, OccurrenceDates = [] });
		Assert.Equal("Attendance", values.Text["VIOLATION"]);
		Assert.Equal("None", values.Text["DATECOMMITTED"]);
	}

	[Fact]
	public void Build_NotIssued_HasNoDate() => Assert.Equal(string.Empty, EvrMemoContent.Build(Model() with { DateIssued = null }).Text["DATE"]);

	[Fact]
	public void Build_DepartmentWithoutTeam_HasNoSeparator() =>
		Assert.Equal("SFR3", EvrMemoContent.Build(Model() with { Team = null }).Text["DEPARTMENT"]);

	[Fact]
	public void Build_RemarksSummariseTheCounters()
	{
		var remarks = EvrMemoContent.Build(Model(superseded: "1")).Text["REMARKS"];
		Assert.Equal("Absences: 2; Tardiness: 1 (15 late minutes); Attendance score: 90% (36 points); "
			+ "Certification period: 1 October 2026 to 29 December 2026; Supersedes: Level 1", remarks);
		Assert.DoesNotContain("skipped", remarks);
	}

	[Fact]
	public void Build_RemarksListSkippedLevels() =>
		Assert.EndsWith("Levels skipped: Level 1, Level 2",
			EvrMemoContent.Build(Model() with { SkippedLevels = "1,2" }).Text["REMARKS"]);

	[Fact]
	public void Build_Level4ScoreReadsBelowThreshold() =>
		Assert.Contains("Attendance score: Below Certification Threshold", EvrMemoContent.Build(Model(percent: null, points: null)).Text["REMARKS"]);

	[Fact]
	public void Build_Justification_PrefersWhatOpsWrote()
	{
		Assert.Equal("Repeated no-call absences.",
			EvrMemoContent.Build(Model() with { ManualJustification = " Repeated no-call absences. " }).Text["JUSTIFICATION"]);
		Assert.Equal("The trainee reached Level 2 of the OPS Training EVR attendance policy based on absences and late minutes "
			+ "during the certification period 1 October 2026 to 29 December 2026.",
			EvrMemoContent.Build(Model()).Text["JUSTIFICATION"]);
	}

	[Fact]
	public void Build_Justification_JoinsManualJustificationAndOverrideReason() =>
		Assert.Equal("No-call. Raised by OPS.",
			EvrMemoContent.Build(Model() with { ManualJustification = "No-call.", OverrideReason = " Raised by OPS. " }).Text["JUSTIFICATION"]);

	[Fact]
	public void Build_FileNameIsSafe() =>
		Assert.Equal("EVR-2026-0001_Ana_Cruz", EvrMemoContent.Build(Model() with { TraineeName = "Ana / Cruz" }).FileBaseName);

	[Fact]
	public void Build_TraineeExplanation_DefaultsToEmpty() =>
		Assert.Equal(string.Empty, EvrMemoContent.Build(Model()).Text["EXPLANATION"]);

	[Fact]
	public void Build_TraineeExplanation_IsTrimmed() =>
		Assert.Equal("I was sick.", EvrMemoContent.Build(Model() with { TraineeExplanation = "  I was sick. " }).Text["EXPLANATION"]);

	[Fact]
	public void Build_WithoutWindow_OmitsThePeriodInsteadOfPrintingADefaultDate()
	{
		var values = EvrMemoContent.Build(Model() with { WindowStart = null, WindowEnd = null });
		Assert.DoesNotContain("Certification period", values.Text["REMARKS"]);
		Assert.DoesNotContain("January 0001", values.Text["JUSTIFICATION"]);
		Assert.EndsWith("based on absences and late minutes.", values.Text["JUSTIFICATION"]);
	}

	[Fact]
	public void TemplateKeys_Tokens() => Assert.Equal("%%NAME%%", EvrMemoTemplateKeys.Token("NAME"));
}
