# Registo de alterações

Regista as alterações que quebram a API pública dos pacotes `Simansoft.SiGestao.*`: o que mudou e como adaptar o código que os consome. As outras alterações lêem-se no histórico da `main`.

O pull request que quebra a API acrescenta a entrada em «Por publicar». Ao publicar uma versão, a secção passa a ter o número dessa versão (tag `vX.Y.Z`, [ADR 0012](docs/adr/0012-branches-e-versoes.md)) e abre-se outra «Por publicar».

## Por publicar

Ainda não há versão publicada. As entradas abaixo comparam com estados anteriores da `main`.

- **Construtor da `Empresa`** (`Simansoft.SiGestao.Core`, [#41](https://github.com/SimansoftMZ/sigestao/pull/41)): ganhou o parâmetro `fuso`, o fuso horário IANA da empresa. Antes: `Empresa(nome, pais, numeroFiscal)`. Agora: `Empresa(nome, pais, numeroFiscal, fuso)`, por exemplo com `"Africa/Maputo"`.
- **`Semeador.SemearAsync`** (`Simansoft.SiGestao.SampleData`, [#47](https://github.com/SimansoftMZ/sigestao/pull/47)): recebe uma função que cria o contexto de uma empresa, em vez de um contexto. Antes: `SemearAsync(contexto, cenario)`. Agora: `SemearAsync(actual => new MeuDbContext(opcoes, actual), cenario)`. O semeador grava as séries de cada empresa com um contexto próprio, na mesma transacção.
- **`MapSiGestao()`** (`Simansoft.SiGestao.Api`, [#84](https://github.com/SimansoftMZ/sigestao/pull/84)): lança `InvalidOperationException` se `UseSiGestao()` não tiver sido chamado antes, e exige autenticação em todo o `/v1`, também nos endpoints da distro, que eram anónimos desde o [#83](https://github.com/SimansoftMZ/sigestao/pull/83). Antes: `MapSiGestao()` chamado sem `UseSiGestao()`, e os endpoints da distro em `/v1` anónimos. Agora: `app.UseSiGestao();` antes de `app.MapSiGestao()`, e `.AllowAnonymous()` nos endpoints que devam ficar públicos.
- **`Utilizador` e `Empresa`** (`Simansoft.SiGestao.Core`): recusam o carácter U+0000 no email, no nome do utilizador e no nome da empresa, com `ArgumentException`, no construtor e nos setters. Antes: aceitavam-no, e o PostgreSQL recusava a gravação com erro de base de dados. Agora: quem cria ou altera estes objectos com dados vindos de fora trata a `ArgumentException`.
- **OpenAPI e host da Comunidade** (`Simansoft.SiGestao.Api` e `Simansoft.SiGestao.Comunidade`): o `AddSiGestao` regista o documento OpenAPI `v1`, com o esquema bearer e as respostas dos endpoints; todo o 401 leva `WWW-Authenticate: Bearer`, sem `error=`; a Comunidade liga a API, com as chaves da Data Protection em `ProteccaoDados:Pasta` e o nome da aplicação em `ProteccaoDados:Aplicacao` (por omissão `Simansoft.SiGestao.Comunidade`), e o executável sem argumentos serve-a em HTTP.
