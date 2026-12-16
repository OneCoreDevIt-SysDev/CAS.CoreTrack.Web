using System.Globalization;
using CAS.CoreTrack.Application.Features.Evr;
using CAS.CoreTrack.Domain.Entities.CurrentApplication.Tables.Evr;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace CAS.CoreTrack.Infrastructure.Documents.Pdf;

/// <summary>
/// The EVR memo (ruling R6: rendered on demand, never stored), laid out like the old portal's "EVR Template v13.docx":
/// page 1 the Corrective Action Notice (TO, DATE, POSITION, DEPARTMENT, REFERENCE CODE, the charge, the offense and
/// penalty, the received/issued block and the employee's explanation), page 2 the Employee Violation Report (violation,
/// provision, dates committed, remarks, penalty, justification, the Prepared by / Noted by / Acknowledged by
/// signatures). The text comes from <see cref="EvrMemoContent"/>; SIG_HR is the approver, SIG_HEAD the immediate head,
/// SIG_EMP the trainee. A signing time printed is the stored one, never invented. A draft carries a watermark line.
/// </summary>
public sealed class EvrMemoDocument(EvrMemoDocumentModel model) : IDocument, IDisposable
{
	private const float FontSize = 10;
	private static readonly CultureInfo Culture = CultureInfo.InvariantCulture;

	private readonly List<Image> _images = [];

	public void Dispose()
	{
		foreach (var image in _images) image.Dispose();
		_images.Clear();
	}

	public DocumentMetadata GetMetadata() => new() { Title = "Employee Violation Report" };

	private string T(string key) => model.Values.Text.TryGetValue(key, out var value) ? value : string.Empty;

	public void Compose(IDocumentContainer container)
	{
		container.Page(page => Page(page, NoticePage));
		container.Page(page => Page(page, ReportPage));
	}

	private void Page(PageDescriptor page, Action<ColumnDescriptor> body)
	{
		page.Size(PageSizes.A4);
		page.Margin(40);
		page.DefaultTextStyle(x => x.FontSize(FontSize));
		page.Content().Column(column =>
		{
			column.Spacing(8);
			if (model.IsDraft)
				column.Item().AlignCenter().Text(DraftBanner).Bold().FontColor(Colors.Red.Darken2);
			body(column);
		});
	}

	internal const string DraftBanner = "DRAFT — NOT YET ISSUED";

	// ---- Page 1: Corrective Action Notice ----

	private void NoticePage(ColumnDescriptor column)
	{
		column.Item().AlignCenter().Text("CORRECTIVE ACTION NOTICE").Bold().FontSize(14);
		column.Item().AlignCenter().Text("One CoreDev IT Inc.");
		column.Item().Element(c => Fields(c, ("TO:", T("NAME")), ("DATE:", T("DATE")), ("POSITION:", T("POSITION")),
			("DEPARTMENT:", T("DEPARTMENT")), ("REFERENCE CODE:", T("REF"))));
		column.Item().Text("You are hereby required to explain in writing within forty-eight (48) hours from receipt of this notice " +
			"why no disciplinary action should be taken against you for the following:");
		column.Item().Text("A. OBSERVATION/CHARGE/VIOLATION").Bold();
		column.Item().PaddingLeft(10).Text(T("PROVISION"));
		column.Item().Text("IN POSSIBLE VIOLATION OF: ( ) COMPANY RULES (SPECIFY)").Bold();
		column.Item().PaddingLeft(10).Text(T("VIOLATION"));
		column.Item().Element(c => Fields(c, ("OFFENSE:", T("OFFENSE")), ("PENALTY OF ABOVE OFFENSE:", T("PENALTY"))));
		column.Item().Text("Failure to submit your written explanation within the period given shall be construed as a waiver of " +
			"your right to be heard, and the management shall decide on the matter based on the available records.");
		column.Item().PaddingTop(6).Text("DISCIPLINARY ACTION NOTICE").Bold();
		column.Item().Row(row =>
		{
			row.RelativeItem().Element(c => SignatureBlock(c, "RECEIVED BY:", EvrSignatureRole.Trainee, "Employee"));
			row.ConstantItem(20);
			row.RelativeItem().Element(c => SignatureBlock(c, "ISSUED BY:", EvrSignatureRole.Head, "Immediate Superior"));
		});
		column.Item().PaddingTop(6).Text("EMPLOYEE EXPLANATION").Bold();
		column.Item().MinHeight(60).Border(0.5f).Padding(4).Text(T("EXPLANATION"));
		column.Item().Text("The management has considered the explanation above, if any, together with the records of the case, " +
			"and imposes the penalty stated in this notice.");
		column.Item().Element(c => SignatureBlock(c, "Acknowledged by:", EvrSignatureRole.Trainee, "Employee"));
	}

	// ---- Page 2: Employee Violation Report ----

	private void ReportPage(ColumnDescriptor column)
	{
		column.Item().AlignCenter().Text("Employee Violation Report").Bold().FontSize(14);
		column.Item().Element(c => Fields(c, ("NAME:", T("NAME")), ("DATE:", T("DATE")), ("POSITION:", T("POSITION")),
			("DEPARTMENT:", T("DEPARTMENT")), ("REFERENCE CODE:", T("REF"))));
		column.Item().Element(c => Fields(c, ("VIOLATION:", T("VIOLATION")), ("SPECIFIC PROVISION:", T("PROVISION")),
			("DATE(S) COMMITTED:", T("DATECOMMITTED")), ("REMARKS:", T("REMARKS")), ("PENALTY TO BE IMPOSED:", T("PENALTY")),
			("JUSTIFICATION:", T("JUSTIFICATION"))));
		column.Item().PaddingTop(6).Row(row =>
		{
			row.RelativeItem().Element(c => SignatureBlock(c, "Prepared by:", EvrSignatureRole.Approver, "Human Resources (HR)"));
			row.ConstantItem(20);
			row.RelativeItem().Element(c => SignatureBlock(c, "Noted by:", EvrSignatureRole.Head, "Immediate Superior"));
		});
		column.Item().Text("I acknowledge that I have received and read this report and understand its contents.");
		column.Item().Text("I understand that a repetition of the same or a similar offense may result in a heavier penalty.");
		column.Item().Element(c => SignatureBlock(c, "Acknowledged and Accepted by:", EvrSignatureRole.Trainee, $"{T("NAME")} (Signature and Date)"));
		column.Item().PaddingTop(10).AlignCenter().Text("Human Resources Department").Bold();
	}

	private static void Fields(IContainer container, params (string Label, string Value)[] fields) =>
		container.Table(table =>
		{
			table.ColumnsDefinition(c => { c.ConstantColumn(160); c.RelativeColumn(); });
			foreach (var (label, value) in fields)
			{
				table.Cell().PaddingVertical(2).Text(label).Bold();
				table.Cell().PaddingVertical(2).Text(value);
			}
		});

	private void SignatureBlock(IContainer container, string label, string role, string caption) =>
		container.ShowEntire().Column(column =>
		{
			var signature = model.Signatures.FirstOrDefault(s => string.Equals(s.Role, role, StringComparison.OrdinalIgnoreCase));
			column.Item().Text(label).Bold();
			// A missing, empty or undecodable image is a blank line (never an error); SignatureImage caps it first.
			var image = SignatureImage.Decode(signature?.Image);
			if (image is not null) _images.Add(image);
			column.Item().Height(45).Width(150).AlignBottom().Element(c =>
			{
				if (image is not null) c.Image(image).FitArea();
			});
			column.Item().BorderTop(0.5f).PaddingTop(2).Text(signature?.SignerName ?? string.Empty);
			column.Item().Text(caption).FontSize(8);
			column.Item().Text("Date: " + SignedDate(signature)).FontSize(8);
		});

	internal static string SignedDate(EvrMemoSignature? signature) =>
		signature is null ? string.Empty : signature.SignedAt.ToString("MMMM dd, yyyy h:mm tt", Culture);
}
