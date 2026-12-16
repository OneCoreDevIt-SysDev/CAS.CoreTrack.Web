using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>BR-EVR-003: Mark reviewed and when detection flags again. Ported from the old portal's EvrReviewRulesTests.cs.</summary>
public class EvrReviewRulesTests
{
	private static readonly DateTime Reviewed = new(2026, 10, 14, 9, 0, 0);

	[Theory]
	[InlineData(EvrReportStatus.Approved, true)]
	[InlineData(EvrReportStatus.Issued, true)]
	[InlineData(EvrReportStatus.Signed, true)]
	[InlineData(EvrReportStatus.DraftReady, false)]
	[InlineData(EvrReportStatus.Cancelled, false)]
	[InlineData(null, false)]
	public void BR_EVR_003_IsReviewable(string? status, bool expected) => Assert.Equal(expected, EvrReviewRules.IsReviewable(status));

	[Fact]
	public void BR_EVR_003_NeverReviewed_Reflags() =>
		Assert.True(EvrReviewRules.ShouldReflag(EvrReportStatus.Issued, null, Reviewed.AddDays(-1)));

	[Fact]
	public void BR_EVR_003_ReviewedAndEventUnchangedSince_DoesNotReflag() =>
		Assert.False(EvrReviewRules.ShouldReflag(EvrReportStatus.Issued, Reviewed, Reviewed.AddDays(-1)));

	[Fact]
	public void BR_EVR_003_ReviewedAtTheSameInstantTheEventChanged_DoesNotReflag() =>
		Assert.False(EvrReviewRules.ShouldReflag(EvrReportStatus.Signed, Reviewed, Reviewed));

	[Fact]
	public void BR_EVR_003_EventChangedAfterTheReview_Reflags() =>
		Assert.True(EvrReviewRules.ShouldReflag(EvrReportStatus.Approved, Reviewed, Reviewed.AddMinutes(1)));

	[Fact]
	public void BR_EVR_003_EventWithNoChangeDate_Reflags() =>
		Assert.True(EvrReviewRules.ShouldReflag(EvrReportStatus.Issued, Reviewed, null));

	[Fact]
	public void BR_EVR_003_ReviewedThenRevertedToDraft_Reflags() =>
		Assert.True(EvrReviewRules.ShouldReflag(EvrReportStatus.DraftReady, Reviewed, Reviewed.AddDays(-1)));
}
