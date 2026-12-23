using FluentValidation;
using Gamer.Contracts.Auth;

namespace Gamer.Api.Features.Auth;

public class ChangePasswordRequestValidator : AbstractValidator<ChangePasswordRequest>
{
    public ChangePasswordRequestValidator()
    {
        RuleFor(r => r.CurrentPassword).NotEmpty().WithMessage("Indica a palavra-passe atual.");
        RuleFor(r => r.NewPassword)
            .Cascade(CascadeMode.Stop)
            .NotEmpty().WithMessage("Indica a nova palavra-passe.")
            .MinimumLength(PasswordRules.MinLength).WithMessage($"A nova palavra-passe tem de ter pelo menos {PasswordRules.MinLength} caracteres.")
            .MaximumLength(PasswordRules.MaxLength).WithMessage($"A nova palavra-passe não pode ter mais de {PasswordRules.MaxLength} caracteres.")
            .NotEqual(r => r.CurrentPassword).WithMessage("A nova palavra-passe tem de ser diferente da atual.");
    }
}
