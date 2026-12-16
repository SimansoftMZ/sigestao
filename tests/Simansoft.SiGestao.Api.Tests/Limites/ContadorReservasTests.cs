using Microsoft.Extensions.Logging.Abstractions;

using Simansoft.SiGestao.Api.Limites;

namespace Simansoft.SiGestao.Api.Tests.Limites;

public class ContadorReservasTests
{
    private static ContadorReservas Criar(RelogioAjustavel relogio, int limite = 3, int tecto = 100_000) =>
        new("teste", limite, TimeSpan.FromHours(1), relogio, NullLogger.Instance, tecto);

    [Fact]
    public void Reservar_LimiteCheioDeEventos_RecusaComEspera()
    {
        var contador = Criar(new RelogioAjustavel());
        for (var i = 0; i < 3; i++)
        {
            contador.Reservar("a", out _)!.Contar();
        }

        var quarta = contador.Reservar("a", out var esperar);

        Assert.Null(quarta);
        Assert.Equal(TimeSpan.FromHours(1), esperar);
    }

    [Fact]
    public void Reservar_EventosForaDaJanela_Aceita()
    {
        var relogio = new RelogioAjustavel();
        var contador = Criar(relogio);
        for (var i = 0; i < 3; i++)
        {
            contador.Reservar("a", out _)!.Contar();
        }

        relogio.Agora = relogio.Agora.AddHours(1).AddSeconds(1);

        Assert.NotNull(contador.Reservar("a", out _));
    }

    [Fact]
    public void Dispose_SemContar_DevolveELimpaAChave()
    {
        var contador = Criar(new RelogioAjustavel());
        var reservas = new[] { contador.Reservar("a", out _)!, contador.Reservar("a", out _)!, contador.Reservar("a", out _)! };
        Assert.Null(contador.Reservar("a", out _));

        reservas[0].Dispose();
        var nova = contador.Reservar("a", out _);

        Assert.NotNull(nova);
        reservas[1].Dispose();
        reservas[2].Dispose();
        nova.Dispose();
        Assert.Equal(0, contador.Chaves);
    }

    [Fact]
    public void Contar_DepoisDispose_ContaUmaVez()
    {
        // Limite 2: um evento e nenhuma reserva em curso deixa reservar uma e recusa a segunda.
        var contador = Criar(new RelogioAjustavel(), limite: 2);
        var reserva = contador.Reservar("a", out _)!;

        reserva.Contar();
        reserva.Contar();
        reserva.Dispose();

        using var primeira = contador.Reservar("a", out _);
        Assert.NotNull(primeira);
        Assert.Null(contador.Reservar("a", out _));
    }

    [Fact]
    public void Reservar_TectoAtingido_DescartaAsMaisAntigas()
    {
        var relogio = new RelogioAjustavel();
        var contador = Criar(relogio, limite: 1, tecto: 10);
        for (var i = 0; i < 10; i++)
        {
            contador.Reservar($"k{i}", out _)!.Contar();
            relogio.Agora = relogio.Agora.AddMinutes(1);
        }

        contador.Reservar("nova", out _)!.Dispose();

        Assert.True(contador.Chaves <= 10);
        Assert.NotNull(contador.Reservar("k0", out _));
    }
}
