using FluentValidation;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;

namespace Leash.Core.Validation;

public sealed class CreatePrivacyRequestValidator : AbstractValidator<CreatePrivacyRequest>
{
    public CreatePrivacyRequestValidator()
    {
        RuleFor(r => r.Type).Must(t => PrivacyRequestTypes.SelfService.Contains(t)).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage("Choose what you're asking for: access, portability, rectification, restriction or objection.");
        // Staff need to know what is wrong, what to stop, or what to stop using it for.
        RuleFor(r => r.Details).NotEmpty().WithMessage("Tell us what you'd like us to do.")
            .When(r => !PrivacyRequestTypes.IsExport(r.Type));
        RuleFor(r => r.Details!).MaximumLength(4000).When(r => r.Details is not null);
        RuleFor(r => r.Password!).MaximumLength(200).When(r => r.Password is not null);
    }
}

public sealed class ChangeEmailRequestValidator : AbstractValidator<ChangeEmailRequest>
{
    public ChangeEmailRequestValidator()
    {
        RuleFor(r => r.NewEmail).NotEmpty().MaximumLength(254)
            .EmailAddress().WithMessage("Enter a valid email.");
        RuleFor(r => r.Password!).MaximumLength(200).When(r => r.Password is not null);
    }
}

public sealed class ConfirmEmailRequestValidator : AbstractValidator<ConfirmEmailRequest>
{
    public ConfirmEmailRequestValidator() => RuleFor(r => r.Token).NotEmpty().MaximumLength(200);
}

public sealed class AdminCreatePrivacyRequestValidator : AbstractValidator<AdminCreatePrivacyRequest>
{
    public AdminCreatePrivacyRequestValidator()
    {
        RuleFor(r => r.Type).Must(t => PrivacyRequestTypes.All.Contains(t)).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Type must be one of: {string.Join(", ", PrivacyRequestTypes.All)}.");
        RuleFor(r => r.Channel).Must(c => PrivacyChannels.Staff.Contains(c)).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Channel must be one of: {string.Join(", ", PrivacyChannels.Staff)}.");
        // Somebody to answer: an account, an address, or both.
        RuleFor(r => r.ContactEmail).NotEmpty().When(r => string.IsNullOrEmpty(r.UserId))
            .WithMessage("Give the account, or the address to answer.");
        RuleFor(r => r.ContactEmail!).MaximumLength(254).EmailAddress().WithMessage("Enter a valid email.")
            .When(r => !string.IsNullOrEmpty(r.ContactEmail));
        RuleFor(r => r.UserId!).MaximumLength(100).When(r => r.UserId is not null);
        RuleFor(r => r.Details!).MaximumLength(4000).When(r => r.Details is not null);
    }
}

public sealed class AdminPrivacyActionRequestValidator : AbstractValidator<AdminPrivacyActionRequest>
{
    public static readonly string[] Actions =
        ["verify_identity", "identity_failed", "assign", "extend", "complete", "refuse", "lift_restriction"];

    public AdminPrivacyActionRequestValidator()
    {
        RuleFor(r => r.Action).Must(a => Actions.Contains(a)).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Action must be one of: {string.Join(", ", Actions)}.");
        RuleFor(r => r.Reason!).MaximumLength(1000).When(r => r.Reason is not null);
        RuleFor(r => r.Outcome!).MaximumLength(2000).When(r => r.Outcome is not null);
        RuleFor(r => r.Purpose!).Must(p => ObjectablePurposes.All.Contains(p)).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Purpose must be one of: {string.Join(", ", ObjectablePurposes.All)}.")
            .When(r => r.Purpose is not null);
    }
}
