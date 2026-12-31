using FluentValidation;

namespace FWork.Service.VerificationService.Validator;

public sealed class SubmitIdentityRequestValidator : AbstractValidator<Request.SubmitIdentityRequest>
{
    public SubmitIdentityRequestValidator()
    {
        RuleFor(x => x.DocumentNumber)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Nhập số giấy tờ mẫu.")
            .Must(number => number.StartsWith("TEST-", StringComparison.Ordinal))
                .WithMessage("Chỉ nhận số giấy tờ mẫu bắt đầu bằng TEST-, không nhập giấy tờ thật.")
            .MaximumLength(30).WithMessage("Số giấy tờ mẫu tối đa 30 ký tự.");
    }
}
