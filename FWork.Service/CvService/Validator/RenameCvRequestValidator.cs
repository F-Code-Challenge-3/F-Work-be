using FluentValidation;

namespace FWork.Service.CvService.Validator;

public sealed class RenameCvRequestValidator : AbstractValidator<Request.RenameCvRequest>
{
    public RenameCvRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Tên CV là bắt buộc.")
            .Must(n => n is null || !n.Contains('\0')).WithMessage("Tên CV chứa ký tự không hợp lệ.")
            .Must(n => n is null || n.Trim().Length <= UploadCvRequestValidator.MaxNameLength)
                .WithMessage($"Tên CV tối đa {UploadCvRequestValidator.MaxNameLength} ký tự.");
    }
}
