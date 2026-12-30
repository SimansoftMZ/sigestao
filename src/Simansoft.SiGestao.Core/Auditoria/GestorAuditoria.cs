using System.Buffers;
using System.Text;
using System.Text.Json;

using Simansoft.SiGestao.Core.Dados;
using Simansoft.SiGestao.Core.Identidade;

namespace Simansoft.SiGestao.Core.Auditoria;

/// <summary>Regista os eventos de auditoria, que se gravam com a alteração a que pertencem.</summary>
public static class GestorAuditoria
{
    /// <summary>Acrescenta um evento ao contexto, sem gravar: vai no <c>SaveChanges</c> seguinte.</summary>
    /// <remarks>
    /// Os <paramref name="dados"/> não levam segredos (palavras-passe, hashes, carimbos, tokens ou chaves): o serviço não os reconhece e um registo não se apaga.
    /// Regista-se depois das chamadas ao <see cref="GestorAcessos"/> e ao <see cref="Numeracao.Numerador"/> da mesma operação, que recusam um contexto com alterações pendentes.
    /// Uma gravação falhada, ou sem aceitar as alterações, larga o evento: quem repete a operação regista-o de novo.
    /// </remarks>
    /// <param name="contexto">Contexto onde a operação grava.</param>
    /// <param name="accao">Código do evento, da forma <c>Area.Evento</c>.</param>
    /// <param name="afectadoId">Utilizador afectado, ou nulo se não houver.</param>
    /// <param name="empresaId">Empresa do evento: a activa, ou nulo se não for de nenhuma.</param>
    /// <param name="dados">Campos dos dados do evento, com nome e valor.</param>
    /// <exception cref="ArgumentException">O código não tem a forma <c>Area.Evento</c>.</exception>
    /// <exception cref="InvalidOperationException">A empresa não é a activa.</exception>
    /// <exception cref="NotSupportedException">Um valor é de um tipo sem escrita na auditoria.</exception>
    [CLSCompliant(false)]
    public static void Registar(SiGestaoDbContext contexto, string accao, Guid? afectadoId, Guid? empresaId, params (string Nome, object? Valor)[] dados)
    {
        ArgumentNullException.ThrowIfNull(contexto);
        ArgumentNullException.ThrowIfNull(dados);
        if (!Permissao.CodigoValido(accao))
        {
            throw new ArgumentException("O código do evento deve ter a forma Area.Evento: dois segmentos de letras (A–Z, a–z), cada um começado por maiúscula, separados por um ponto, até 100 caracteres.", nameof(accao));
        }

        if (empresaId is not null && empresaId != contexto.EmpresaActualId)
        {
            throw new InvalidOperationException("A empresa do evento não é a empresa activa.");
        }

        var texto = new ArrayBufferWriter<byte>();
        using (var json = new Utf8JsonWriter(texto))
        {
            json.WriteStartObject();
            foreach (var (nome, valor) in dados)
            {
                EscritorDados.EscreverValor(json, nome, valor);
            }

            json.WriteEndObject();
        }

        // Só se acrescenta no fim: uma recusa não deixa nada pendente.
        var auditoria = contexto.ContextoAuditoria;
        contexto.Add(new RegistoAuditoria(
            auditoria, CapturaAuditoria.Momento(contexto, auditoria), accao, Encoding.UTF8.GetString(texto.WrittenSpan), empresaId, afectadoId));
    }
}
