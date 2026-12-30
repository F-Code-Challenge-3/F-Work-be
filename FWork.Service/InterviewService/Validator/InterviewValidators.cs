using FluentValidation;
using FWork.Repository.Enum;
using FWork.Service.Common;

namespace FWork.Service.InterviewService.Validator;

public sealed class ScheduleInterviewRequestValidator : AbstractValidator<Request.ScheduleInterviewRequest>
{
    public ScheduleInterviewRequestValidator()
    {
        RuleFor(x => x.StartsAt)
            .NotNull().WithMessage("Thời gian phỏng vấn là bắt buộc.")
            .Must(s => s!.Value > DateTimeOffset.UtcNow)
                .When(x => x.StartsAt.HasValue, ApplyConditionTo.CurrentValidator)
                .WithMessage("Thời gian phỏng vấn phải ở tương lai.");

        RuleFor(x => x.Mode)
            .NotNull().WithMessage("Hình thức phỏng vấn là bắt buộc.")
            .IsInEnum().WithMessage("Hình thức phỏng vấn không hợp lệ.");

        RuleFor(x => x.Location)
            .NotEmpty().WithMessage("Địa điểm hoặc link phỏng vấn là bắt buộc.")
            .MaximumLength(300).WithMessage("Địa điểm hoặc link tối đa 300 ký tự.")
            .Must(ValidationHelper.IsValidHttpUrl)
            .When(x => x.Mode == InterviewMode.ONLINE, ApplyConditionTo.CurrentValidator)
            .WithMessage("Link phỏng vấn online phải bắt đầu bằng https:// hoặc http://.");

        RuleFor(x => x.Note)
            .MaximumLength(1000).WithMessage("Lời nhắn tối đa 1000 ký tự.");
    }
}

public sealed class FeedbackRequestValidator : AbstractValidator<Request.FeedbackRequest>
{
    public FeedbackRequestValidator()
    {
        RuleFor(x => x.Feedback)
            .MaximumLength(2000).WithMessage("Nhận xét nội bộ tối đa 2000 ký tự.");
    }
}

public sealed class RequestRescheduleRequestValidator : AbstractValidator<Request.RequestRescheduleRequest>
{
    public RequestRescheduleRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Lý do xin đổi lịch là bắt buộc.")
            .MaximumLength(500).WithMessage("Lý do xin đổi lịch tối đa 500 ký tự.");
    }
}
