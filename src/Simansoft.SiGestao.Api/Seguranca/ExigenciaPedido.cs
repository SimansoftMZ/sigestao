using Microsoft.AspNetCore.Authorization;

namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Exigências que um endpoint ou grupo faz ao pedido; as do endpoint e as dos grupos somam-se.
/// Juntam à autorização o requisito <see cref="PedidoTratado"/>, sem substituir a política por omissão.</summary>
internal sealed record ExigenciaPedido : IAuthorizationRequirementData
{
    public bool Empresa { get; init; }

    public string? Permissao { get; init; }

    public bool AdministradorInstalacao { get; init; }

    public bool PermitePalavraPasseTemporaria { get; init; }

    public bool SessaoRecente { get; init; }

    public IEnumerable<IAuthorizationRequirement> GetRequirements() => [PedidoTratado.Instancia];
}
