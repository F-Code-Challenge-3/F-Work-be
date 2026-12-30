using FluentValidation;
using FWork.Repository.Entities;
using FWork.Repository.Enum;

namespace FWork.Service.JobService.Validator;

public sealed class SaveDraftJobValidator : AbstractValidator<Request.UpsertJobRequest>
{
    public SaveDraftJobValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Tiêu đề tin là bắt buộc.")
            .MaximumLength(150).WithMessage("Tiêu đề tối đa 150 ký tự.");

        RuleFor(x => x.Description)
            .MaximumLength(5000).WithMessage("Mô tả công việc tối đa 5000 ký tự.");

        RuleFor(x => x.Skills)
            .Must(s => s is null || s.Count <= 20).WithMessage("Tối đa 20 kỹ năng.");

        RuleForEach(x => x.Skills)
            .MaximumLength(50).WithMessage("Mỗi kỹ năng tối đa 50 ký tự.")
            .When(x => x.Skills is not null);

        RuleFor(x => x.Requirements)
            .Must(r => r is null || r.Count <= 20).WithMessage("Tối đa 20 dòng yêu cầu.");

        RuleForEach(x => x.Requirements)
            .NotNull().WithMessage("Yêu cầu không hợp lệ.")
            .ChildRules(req =>
            {
                req.RuleFor(r => r.Content)
                    .MaximumLength(300).WithMessage("Mỗi dòng yêu cầu tối đa 300 ký tự.");
            })
            .When(x => x.Requirements is not null);

        RuleFor(x => x.WorkSchedule)
            .MaximumLength(200).WithMessage("Thời gian làm việc tối đa 200 ký tự.");

        RuleFor(x => x.EmploymentType)
            .IsInEnum().WithMessage("Loại hình công việc không hợp lệ.")
            .When(x => x.EmploymentType.HasValue);

        RuleFor(x => x.WorkMode)
            .IsInEnum().WithMessage("Hình thức làm việc không hợp lệ.")
            .When(x => x.WorkMode.HasValue);

        RuleFor(x => x.Location)
            .MaximumLength(200).WithMessage("Địa điểm tối đa 200 ký tự.");
    }
}

public sealed class SubmitJobValidator : AbstractValidator<Job>
{
    public SubmitJobValidator()
    {
        RuleFor(x => x.Title)
            .NotEmpty().WithMessage("Tiêu đề tin là bắt buộc.")
            .MaximumLength(150).WithMessage("Tiêu đề tối đa 150 ký tự.");

        RuleFor(x => x.Description)
            .NotEmpty().WithMessage("Mô tả công việc là bắt buộc.")
            .MaximumLength(5000).WithMessage("Mô tả công việc tối đa 5000 ký tự.");

        RuleFor(x => x.Skills)
            .Must(s => s is { Length: >= 1 }).WithMessage("Cần ít nhất một kỹ năng.")
            .Must(s => s is null || s.Length <= 20).WithMessage("Tối đa 20 kỹ năng.");

        RuleForEach(x => x.Skills)
            .NotEmpty().WithMessage("Kỹ năng không được để trống.")
            .MaximumLength(50).WithMessage("Mỗi kỹ năng tối đa 50 ký tự.");

        RuleFor(x => x.Requirements)
            .Must(r => r is { Count: >= 1 }).WithMessage("Cần ít nhất một dòng yêu cầu.")
            .Must(r => r is null || r.Count <= 20).WithMessage("Tối đa 20 dòng yêu cầu.");

        RuleForEach(x => x.Requirements)
            .NotNull().WithMessage("Yêu cầu không hợp lệ.")
            .ChildRules(req =>
            {
                req.RuleFor(r => r.Content)
                    .NotEmpty().WithMessage("Nội dung yêu cầu không được để trống.")
                    .MaximumLength(300).WithMessage("Mỗi dòng yêu cầu tối đa 300 ký tự.");
            });

        RuleFor(x => x.WorkSchedule)
            .NotEmpty().WithMessage("Thời gian làm việc là bắt buộc.")
            .MaximumLength(200).WithMessage("Thời gian làm việc tối đa 200 ký tự.");

        RuleFor(x => x.EmploymentType)
            .NotNull().WithMessage("Loại hình công việc là bắt buộc.")
            .IsInEnum().WithMessage("Loại hình công việc không hợp lệ.");

        RuleFor(x => x.WorkMode)
            .NotNull().WithMessage("Hình thức làm việc là bắt buộc.")
            .IsInEnum().WithMessage("Hình thức làm việc không hợp lệ.");

        RuleFor(x => x.Location)
            .NotEmpty().WithMessage("Địa điểm là bắt buộc với hình thức ONSITE hoặc HYBRID.")
            .When(x => x.WorkMode is WorkMode.ONSITE or WorkMode.HYBRID);

        RuleFor(x => x.Location)
            .MaximumLength(200).WithMessage("Địa điểm tối đa 200 ký tự.");

        RuleFor(x => x.SalaryMin)
            .NotNull().WithMessage("Vui lòng nhập mức lương tối thiểu hoặc chọn Thỏa thuận.")
            .GreaterThan(0).WithMessage("Lương tối thiểu phải lớn hơn 0.")
            .When(x => !x.IsSalaryNegotiable);

        RuleFor(x => x.SalaryMax)
            .NotNull().WithMessage("Vui lòng nhập mức lương tối đa hoặc chọn Thỏa thuận.")
            .GreaterThan(0).WithMessage("Lương tối đa phải lớn hơn 0.")
            .GreaterThanOrEqualTo(x => x.SalaryMin ?? 0).WithMessage("Lương tối đa phải lớn hơn hoặc bằng lương tối thiểu.")
            .When(x => !x.IsSalaryNegotiable);

        RuleFor(x => x.Deadline)
            .NotNull().WithMessage("Hạn nộp hồ sơ là bắt buộc.")
            .Must(d => d!.Value > DateTimeOffset.UtcNow)
                .When(x => x.Deadline.HasValue, ApplyConditionTo.CurrentValidator)
                .WithMessage("Hạn nộp hồ sơ phải ở tương lai.");
    }
}

public sealed class RejectJobRequestValidator : AbstractValidator<Request.RejectJobRequest>
{
    public RejectJobRequestValidator()
    {
        RuleFor(x => x.Reason)
            .NotEmpty().WithMessage("Lý do từ chối là bắt buộc.")
            .MaximumLength(500).WithMessage("Lý do từ chối tối đa 500 ký tự.");
    }
}
