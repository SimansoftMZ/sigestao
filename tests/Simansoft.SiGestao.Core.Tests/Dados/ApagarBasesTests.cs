using Simansoft.SiGestao.Testing.Contentores;

using Xunit.v3;

namespace Simansoft.SiGestao.Core.Tests.Dados;

public class ApagarBasesTests(ContentoresSgbd contentores)
{
    [Fact]
    [Trait("Sgbd", ContentoresSgbd.SqlServer)]
    public async Task After_BaseCriadaNoTeste_ApagaABase()
    {
        var ct = TestContext.Current.CancellationToken;
        var bd = await BaseTeste.CriarAsync(contentores, ContentoresSgbd.SqlServer);
        await using var contexto = bd.Abrir(null);
        Assert.True(await contexto.Database.CanConnectAsync(ct));
        var teste = Assert.IsAssignableFrom<IXunitTest>(TestContext.Current.Test);
        var atributo = Assert.Single(teste.TestMethod.BeforeAfterTestAttributes.OfType<ApagarBasesAttribute>());

        atributo.After(teste.TestMethod.Method, teste);

        Assert.False(await contexto.Database.CanConnectAsync(ct));
    }
}
