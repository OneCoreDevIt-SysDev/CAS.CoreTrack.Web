using CAS.CoreTrack.Application.Features.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>Auto-enrolment eligibility and window overlap. Ported from the old portal's EvrEnrolmentRulesTests.cs.</summary>
public class EvrEnrolmentRulesTests
{
	private static readonly DateOnly Today = new(2026, 10, 13);

	[Theory]
	[InlineData("Trainee", true)]
	[InlineData("Probationary", true)]
	[InlineData(" probationary ", true)]
	[InlineData("TRAINEE", true)]
	[InlineData("Regular", false)]
	[InlineData("Contract", false)]
	[InlineData(null, false)]
	public void IsTraineeStatus_IgnoresCaseAndWhitespace(string? status, bool expected) =>
		Assert.Equal(expected, EvrEnrolmentRules.IsTraineeStatus(status));

	[Theory]
	[InlineData(2, 2, true)]
	[InlineData(2, 1, false)]
	[InlineData(1, 2, false)]
	public void IsOpsDepartment(int group, int coreService, bool expected) =>
		Assert.Equal(expected, EvrEnrolmentRules.IsOpsDepartment(group, coreService));

	[Fact]
	public void IsAutoEligible_OnFirstAndLastWindowDay()
	{
		Assert.True(EvrEnrolmentRules.IsAutoEligible(true, "Trainee", 2, 2, Today, Today));
		Assert.True(EvrEnrolmentRules.IsAutoEligible(true, "Trainee", 2, 2, Today.AddDays(-89), Today));
	}

	[Fact]
	public void IsAutoEligible_FalseOnDay91_OrBeforeStart()
	{
		Assert.False(EvrEnrolmentRules.IsAutoEligible(true, "Trainee", 2, 2, Today.AddDays(-90), Today));
		Assert.False(EvrEnrolmentRules.IsAutoEligible(true, "Trainee", 2, 2, Today.AddDays(1), Today));
	}

	[Fact]
	public void IsAutoEligible_FalseWhenInactiveOrNotOpsOrNotTrainee()
	{
		Assert.False(EvrEnrolmentRules.IsAutoEligible(false, "Trainee", 2, 2, Today, Today));
		Assert.False(EvrEnrolmentRules.IsAutoEligible(true, "Trainee", 3, 2, Today, Today));
		Assert.False(EvrEnrolmentRules.IsAutoEligible(true, "Regular", 2, 2, Today, Today));
	}

	[Theory]
	[InlineData(0, 9, 10, 19, false)] // disjoint
	[InlineData(0, 9, 9, 18, true)] // touching on one day
	[InlineData(0, 89, 10, 20, true)] // contained
	[InlineData(0, 89, 0, 89, true)] // identical
	public void WindowsOverlap(int aStart, int aEnd, int bStart, int bEnd, bool expected) =>
		Assert.Equal(expected, EvrEnrolmentRules.WindowsOverlap(Today.AddDays(aStart), Today.AddDays(aEnd), Today.AddDays(bStart), Today.AddDays(bEnd)));
}
