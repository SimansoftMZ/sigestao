using Microsoft.AspNetCore.Identity;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Erros do Identity em português de Moçambique, com os códigos originais.</summary>
internal sealed class DescritorErrosIdentity : IdentityErrorDescriber
{
    public override IdentityError DefaultError() =>
        Erro(nameof(DefaultError), "Ocorreu um erro desconhecido.");

    public override IdentityError ConcurrencyFailure() =>
        Erro(nameof(ConcurrencyFailure), "O registo foi alterado por outra operação. Tente de novo.");

    public override IdentityError PasswordMismatch() =>
        Erro(nameof(PasswordMismatch), "A palavra-passe está errada.");

    public override IdentityError InvalidToken() =>
        Erro(nameof(InvalidToken), "O token é inválido.");

    public override IdentityError RecoveryCodeRedemptionFailed() =>
        Erro(nameof(RecoveryCodeRedemptionFailed), "O código de recuperação não foi aceite.");

    public override IdentityError LoginAlreadyAssociated() =>
        Erro(nameof(LoginAlreadyAssociated), "Já existe um utilizador associado a esta conta externa.");

    public override IdentityError InvalidUserName(string? userName) =>
        Erro(nameof(InvalidUserName), $"O nome de utilizador «{userName}» é inválido.");

    public override IdentityError InvalidEmail(string? email) =>
        Erro(nameof(InvalidEmail), $"O email «{email}» é inválido.");

    public override IdentityError DuplicateUserName(string userName) =>
        Erro(nameof(DuplicateUserName), $"O nome de utilizador «{userName}» já está em uso.");

    public override IdentityError DuplicateEmail(string email) =>
        Erro(nameof(DuplicateEmail), $"O email «{email}» já está em uso.");

    public override IdentityError InvalidRoleName(string? role) =>
        Erro(nameof(InvalidRoleName), $"O nome do papel «{role}» é inválido.");

    public override IdentityError DuplicateRoleName(string role) =>
        Erro(nameof(DuplicateRoleName), $"O nome do papel «{role}» já está em uso.");

    public override IdentityError UserAlreadyHasPassword() =>
        Erro(nameof(UserAlreadyHasPassword), "O utilizador já tem palavra-passe.");

    public override IdentityError UserLockoutNotEnabled() =>
        Erro(nameof(UserLockoutNotEnabled), "O bloqueio não está activo para este utilizador.");

    public override IdentityError UserAlreadyInRole(string role) =>
        Erro(nameof(UserAlreadyInRole), $"O utilizador já tem o papel «{role}».");

    public override IdentityError UserNotInRole(string role) =>
        Erro(nameof(UserNotInRole), $"O utilizador não tem o papel «{role}».");

    public override IdentityError PasswordTooShort(int length) =>
        Erro(nameof(PasswordTooShort), $"A palavra-passe deve ter pelo menos {length} caracteres.");

    public override IdentityError PasswordRequiresUniqueChars(int uniqueChars) =>
        Erro(nameof(PasswordRequiresUniqueChars), $"A palavra-passe deve ter pelo menos {uniqueChars} caracteres diferentes.");

    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        Erro(nameof(PasswordRequiresNonAlphanumeric), "A palavra-passe deve ter pelo menos um carácter que não seja letra nem dígito.");

    public override IdentityError PasswordRequiresDigit() =>
        Erro(nameof(PasswordRequiresDigit), "A palavra-passe deve ter pelo menos um dígito.");

    public override IdentityError PasswordRequiresLower() =>
        Erro(nameof(PasswordRequiresLower), "A palavra-passe deve ter pelo menos uma letra minúscula.");

    public override IdentityError PasswordRequiresUpper() =>
        Erro(nameof(PasswordRequiresUpper), "A palavra-passe deve ter pelo menos uma letra maiúscula.");

    private static IdentityError Erro(string codigo, string descricao) => new() { Code = codigo, Description = descricao };
}
