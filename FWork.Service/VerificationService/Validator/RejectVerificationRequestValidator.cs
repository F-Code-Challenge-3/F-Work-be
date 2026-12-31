using FluentValidation;

namespace FWork.Service.VerificationService.Validator;

public sealed class RejectVerificationRequestValidator : AbstractValidator<Request.RejectVerificationRequest>
{
    public RejectVerificationRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Lý do từ chối là bắt buộc.")
            .MaximumLength(500).WithMessage("Lý do từ chối tối đa 500 ký tự.");
    }
}
