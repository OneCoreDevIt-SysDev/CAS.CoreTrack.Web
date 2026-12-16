using FluentValidation;

namespace CAS.CoreTrack.Application.Features.Evr;

/// <summary>The request messages of the tracking API, in the old portal's wording (EvrEnrolmentService.cs, EvrCertificationService.cs).</summary>
public static class EvrMessages
{
	public const string ReasonRequired = "A reason is required.";
	public const string ReasonTooLong = "The reason is limited to 500 characters.";
	public const string RemarkEmpty = "The remark is empty.";
	public const string RemarkTooLong = "Remarks are limited to 2000 characters.";
	public const string EmployeeRequired = "Employee is required.";
	public const string RangeOrder = "The start date must be on or before the end date.";

	/// <summary>evr.Enrolments.Reason is NVARCHAR(1000).</summary>
	public const int MaxEnrolReasonLength = 1000;

	/// <summary>Extension and recompute reasons (old EvrEnrolmentService.cs:200, EvrCertificationService.cs:102).</summary>
	public const int MaxReasonLength = 500;

	/// <summary>evr.TraineeRemarks.Remark is NVARCHAR(2000) (old EvrEnrolmentService.cs:249).</summary>
	public const int MaxRemarkLength = 2000;
}

public sealed class EnrolEvrTraineeRequestValidator : AbstractValidator<EnrolEvrTraineeRequest>
{
	public EnrolEvrTraineeRequestValidator()
	{
		RuleFor(x => x.EmployeeId).GreaterThan(0).WithMessage(EvrMessages.EmployeeRequired);
		RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage(EvrMessages.ReasonRequired);
		RuleFor(x => x.Reason).Must(r => r is null || r.Trim().Length <= EvrMessages.MaxEnrolReasonLength)
			.WithMessage($"The reason is limited to {EvrMessages.MaxEnrolReasonLength} characters.");
	}
}

public sealed class ExcludeEvrTraineeRequestValidator : AbstractValidator<ExcludeEvrTraineeRequest>
{
	public ExcludeEvrTraineeRequestValidator()
	{
		// BR-EVR-008: removing from the Tracker needs a reason.
		RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage(EvrMessages.ReasonRequired);
		RuleFor(x => x.Reason).Must(r => r is null || r.Trim().Length <= EvrMessages.MaxEnrolReasonLength)
			.WithMessage($"The reason is limited to {EvrMessages.MaxEnrolReasonLength} characters.");
	}
}

public sealed class ExtendEvrTraineeRequestValidator : AbstractValidator<ExtendEvrTraineeRequest>
{
	public ExtendEvrTraineeRequestValidator()
	{
		RuleFor(x => x.Days).InclusiveBetween(1, EvrExtensionRules.MaxDays)
			.WithMessage($"Extend by 1 to {EvrExtensionRules.MaxDays} days.");
		RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage(EvrMessages.ReasonRequired);
		RuleFor(x => x.Reason).Must(r => r is null || r.Trim().Length <= EvrMessages.MaxReasonLength)
			.WithMessage(EvrMessages.ReasonTooLong);
	}
}

public sealed class AddEvrRemarkRequestValidator : AbstractValidator<AddEvrRemarkRequest>
{
	public AddEvrRemarkRequestValidator()
	{
		RuleFor(x => x.Remark).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage(EvrMessages.RemarkEmpty);
		RuleFor(x => x.Remark).Must(r => r is null || r.Trim().Length <= EvrMessages.MaxRemarkLength)
			.WithMessage(EvrMessages.RemarkTooLong);
	}
}

public sealed class RunEvrDetectionRequestValidator : AbstractValidator<RunEvrDetectionRequest>
{
	public RunEvrDetectionRequestValidator()
	{
		// BR-EVR-003 (detection overview step 1, old EvrDetectionService.cs:25).
		RuleFor(x => x).Must(x => x.RangeStart <= x.RangeEnd)
			.OverridePropertyName(nameof(RunEvrDetectionRequest.RangeEnd)).WithMessage(EvrMessages.RangeOrder);
	}
}

public sealed class RecomputeEvrCertificationRequestValidator : AbstractValidator<RecomputeEvrCertificationRequest>
{
	public RecomputeEvrCertificationRequestValidator()
	{
		RuleFor(x => x.Reason).Must(r => !string.IsNullOrWhiteSpace(r)).WithMessage(EvrMessages.ReasonRequired);
		RuleFor(x => x.Reason).Must(r => r is null || r.Trim().Length <= EvrMessages.MaxReasonLength)
			.WithMessage(EvrMessages.ReasonTooLong);
	}
}

/// <summary>
/// The column bounds of a new rule set's levels (evr.RuleLevels: SanctionName NVARCHAR(200), CertificationEffectText
/// NVARCHAR(1000)), so an over-long text is a 400 on its field, not a failed save. The rules themselves (levels 1-4,
/// increasing bounds, scores, effective date) are BR-EVR-006's <see cref="EvrRuleSetValidator"/>, run by the service
/// because it reads "today".
/// </summary>
public sealed class CreateEvrRuleSetRequestValidator : AbstractValidator<CreateEvrRuleSetRequest>
{
	public const int MaxSanctionNameLength = 200;
	public const int MaxCertificationEffectTextLength = 1000;

	public CreateEvrRuleSetRequestValidator()
	{
		RuleForEach(x => x.Levels).ChildRules(level =>
		{
			level.RuleFor(l => l.SanctionName).Must(s => s is null || s.Trim().Length <= MaxSanctionNameLength)
				.WithMessage($"The sanction name is limited to {MaxSanctionNameLength} characters.");
			level.RuleFor(l => l.CertificationEffectText).Must(s => s is null || s.Trim().Length <= MaxCertificationEffectTextLength)
				.WithMessage($"The certification effect text is limited to {MaxCertificationEffectTextLength} characters.");
		});
	}
}
