using FluentValidation;

namespace FWork.Service.AuthService.Validator;

public sealed class RegisterRequestValidator : AbstractValidator<Request.RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.FullName)
            .NotEmpty().WithMessage("Họ tên là bắt buộc.")
            .MaximumLength(100).WithMessage("Họ tên tối đa 100 ký tự.");

        // Dừng ở lỗi đầu tiên: regex bên dưới chạy rất lâu trên chuỗi dài, nên phải kiểm tra độ dài trước.
        RuleFor(x => x.Email)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Email là bắt buộc.")
            .MaximumLength(254).WithMessage("Email tối đa 254 ký tự.")
            .EmailAddress().WithMessage("Email cần có dạng ten@example.com.")
            .Matches(@"^[^@\s]+@[^@\s]+\.[^@\s]+$").WithMessage("Email cần có dạng ten@example.com.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Mật khẩu là bắt buộc.")
            .MinimumLength(8).WithMessage("Mật khẩu tối thiểu 8 ký tự.")
            .MaximumLength(100).WithMessage("Mật khẩu tối đa 100 ký tự.");
    }
}
