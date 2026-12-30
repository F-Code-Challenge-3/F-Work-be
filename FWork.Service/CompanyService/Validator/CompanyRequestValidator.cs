using FluentValidation;
using FWork.Service.Common;

namespace FWork.Service.CompanyService.Validator;

public sealed class CompanyRequestValidator : AbstractValidator<Request.CompanyRequest>
{
    public CompanyRequestValidator()
    {
        RuleFor(x => x.Name).NotEmpty().WithMessage("Nhập tên doanh nghiệp.")
            .MaximumLength(200).WithMessage("Tên doanh nghiệp tối đa 200 ký tự.");
        RuleFor(x => x.TaxCode).NotEmpty().WithMessage("Nhập mã số thuế mẫu.")
            .MaximumLength(20).WithMessage("Mã số thuế tối đa 20 ký tự.");
        RuleFor(x => x.Address).NotEmpty().WithMessage("Nhập địa chỉ.")
            .MaximumLength(300).WithMessage("Địa chỉ tối đa 300 ký tự.");
        RuleFor(x => x.Website).MaximumLength(300).WithMessage("Website tối đa 300 ký tự.")
            .Must(ValidationHelper.IsValidHttpUrl).WithMessage("Website cần bắt đầu bằng http:// hoặc https://.");
        RuleFor(x => x.Description).MaximumLength(2000).WithMessage("Mô tả tối đa 2000 ký tự.");
    }
}
