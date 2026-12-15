using CAS.CoreTrack.Application.Features.Evr;

namespace CAS.CoreTrack.Application.Tests.Evr;

/// <summary>BR-EVR-004: the Cc list on a signing request. Ported from the old portal's EvrCcEmailsTests.cs.</summary>
public class EvrCcEmailsTests
{
	[Fact]
	public void BR_EVR_004_Parse_TrimsDropsBlanksAndDedupes()
	{
		var (emails, error) = EvrCcEmails.Parse([" a@x.com ", "", "A@x.com", "b@y.org"]);
		Assert.Null(error);
		Assert.Equal(new[] { "a@x.com", "b@y.org" }, emails);
	}

	[Fact]
	public void BR_EVR_004_Parse_Null_IsEmpty()
	{
		var (emails, error) = EvrCcEmails.Parse(null);
		Assert.Null(error);
		Assert.Empty(emails);
	}

	[Theory]
	[InlineData("not-an-email")]
	[InlineData("a@b")]
	[InlineData("a;b@x.com")]
	[InlineData("a b@x.com")]
	public void BR_EVR_004_Parse_Invalid_ReportsTheAddress(string bad)
	{
		var (emails, error) = EvrCcEmails.Parse([bad]);
		Assert.Empty(emails);
		Assert.Equal($"'{bad}' is not a valid email address.", error);
	}

	[Fact]
	public void BR_EVR_004_Parse_MoreThanTen_Errors()
	{
		var (_, error) = EvrCcEmails.Parse(Enumerable.Range(1, 11).Select(i => $"u{i}@x.com"));
		Assert.Equal("Add at most 10 Cc addresses.", error);
	}

	[Fact]
	public void BR_EVR_004_Parse_Ten_IsFine() => Assert.Null(EvrCcEmails.Parse(Enumerable.Range(1, 10).Select(i => $"u{i}@x.com")).Error);

	[Fact]
	public void BR_EVR_004_Parse_TooLongJoined_Errors()
	{
		var (_, error) = EvrCcEmails.Parse(Enumerable.Range(1, 10).Select(i => new string('a', 100) + i + "@x.com"));
		Assert.Equal("The Cc list is too long.", error);
	}

	[Fact]
	public void BR_EVR_004_JoinAndSplit_RoundTrip()
	{
		Assert.Null(EvrCcEmails.Join([]));
		Assert.Equal("a@x.com;b@y.org", EvrCcEmails.Join(["a@x.com", "b@y.org"]));
		Assert.Equal(new[] { "a@x.com", "b@y.org" }, EvrCcEmails.Split("a@x.com;b@y.org"));
		Assert.Empty(EvrCcEmails.Split(null));
	}
}
