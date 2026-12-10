using FluentValidation;
using Leash.Core.Models.Dtos;
using Leash.Core.Models.Enums;
using Leash.Core.Security;

namespace Leash.Core.Validation;

/// <summary>
/// Messages are written for the person filling in the form, not for the
/// developer reading a log.
/// </summary>
public sealed class VetContactValidator : AbstractValidator<VetContactDto>
{
    public VetContactValidator()
    {
        RuleFor(v => v.Name).NotEmpty().WithMessage("Your vet's name is required")
            .MaximumLength(120);
        RuleFor(v => v.Phone).NotEmpty().WithMessage("Your vet's phone number is required")
            .MaximumLength(40);
    }
}

public sealed class PetInputValidator : AbstractValidator<PetInputRequest>
{
    public PetInputValidator()
    {
        RuleFor(p => p.Name).NotEmpty().WithMessage("Give your pet a name")
            .MaximumLength(80);

        RuleFor(p => p.Species)
            .Must(Species.IsValid).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Species must be one of: {string.Join(", ", Species.All)}");

        RuleFor(p => p.Sex)
            .Must(PetSex.IsValid).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Sex must be one of: {string.Join(", ", PetSex.All)}");

        // Breed and photo are required, as the add-pet form has always asked
        // (VALIDATION_PLAN.md V2, decided 2026-12-08): the API holds the rule
        // so the mobile app gets it without copying the web's.
        RuleFor(p => p.Breed).NotEmpty().WithMessage(BreedRequired).MaximumLength(120);
        RuleFor(p => p.PhotoUrl).NotEmpty().WithMessage(PhotoRequired)
            .Must(OwnImages.IsAllowed).WithErrorCode(IssueCodes.InvalidFormat).WithMessage(OwnImages.Message);
        RuleFor(p => p.BehaviorNotes).NotNull().MaximumLength(4000);
        RuleFor(p => p.FeedingInstructions).NotNull().MaximumLength(4000);

        // A pet born tomorrow is a typo, and a pet born in 1900 is a different
        // typo. Both are worth catching at the boundary rather than showing a
        // life stage of "senior" for a puppy.
        RuleFor(p => p.Dob)
            .Must(BeAPlausibleBirthday).WithErrorCode(IssueCodes.OutOfRange)
            .WithMessage("Date of birth must be in the past, and within the last 50 years");

        RuleFor(p => p.WeightLbs).InclusiveBetween(MinWeightLbs, MaxWeightLbs)
            .WithMessage(WeightMessage);

        RuleFor(p => p.Allergies).NotNull();
        RuleFor(p => p.Medications).NotNull();
        RuleForEach(p => p.Allergies).NotEmpty().WithMessage("An allergy cannot be blank")
            .MaximumLength(120);
        RuleForEach(p => p.Medications).NotEmpty().MaximumLength(200);

        RuleFor(p => p.VetContact).NotNull().SetValidator(new VetContactValidator()!);
    }

    internal const string BreedRequired = "Add a breed (or “Mixed”).";
    internal const string PhotoRequired = "Pick a photo.";

    /// <summary>
    /// Whole pounds, more than nothing. The add-pet form's "greater than 0";
    /// the column is an integer, so a decimal is refused at binding with
    /// <c>invalid_type</c> before this rule runs. The guest form keeps 0–400
    /// (<see cref="GuestPetValidator"/>), as its form does.
    /// </summary>
    internal const int MinWeightLbs = 1;
    internal const int MaxWeightLbs = 400;
    internal const string WeightMessage = "Weight must be between 1 and 400 lb";

    internal static bool BeAPlausibleBirthday(DateOnly dob)
    {
        var today = DateOnly.FromDateTime(Persistence.Ids.Now().UtcDateTime);
        return dob <= today && dob >= today.AddYears(-50);
    }
}

/// <summary>
/// The patch. Every rule is conditional on the property having been sent, so
/// <c>{ "weightLbs": 70 }</c> is not failed for the twelve fields it omits.
///
/// There is no <c>ownerId</c> rule here because there is no <c>ownerId</c>
/// property — the transfer backdoor is closed by the type, not by a check. A
/// client still sending one gets a 400 from the strict-binding rule below rather
/// than having it silently ignored, which is the version that lets a stale
/// client go on believing it works.
/// </summary>
public sealed class PetPatchValidator : AbstractValidator<PetPatchRequest>
{
    public PetPatchValidator()
    {
        RuleFor(p => p.Name!).NotEmpty().WithMessage("Give your pet a name")
            .MaximumLength(80)
            .When(p => p.Name is not null);

        RuleFor(p => p.Species!)
            .Must(Species.IsValid).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Species must be one of: {string.Join(", ", Species.All)}")
            .When(p => p.Species is not null);

        RuleFor(p => p.Sex!)
            .Must(PetSex.IsValid).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Sex must be one of: {string.Join(", ", PetSex.All)}")
            .When(p => p.Sex is not null);

        // Sent means set, so sent blank is refused as on create; omitted still
        // means "leave it as it is", which is what keeps an older pet with no
        // breed editable.
        RuleFor(p => p.Breed!).NotEmpty().WithMessage(PetInputValidator.BreedRequired)
            .MaximumLength(120).When(p => p.Breed is not null);
        RuleFor(p => p.PhotoUrl!).NotEmpty().WithMessage(PetInputValidator.PhotoRequired)
            .Must(OwnImages.IsAllowed).WithErrorCode(IssueCodes.InvalidFormat).WithMessage(OwnImages.Message)
            .When(p => p.PhotoUrl is not null);
        RuleFor(p => p.BehaviorNotes!).MaximumLength(4000).When(p => p.BehaviorNotes is not null);
        RuleFor(p => p.FeedingInstructions!).MaximumLength(4000)
            .When(p => p.FeedingInstructions is not null);

        RuleFor(p => p.Dob!.Value)
            .Must(PetInputValidator.BeAPlausibleBirthday).WithErrorCode(IssueCodes.OutOfRange)
            .WithMessage("Date of birth must be in the past, and within the last 50 years")
            .OverridePropertyName("Dob")
            .When(p => p.Dob is not null);

        // OverridePropertyName: `.Value` on a nullable would otherwise report
        // the path as "weightLbs.value", which no form field is called.
        RuleFor(p => p.WeightLbs!.Value)
            .InclusiveBetween(PetInputValidator.MinWeightLbs, PetInputValidator.MaxWeightLbs)
            .WithMessage(PetInputValidator.WeightMessage)
            .OverridePropertyName("WeightLbs")
            .When(p => p.WeightLbs is not null);

        RuleForEach(p => p.Allergies!).NotEmpty().WithMessage("An allergy cannot be blank")
            .MaximumLength(120)
            .When(p => p.Allergies is not null);

        RuleForEach(p => p.Medications!).NotEmpty().MaximumLength(200)
            .When(p => p.Medications is not null);

        RuleFor(p => p.VetContact!).SetValidator(new VetContactValidator())
            .When(p => p.VetContact is not null);
    }
}

/// <summary>
/// A health record.
///
/// Note what is <b>not</b> validated: the author and the vet profile. They are
/// not on the request at all — the server stamps both from the authenticated
/// caller and from the access check that granted the write. See
/// <see cref="Services.MedicalRecordService"/>.
/// </summary>
public sealed class MedicalRecordValidator : AbstractValidator<MedicalRecordRequest>
{
    public MedicalRecordValidator()
    {
        RuleFor(r => r.Type)
            .Must(MedicalRecordTypes.IsValid).WithErrorCode(IssueCodes.InvalidChoice)
            .WithMessage($"Type must be one of: {string.Join(", ", MedicalRecordTypes.All)}");

        RuleFor(r => r.Title).NotEmpty().WithMessage("Give this entry a title")
            .MaximumLength(200);

        RuleFor(r => r.Details!).MaximumLength(8000).When(r => r.Details is not null);
        RuleFor(r => r.MedicationName!).MaximumLength(200).When(r => r.MedicationName is not null);
        RuleFor(r => r.Dosage!).MaximumLength(400).When(r => r.Dosage is not null);

        RuleFor(r => r.RefillsLeft!.Value)
            .GreaterThanOrEqualTo(0).WithMessage("Refills cannot be negative")
            .When(r => r.RefillsLeft is not null);

        RuleForEach(r => r.ProductSlugs!).NotEmpty().MaximumLength(200)
            .When(r => r.ProductSlugs is not null);

        // A prescription that expires before it was written authorises nothing
        // and is almost certainly a mistyped year. Only checked for
        // prescriptions: a vaccination's nextDueAt is legitimately years out and
        // an expiry is meaningless on a weight entry.
        RuleFor(r => r)
            .Must(r => r.ExpiresAt is null || r.ExpiresAt > r.OccurredAt)
            .WithName("expiresAt")
            .WithMessage("A prescription cannot expire before it was written")
            .When(r => r.Type == MedicalRecordTypes.Prescription);
    }
}
