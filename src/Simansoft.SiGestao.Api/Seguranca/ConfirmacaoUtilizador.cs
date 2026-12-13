using Microsoft.AspNetCore.Identity;

using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Só os utilizadores activos podem entrar.</summary>
internal sealed class ConfirmacaoUtilizador : IUserConfirmation<Utilizador>
{
    public Task<bool> IsConfirmedAsync(UserManager<Utilizador> manager, Utilizador user)
    {
        ArgumentNullException.ThrowIfNull(user);
        return Task.FromResult(user.Activo);
    }
}
