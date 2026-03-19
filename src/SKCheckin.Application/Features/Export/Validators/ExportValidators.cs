using FluentValidation;
using SKCheckin.Application.Features.Export.DTOs;

namespace SKCheckin.Application.Features.Export.Validators;

public class ExportRequestValidator : AbstractValidator<ExportRequest>
{
    public ExportRequestValidator()
    {
        RuleFor(x => x.EventId).NotEmpty();
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.Format).IsInEnum();
        RuleFor(x => x.FileNamePattern).MaximumLength(500);
    }
}
