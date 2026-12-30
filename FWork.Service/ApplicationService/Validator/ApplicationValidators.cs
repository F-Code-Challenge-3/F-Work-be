using FluentValidation;

namespace FWork.Service.ApplicationService.Validator;

public sealed class WithdrawRequestValidator : AbstractValidator<Request.WithdrawRequest>
{
    public WithdrawRequestValidator()
    {
        RuleFor(x => x.Reason)
            .MaximumLength(500).WithMessage("Lý do rút hồ sơ tối đa 500 ký tự.");
    }
}

public sealed class RejectApplicationRequestValidator : AbstractValidator<Request.RejectApplicationRequest>
{
    public RejectApplicationRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Lý do từ chối là bắt buộc.")
            .MaximumLength(500).WithMessage("Lý do từ chối tối đa 500 ký tự.");
    }
}

public sealed class UpdateInternalNoteRequestValidator : AbstractValidator<Request.UpdateInternalNoteRequest>
{
    public UpdateInternalNoteRequestValidator()
    {
        RuleFor(x => x.Note)
            .MaximumLength(2000).WithMessage("Ghi chú nội bộ tối đa 2000 ký tự.");
    }
}

public sealed class SendOfferRequestValidator : AbstractValidator<Request.SendOfferRequest>
{
    public SendOfferRequestValidator()
    {
        RuleFor(x => x.Salary)
            .NotNull().WithMessage("Mức lương đề nghị là bắt buộc.")
            .GreaterThan(0).WithMessage("Mức lương đề nghị phải lớn hơn 0.");

        RuleFor(x => x.StartDate)
            .NotNull().WithMessage("Ngày bắt đầu làm việc là bắt buộc.")
            .Must(d => d!.Value >= DateOnly.FromDateTime(DateTime.UtcNow.AddHours(7)))
                .When(x => x.StartDate.HasValue, ApplyConditionTo.CurrentValidator)
                .WithMessage("Ngày bắt đầu không được ở quá khứ.");

        RuleFor(x => x.RespondBy)
            .NotNull().WithMessage("Hạn phản hồi là bắt buộc.")
            .Must(r => r!.Value > DateTimeOffset.UtcNow)
                .When(x => x.RespondBy.HasValue, ApplyConditionTo.CurrentValidator)
                .WithMessage("Hạn phản hồi phải ở tương lai.");

        RuleFor(x => x.Message)
            .MaximumLength(1000).WithMessage("Lời nhắn tối đa 1000 ký tự.");
    }
}

public sealed class WithdrawOfferRequestValidator : AbstractValidator<Request.WithdrawOfferRequest>
{
    public WithdrawOfferRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Lý do rút đề nghị là bắt buộc.")
            .MaximumLength(500).WithMessage("Lý do rút đề nghị tối đa 500 ký tự.");
    }
}

public sealed class DeclineOfferRequestValidator : AbstractValidator<Request.DeclineOfferRequest>
{
    public DeclineOfferRequestValidator()
    {
        RuleFor(x => x.Reason)
            .MaximumLength(500).WithMessage("Lý do từ chối đề nghị tối đa 500 ký tự.");
    }
}
