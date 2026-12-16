# Fase 3 do auto-registo — `envio-email`

Fase 3 de `docs/planos/2026-12-16-auto-registo.md`. Contrato: secções 4 («Envio disponível») e 7 de `docs/especificacoes/2026-11-30-auto-registo-design.md`; ADR 0021 e 0026; dúvida 1 e interpretações 1, 2 e 4 do índice. **Conferido no código:** o `Api` ainda não regista logs nem lê configuração; o `AddSiGestao` recebe só o `IServiceCollection`; o `Exigir` de `ExigenciasExtensions` exige autenticação e recusa endpoints anónimos, por isso não serve para o envio; o `Api` não tem `InternalsVisibleTo`; os contentores do `Testing` arrancam no primeiro pedido e são fixtures do assembly. **Licenças** (nuspec da cache NuGet local): MailKit 4.18.2 MIT, MimeKit 4.18.2 MIT, BouncyCastle.Cryptography 2.7.0 MIT; o MimeKit traz ainda `System.Security.Cryptography.Pkcs` e o MailKit `System.Formats.Asn1` (Microsoft, MIT).

## Objectivo

Dar ao `Api` a infra-estrutura de email: `IEnviadorEmail`, a implementação SMTP com MailKit, a fila em memória com o serviço em segundo plano, as opções `Email`, o metadado `.ExigeEnvioEmail()` (503) e a codificação HTML. Dar ao kit de testes o `ContentorMailpit`.
**Fora:** modelos de email e endpoints que enviam (fases 5 a 9); descartar mensagens sem envio disponível (fase 6, com os avisos); OAuth2; repetir envios falhados.

## Critérios de aceitação

1. `dotnet build` passa; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGenericType" src/Simansoft.SiGestao.Api/Email src/Simansoft.SiGestao.Testing/Contentores/ContentorMailpit.cs` saem vazios. Um aviso `IL2xxx`/`IL3xxx` do MailKit pára a fase.
2. `dotnet list src/Simansoft.SiGestao.Api package --include-transitive` mostra MailKit 4.18.2, MimeKit 4.18.2 e BouncyCastle.Cryptography 2.7.0; `Directory.Packages.props` ganha só `MailKit` 4.18.2.
3. Os testes da tabela passam; os do Mailpit têm o trait `Contentor=Mailpit`; os de `Api.Tests` não têm trait e passam com o Docker parado.
4. `git diff origin/main -- .github/workflows/ci.yml` só muda as linhas `filtro` de `windows-latest` e `macos-26-intel`, cada uma com `--filter-not-trait Contentor=Mailpit`; os `name:` ficam iguais.
5. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/Simansoft.SiGestao.Comunidade src/*Migrations* src/Simansoft.SiGestao.Api.Contracts CHANGELOG.md` sai vazio.
6. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; os testes existentes passam sem mudanças.

## Desenho (`src/Simansoft.SiGestao.Api/Email/`, namespace `Simansoft.SiGestao.Api.Email`)

- **Público:** `IEnviadorEmail.EnviarAsync(MensagemEmail mensagem, CancellationToken ct)`; `sealed record MensagemEmail(string Tipo, string Destinatario, string Assunto, string Texto, string Html)`. O `Tipo` (código curto, por exemplo `confirmacao-email`) é o que os logs mostram (secção 7); `ExigenciasExtensions.ExigeEnvioEmail<TBuilder>()`.
- **`OpcoesEmail`** (interno): lido à mão de `IConfiguration` (sem binder), registado por fábrica a partir de `sp.GetService<IConfiguration>()`; chaves da secção 4. Por omissão `Seguranca` = `StartTls` e `Porta` = 587 (465 com `SslTls`); `Porta` não inteira ou `Seguranca` fora de `Nenhuma|StartTls|SslTls` lança `InvalidOperationException` com a chave.
- **Registo no `AddSiGestao`:** lê o `IConfiguration` que o `WebApplicationBuilder`/`HostApplicationBuilder` já põe na colecção (descritor com instância); com `Email:Smtp:Servidor`, `TryAddSingleton<IEnviadorEmail, EnviadorEmailSmtp>()`, para o da distro ganhar, registado antes ou depois. Regista também `FilaEmail` (singleton) e `AddHostedService<ServicoEnvioEmail>()`.
- **`EnviadorEmailSmtp`** (interno): por mensagem, `SmtpClient` novo: `ConnectAsync` (`None`, `StartTls`, `SslOnConnect`), `AuthenticateAsync` só com `Utilizador`, `SendAsync` de um `MimeMessage` com `BodyBuilder` (texto e HTML), `DisconnectAsync`.
- **`FilaEmail`** (interno): `Channel.CreateBounded<MensagemEmail>(1000)` (`FullMode = Wait`, um leitor); `bool Enfileirar(MensagemEmail)` com `TryWrite`, sem esperar; com a fila cheia devolve `false` e regista aviso com o `Tipo`. `bool Disponivel` = `IServiceProviderIsService.IsService(typeof(IEnviadorEmail))`, calculado uma vez.
- **`ServicoEnvioEmail : BackgroundService`** (interno): `StartAsync`, com `Disponivel`, lança `InvalidOperationException` «Falta a configuração Email:Remetente:Endereco.» (idem `Email:UrlCliente`) e o host não arranca. `ExecuteAsync` sai já sem envio; senão lê a fila e, por mensagem, cria um âmbito, resolve o `IEnviadorEmail` e envia. Falha (fora do cancelamento de paragem): `LogError` com o `Tipo` e o nome do tipo da excepção, **sem** passar a excepção ao logger (a mensagem do SMTP pode trazer o endereço). Logs com `[LoggerMessage]`. `// ponytail: um envio de cada vez; paralelizar se a fila não escoar.`
- **`ExigenciaEnvioEmail`** (interno, marca única) e **`.ExigeEnvioEmail()`**: `WithMetadata(marca)` e `AddEndpointFilter` que, sem `FilaEmail.Disponivel`, devolve `TypedResults.Problem("O envio de email não está disponível nesta instalação.", statusCode: 503)`. Não passa pelo `Exigir`: serve endpoints anónimos e não exige autenticação. O filtro corre depois da autenticação e da leitura do corpo (400 e 401 vêm antes).
- **`DocumentacaoOpenApi`:** `"503"` em `Descricoes`; com a marca, `PorAsync(..., 503, ...)` com `ProblemDetails`.
- **`CodificacaoHtml.Codificar(string valor) => WebUtility.HtmlEncode(valor)`** (interno): cobre `<`, `>`, `&`, `"` e `'`.
- **`Testing/Contentores/ContentorMailpit`** (público, `IAsyncDisposable`, construtor sem parâmetros, como fixture): `ContainerBuilder` do Testcontainers com `axllent/mailpit` numa etiqueta fixa (não `latest`; o codificador escolhe a estável mais recente, multi-arquitectura), portas 1025 e 8025, espera HTTP por `/livez`; `IniciarAsync(ct)` arranca uma vez (como o `Lazy` de `ContentoresSgbd`); `Servidor`, `PortaSmtp`; `LerMensagensAsync(ct)` lê `GET /api/v1/messages` e `GET /api/v1/message/{ID}` com `JsonDocument` e devolve `IReadOnlyList<MensagemMailpit>`, `sealed record MensagemMailpit(string De, IReadOnlyList<string> Para, string Assunto, string Texto, string Html)`.

## Testes a escrever

Testador. Auxiliar novo em `Api.Tests`: `EnviadorEmailMemoria : IEnviadorEmail` (raiz; as fases 5 a 9 reutilizam-no), com `Mensagens` e `Task<MensagemEmail> EsperarAsync(CancellationToken)`. Os enviadores que bloqueiam (respeitam o `ct`, para o host parar) e que falham ficam privados no ficheiro. O host «sem base» é o do `SiGestaoExtensionsTests`: slim, `TestServer`, `UseNpgsql` fictício, `LogsCapturados`, configuração em memória **antes** do `AddSiGestao`, e `app.MapPost("/teste/email", (FilaEmail f) => …).AllowAnonymous().ExigeEnvioEmail()`, que enfileira e responde 202.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Api.Tests/Email/FilaEmailTests.cs` | `Enfileirar_FilaCom1000Mensagens_DescartaARegista` | 1 000 `Enfileirar` sem leitor → `true`; a 1 001.ª → `false` e um aviso com o `Tipo`, sem o destinatário |
| `Api.Tests/Email/CodificacaoHtmlTests.cs` | `Codificar_CaracteresEspeciais_DevolveEntidades` | `<a href="x">'&` → `&lt;a href=&quot;x&quot;&gt;&#39;&amp;` |
| `Api.Tests/Email/EnvioEmailTests.cs` | `ExigeEnvioEmail_SemEnvioDisponivel_Responde503` | sem enviador nem `Email:Smtp` → 503 `problem+json`, `detail` do desenho |
| idem | `ExigeEnvioEmail_ComEnviadorDeTesteSemSmtp_EntregaAMensagem` | `EnviadorEmailMemoria` + remetente e `UrlCliente` → 202; a mensagem chega igual |
| idem | `Arrancar_ComEnvioEConfiguracaoEmFalta_NaoArranca` | `Com(SemRemetente, SemUrlCliente, PortaInvalida, SegurancaDesconhecida)` → `StartAsync` lança `InvalidOperationException` com `Email:Remetente:Endereco`, `Email:UrlCliente`, `Email:Smtp:Porta`, `Email:Smtp:Seguranca` |
| idem | `ExigeEnvioEmail_ComEnviadorQueBloqueia_RespondeNaMesma` | duas chamadas → 202 e 202 em menos de 5 s |
| idem | `Enviar_EnviadorFalha_RegistaTipoSemEndereco` | excepção com o endereço na mensagem → um registo com o `Tipo`; nenhum registo nem excepção capturada contém o endereço |
| idem | `AddSiGestao_ComEmailSmtpServidor_RegistaEnviadorEmailSmtp` | `Email:Smtp:Servidor` → `IEnviadorEmail` é `EnviadorEmailSmtp`; com um da distro registado depois, é o da distro |
| idem | `Documento_ExigeEnvioEmail_Documenta503` | `MapOpenApi` → a operação tem 503 com `application/problem+json` |
| `Testing.Tests/Contentores/ContentorMailpitTests.cs` (trait `Contentor=Mailpit` na classe; `[assembly: AssemblyFixture(typeof(ContentorMailpit))]`) | `EnviarAsync_EnviadorSmtpParaMailpit_DevolveTextoEHtmlPelaApi` | `EnviadorEmailSmtp` com `Seguranca=Nenhuma` e a porta do contentor, assunto único → `LerMensagensAsync` devolve-a com remetente, destinatário, texto e HTML |

## Ficheiros a tocar

- `Directory.Packages.props`: `MailKit` 4.18.2.
- `src/Simansoft.SiGestao.Api/Simansoft.SiGestao.Api.csproj`: `PackageReference` `MailKit`; `InternalsVisibleTo` de `Api.Tests` e `Testing.Tests`.
- `src/Simansoft.SiGestao.Api/Email/`: `IEnviadorEmail.cs`, `MensagemEmail.cs`, `OpcoesEmail.cs`, `EnviadorEmailSmtp.cs`, `FilaEmail.cs`, `ServicoEnvioEmail.cs`, `ExigenciaEnvioEmail.cs`, `CodificacaoHtml.cs` (novos).
- `SiGestaoExtensions.cs` (registo); `ExigenciasExtensions.cs` (`ExigeEnvioEmail`); `DocumentacaoOpenApi.cs` (503).
- `src/Simansoft.SiGestao.Testing/Contentores/ContentorMailpit.cs` e `MensagemMailpit.cs` (novos).
- `tests/Simansoft.SiGestao.Testing.Tests/*.csproj`: `ProjectReference` ao `Api`; `.github/workflows/ci.yml`: os dois filtros.
- Testes (testador): os da tabela e `Api.Tests/EnviadorEmailMemoria.cs`.

## Riscos

- **AOT:** evidência só numa biblioteca; o `RequestDelegateGenerator` com `AddEndpointFilter` e o `BackgroundService` provam-se no primeiro build (critério 1). O MimeKit puxa pacotes do .NET 10 (`Pkcs`, `Asn1`); um aviso `NU19xx` de auditoria com avisos como erros pára a fase.
- **Regressão:** todos os hosts passam a ter o serviço em segundo plano; sem envio sai logo e não valida nada, por isso os testes e a Comunidade actuais não mudam. O teste com `ValidateOnBuild` continua válido (`OpcoesEmail` por fábrica).
- **Configuração:** um host que registe o `IConfiguration` por fábrica, ou só depois do `AddSiGestao`, fica sem SMTP automático; o documentador di-lo.
- **Segurança:** a palavra-passe SMTP nunca vai a logs (sem `ProtocolLogger`); os cabeçalhos codifica-os o MimeKit (sem injecção de CRLF); a falha regista só o nome do tipo da excepção.
- **Concorrência:** `Enfileirar` não espera; um enviador lento atrasa só a fila. **Portabilidade entre SGBD:** sem efeito.
- **Mailpit em ARM64:** imagem multi-arquitectura; se falhar localmente, o CI Linux decide.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações (critério 5).
- **Documentação: sim.** `criar-uma-distro.md`: chaves `Email`, valores por omissão, o arranque que falha, trocar o `IEnviadorEmail` (antes ou depois do `AddSiGestao`), o `IConfiguration` do builder, SPF, DKIM e DMARC. `testes.md`: `ContentorMailpit`, o trait e os filtros do CI, `EnviadorEmailMemoria`. `api.md`: o 503 e a ordem (401 e 400 antes). `CHANGELOG.md`: não (só acrescenta API).

## Dúvidas para o responsável

1. **`Tipo` na `MensagemEmail`.** O índice lista quatro campos, mas a secção 7 pede o tipo nos logs. **Recomendação:** quinto campo `Tipo`. Alternativa: registar o assunto, que pode ter nomes de empresas.
2. **Configuração no `AddSiGestao`.** **Recomendação:** ler o `IConfiguration` já registado, sem mudar a assinatura. Alternativa: `AddSiGestao<T>(IConfiguration)`, que quebra as distros e o `Comandos.RegistarServicos`.
3. **MailKit 5.1.0** (MIT, já na cache, troca o MimeKit pelo `MimeKit.Core`). **Recomendação:** 4.18.2, que tem a evidência AOT; o 5.x numa fase própria.
4. **Critério 7 da especificação** («em `Directory.Packages.props`»). **Recomendação:** só o `MailKit`; os transitivos verificam-se pelo critério 2.
5. **Tamanho.** 79 linhas, pelo desenho e pela tabela, como a fase 10 da identidade. **Recomendação:** não dividir.

## Desvios na implementação

- **Registo do `IEnviadorEmail`:** o `AddSiGestao` regista sempre o `IEnviadorEmail` por fábrica (`TryAddSingleton`), e não só com `Email:Smtp:Servidor`. Com servidor devolve o `EnviadorEmailSmtp`; sem ele devolve o `EnviadorEmailIndisponivel` (ficheiro novo, não previsto no desenho), que marca o envio como indisponível.
- **`Disponivel`:** `FilaEmail.Disponivel` não usa `IServiceProviderIsService`. Resolve o `IEnviadorEmail` e conta como disponível qualquer um que não seja o `EnviadorEmailIndisponivel`.
- **Quando se decide:** «envio disponível» decide-se no arranque do host, quando o `ServicoEnvioEmail` cria a `FilaEmail` (singleton), com a configuração e os registos que existem então. Não se decide no registo nem se reavalia depois.
