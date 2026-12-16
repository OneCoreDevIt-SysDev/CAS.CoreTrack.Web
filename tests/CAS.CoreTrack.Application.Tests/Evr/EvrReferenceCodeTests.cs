using CAS.CoreTrack.Application.Features.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>
/// BR-EVR-004 pure part (ruling R8, R11): DRAFT-/EVR- YYYY-NNNN codes. Ported from the old portal's
/// EvrReferenceCodeTests.cs, plus the next-number cases of the module doc.
/// </summary>
public class EvrReferenceCodeTests
{
	private static string EvrPrefix(int year) => EvrReferenceCode.PrefixFor(EvrReferenceCode.IssuedPrefix, year);

	[Fact]
	public void BR_EVR_004_DraftCode_IsDraftYearFourDigits() =>
		Assert.Equal("DRAFT-2026-0001", EvrReferenceCode.Format(EvrReferenceCode.DraftPrefix, 2026, 1));

	// BR-EVR-004: the next EVR- number is the highest of that year plus one; other years and the draft series do not count.
	[Fact]
	public void BR_EVR_004_NextIssuedNumber_IsHighestOfTheYearPlusOne() =>
		Assert.Equal("EVR-2026-0013", EvrReferenceCode.Next(EvrReferenceCode.IssuedPrefix, 2026,
			["DRAFT-2026-0007", "EVR-2026-0012", "EVR-2025-0300", "EVR-2026-0003"]));

	[Fact]
	public void BR_EVR_004_NewYear_RestartsAt0001() =>
		Assert.Equal("EVR-2027-0001", EvrReferenceCode.Next(EvrReferenceCode.IssuedPrefix, 2027, ["EVR-2026-0013"]));

	// BR-EVR-004 / ruling R11: the draft sequence counts every row, Cancelled ones included, so no code is reissued.
	[Fact]
	public void BR_EVR_004_DraftSequence_CountsCancelledDrafts() =>
		Assert.Equal("DRAFT-2026-0004", EvrReferenceCode.Next(EvrReferenceCode.DraftPrefix, 2026,
			["DRAFT-2026-0001", "DRAFT-2026-0003" /* cancelled */, "EVR-2026-0009"]));

	// BR-EVR-004: a reverted EVR keeps its EVR- code; re-approving allocates no new number.
	[Fact]
	public void BR_EVR_004_RevertedEvr_KeepsItsEvrCode()
	{
		Assert.False(EvrReferenceCode.NeedsIssuedCode("EVR-2026-0013"));
		Assert.True(EvrReferenceCode.NeedsIssuedCode("DRAFT-2026-0007"));
	}

	[Fact]
	public void BR_EVR_004_MaxSequence_NoCodes_IsZero() => Assert.Equal(0, EvrReferenceCode.MaxSequence(EvrPrefix(2026), []));

	// ---------- ported: EvrReferenceCodeTests.cs ----------

	[Fact]
	public void Format_PadsToFourDigits() =>
		Assert.Equal("EVR-2026-0007", EvrReferenceCode.Format(EvrReferenceCode.IssuedPrefix, 2026, 7));

	[Fact]
	public void Format_GrowsPast9999() =>
		Assert.Equal("DRAFT-2026-10000", EvrReferenceCode.Format(EvrReferenceCode.DraftPrefix, 2026, 10000));

	[Fact]
	public void SequenceOf_RoundTrips() =>
		Assert.Equal(42, EvrReferenceCode.SequenceOf(EvrPrefix(2026), EvrReferenceCode.Format(EvrReferenceCode.IssuedPrefix, 2026, 42)));

	[Theory]
	[InlineData("DRAFT-2026-0042")]
	[InlineData("EVR-2025-0042")]
	[InlineData("EVR-2026-abc")]
	[InlineData(null)]
	public void SequenceOf_ForeignCodeIsZero(string? code) => Assert.Equal(0, EvrReferenceCode.SequenceOf(EvrPrefix(2026), code));

	[Fact]
	public void IsDraft_DistinguishesSeries()
	{
		Assert.True(EvrReferenceCode.IsDraft("DRAFT-2026-0001"));
		Assert.False(EvrReferenceCode.IsDraft("EVR-2026-0001"));
		Assert.False(EvrReferenceCode.IsDraft(null));
	}

	[Fact]
	public void NeedsIssuedCode_TrueForDraftOrBlank()
	{
		Assert.True(EvrReferenceCode.NeedsIssuedCode("DRAFT-2026-0001"));
		Assert.True(EvrReferenceCode.NeedsIssuedCode(""));
		Assert.True(EvrReferenceCode.NeedsIssuedCode(null));
	}

	// evr.Reports.ReferenceCode is VARCHAR(20) (references/database/Current/evr_tables.sql).
	[Fact]
	public void Format_FitsTheColumn() =>
		Assert.True(EvrReferenceCode.Format(EvrReferenceCode.DraftPrefix, 2026, 99999).Length <= 20);
}
