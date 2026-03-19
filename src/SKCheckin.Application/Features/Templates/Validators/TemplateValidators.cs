using FluentValidation;
using SKCheckin.Application.Features.Templates.DTOs;

namespace SKCheckin.Application.Features.Templates.Validators;

public class UploadTemplateRequestValidator : AbstractValidator<UploadTemplateRequest>
{
    public UploadTemplateRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().MaximumLength(200);
        RuleFor(x => x.Description).MaximumLength(2000);
    }
}

public class SaveMappingsRequestValidator : AbstractValidator<SaveMappingsRequest>
{
    public SaveMappingsRequestValidator()
    {
        RuleFor(x => x.TemplateId).NotEmpty();
        RuleFor(x => x.Mappings).NotNull();
        RuleForEach(x => x.Mappings).ChildRules(mapping =>
        {
            mapping.RuleFor(m => m.FieldKey).NotEmpty().MaximumLength(100);
            mapping.RuleFor(m => m.MappingMode).IsInEnum();
            mapping.RuleFor(m => m.FontSize).GreaterThan(0).When(m => m.FontSize.HasValue);
            mapping.RuleFor(m => m.Opacity).InclusiveBetween(0, 1).When(m => m.Opacity.HasValue);
            mapping.RuleFor(m => m.ZIndex).GreaterThanOrEqualTo(0).When(m => m.ZIndex.HasValue);
        });
    }
}
