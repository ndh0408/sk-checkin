using FluentValidation;
using SKCheckin.Application.Features.Guests.DTOs;

namespace SKCheckin.Application.Features.Guests.Validators;

public class CreateGuestRequestValidator : AbstractValidator<CreateGuestRequest>
{
    public CreateGuestRequestValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.GuestGroup).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.GuestGroup));
        RuleFor(x => x.SeatNumber).MaximumLength(500).When(x => !string.IsNullOrEmpty(x.SeatNumber));
        RuleFor(x => x.Notes).MaximumLength(1000).When(x => !string.IsNullOrEmpty(x.Notes));
        RuleFor(x => x.SlotCount).GreaterThanOrEqualTo(1);
    }
}

public class UpdateGuestRequestValidator : AbstractValidator<UpdateGuestRequest>
{
    public UpdateGuestRequestValidator()
    {
        RuleFor(x => x.FullName).NotEmpty().MaximumLength(200);
        RuleFor(x => x.GuestGroup).MaximumLength(100).When(x => !string.IsNullOrEmpty(x.GuestGroup));
        RuleFor(x => x.SeatNumber).MaximumLength(500).When(x => !string.IsNullOrEmpty(x.SeatNumber));
        RuleFor(x => x.Notes).MaximumLength(1000).When(x => !string.IsNullOrEmpty(x.Notes));
        RuleFor(x => x.SlotCount).GreaterThanOrEqualTo(1);
    }
}

public class BulkCreateGuestRequestValidator : AbstractValidator<BulkCreateGuestRequest>
{
    public BulkCreateGuestRequestValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.NamesText).NotEmpty().MaximumLength(50000)
            .WithMessage("Danh sách tên không được để trống.");
        RuleFor(x => x.SlotCount).GreaterThanOrEqualTo(1);
    }
}

public class UpdateSeatRequestValidator : AbstractValidator<UpdateSeatRequest>
{
    public UpdateSeatRequestValidator()
    {
        RuleFor(x => x.GuestId).NotEmpty();
        RuleFor(x => x.SeatNumber).MaximumLength(500).When(x => !string.IsNullOrEmpty(x.SeatNumber));
    }
}
