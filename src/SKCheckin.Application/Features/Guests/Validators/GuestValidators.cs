using FluentValidation;
using SKCheckin.Application.Features.Guests.DTOs;

namespace SKCheckin.Application.Features.Guests.Validators;

public class CreateGuestRequestValidator : AbstractValidator<CreateGuestRequest>
{
    public CreateGuestRequestValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Email).EmailAddress().When(x => !string.IsNullOrEmpty(x.Email));
        RuleFor(x => x.Phone).MaximumLength(20);
        RuleFor(x => x.Company).MaximumLength(200);
        RuleFor(x => x.SlotCount).GreaterThanOrEqualTo(1);
        RuleFor(x => x.CompanionCount).GreaterThanOrEqualTo(0);
    }
}
