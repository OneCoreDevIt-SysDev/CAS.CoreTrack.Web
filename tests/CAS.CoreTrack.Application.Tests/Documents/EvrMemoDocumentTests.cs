using System.Text;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Infrastructure.Documents.Pdf;
using QuestPDF.Infrastructure;

namespace CAS.CoreTrack.Application.Tests.Documents;

/// <summary>The EVR memo PDF (ruling R6, Plan 09 Task 2c): rendered from EvrMemoContent with the three signatures.</summary>
public sealed class EvrMemoDocumentTests
{
	static EvrMemoDocumentTests() => QuestPDF.Settings.License = LicenseType.Community;

	private static readonly QuestPdfRenderer Renderer = new();

	private static EvrMemoDocumentModel Model(string status, params EvrMemoSignature[] signatures) => new(
		EvrMemoContent.Build(new EvrMemoModel(
			"EVR-2026-0042", status, new DateOnly(2026, 12, 3), "Ana Cruz", "Agent", "Support", "RosterAlpha",
			new DateOnly(2026, 11, 2), new DateOnly(2027, 1, 30), 2, "Written Warning", null, "OPS Training EVR Policy — Level 2",
			null, null, null, null, null, "Absences", 2, 0, 0, 90m, 36m, [new DateOnly(2026, 11, 20), new DateOnly(2026, 11, 24)], "I was sick.")),
		signatures, status == "Draft Ready");

	[Fact]
	public async Task Memo_RendersBothPages_WithTheSignatures()
	{
		var at = new DateTime(2026, 12, 3, 10, 0, 0);
		var model = Model("Signed",
			new EvrMemoSignature("Approver", "Hana HR", at, QuestPdfRendererTests.Png),
			new EvrMemoSignature("Head", "Tess Lead", at, QuestPdfRendererTests.Png),
			new EvrMemoSignature("Trainee", "Ana Cruz", at, "not an image"));

		var bytes = await Renderer.RenderAsync(EvrMemoDocumentModel.Template, model);

		Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
	}

	[Fact]
	public async Task Memo_ADraft_RendersWithoutSignatures()
	{
		var bytes = await Renderer.RenderAsync(EvrMemoDocumentModel.Template, Model("Draft Ready"));

		Assert.Equal("%PDF", Encoding.ASCII.GetString(bytes, 0, 4));
		Assert.Equal("December 03, 2026 10:00 AM", EvrMemoDocument.SignedDate(new EvrMemoSignature("Head", "x", new DateTime(2026, 12, 3, 10, 0, 0), "")));
		Assert.Equal("", EvrMemoDocument.SignedDate(null));
	}
}
