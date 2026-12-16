using CAS.CoreTrack.Application.Common.Documents;
using CAS.CoreTrack.Application.Features.Coaching;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Application.Features.Ovr;
using CAS.CoreTrack.Application.Features.PerformanceEvaluations;
using CAS.CoreTrack.Application.Features.Pips;
using CAS.CoreTrack.Application.Features.Scorecards;
using QuestPDF.Fluent;
using QuestPDF.Drawing;
using QuestPDF.Infrastructure;

namespace CAS.CoreTrack.Infrastructure.Documents.Pdf;

/// <summary>
/// <see cref="IPdfRenderer"/> on QuestPDF Community (decision D3). The template name picks a per-template
/// <see cref="IDocument"/>; a new module's PDF (Plan 03 PEV) is a new class and one line in
/// <see cref="Templates"/>, not a change to an existing document. An unknown name, or a model of the wrong
/// type for the template, throws.
/// </summary>
public sealed class QuestPdfRenderer : IPdfRenderer
{
	private static readonly IReadOnlyDictionary<string, (Type Model, Func<object, IDocument> Create)> Templates =
		new Dictionary<string, (Type, Func<object, IDocument>)>(StringComparer.Ordinal)
		{
			[ScorecardDocumentService.PdfTemplate] = (typeof(ScorecardDetailDto), model => new ScorecardDocument((ScorecardDetailDto)model)),
			[EvaluationDocumentService.PdfTemplate] = (typeof(EvaluationDetailDto), model => new EvaluationDocument((EvaluationDetailDto)model)),
			[CoachingDocumentService.PdfTemplate] = (typeof(CoachingDocumentModel), model => new CoachingDocument((CoachingDocumentModel)model)),
			[PipDocumentService.PdfTemplate] = (typeof(PipDocumentModel), model => new PipDocument((PipDocumentModel)model)),
			[OvrDocumentService.PdfTemplate] = (typeof(OvrDocumentModel), model => new OvrDocument((OvrDocumentModel)model)),
			[EvrMemoDocumentModel.Template] = (typeof(EvrMemoDocumentModel), model => new EvrMemoDocument((EvrMemoDocumentModel)model)),
		};

	public Task<byte[]> RenderAsync<TModel>(string templateName, TModel model, CancellationToken ct = default)
	{
		if (!Templates.TryGetValue(templateName, out var template))
			throw new ArgumentException($"There is no PDF template named '{templateName}'.", nameof(templateName));

		if (model is null || !template.Model.IsInstanceOfType(model))
			throw new ArgumentException(
				$"PDF template '{templateName}' renders a {template.Model.Name}, not a {typeof(TModel).Name}.", nameof(model));

		ct.ThrowIfCancellationRequested();
		// QuestPDF layout is synchronous and CPU-bound; one document is small.
		var document = template.Create(model);
		try
		{
			return Task.FromResult(document.GeneratePdf());
		}
		finally
		{
			// The document owns the signature images it decoded while composing.
			(document as IDisposable)?.Dispose();
		}
	}
}
