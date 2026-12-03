using System.Globalization;

using Simansoft.SiGestao.Core.Numeracao;

namespace Simansoft.SiGestao.Core.Tests.Numeracao;

public class NumeroDocumentoTests
{
    [Theory]
    [InlineData("FT", "A", 2026, 15, "FT A2026/15")]
    [InlineData("NC", "B1", 2027, 1, "NC B12027/1")]
    [InlineData("FR", "LOJA2", 2026, 1235, "FR LOJA22026/1235")]
    public void ToString_Valores_DevolveFormatoSemZeros(string tipo, string codigo, int ano, int numero, string esperado)
    {
        Assert.Equal(esperado, new NumeroDocumento(tipo, codigo, ano, numero).ToString());
    }

    [Fact]
    public void ToString_OutraCultura_DevolveMesmoTexto()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = new CultureInfo("ar-SA");

            Assert.Equal("FT A2026/15", new NumeroDocumento("FT", "A", 2026, 15).ToString());
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
