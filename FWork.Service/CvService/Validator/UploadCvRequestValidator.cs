using FluentValidation;

namespace FWork.Service.CvService.Validator;

public sealed class UploadCvRequestValidator : AbstractValidator<Request.UploadCvRequest>
{
    public const int MaxFileSizeBytes = 5 * 1024 * 1024;
    public const int MaxNameLength = 100;

    public UploadCvRequestValidator()
    {
        RuleFor(x => x.Name)
            .Must(n => !string.IsNullOrWhiteSpace(n)).WithMessage("Tên CV là bắt buộc.")
            .Must(n => n is null || !n.Contains('\0')).WithMessage("Tên CV chứa ký tự không hợp lệ.")
            .Must(n => n is null || n.Trim().Length <= MaxNameLength)
                .WithMessage($"Tên CV tối đa {MaxNameLength} ký tự.");

        RuleFor(x => x.FileSize)
            .GreaterThan(0).WithMessage("File CV là bắt buộc.")
            .LessThanOrEqualTo(MaxFileSizeBytes).WithMessage("File CV tối đa 5 MB.");
    }
}
