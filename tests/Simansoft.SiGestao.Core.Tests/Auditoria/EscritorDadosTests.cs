using System.Globalization;
using System.Text.Json.Nodes;

using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

using Simansoft.SiGestao.Core.Auditoria;

namespace Simansoft.SiGestao.Core.Tests.Auditoria;

/// <summary>Corre sem SGBD: o escritor só lê as entradas e o modelo de cada provedor.</summary>
public class EscritorDadosTests
{
    public static IEnumerable<TheoryDataRow<string>> Provedores => Sgbds.Todos;

    public enum SemRegisto
    {
        SoCamposFora,
        UpdateComValoresIguais,
    }

    public enum Recusado
    {
        TipoDesconhecido,
        Coleccao,
        ColeccaoComplexa,
        ComplexaOpcional,
    }

    public static IEnumerable<TheoryDataRow<string, SemRegisto>> CasosSemRegisto =>
        Sgbds.Com(SemRegisto.SoCamposFora, SemRegisto.UpdateComValoresIguais);

    public static IEnumerable<TheoryDataRow<string, Recusado>> CasosRecusados =>
        Sgbds.Com(Recusado.TipoDesconhecido, Recusado.Coleccao, Recusado.ColeccaoComplexa, Recusado.ComplexaOpcional);

    // A entidade como se tivesse sido lida da base.
    private static EntityEntry<T> Seguida<T>(ContextoProva contexto, T entidade)
        where T : class
    {
        var entrada = contexto.Add(entidade);
        entrada.State = EntityState.Unchanged;
        return entrada;
    }

    private static string? Escrever(ContextoProva contexto, EntityEntry entrada)
    {
        contexto.ChangeTracker.DetectChanges();
        return EscritorDados.Escrever(entrada);
    }

    [Theory]
    [MemberData(nameof(Provedores))]
    public void Escrever_CadaTipo_ValorQueVaiParaABase(string sgbd)
    {
        using var contexto = ContextoProva.Criar(sgbd);
        var entidade = new EntidadeTipos();
        var entrada = contexto.Add(entidade);
        entrada.Property("Sombra").CurrentValue = "escondida";

        var dados = LeituraDados.Ler(Escrever(contexto, entrada));

        JsonNode Depois(string nome)
        {
            var campo = Assert.IsType<JsonObject>(dados[nome]);
            Assert.Equal("depois", Assert.Single(campo).Key);
            return campo["depois"]!;
        }

        string[] nomes =
        [
            "Texto", "Letra", "Sim", "Octeto", "Curto", "Inteiro", "Longo", "Simples", "Duplo", "Preco", "Referencia",
            "Momento", "Instante", "Dia", "Hora", "Duracao", "Cor", "Nulo", "NumeroNulo", "Sombra",
            "Morada.Rua", "Morada.Segredo", "Morada.Cache", "Morada.Interior.Nota", "Morada.Interior.Numero",
        ];
        Assert.Equal(nomes.Order(StringComparer.Ordinal), dados.Select(c => c.Key).Order(StringComparer.Ordinal));
        Assert.Equal("texto", Depois("Texto").GetValue<string>());
        Assert.Equal("x", Depois("Letra").GetValue<string>());
        Assert.True(Depois("Sim").GetValue<bool>());
        (string Nome, decimal Valor)[] numeros =
        [
            ("Octeto", 200), ("Curto", -300), ("Inteiro", 70_000), ("Longo", 5_000_000_000), ("Simples", 1.5m),
            ("Duplo", 2.25m), ("Preco", 1234.56m), ("Cor", 2), ("Morada.Interior.Numero", 3),
        ];
        Assert.All(numeros, n => Assert.Equal(n.Valor, decimal.Parse(Depois(n.Nome).ToJsonString(), CultureInfo.InvariantCulture)));
        Assert.Equal(entidade.Referencia, Guid.Parse(Depois("Referencia").GetValue<string>()));
        var momento = DateTime.Parse(Depois("Momento").GetValue<string>(), CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind);
        Assert.Equal(DateTimeKind.Utc, momento.Kind);
        Assert.Equal(new DateTime(2026, 3, 1, 10, 20, 30, DateTimeKind.Utc).AddTicks(1_234_560), momento);
        Assert.Equal(entidade.Instante, DateTimeOffset.Parse(Depois("Instante").GetValue<string>(), CultureInfo.InvariantCulture));
        Assert.Equal(entidade.Dia, DateOnly.Parse(Depois("Dia").GetValue<string>(), CultureInfo.InvariantCulture));
        Assert.Equal(entidade.Hora, TimeOnly.Parse(Depois("Hora").GetValue<string>(), CultureInfo.InvariantCulture));
        Assert.Equal(entidade.Duracao, TimeSpan.Parse(Depois("Duracao").GetValue<string>(), CultureInfo.InvariantCulture));
        Assert.Null(dados["Nulo"]!["depois"]);
        Assert.Null(dados["NumeroNulo"]!["depois"]);
        Assert.Equal("escondida", Depois("Sombra").GetValue<string>());
        Assert.Equal("Rua A", Depois("Morada.Rua").GetValue<string>());
        Assert.Equal("nota", Depois("Morada.Interior.Nota").GetValue<string>());
    }

    [Theory]
    [MemberData(nameof(Provedores))]
    public void Escrever_CriacaoAlteracaoEliminacao_SoDepoisAmbosOuSoAntes(string sgbd)
    {
        using var contexto = ContextoProva.Criar(sgbd);

        var criada = contexto.Add(new EntidadeSimples());
        LeituraDados.Igual("""{"Nome":{"depois":"A"},"Numero":{"depois":1}}""", Escrever(contexto, criada));

        var alterada = Seguida(contexto, new EntidadeSimples());
        alterada.Entity.Nome = "B";
        LeituraDados.Igual("""{"Nome":{"antes":"A","depois":"B"}}""", Escrever(contexto, alterada));

        var eliminada = Seguida(contexto, new EntidadeSimples());
        eliminada.Entity.Nome = "Nunca gravado";
        eliminada.State = EntityState.Deleted;
        LeituraDados.Igual("""{"Nome":{"antes":"A"},"Numero":{"antes":1}}""", Escrever(contexto, eliminada));
    }

    [Theory]
    [MemberData(nameof(Provedores))]
    public void Escrever_OcultoOuBytes_SemValor(string sgbd)
    {
        using var contexto = ContextoProva.Criar(sgbd);
        var entrada = contexto.Add(new EntidadeSegredos());

        var dados = LeituraDados.Ler(Escrever(contexto, entrada));

        // Palavra e Bytes estão a nulo: nem isso se diz.
        string[] ocultos = ["Palavra", "Bytes", "BytesParaTexto", "TextoParaBytes", "Morada.Segredo"];
        Assert.All(ocultos, nome => LeituraDados.Igual("""{"oculto":true}""", dados[nome]?.ToJsonString()));
    }

    [Theory]
    [MemberData(nameof(Provedores))]
    public void Escrever_CampoFora_NaoAparece(string sgbd)
    {
        using var contexto = ContextoProva.Criar(sgbd);
        var entrada = contexto.Add(new EntidadeSegredos());

        var dados = LeituraDados.Ler(Escrever(contexto, entrada));

        Assert.True(dados.ContainsKey("Nome"));
        Assert.True(dados.ContainsKey("Morada.Rua"));
        Assert.False(dados.ContainsKey("Cache"));
        Assert.False(dados.ContainsKey("Morada.Cache"));
    }

    [Theory]
    [MemberData(nameof(CasosSemRegisto))]
    public void Escrever_SoCamposForaOuSemMudanca_Nulo(string sgbd, SemRegisto caso)
    {
        using var contexto = ContextoProva.Criar(sgbd);
        var entrada = Seguida(contexto, new EntidadeSegredos());
        switch (caso)
        {
            case SemRegisto.SoCamposFora:
                entrada.Entity.Cache = "outra";
                entrada.Entity.Morada.Cache = "outra";
                break;
            case SemRegisto.UpdateComValoresIguais:
                contexto.Update(entrada.Entity);
                break;
        }

        Assert.Null(Escrever(contexto, entrada));
    }

    [Theory]
    [MemberData(nameof(CasosRecusados))]
    public void Escrever_TipoDesconhecidoColeccaoOuComplexaOpcional_LancaNotSupportedException(string sgbd, Recusado caso)
    {
        using var contexto = ContextoProva.Criar(sgbd);
        var (entrada, propriedade) = caso switch
        {
            Recusado.TipoDesconhecido => (
                (EntityEntry)contexto.Add(new EntidadeDesconhecida()), contexto.Database.IsNpgsql() ? "Endereco" : "Variante"),
            Recusado.Coleccao => (contexto.Add(new EntidadeColeccao()), "Numeros"),
            Recusado.ColeccaoComplexa => (contexto.Add(new EntidadeColeccaoComplexa()), "Itens"),
            _ => (contexto.Add(new EntidadeOpcional()), "Extra"),
        };

        var excepcao = Assert.Throws<NotSupportedException>(() => Escrever(contexto, entrada));

        Assert.Contains(propriedade, excepcao.Message, StringComparison.Ordinal);
        Assert.Contains(entrada.Metadata.ClrType.Name, excepcao.Message, StringComparison.Ordinal);
    }
}
