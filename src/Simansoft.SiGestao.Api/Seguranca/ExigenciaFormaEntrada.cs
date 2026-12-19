namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Marca os endpoints que exigem uma forma de entrar configurada.</summary>
internal sealed record ExigenciaFormaEntrada(FormaEntrada Forma)
{
    public const string Mensagem = "Esta forma de entrar não está configurada nesta instalação.";
}
