using System.Buffers;
using System.Globalization;
using System.Text;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata;

using Simansoft.SiGestao.Core.Dados;

namespace Simansoft.SiGestao.Core.Auditoria;

/// <summary>Escreve os <c>Dados</c> de um registo de auditoria a partir de uma entrada do contexto. As mensagens de erro nunca levam valores.</summary>
internal static class EscritorDados
{
    /// <summary>Os campos auditados em JSON, ou nulo numa alteração sem campos auditados mudados.</summary>
    public static string? Escrever(EntityEntry entrada)
    {
        var texto = new ArrayBufferWriter<byte>();
        int campos;
        using (var json = new Utf8JsonWriter(texto))
        {
            json.WriteStartObject();
            campos = Percorrer(json, entrada, entrada.Properties, entrada.ComplexProperties, entrada.ComplexCollections, string.Empty);
            json.WriteEndObject();
        }

        return campos == 0 && entrada.State == EntityState.Modified ? null : Encoding.UTF8.GetString(texto.WrittenSpan);
    }

    /// <summary>Escreve a propriedade JSON <paramref name="nome"/> com o valor.</summary>
    /// <exception cref="NotSupportedException">O tipo do valor não tem escrita.</exception>
    public static void EscreverValor(Utf8JsonWriter json, string nome, object? valor)
    {
        if (!TentarEscrever(json, nome, valor))
        {
            throw new NotSupportedException($"O valor de '{nome}' é de um tipo sem escrita na auditoria.");
        }
    }

    private static int Percorrer(
        Utf8JsonWriter json,
        EntityEntry entrada,
        IEnumerable<PropertyEntry> propriedades,
        IEnumerable<ComplexPropertyEntry> complexas,
        IEnumerable<ComplexCollectionEntry> coleccoes,
        string prefixo)
    {
        if (coleccoes.FirstOrDefault() is { } coleccao)
        {
            throw Recusa(entrada, prefixo + coleccao.Metadata.Name);
        }

        var campos = 0;
        foreach (var propriedade in propriedades)
        {
            var metadados = propriedade.Metadata;
            if ((prefixo.Length == 0 && metadados.Name is nameof(Entidade.Id) or nameof(Entidade.Versao) or nameof(EntidadeDeEmpresa.EmpresaId))
                || metadados.FindAnnotation(ModeloExtensions.AnotacaoForaDaAuditoria) is not null
                || (entrada.State == EntityState.Modified
                    && (!propriedade.IsModified || metadados.GetValueComparer().Equals(propriedade.OriginalValue, propriedade.CurrentValue))))
            {
                continue;
            }

            campos++;
            var nome = prefixo + metadados.Name;
            var conversor = metadados.GetTypeMapping().Converter;
            json.WriteStartObject(nome);
            if (metadados.FindAnnotation(ModeloExtensions.AnotacaoOcultoNaAuditoria) is not null
                || metadados.ClrType == typeof(byte[])
                || conversor?.ProviderClrType == typeof(byte[]))
            {
                json.WriteBoolean("oculto", true);
            }
            else
            {
                // Um valor gerado pela base ainda não existe quando se captura a criação: registaria um valor falso.
                // Recusa-se em todas as acções, para o modelo falhar sempre e não só ao criar.
                if (metadados.GetElementType() is not null || metadados.ValueGenerated != ValueGenerated.Never)
                {
                    throw Recusa(entrada, nome);
                }

                if (entrada.State != EntityState.Added)
                {
                    Valor("antes", propriedade.OriginalValue);
                }

                if (entrada.State != EntityState.Deleted)
                {
                    Valor("depois", propriedade.CurrentValue);
                }

                void Valor(string lado, object? valor)
                {
                    if (conversor is not null)
                    {
                        try
                        {
                            valor = conversor.ConvertToProvider(valor);
                        }
                        catch (ArgumentException excepcao)
                        {
                            // Sem a captura, era o EF a converter ao gravar e saía DbUpdateException: mantém o contrato.
                            throw new DbUpdateException(
                                $"Não foi possível converter a propriedade '{nome}' da entidade '{entrada.Metadata.ClrType.Name}'.", excepcao);
                        }
                    }

                    if (!TentarEscrever(json, lado, valor))
                    {
                        throw Recusa(entrada, nome);
                    }
                }
            }

            json.WriteEndObject();
        }

        foreach (var complexa in complexas)
        {
            // Com a complexa a nulo, o EF devolve valores por omissão nos campos: registaria um valor falso.
            if (complexa.Metadata.IsNullable)
            {
                throw Recusa(entrada, prefixo + complexa.Metadata.Name);
            }

            campos += Percorrer(
                json, entrada, complexa.Properties, complexa.ComplexProperties, complexa.ComplexCollections, $"{prefixo}{complexa.Metadata.Name}.");
        }

        return campos;
    }

    private static NotSupportedException Recusa(EntityEntry entrada, string propriedade) =>
        new($"A auditoria não sabe escrever a propriedade '{propriedade}' da entidade '{entrada.Metadata.ClrType.Name}'.");

    private static bool TentarEscrever(Utf8JsonWriter json, string nome, object? valor)
    {
        switch (valor)
        {
            case null:
                json.WriteNull(nome);
                break;
            case string texto:
                json.WriteString(nome, texto);
                break;
            case char letra:
                json.WriteString(nome, letra.ToString());
                break;
            case bool logico:
                json.WriteBoolean(nome, logico);
                break;
            case sbyte or byte or short or ushort or int or uint or long:
                json.WriteNumber(nome, Convert.ToInt64(valor, CultureInfo.InvariantCulture));
                break;
            case ulong numero:
                json.WriteNumber(nome, numero);
                break;
            case float numero when !float.IsFinite(numero):
                json.WriteString(nome, numero.ToString(CultureInfo.InvariantCulture));
                break;
            case float numero:
                json.WriteNumber(nome, numero);
                break;
            case double numero when !double.IsFinite(numero):
                json.WriteString(nome, numero.ToString(CultureInfo.InvariantCulture));
                break;
            case double numero:
                json.WriteNumber(nome, numero);
                break;
            case decimal numero:
                json.WriteNumber(nome, numero);
                break;
            case Guid guid:
                json.WriteString(nome, guid);
                break;
            case DateTime momento:
                json.WriteString(nome, momento);
                break;
            case DateTimeOffset instante:
                json.WriteString(nome, instante);
                break;
            case DateOnly dia:
                json.WriteString(nome, dia.ToString("O", CultureInfo.InvariantCulture));
                break;
            case TimeOnly hora:
                json.WriteString(nome, hora.ToString("O", CultureInfo.InvariantCulture));
                break;
            case TimeSpan duracao:
                json.WriteString(nome, duracao.ToString("c", CultureInfo.InvariantCulture));
                break;
            default:
                return false;
        }

        return true;
    }
}
