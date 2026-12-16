namespace Simansoft.SiGestao.Core.Identidade;

/// <summary>Estado de um <see cref="Convite"/>.</summary>
public enum EstadoConvite
{
    /// <summary>À espera de resposta.</summary>
    Pendente = 1,

    /// <summary>Aceite pelo convidado.</summary>
    Aceite = 2,

    /// <summary>Cancelado por quem administra a empresa.</summary>
    Cancelado = 3,
}
