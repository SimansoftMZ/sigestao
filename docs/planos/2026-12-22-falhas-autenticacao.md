# `falhas-autenticacao` — falhas dos fornecedores e da chave de acesso

Issues [#150](https://github.com/SimansoftMZ/sigestao/issues/150), [#163](https://github.com/SimansoftMZ/sigestao/issues/163) e [#146](https://github.com/SimansoftMZ/sigestao/issues/146); ADR 0021 e 0023. Branch `fix/falhas-autenticacao`, a partir da `main` com o `limites-autenticacao`.

## Objectivo

Responder 503, sem contar como falha de entrada, quando é o fornecedor externo que falha, e deixar no log a categoria das falhas que hoje são mudas. Revê duas decisões escritas em `api.md`: «sem 503» no OIDC e «nada se regista em log» na chave de acesso. **Fora:** #156, #157 e #159; os limites do PR anterior; métricas; respostas 200 do Graph com corpo inválido (continuam nulas); o kit `EmissorOidcFalso`. **Decidido pelo responsável em 2026-12-29:** o 503 do Graph e o registo de chaves com origem recusada também deixam um aviso.

## Critérios de aceitação

1. `dotnet build` sem avisos novos (`IL2xxx`/`IL3xxx` incluídos), `dotnet test --no-build --coverlet` verde e `dotnet format --verify-no-changes` limpo; nenhum ficheiro em `src/` contém «só no clássico».
2. Sem configuração em cache, metadados ou JWKS inacessíveis dão 503 na entrada, na associação e no convite, nos quatro fornecedores, sem contar nem gastar o nonce, e um aviso com o fornecedor e o tipo do erro.
3. Nonce inválido ou token ilegível dão nulo sem nenhuma descarga; o cancelamento do pedido propaga-se; com configuração em cache, uma renovação falhada não dá 503.
4. Os erros passageiros do Graph, e o Graph inacessível, dão 503 sem contar, com um aviso que só traz o estado HTTP e o código (quando os há) ou o tipo do erro; os outros 4xx com erro do Graph dão a recusa de hoje, com um aviso que só traz o estado HTTP e o código.
5. Cada 401 da chave de acesso deixa um só registo com a categoria: aviso na origem recusada, informação nas outras. O registo de uma chave com origem recusada continua a dar 400 e deixa um aviso. Nenhum log traz token, nonce, chave, URI, origem nem a mensagem do Graph.

## Desenho

- **#150, ordem.** Em `ValidarAsync`, depois do `Unprotect` do nonce e do ramo clássico: (1) `ReadJsonWebToken(token)`, com `ArgumentException` e `SecurityTokenException` a darem nulo; o `CanReadToken` não chega, porque aceita `a.b.c`; (2) `ConfigurationManager.GetBaseConfigurationAsync(ct).WaitAsync(ct)`; (3) o `ValidateTokenAsync` de hoje. O `WaitAsync` é preciso porque a descarga é partilhada e não segue o `ct`.
- **#150, tradução.** No passo 2, `catch (Exception e) when (e is not OperationCanceledException || !ct.IsCancellationRequested)` escreve o aviso com `(e.InnerException ?? e).GetType().Name` e lança `FornecedorIndisponivelException`, sem a original. O timeout do `HttpClient` cai aqui; o `ct` cancelado propaga-se. Metadados que não são JSON também dão 503. O `catch` do passo 3 fica como está: só apanha falhas inesperadas do token, que dão nulo. Com cache, o `ConfigurationManager` devolve a antiga e renova em fundo, sem código nosso. Os três consumidores já traduzem a excepção; não mudam.
- **#163.** Em `GraphAsync`, 5xx, 407 e 429 lançam sem ler o corpo. Nas outras respostas sem sucesso lê-se `RespostaErroFacebook` (`error` com `code` e `is_transient`): sem `error` ou sem `code`, `is_transient` verdadeiro, ou código 1, 2, 4, 17, 32 ou 613, lança; senão, aviso e nulo. Um 3xx segue a mesma regra: o Graph não redirecciona estes pedidos. Antes de cada `FornecedorIndisponivelException` do Graph escreve-se um aviso: com o estado e o código, se houve resposta; com o tipo do erro, como no OIDC, se não houve (rede ou timeout). O `ct` cancelado propaga-se sem aviso. A leitura tolerante do corpo passa a um método usado também pelo 200.
- **#146, categorias.** `ValidarAsync` devolve `(Utilizador?, string? Falha)` e `EntrarChaveAcessoAsync` escreve uma linha junto do `reserva.Contar()`: «credencial mal formada», «estado inválido», «asserção recusada», «origem recusada», «estado já usado», «conta que não pode entrar», «contador que não sobe» e «corrida» (gravação concorrente, ou chave apagada entretanto). O `PasskeyHandler` já recusa um contador que não sobe, por isso o caso normal aparece como «asserção recusada»; o nosso ramo só o vê numa corrida.
- **#146, origem e log.** O `ValidateOrigin` só marca `HttpContext.Items[AutenticacaoEndpoints.OrigemRecusada]`; quem escreve são os endpoints, quando a marca existe: o de entrada, se a asserção falha, e o `ChavesAcessoEndpoints.RegistarAsync`, se a atestação falha. Assim há um só aviso por pedido, sem o valor da origem; a resposta do registo de chaves não muda. `LoggerMessage` em classes `partial`; no endpoint, que é estático, um `ILoggerFactory` com `CreateLogger(typeof(AutenticacaoEndpoints))` e um só método, com o `LogLevel` por parâmetro.

## Testes a escrever

Testador. Em `Api.Tests`. **Apoio:** `LogsCapturados` ganha `PorNivel` (nível e mensagem), sem mudar `Registos`. O `Cenario` passa um logger ao validador e aceita um `ct`. No `HandlerGraphFalhado`, os modos `MetadadosLimitado*` e `JwksLimitado*` passam a `Metadados500`, `MetadadosRede`, `Jwks500` e `JwksRede`, para qualquer fornecedor; entram `MetadadosTimeout`, `MetadadosPresos`, `ErroGraph4` e `ErroGraph190` (este com um texto próprio na mensagem), `RespostaGraph` (estado, corpo e tipo) e `PedidosMetadados`.
- **`Externos/ValidadorTokensExternosTests`** (sem base):
  - `ValidarAsync_MetadadosInacessiveis_LancaSemGastarNonce` (Google, Apple, Microsoft e `FacebookLimitado` × `Metadados500`, `MetadadosRede`, `MetadadosTimeout`, `Jwks500` e `JwksRede`; um aviso, sem token, nonce, `sub` nem URI; sem a falha, o mesmo nonce passa);
  - `ValidarAsync_LixoComMetadadosInacessiveis_NuloSemDescarregar` (nonce inválido; tokens `lixo` e `a.b.c`; zero `PedidosMetadados`, zero avisos);
  - `ValidarAsync_PedidoCanceladoNaDescarga_PropagaCancelamento` (`MetadadosPresos`; cancela depois de o pedido chegar; `OperationCanceledException`, sem aviso);
  - `ValidarAsync_RenovacaoFalhadaComCache_ContinuaAValidar` (um token bom; depois `MetadadosRede`, um `kid` desconhecido dá nulo e outro token bom passa);
  - `ValidarAsync_FacebookErroPassageiroDoGraph_LancaSemGastarNonce` (400 com os códigos 1, 2, 4, 17, 32 e 613; 190 com `is_transient`; 429 e 407 vazios; 403 em HTML; 400 com `{}`; 500; rede e timeout; um aviso com o estado e o código, ou com o tipo do erro, sem a mensagem, o token, o `AppSecret` nem `graph.facebook.com`);
  - `ValidarAsync_FacebookErroDoGraph_NuloComAviso` (400/190, 400/100, 401/190, e 400/190 em `text/javascript`; um aviso com o estado e o código, sem a mensagem, o token, o `AppSecret` nem `graph.facebook.com`).
- **Nos SGBD:** `FacebookTests.EntrarExterno_FacebookErroDoGraph_Responde401ContaEAvisa` (`ErroGraph190`) e `LoginsExternosTests.Associar_MetadadosInacessiveis_Responde503` (Google, `MetadadosRede`; nada gravado). Em `EntradaChaveAcessoTests`, `Entrar_OrigemForaDaLista_Responde401ContaEAvisa` (chave registada num host; entrada noutro, na mesma base, com outras `Origens`; um aviso, sem a origem) e `Entrar_ChaveAlteradaAntesDeGravar_RegistaCorrida` (`AntesDeGravar`; 401 e informação).
- **A actualizar, fornecedores:** `FacebookTests.EntrarExterno_FacebookLimitadoComMetadadosOuJwksEmFalha_Responde401` passa a `…_Responde503SemContar` (21 pedidos, como no clássico), com os modos novos em `CasosFalhaOidcLimitado`; `CasosFalhaEntrada` e `CasosFalhaAssociar` ganham `ErroGraph4`. `ConvitesAceitarExternoTests.Aceitar_ExternoFacebookComGraphEmFalha_Responde503SemGastarConviteNemNonce` passa a `Aceitar_ExternoComFornecedorEmFalha_…`, com `ErroGraph4` e, com a Google, `MetadadosRede`.
- **A actualizar, chave de acesso:** em `EntradaChaveAcessoTests`, conferem também o registo único, em informação, `Entrar_EstadoInvalido_…`, `Entrar_CredencialDesconhecida_…`, `Entrar_AssinaturaAlterada_…`, `Entrar_CredencialMalFormada_…` (duas categorias, conforme o caso), `Entrar_RpIdErrado_…`, `Entrar_ContadorNaoSobe_…` e `Entrar_UtilizadorInactivo_…`; `Entrar_DuasAssercoesSimultaneas…` aceita «asserção recusada», «contador que não sobe» ou «corrida». `ChavesAcessoTests.Registar_OrigemNaoConfigurada_Responde400` passa a `…_Responde400EAvisa` (um só aviso, sem a origem). Nenhum teste actual exige a ausência de logs: os `*_Logs_Sem*` só proíbem segredos e ficam iguais.

**Membros novos** (`internal`): `RespostaErroFacebook`, `ErroFacebook`, `AutenticacaoEndpoints.OrigemRecusada` e o parâmetro final `ILogger<ValidadorTokensExternos>` no construtor do validador.

## Ficheiros a tocar

- `Api/Externos/ValidadorTokensExternos.cs`: a ordem, a tradução, o Graph, os avisos e os comentários. `GraphFacebook.cs` e `Api/ApiJsonContext.cs`: o DTO do erro. `FornecedorIndisponivelException.cs`: o resumo.
- `Api/Seguranca/AutenticacaoEndpoints.cs`: categorias, log e descrição do `externo`. `LoginsExternosEndpoints.cs` e `ConvitesEndpoints.cs`: só a descrição («se o fornecedor não responder, dá 503»). `Api/SiGestaoExtensions.cs`: a marca no `ValidateOrigin`. `Api/Seguranca/ChavesAcessoEndpoints.cs`: o aviso da origem recusada no registo.

## Riscos

- **Volume de log.** Em `externo` e `chave-acesso`, cada falha registada conta: no máximo 20 linhas por hora e por IP, também em paralelo. O `convites/aceitar` não usa a `falhas-entrada`: a recusa do Graph fica pelo `publico` (10 por minuto e por IP) e exige um link de convite pendente. A associação exige sessão recente, mas não tem limite. O registo de chaves tem o do PR anterior: no máximo 30 avisos por hora e por utilizador.
- **503 sem contar.** Fica só o `autenticacao`: até 60 avisos e 60 pedidos ao fornecedor por minuto e por IP (10 no convite), enquanto durar a falha. Sem cache, as descargas fazem-se uma de cada vez, até 10 s cada documento: numa rede que não responde, os pedidos esperam em fila. Já era assim; o `ct` passa a tirar da fila quem desiste.
- **Segurança:** um token enorme que o Graph recuse com um corpo que não é JSON (por exemplo, 414) dá 503 sem contar; não ajuda a adivinhar nada. **Limite conhecido:** com cache antiga e as chaves do fornecedor já rodadas, um token bom continua a dar 401.
- **Compatibilidade:** 401 e 400 passam a 503 nestes casos; sem mudança de DTO público. **AOT:** JSON por source generator, sem reflexão. **SGBD e concorrência:** sem consultas novas.

## Etapas condicionais

- **Revisão de dados: não**; sem modelo nem migrações.
- **Documentação: sim.** `api.md`: «Logins externos», «Entrar com chave de acesso» (as categorias e os níveis), «Chaves de acesso» (o aviso da origem no registo), «Entrar com um fornecedor» (tabela, nonce, Facebook e logs), a tabela do convite e «Limites de pedidos». `criar-uma-distro.md`: diagnosticar metadados inacessíveis, o par `AppId`/`AppSecret` (o aviso com o código substitui «sem nenhuma linha no log»), as `Origens` (aviso) e um RP ID errado («asserção recusada»), e o 503 do Limited Login. `CHANGELOG.md`: uma entrada, pelo 503 novo. Sem ADR novo: nenhum fixa estas duas decisões.
