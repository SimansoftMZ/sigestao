namespace Simansoft.SiGestao.Api.Seguranca;

/// <summary>Formas de entrar que dependem de configuração; a palavra-passe está sempre disponível.</summary>
internal enum FormaEntrada
{
    Passkeys,
    Microsoft,
    Google,
    Apple,
    Facebook,
}
