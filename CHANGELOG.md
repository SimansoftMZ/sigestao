# Registo de alterações

Regista as alterações que quebram a API pública dos pacotes `Simansoft.SiGestao.*`: o que mudou e como adaptar o código que os consome. As outras alterações lêem-se no histórico da `main`.

O pull request que quebra a API acrescenta a entrada em «Por publicar». Ao publicar uma versão, a secção passa a ter o número dessa versão (tag `vX.Y.Z`, [ADR 0012](docs/adr/0012-branches-e-versoes.md)) e abre-se outra «Por publicar».

## Por publicar

Ainda não há versão publicada. As entradas abaixo comparam com estados anteriores da `main`.

- **Construtor da `Empresa`** (`Simansoft.SiGestao.Core`, [#41](https://github.com/SimansoftMZ/sigestao/pull/41)): ganhou o parâmetro `fuso`, o fuso horário IANA da empresa. Antes: `Empresa(nome, pais, numeroFiscal)`. Agora: `Empresa(nome, pais, numeroFiscal, fuso)`, por exemplo com `"Africa/Maputo"`.
- **`Semeador.SemearAsync`** (`Simansoft.SiGestao.SampleData`, [#47](https://github.com/SimansoftMZ/sigestao/pull/47)): recebe uma função que cria o contexto de uma empresa, em vez de um contexto. Antes: `SemearAsync(contexto, cenario)`. Agora: `SemearAsync(actual => new MeuDbContext(opcoes, actual), cenario)`. O semeador grava as séries de cada empresa com um contexto próprio, na mesma transacção.
