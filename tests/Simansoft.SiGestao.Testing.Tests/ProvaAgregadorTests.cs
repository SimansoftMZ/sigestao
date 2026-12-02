namespace Simansoft.SiGestao.Testing.Tests;

/// <summary>Prova temporária do agregador do CI (critério 4 do plano); reverte-se antes do merge.</summary>
public class ProvaAgregadorTests
{
    [Fact]
    public void Agregador_FalhaSoEmMacOS_FicaVermelho() => Assert.False(OperatingSystem.IsMacOS());
}
