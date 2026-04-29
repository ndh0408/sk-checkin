using FluentValidation;
using SKCheckin.Application.Features.Checkins.DTOs;

namespace SKCheckin.Application.Features.Checkins.Validators;

public class CheckinRequestValidator : AbstractValidator<CheckinRequest>
{
    public CheckinRequestValidator()
    {
        RuleFor(x => x.QrData).NotEmpty().WithMessage("QR data is required.");
        RuleFor(x => x.EventId).NotEmpty().WithMessage("Event ID is required.");
    }
}
