using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using static CAS.CoreTrack.Application.Tests.Evr.EvrTestData;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>The certification summary's frozen values and live EVR counts. Ported from the old portal's EvrCertificationTests.cs.</summary>
public class EvrCertificationTests
{
	private static readonly RuleSetSnapshot Rules = V1();

	[Fact]
	public void FromCounters_Clean_IsLevel0WithLevel1Score()
	{
		var v = EvrCertification.FromCounters(new Counters(0, 0, 0), Rules);
		Assert.Equal(0, v.FinalLevel);
		Assert.Null(v.SanctionName);
		Assert.Null(v.TriggerCounters);
		Assert.Equal(100m, v.ScorePercent);
		Assert.Equal(40m, v.ScorePoints);
	}

	[Fact]
	public void FromCounters_Level2_CarriesSanctionAndTrigger()
	{
		var v = EvrCertification.FromCounters(new Counters(2, 0, 0), Rules);
		Assert.Equal(2, v.FinalLevel);
		Assert.Equal("Written Warning", v.SanctionName);
		Assert.Equal("Absence", v.TriggerCounters);
		Assert.Equal(90m, v.ScorePercent);
		Assert.Equal(36m, v.ScorePoints);
		Assert.Equal(2, v.AbsenceCount);
	}

	[Fact]
	public void FromCounters_Level4_HasNoScore()
	{
		var v = EvrCertification.FromCounters(new Counters(10, 0, 0), Rules);
		Assert.Equal(4, v.FinalLevel);
		Assert.Null(v.ScorePercent);
		Assert.Null(v.ScorePoints);
	}

	[Fact]
	public void FromCounters_TiedTriggers_ListBothNames()
	{
		var v = EvrCertification.FromCounters(new Counters(2, 4, 10), Rules);
		Assert.Equal("Absence, LateCount", v.TriggerCounters);
		Assert.Equal(4, v.LateCount);
		Assert.Equal(10, v.LateMinutesTotal);
	}

	[Fact]
	public void Evaluate_CountsAbsenceFromAttendance()
	{
		var rows = new[] { Row(tagId: 50, tagGroupId: EvrDetection.AbsentGroupId) };
		var v = EvrCertification.Evaluate(rows, Rules);
		Assert.Equal(1, v.AbsenceCount);
		Assert.Equal(1, v.FinalLevel);
	}

	[Fact]
	public void Evaluate_UsesTheRuleSetGrace()
	{
		var v = EvrCertification.Evaluate([Row(clockIn: At(9, 5))], V1(graceMinutes: 5));
		Assert.Equal(0, v.LateCount);
	}

	[Fact]
	public void Evaluate_NoRows_IsClean() => Assert.Equal(0, EvrCertification.Evaluate([], Rules).FinalLevel);

	[Fact]
	public void CountEvrs_GroupsByStatus()
	{
		var counts = EvrCertification.CountEvrs([
			(EvrReportStatus.Issued, 1), (EvrReportStatus.Signed, 3), (EvrReportStatus.DraftReady, 2),
			(EvrReportStatus.Approved, 2), (EvrReportStatus.Cancelled, 4),
		]);
		Assert.Equal(2, counts.Issued);
		Assert.Equal(1, counts.Signed);
		Assert.Equal(2, counts.Open);
		Assert.Equal(1, counts.Cancelled);
		Assert.Equal(3, counts.HighestLevelIssued);
	}

	[Fact]
	public void CountEvrs_NoneIssued_HasNoHighest() =>
		Assert.Null(EvrCertification.CountEvrs([(EvrReportStatus.DraftReady, 2)]).HighestLevelIssued);

	[Fact]
	public void CountEvrs_IsCaseInsensitive() => Assert.Equal(1, EvrCertification.CountEvrs([("signed", 1)]).Signed);
}
