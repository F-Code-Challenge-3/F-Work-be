using FluentValidation;

namespace FWork.Service.AuthService.Validator;

public sealed class LoginRequestValidator : AbstractValidator<Request.LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Email)
            .NotEmpty().WithMessage("Email là bắt buộc.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Mật khẩu là bắt buộc.");
    }
}
