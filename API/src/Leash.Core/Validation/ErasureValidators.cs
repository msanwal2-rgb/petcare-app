using FluentValidation;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;

namespace Leash.Core.Validation;

public sealed class ErasureRequestValidator : AbstractValidator<ErasureRequest>
{
    public ErasureRequestValidator()
    {
        RuleFor(r => r.When).Must(ErasureWhen.IsValid).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Choose when: \"{ErasureWhen.Now}\" or \"{ErasureWhen.InSevenDays}\".");
        RuleFor(r => r.Password!).MaximumLength(200).When(r => r.Password is not null);
    }
}

public sealed class CancelErasureRequestValidator : AbstractValidator<CancelErasureRequest>
{
    public CancelErasureRequestValidator()
    {
        RuleFor(r => r.Token).NotEmpty().MaximumLength(200);
    }
}

public sealed class AdminErasureRequestValidator : AbstractValidator<AdminErasureRequest>
{
    public AdminErasureRequestValidator()
    {
        // Accountability, not a case file: say why, without the person's details.
        RuleFor(r => r.Reason!).MaximumLength(500).When(r => r.Reason is not null);
    }
}
