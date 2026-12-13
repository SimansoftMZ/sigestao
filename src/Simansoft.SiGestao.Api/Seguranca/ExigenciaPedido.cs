namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Exigências que um endpoint ou grupo faz ao pedido; as do endpoint e as dos grupos somam-se.</summary>
internal sealed record ExigenciaPedido
{
    public bool Empresa { get; init; }

    public string? Permissao { get; init; }

    public bool AdministradorInstalacao { get; init; }

    public bool PermitePalavraPasseTemporaria { get; init; }
}
