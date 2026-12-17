# Fase 4 do auto-registo — `limitador-pedidos`

Fase 4 de `docs/planos/2026-12-16-auto-registo.md`. Contrato: secções 4 (`ProxiesConfiaveis`) e 8 de `docs/especificacoes/2026-11-30-auto-registo-design.md`; ADR 0021, 0003 e 0026; dúvidas 6 e 7 e interpretações 1 e 5 do índice. **Conferido no código:** cada `HostApi` e cada host «sem base» é uma aplicação nova, com singletons próprios, e nenhum teste actual passa de 6 entradas por host: as dúvidas 6 e 7 não obrigam a mudar testes existentes. O `HostApi` regista o `RelogioAjustavel` como `TimeProvider` e o `ContadorComandos` conta os comandos à base. O `PedidoMiddleware.RecusarAsync` já escreve `ProblemDetails`. O `TestServer` deixa o `RemoteIpAddress` nulo.

## Objectivo

Proteger os endpoints anónimos com as políticas por IP (`publico`, `autenticacao`), o contador com reserva da política `falhas-entrada` no `entrar` e os dois limitadores por email que as fases 5 a 9 chamam, com 429, `Retry-After` e o ponto de extensão para CAPTCHA. Na Comunidade, aceitar o `X-Forwarded-For` só dos `ProxiesConfiaveis`.
**Fora:** `registos-concluidos` (fase 9, reutiliza o `ContadorReservas`); ligar `publico` e os limitadores por email a endpoints (fases 5 a 9); redes CIDR em `ProxiesConfiaveis`; `X-Forwarded-Proto`/`Host`; limites partilhados entre instâncias.

## Critérios de aceitação

1. `dotnet build` passa; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGenericType" src/Simansoft.SiGestao.Api/Limites` saem vazios.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/*Migrations* src/Simansoft.SiGestao.Api.Contracts Directory.Packages.props` sai vazio (sem modelo, migrações, DTO nem pacotes).
3. Os testes da tabela passam; os testes existentes passam sem mudanças, além do `HostApi`.
4. O `OpenApiTests` da Comunidade continua verde, com o 429 de `entrar` e `renovar` em `application/problem+json`.
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho (`src/Simansoft.SiGestao.Api/Limites/`, namespace `Simansoft.SiGestao.Api.Limites`)

- **`ChaveIp.De(IPAddress?)`** (interno, estático): nulo → `""`, uma partição única (dúvida 6); IPv4 mapeado → `MapToIPv4()`; IPv4 → o endereço; IPv6 → os primeiros 8 bytes, o resto a zero, mais `/64`.
- **`ContadorReservas(string nome, int limite, TimeSpan janela, TimeProvider relogio, ILogger logger, int tecto = 100_000)`** (interno, `partial`): `Dictionary<string, Entrada>` (fila de horas e contagem em curso) sob **um só bloqueio**. `Reserva? Reservar(string chave, out TimeSpan esperar)`: tira as horas fora da janela; com horas + em curso ≥ limite devolve `null` e `esperar` = hora mais antiga + janela − agora (1 s se só houver em curso); senão conta mais uma em curso. `Reserva : IDisposable`: `Contar()` passa-a a evento com a hora (uma vez), e regista um aviso `[LoggerMessage]` com o nome e a chave quando o evento enche o limite; `Dispose()` devolve-a se não foi contada. Uma chave sem horas nem em curso apaga-se. Ao criar uma chave com `tecto` atingido, apaga as vazias e, se não chegar, as 10 % mais antigas pela última hora, sem reservas em curso. `// ponytail: bloqueio único e varrimento O(n) só no tecto; bloqueio por chave se o perfil o pedir.`
- **`LimitesPedidos(TimeProvider, ILogger<LimitesPedidos>)`** (interno, singleton, `IDisposable`): constantes `Publico = "publico"`, `Autenticacao = "autenticacao"`; `FalhasEntrada` = `ContadorReservas("falhas-entrada", 20, 1 h, …)`; `bool TentarEnvioPublico(string chave, out TimeSpan esperar)` e `TentarEnvioAutenticado(…)`, cada um sobre o seu `PartitionedRateLimiter<string>` de janela fixa, 3 por hora, `QueueLimit = 0` (a chave constrói-a cada fase); `static IResult Recusar(HttpContext, TimeSpan esperar)`: põe `Retry-After` em segundos inteiros, arredondado para cima, e devolve `TypedResults.Problem("Demasiados pedidos. Tente de novo mais tarde.", 429)`.
- **Registo no `AddSiGestao`:** `TryAddSingleton<LimitesPedidos>()`; `AddRateLimiter` com `RejectionStatusCode = 429`, `OnRejected` que lê `MetadataName.RetryAfter` (sem ela, a janela) e executa o `Recusar`, e as políticas `publico` (10/min) e `autenticacao` (60/min), `GetFixedWindowLimiter(ChaveIp.De(ctx.Connection.RemoteIpAddress), …)`, `QueueLimit = 0`.
- **`UseSiGestao`:** `.UseRateLimiter()` logo depois do `RecusarCorpoIlegivelAsync`, antes da autenticação; o comentário diz que o `UseForwardedHeaders` da distro vem antes.
- **`IFiltroCaptcha : IEndpointFilter`** (público, vazio) e `ComCaptcha<TBuilder>()` (interno): `AddEndpointFilter` que, com um `IFiltroCaptcha` nos serviços do pedido, delega nele; senão segue.
- **`AutenticacaoEndpoints`:** o grupo ganha `.RequireRateLimiting(LimitesPedidos.Autenticacao)`; `entrar` ganha `.ComCaptcha()` e os parâmetros `LimitesPedidos` e `HttpContext`. Depois do 400 (que não verifica nada), `using var reserva = limites.FalhasEntrada.Reservar(ChaveIp.De(…), out var esperar)`; sem reserva, `Recusar`. Cada caminho que hoje devolve `Recusar(MensagemGenerica)` chama antes `reserva.Contar()`; sucesso, excepção e cancelamento devolvem-na no `Dispose`.
- **`DocumentacaoOpenApi`:** `"429"` em `Descricoes`; com `EnableRateLimitingAttribute` nos metadados, `PorAsync(…, 429, …)` e o cabeçalho `Retry-After` (inteiro) na resposta.
- **Comunidade (`Comandos.ConstruirHost`):** lê `ProxiesConfiaveis:N` (`IPAddress.TryParse`; inválido lança `InvalidOperationException` com a chave) e chama, antes do `UseSiGestao()`, `UseForwardedHeaders` com `XForwardedFor`, `KnownProxies` e `KnownIPNetworks` limpos (sem a confiança por omissão no loopback), só os configurados, e `ForwardLimit = null`.

## Testes a escrever

Testador. Auxiliar novo `Api.Tests/IpTeste.cs`: `Usar(WebApplication)` põe um middleware que, com o cabeçalho `X-Ip-Teste`, define o `RemoteIpAddress`. O `HostApi` chama-o antes do `UseSiGestao`, mapeia `/v1/teste/publico` (anónimo, `RequireRateLimiting("publico")`) e ganha `string? ip = null` em `EntrarAsync` e `RenovarAsync`. «Sem base» = host do `EnvioEmailTests`, com `UseSiGestao`, `MapSiGestao` e `IpTeste`.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Api.Tests/Limites/ChaveIpTests.cs` | `De_Endereco_DevolveChave` | `203.0.113.7` e `::ffff:203.0.113.7` → `203.0.113.7`; `2001:db8:1:2:aaaa::1` e `2001:db8:1:2:bbbb::2` → `2001:db8:1:2::/64`; `2001:db8:1:3::1` → outra; nulo → `""` |
| `Api.Tests/Limites/ContadorReservasTests.cs` (`RelogioAjustavel`, limite 3) | `Reservar_LimiteCheioDeEventos_RecusaComEspera` | 3 × reservar e `Contar` → a 4.ª é `null` e `esperar` = 1 h |
| idem | `Reservar_EventosForaDaJanela_Aceita` | relógio + 1 h 1 s → reserva |
| idem | `Dispose_SemContar_DevolveELimpaAChave` | 3 em curso → 4.ª `null`; `Dispose` de uma → reserva; todas devolvidas → 0 chaves |
| idem | `Contar_DepoisDispose_ContaUmaVez` | `Contar`, `Contar`, `Dispose` → 1 evento, 0 em curso |
| idem | `Reservar_TectoAtingido_DescartaAsMaisAntigas` | `tecto` 10, limite 1, 10 chaves com um evento a horas crescentes, 11.ª chave → ≤ 10 chaves e a mais antiga volta a reservar |
| `Api.Tests/Limites/LimitesPedidosTests.cs` | `TentarEnvio_QuartoNaMesmaHora_Recusa` | por contador: 3 → `true`; 4.º → `false`, `esperar` > 0; outra chave → `true` |
| idem | `TentarEnvio_ContadoresSeparados_NaoSePartilham` | 3 públicos para `X` → o autenticado para `X` passa |
| `Api.Tests/Limites/LimitesIpTests.cs` (sem base) | `Autenticacao_61PedidosNoMinuto_Responde429ComRetryAfter` | 60 `renovar` vazios → 400; o 61.º, `renovar` ou `entrar` → 429 `problem+json`, `detail` do desenho, `Retry-After` entre 1 e 60 |
| idem | `Autenticacao_ChaveIp_PartilhaOuSepara` | depois de 60 de A: B no mesmo /64, A mapeado em IPv6, e sem IP depois de 60 sem IP → 429; outro IP → 400 |
| idem | `Publico_11PedidosNoMinuto_Responde429` | `/v1/teste/publico` → 10 × 200, 11.º 429 |
| idem | `Documento_EntrarERenovar_Documentam429` | `MapOpenApi` → 429 com `application/problem+json` e cabeçalho `Retry-After` |
| `Api.Tests/Limites/FalhasEntradaTests.cs` (nos SGBD, IP fixo) | `Entrar_20Falhas_21aResponde429SemVerificar` | `(sgbd, Certa\|Errada)`: 20 falhas com emails inexistentes; a 21.ª para um utilizador real → 429, `Retry-After` ≈ 3600, 0 comandos à base, `TentativasFalhadas` 0; outro IP → 200 |
| idem | `Entrar_SucessosNaoContam` | 25 entradas certas e 20 erradas → nenhuma 429 |
| idem | `Entrar_19FalhasE60EmSimultaneo_VerificaUma` | 19 falhas postas pelo `LimitesPedidos` do host; 60 em paralelo → um 401 e 59 429 |
| idem | `Entrar_ErroDuranteAVerificacao_DevolveOLugar` | `(sgbd, Excepcao\|Cancelamento)`: 19 falhas; interceptor de comandos que lança uma vez `InvalidOperationException` ou `OperationCanceledException` → o pedido falha; a seguinte, certa → 200 |
| idem | `Entrar_UmaHoraDepois_LibertaAsFalhas` | 20 falhas; `Relogio` + 1 h 1 s → 200 |
| idem | `Entrar_ComFiltroCaptcha_PassaPeloFiltro` | `(sgbd, Aceita\|Recusa)`: filtro registado; aceita → 200, chamado uma vez; recusa → o 400 do filtro, 0 comandos |
| idem | `Entrar_LimiteAtingido_RegistaAChaveSemEmail` | 20 falhas → um aviso com `falhas-entrada` e o IP, sem nenhum dos emails |
| `Comunidade.Tests/ComandosTests.cs` (sem base) | `ConstruirHost_ProxiesConfiaveis_IpDoForwardedFor` | `/teste/ip` por `mapearExtra`, `TestServer.SendAsync` com origem e `X-Forwarded-For: 203.0.113.9`: proxy listado → `203.0.113.9`; outra origem → a origem; sem lista, origem `127.0.0.1` → `127.0.0.1` |
| idem | `ConstruirHost_ProxyInvalido_Lanca` | `ProxiesConfiaveis:0=abc` → `InvalidOperationException` com `ProxiesConfiaveis:0` |

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Api/Limites/`: `ChaveIp.cs`, `ContadorReservas.cs`, `LimitesPedidos.cs`, `IFiltroCaptcha.cs` (novos).
- `SiGestaoExtensions.cs` (registo e `UseRateLimiter`); `Seguranca/AutenticacaoEndpoints.cs`; `DocumentacaoOpenApi.cs` (429).
- `src/Simansoft.SiGestao.Comunidade/Comandos.cs` (`ProxiesConfiaveis`, `UseForwardedHeaders`).
- Testes (testador): os da tabela, `Api.Tests/IpTeste.cs`, `HostApi.cs`; `HostComunidade.cs` só se precisar de expor o `TestServer`.

## Riscos

- **Regressão:** distros atrás de um proxy sem `UseForwardedHeaders` passam a ter todos os clientes num só IP (60 entradas por minuto e 20 falhas por hora para a instalação inteira); vai para o `CHANGELOG.md` e para o guia. Pedidos sem IP partilham uma partição (dúvida 6).
- **AOT:** `AddRateLimiter` com janela fixa está na evidência; `RequireRateLimiting`, o `PartitionedRateLimiter.Create` e o `UseForwardedHeaders` provam-se no primeiro build (critério 1).
- **Concorrência:** o bloqueio único serializa reservas; a reserva antes da verificação impede ultrapassar o limite. O `Dispose` tolera uma chave já descartada.
- **Memória:** o contador tem tecto; os limitadores por email apagam as partições ociosas, mas guardam até uma hora de chaves (cada pedido já passa por `publico` ou pela autenticação).
- **Segurança:** o tecto deixa um atacante com muitos /64 apagar as falhas antigas (aceite pela especificação); os logs levam a chave IP, nunca emails nem palavras-passe. **SGBD:** sem efeito.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo nem migrações (critério 2).
- **Documentação: sim.** `api.md`: 429, `Retry-After`, as políticas e os limites, pedido sem IP. `criar-uma-distro.md`: `UseForwardedHeaders` antes do `UseSiGestao`, `ProxiesConfiaveis` na Comunidade, registar um `IFiltroCaptcha`, limites em memória por instância. `testes.md`: `IpTeste` e o `X-Ip-Teste`. `CHANGELOG.md`: sim, pela regressão acima.

## Dúvidas para o responsável

1. **Bloqueio único** em vez de «por chave» (índice): mais simples e sem corrida ao apagar chaves vazias; o trabalho sob o bloqueio é de microssegundos. Alternativa: `ConcurrentDictionary` com bloqueio por entrada.
2. **400 antes da reserva** em `entrar`: um corpo sem email ou palavra-passe não verifica nada e responde 400 mesmo com o IP travado.
3. **Um só `LimitesPedidos`** com o contador e os dois limitadores por email, em vez de dois singletons; a fase 9 junta-lhe `RegistosConcluidos`.
4. **`ProxiesConfiaveis`** só com endereços, sem a confiança por omissão no loopback, `ForwardLimit` sem limite; recusa o arranque com um endereço inválido.
5. **Tamanho:** 84 linhas, mais do que as 60 da regra, pela tabela de testes. **Recomendação:** não dividir, como na fase 3. Alternativa: 4a (políticas por IP, 429, OpenAPI, Comunidade) e 4b (contador, `falhas-entrada`, limitadores por email, CAPTCHA).
