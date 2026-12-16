using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// The certification period: effective end, early end, finalisation, day number, tracker status, day stage and
/// extension. Ported from the old portal's EvrPeriodRulesTests.cs.
/// </summary>
public class EvrPeriodRulesTests
{
	private static readonly DateOnly Start = new(2026, 7, 1);
	private static readonly DateOnly End = new(2026, 9, 28);

	[Fact]
	public void EffectiveEnd_NoPeriodEnd_IsWindowEnd() => Assert.Equal(End, EvrPeriodRules.EffectiveEnd(End, null));

	[Fact]
	public void EffectiveEnd_UsesEarlierPeriodEnd() =>
		Assert.Equal(new DateOnly(2026, 8, 1), EvrPeriodRules.EffectiveEnd(End, new DateOnly(2026, 8, 1)));

	[Fact]
	public void EffectiveEnd_IgnoresLaterPeriodEnd() => Assert.Equal(End, EvrPeriodRules.EffectiveEnd(End, End.AddDays(5)));

	[Fact]
	public void EarlyEndReason_ActiveTrainee_IsNull() => Assert.Null(EvrPeriodRules.EarlyEndReason(true, "Trainee", End, Start.AddDays(10)));

	[Fact]
	public void EarlyEndReason_Inactive() => Assert.Equal("Inactive in HRIS", EvrPeriodRules.EarlyEndReason(false, "Trainee", End, Start.AddDays(10)));

	[Fact]
	public void EarlyEndReason_StatusChanged() =>
		Assert.Equal("Employment status changed to Regular", EvrPeriodRules.EarlyEndReason(true, " Regular ", End, Start.AddDays(10)));

	[Fact]
	public void EarlyEndReason_BlankStatus() =>
		Assert.Equal("Employment status changed to (blank)", EvrPeriodRules.EarlyEndReason(true, "  ", End, Start.AddDays(10)));

	[Fact]
	public void EarlyEndReason_AfterWindowEnd_IsNull() => Assert.Null(EvrPeriodRules.EarlyEndReason(false, "Regular", End, End.AddDays(1)));

	[Fact]
	public void EarlyEndReason_OnWindowEnd_StillCounts() => Assert.NotNull(EvrPeriodRules.EarlyEndReason(false, "Trainee", End, End));

	[Fact]
	public void EarlyEndDate_IsYesterday() => Assert.Equal(new DateOnly(2026, 8, 9), EvrPeriodRules.EarlyEndDate(Start, new DateOnly(2026, 8, 10)));

	[Fact]
	public void EarlyEndDate_OnWindowStart_IsWindowStart() => Assert.Equal(Start, EvrPeriodRules.EarlyEndDate(Start, Start));

	[Fact]
	public void ShouldFinalise_BeforeSettlement_IsFalse() =>
		Assert.False(EvrPeriodRules.ShouldFinalise(EvrEnrolmentStatus.Active, End, End.AddDays(1), 2));

	[Fact]
	public void ShouldFinalise_OnSettlementDay_IsTrue() =>
		Assert.True(EvrPeriodRules.ShouldFinalise(EvrEnrolmentStatus.Active, End, End.AddDays(2), 2));

	[Fact]
	public void ShouldFinalise_LongPastEnd_IsTrue() =>
		Assert.True(EvrPeriodRules.ShouldFinalise(EvrEnrolmentStatus.Active, End, End.AddDays(40), 2));

	[Theory]
	[InlineData(EvrEnrolmentStatus.Completed)]
	[InlineData(EvrEnrolmentStatus.Excluded)]
	public void ShouldFinalise_NotActive_IsFalse(string status) =>
		Assert.False(EvrPeriodRules.ShouldFinalise(status, End, End.AddDays(10), 2));

	[Fact]
	public void ShouldFinalise_ZeroSettlement_OnEndDay() =>
		Assert.False(EvrPeriodRules.ShouldFinalise(EvrEnrolmentStatus.Active, End, End, 0));

	[Fact]
	public void ShouldFinalise_ZeroSettlement_DayAfterEnd() =>
		Assert.True(EvrPeriodRules.ShouldFinalise(EvrEnrolmentStatus.Active, End, End.AddDays(1), 0));

	[Fact]
	public void FinaliseOn_ZeroSettlement_IsDayAfterEnd() => Assert.Equal(End.AddDays(1), EvrPeriodRules.FinaliseOn(End, 0));

	[Fact]
	public void FinaliseOn_AddsSettlementDays() => Assert.Equal(End.AddDays(2), EvrPeriodRules.FinaliseOn(End, 2));

	[Fact]
	public void TrackerStatus_ActiveInsideWindow() =>
		Assert.Equal(EvrTrackerStatus.Active, EvrPeriodRules.TrackerStatus(EvrEnrolmentStatus.Active, End, End));

	[Fact]
	public void TrackerStatus_ActivePastEnd_IsFinalising() =>
		Assert.Equal(EvrTrackerStatus.Finalising, EvrPeriodRules.TrackerStatus(EvrEnrolmentStatus.Active, End, End.AddDays(1)));

	[Theory]
	[InlineData(EvrEnrolmentStatus.Completed)]
	[InlineData(EvrEnrolmentStatus.Excluded)]
	public void TrackerStatus_OtherStatuses_PassThrough(string status) =>
		Assert.Equal(status, EvrPeriodRules.TrackerStatus(status, End, End.AddDays(30)));

	[Fact]
	public void WindowDays_StandardWindow_Is90() => Assert.Equal(90, EvrPeriodRules.WindowDays(Start, End));

	[Fact]
	public void WindowDays_Extended() => Assert.Equal(120, EvrPeriodRules.WindowDays(Start, End.AddDays(30)));

	[Fact]
	public void DayNumber_BeforeWindow_IsZero() => Assert.Equal(0, EvrPeriodRules.DayNumber(Start, End, Start.AddDays(-1)));

	[Fact]
	public void DayNumber_OnWindowStart_IsOne() => Assert.Equal(1, EvrPeriodRules.DayNumber(Start, End, Start));

	[Fact]
	public void DayNumber_MidWindow() => Assert.Equal(45, EvrPeriodRules.DayNumber(Start, End, Start.AddDays(44)));

	[Fact]
	public void DayNumber_OnWindowEnd_Is90() => Assert.Equal(90, EvrPeriodRules.DayNumber(Start, End, End));

	[Fact]
	public void DayNumber_PastWindow_ClampsTo90() => Assert.Equal(90, EvrPeriodRules.DayNumber(Start, End, End.AddDays(30)));

	[Fact]
	public void DayNumber_ExtendedWindow_CountsPast90() => Assert.Equal(95, EvrPeriodRules.DayNumber(Start, End.AddDays(30), End.AddDays(5)));

	[Fact]
	public void DayNumber_PastExtendedWindow_ClampsToItsLength() =>
		Assert.Equal(120, EvrPeriodRules.DayNumber(Start, End.AddDays(30), End.AddDays(60)));

	[Theory]
	[InlineData(EvrDayStage.First, 1, true)]
	[InlineData(EvrDayStage.First, 30, true)]
	[InlineData(EvrDayStage.First, 31, false)]
	[InlineData(EvrDayStage.First, 0, false)]
	[InlineData(EvrDayStage.Second, 31, true)]
	[InlineData(EvrDayStage.Second, 60, true)]
	[InlineData(EvrDayStage.Second, 61, false)]
	[InlineData(EvrDayStage.Third, 61, true)]
	[InlineData(EvrDayStage.Third, 90, true)]
	[InlineData(EvrDayStage.Third, 91, false)]
	[InlineData(EvrDayStage.Beyond, 90, false)]
	[InlineData(EvrDayStage.Beyond, 91, true)]
	[InlineData(" 1-30 ", 15, true)]
	public void DayStage_Bounds(string stage, int day, bool expected) => Assert.Equal(expected, EvrDayStage.Matches(stage, day));

	[Theory]
	[InlineData(null)]
	[InlineData("")]
	[InlineData("  ")]
	public void DayStage_NoStage_MatchesEveryDay(string? stage)
	{
		Assert.True(EvrDayStage.Matches(stage, 0));
		Assert.True(EvrDayStage.Matches(stage, 120));
	}

	[Fact]
	public void DayStage_Unknown_MatchesNothing() => Assert.False(EvrDayStage.Matches("1-45", 10));

	[Fact]
	public void ExtensionBlocker_ActiveInRange_IsNull() => Assert.Null(EvrExtensionRules.Blocker(EvrEnrolmentStatus.Active, null, 30));

	[Theory]
	[InlineData(0)]
	[InlineData(-5)]
	[InlineData(EvrExtensionRules.MaxDays + 1)]
	public void ExtensionBlocker_DaysOutOfRange(int days) =>
		Assert.Equal($"Extend by 1 to {EvrExtensionRules.MaxDays} days.", EvrExtensionRules.Blocker(EvrEnrolmentStatus.Active, null, days));

	[Fact]
	public void ExtensionBlocker_MaxDays_IsAllowed() => Assert.Null(EvrExtensionRules.Blocker(EvrEnrolmentStatus.Active, null, EvrExtensionRules.MaxDays));

	[Theory]
	[InlineData(EvrEnrolmentStatus.Completed)]
	[InlineData(EvrEnrolmentStatus.Excluded)]
	public void ExtensionBlocker_NotActive(string status) =>
		Assert.Equal("Only a trainee who is still in training can be extended.", EvrExtensionRules.Blocker(status, null, 30));

	[Fact]
	public void ExtensionBlocker_EndedEarly() =>
		Assert.Equal("This trainee's period ended early, so it cannot be extended.",
			EvrExtensionRules.Blocker(EvrEnrolmentStatus.Active, Start.AddDays(20), 30));

	[Fact]
	public void EndType_StoredValues_AreTheCheckConstants()
	{
		Assert.Equal(EvrCertificationEndType.Completed, EvrEndType.Completed);
		Assert.Equal(EvrCertificationEndType.EndedEarly, EvrEndType.EndedEarly);
	}

	[Fact]
	public void LiveEndType_InsideWindow_IsInTraining() => Assert.Equal(EvrEndType.InTraining, EvrEndType.Live(End, Start.AddDays(10)));

	[Fact]
	public void LiveEndType_OnEndDay_IsStillInTraining() => Assert.Equal(EvrEndType.InTraining, EvrEndType.Live(End, End));

	[Fact]
	public void LiveEndType_PastEnd_IsFinalising() => Assert.Equal(EvrEndType.Finalising, EvrEndType.Live(End, End.AddDays(1)));

	[Theory]
	[InlineData(EvrEndType.InTraining)]
	[InlineData(EvrEndType.Finalising)]
	[InlineData("in TRAINING")]
	public void IsLive_LiveEndTypes(string endType) => Assert.True(EvrEndType.IsLive(endType));

	[Theory]
	[InlineData(EvrEndType.Completed)]
	[InlineData(EvrEndType.EndedEarly)]
	[InlineData("")]
	[InlineData(null)]
	public void IsLive_FrozenOrNoFilter_IsFalse(string? endType) => Assert.False(EvrEndType.IsLive(endType));
}
