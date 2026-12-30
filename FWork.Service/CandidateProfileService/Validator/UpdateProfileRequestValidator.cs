using System.Text.RegularExpressions;
using FluentValidation;
using FWork.Service.Common;

namespace FWork.Service.CandidateProfileService.Validator;

public sealed partial class UpdateProfileRequestValidator : AbstractValidator<Request.UpdateProfileRequest>
{
    [GeneratedRegex(@"^0\d{9,10}$")]
    private static partial Regex PhoneRegex();

    public UpdateProfileRequestValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Họ tên là bắt buộc.")
            .MaximumLength(100).WithMessage("Họ tên tối đa 100 ký tự.");

        RuleFor(x => x.Phone)
            .Must(p => string.IsNullOrEmpty(p) || PhoneRegex().IsMatch(p))
            .WithMessage("Số điện thoại gồm 10 hoặc 11 chữ số, bắt đầu bằng 0.");

        RuleFor(x => x.About)
            .MaximumLength(2000).WithMessage("Giới thiệu tối đa 2000 ký tự.");

        RuleFor(x => x.Skills)
            .NotNull().WithMessage("Danh sách kỹ năng không hợp lệ.")
            .Must(s => s is null || s.Count <= 30).WithMessage("Tối đa 30 kỹ năng.");

        RuleForEach(x => x.Skills)
            .NotEmpty().WithMessage("Kỹ năng không được để trống.")
            .MaximumLength(50).WithMessage("Mỗi kỹ năng tối đa 50 ký tự.");

        RuleFor(x => x.Educations)
            .NotNull().WithMessage("Danh sách học vấn không hợp lệ.")
            .Must(e => e is null || e.Count <= 20).WithMessage("Tối đa 20 mục học vấn.");

        RuleForEach(x => x.Educations)
            .NotNull().WithMessage("Mục học vấn không hợp lệ.")
            .ChildRules(edu =>
            {
                edu.RuleFor(e => e.School)
                    .NotEmpty().WithMessage("Tên trường là bắt buộc.")
                    .MaximumLength(200).WithMessage("Tên trường tối đa 200 ký tự.");
                edu.RuleFor(e => e.Major)
                    .MaximumLength(200).WithMessage("Chuyên ngành tối đa 200 ký tự.");
                edu.RuleFor(e => e.StartDate)
                    .NotNull().WithMessage("Ngày bắt đầu là bắt buộc.");
                edu.RuleFor(e => e.EndDate)
                    .Must((item, end) => end is null || item.StartDate is null || end >= item.StartDate)
                    .WithMessage("Ngày kết thúc không được trước ngày bắt đầu.");
            });

        RuleFor(x => x.Experiences)
            .NotNull().WithMessage("Danh sách kinh nghiệm không hợp lệ.")
            .Must(e => e is null || e.Count <= 20).WithMessage("Tối đa 20 mục kinh nghiệm.");

        RuleForEach(x => x.Experiences)
            .NotNull().WithMessage("Mục kinh nghiệm không hợp lệ.")
            .ChildRules(exp =>
            {
                exp.RuleFor(e => e.Company)
                    .NotEmpty().WithMessage("Tên công ty là bắt buộc.")
                    .MaximumLength(200).WithMessage("Tên công ty tối đa 200 ký tự.");
                exp.RuleFor(e => e.Position)
                    .NotEmpty().WithMessage("Vị trí là bắt buộc.")
                    .MaximumLength(200).WithMessage("Vị trí tối đa 200 ký tự.");
                exp.RuleFor(e => e.StartDate)
                    .NotNull().WithMessage("Ngày bắt đầu là bắt buộc.");
                exp.RuleFor(e => e.EndDate)
                    .Must((item, end) => end is null || item.StartDate is null || end >= item.StartDate)
                    .WithMessage("Ngày kết thúc không được trước ngày bắt đầu.");
                exp.RuleFor(e => e.Description)
                    .MaximumLength(2000).WithMessage("Mô tả tối đa 2000 ký tự.");
            });

        RuleFor(x => x.Projects)
            .NotNull().WithMessage("Danh sách dự án không hợp lệ.")
            .Must(p => p is null || p.Count <= 20).WithMessage("Tối đa 20 mục dự án.");

        RuleForEach(x => x.Projects)
            .NotNull().WithMessage("Mục dự án không hợp lệ.")
            .ChildRules(proj =>
            {
                proj.RuleFor(p => p.Name)
                    .NotEmpty().WithMessage("Tên dự án là bắt buộc.")
                    .MaximumLength(200).WithMessage("Tên dự án tối đa 200 ký tự.");
                proj.RuleFor(p => p.Description)
                    .MaximumLength(2000).WithMessage("Mô tả tối đa 2000 ký tự.");
                proj.RuleFor(p => p.Link)
                    .MaximumLength(200).WithMessage("Đường dẫn tối đa 200 ký tự.")
                    .Must(ValidationHelper.IsValidHttpUrl).WithMessage("Đường dẫn phải bắt đầu bằng https:// hoặc http://.");
            });
    }
}
