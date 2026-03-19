using FluentValidation;
using SKCheckin.Application.Features.Events.DTOs;

namespace SKCheckin.Application.Features.Events.Validators;

public class CreateEventRequestValidator : AbstractValidator<CreateEventRequest>
{
    public CreateEventRequestValidator()
    {
        RuleFor(x => x.EventName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(2000);
        RuleFor(x => x.EventDate).GreaterThan(DateTime.MinValue);
        RuleFor(x => x.Venue).MaximumLength(500);
        RuleFor(x => x.VenueAddress).MaximumLength(1000);
        RuleFor(x => x.MaxCheckinPerGuest).GreaterThanOrEqualTo(1);
    }
}

public class UpdateEventRequestValidator : AbstractValidator<UpdateEventRequest>
{
    public UpdateEventRequestValidator()
    {
        RuleFor(x => x.EventName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.EventDate).GreaterThan(DateTime.MinValue);
        RuleFor(x => x.Venue).MaximumLength(500);
        RuleFor(x => x.MaxCheckinPerGuest).GreaterThanOrEqualTo(1);
    }
}
