using CAS.CoreTrack.Application.Features.Scorecards;
using FluentValidation;

namespace CAS.CoreTrack.Application.Features.Evr;

// The 400s of the report lifecycle and signing requests (Plan 09 Task 2c), in the old portal's wording. Validators never
// query the database; the services repeat the signature, reason and id checks so a direct call is held to them too.

internal static class EvrRequestRules
{
	public static void Reason<T>(IRuleBuilder<T, string?> rule) =>
		rule.Must(r => EvrSigningRules.ReasonError(r) is null).WithMessage((_, r) => EvrSigningRules.ReasonError(r));

	public static void Ids<T>(IRuleBuilder<T, IReadOnlyList<int>?> rule, string verb, int max = EvrReportMessages.MaxBulk) =>
		rule.Must(ids => ids is { Count: > 0 }).WithMessage(EvrReportMessages.SelectAtLeastOne(verb))
			.Must(ids => ids is null || ids.Distinct().Count() <= max)
			.WithMessage(max == EvrReportMessages.MaxBulk ? EvrReportMessages.AtMost(verb) : $"Select between 1 and {max} EVRs.");

	/// <summary>R38 (SEC M2): parsed once (Must + WithMessage parsed twice), keyed on the property as before.</summary>
	public static void Cc<T>(IRuleBuilder<T, IReadOnlyList<string>?> rule) =>
		rule.Custom((cc, context) =>
		{
			if (EvrCcEmails.Parse(cc).Error is { } error) context.AddFailure(error);
		});
}

public sealed class EvrReasonRequestValidator : AbstractValidator<EvrReasonRequest>
{
	public EvrReasonRequestValidator() => EvrRequestRules.Reason(RuleFor(x => x.Reason));
}

public sealed class AddEvrNoteRequestValidator : AbstractValidator<AddEvrNoteRequest>
{
	public AddEvrNoteRequestValidator()
	{
		RuleFor(x => x.Note).Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage(EvrReportMessages.NoteEmpty);
		RuleFor(x => x.Note).Must(n => n is null || n.Trim().Length <= EvrReportMessages.MaxNoteLength).WithMessage(EvrReportMessages.NoteTooLong);
	}
}

public sealed class CreateManualEvrRequestValidator : AbstractValidator<CreateManualEvrRequest>
{
	public CreateManualEvrRequestValidator()
	{
		RuleFor(x => x.EnrolmentId).GreaterThan(0).WithMessage("Choose a trainee.");
		RuleFor(x => x.Level).InclusiveBetween(1, 4).WithMessage(EvrReportMessages.ManualLevel);
		RuleFor(x => x.Justification).Must(j => !string.IsNullOrWhiteSpace(j)).WithMessage(EvrReportMessages.JustificationRequired);
		RuleFor(x => x.Justification).Must(j => j is null || j.Trim().Length <= EvrReportMessages.MaxJustificationLength)
			.WithMessage(EvrReportMessages.JustificationTooLong);
		RuleFor(x => x.SanctionOverride).Must(s => s is null || s.Trim().Length <= EvrReportMessages.MaxSanctionLength)
			.WithMessage(EvrReportMessages.SanctionTooLong);
	}
}

public sealed class OverrideEvrRequestValidator : AbstractValidator<OverrideEvrRequest>
{
	public OverrideEvrRequestValidator()
	{
		RuleFor(x => x).Must(r =>
				(r.SanctionOverride?.Trim().Length ?? 0) <= EvrReportMessages.MaxSanctionLength
				&& (r.PolicyBasisOverride?.Trim().Length ?? 0) <= EvrReportMessages.MaxPolicyBasisLength
				&& (r.Reason?.Trim().Length ?? 0) <= EvrReportMessages.MaxOverrideReasonLength)
			.WithName("override").WithMessage(EvrReportMessages.OverrideTooLong);
	}
}

public sealed class ApproveEvrRequestValidator : AbstractValidator<ApproveEvrRequest>
{
	public ApproveEvrRequestValidator() => ScorecardRules.Signature(RuleFor(x => x.Signature), Common.Records.SignatureImage.EmptyMessage);
}

public sealed class ApproveManyEvrRequestValidator : AbstractValidator<ApproveManyEvrRequest>
{
	public ApproveManyEvrRequestValidator()
	{
		EvrRequestRules.Ids(RuleFor(x => x.Ids), "approve");
		ScorecardRules.Signature(RuleFor(x => x.Signature), Common.Records.SignatureImage.EmptyMessage);
	}
}

public sealed class SignEvrRequestValidator : AbstractValidator<SignEvrRequest>
{
	public SignEvrRequestValidator()
	{
		ScorecardRules.Signature(RuleFor(x => x.Signature), Common.Records.SignatureImage.EmptyMessage);
		RuleFor(x => x.Explanation).Must(e => EvrSigningRules.ExplanationError(e) is null)
			.WithMessage((_, e) => EvrSigningRules.ExplanationError(e));
	}
}

public sealed class TeamSignManyEvrRequestValidator : AbstractValidator<TeamSignManyEvrRequest>
{
	public TeamSignManyEvrRequestValidator()
	{
		EvrRequestRules.Ids(RuleFor(x => x.Ids), "sign");
		ScorecardRules.Signature(RuleFor(x => x.Signature), Common.Records.SignatureImage.EmptyMessage);
	}
}

public sealed class TeamCancelManyEvrRequestValidator : AbstractValidator<TeamCancelManyEvrRequest>
{
	public TeamCancelManyEvrRequestValidator()
	{
		EvrRequestRules.Ids(RuleFor(x => x.Ids), "cancel");
		EvrRequestRules.Reason(RuleFor(x => x.Reason));
	}
}

public sealed class SendEvrForSigningRequestValidator : AbstractValidator<SendEvrForSigningRequest>
{
	public SendEvrForSigningRequestValidator() => EvrRequestRules.Cc(RuleFor(x => x.CcEmails));
}

public sealed class SendManyEvrForSigningRequestValidator : AbstractValidator<SendManyEvrForSigningRequest>
{
	public SendManyEvrForSigningRequestValidator()
	{
		EvrRequestRules.Ids(RuleFor(x => x.Ids), "send");
		EvrRequestRules.Cc(RuleFor(x => x.CcEmails));
	}
}

public sealed class EvrSigningPreviewRequestValidator : AbstractValidator<EvrSigningPreviewRequest>
{
	public EvrSigningPreviewRequestValidator() => EvrRequestRules.Ids(RuleFor(x => x.Ids), "preview", EvrReportMessages.MaxPreview);
}
