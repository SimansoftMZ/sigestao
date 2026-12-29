# `limites-autenticacao` — limites do registo de chaves, do corpo e do `metodos`

Issues [#142](https://github.com/SimansoftMZ/sigestao/issues/142), [#145](https://github.com/SimansoftMZ/sigestao/issues/145) e [#129](https://github.com/SimansoftMZ/sigestao/issues/129); ADR 0021 e 0023. Branch `fix/limites-autenticacao`. A [#151](https://github.com/SimansoftMZ/sigestao/issues/151) só se fecha: já ficou resolvida no #162.

## Objectivo

Impedir que um utilizador encha o registo de uso único e que um anónimo envie corpos enormes, e dar ao `GET autenticacao/metodos` um contador próprio, para não gastar o do login. **Fora:** `RegistoUsoUnico` (continua a falhar fechado); limite nas `/opcoes`; limite do corpo na `/v1` inteira ou nas rotas autenticadas; `Cache-Control`; #146, #150, #159 e #163.

## Critérios de aceitação

1. `dotnet build` sem avisos novos (`IL2xxx`/`IL3xxx` incluídos), `dotnet test --no-build --coverlet` verde e `dotnet format --verify-no-changes` limpo.
2. A 31.ª tentativa de `POST eu/chaves-acesso` do mesmo utilizador numa hora responde 429 com `Retry-After`; outro utilizador e as `/opcoes` não são afectados.
3. Em Kestrel, um corpo de 65 537 bytes nos três grupos anónimos responde 413 em `ProblemDetails`, com `Content-Length` e com `chunked`; um de 65 536 passa.
4. Com a política `autenticacao` esgotada, `metodos` responde 200; o 61.º `metodos` no minuto responde 429 e `renovar` continua a responder.

## Desenho

- **#142.** `LimitesPedidos.TentarRegistoChaveAcesso(string chave, out TimeSpan esperar)`: um `ContadorReservas("registo-chave-acesso", 30, 1 hora)` pelo `Tentar` que já existe, com a chave `utilizador:{id:N}`, como no `eu/email/confirmar`. Em `RegistarAsync` chama-se **depois do `Unprotect` com sucesso e logo antes do `usados.TentarUsar`**: nome, credencial ou estado inválidos (400) nunca ocupam o registo e não contam. Um estado válido repetido conta, embora não ocupe: evita uma reserva com dois desfechos e só afecta quem o repete. O 429 não gasta o estado.
- **Log.** O contador usa o `logger`: escreve um aviso ao 30.º evento, com o identificador. É um GUID aleatório, sem nome nem email; o ADR 0021 só proíbe tokens, palavras-passe e emails, e o aviso permite achar a conta que abusa.
- **#145.** `Limites/LimiteCorpo.cs`: `internal sealed class LimiteCorpo : IRequestSizeLimitMetadata`, com `Instancia` e `MaxRequestBodySize` = 65 536, posta com `.WithMetadata(LimiteCorpo.Instancia)` nos três grupos (os subgrupos herdam). Não se usa o `RequestSizeLimitAttribute`, que é um filtro do MVC. O maior pedido legítimo é o convite com `externo`: token 16 KB, nonce 1 KB, token do convite, nome e palavra-passe, cerca de 20 KB; a asserção WebAuthn e os tokens de registo e de renovação têm poucos KB.
- **Resposta 413.** `RecusarCorpoIlegivelAsync` dá «O corpo do pedido é demasiado grande.» nos dois caminhos: a excepção com estado 413 e o estado 413 sem corpo, ao lado do 415. Sem o número na mensagem, porque também serve o limite por omissão do Kestrel e os das distros.
- **OpenAPI.** Nas operações com corpo e `IRequestSizeLimitMetadata` nos metadados, `PorAsync(413)`; `Descricoes` ganha «413» com a mesma frase. `RegistarAsync` ganha `.ProducesProblem(429)`; o `Retry-After` já sai sozinho.
- **#129.** `LimitesPedidos.Metodos = "metodos"` e `AddPolicy(LimitesPedidos.Metodos, … PorIp(contexto, 60))`; o endpoint troca de política.

## Testes a escrever

Testador. Em `Api.Tests`, salvo indicação. O `ConstruirAsync` do `LimitesIpTests` ganha `bool kestrel = false` (`UseUrls("http://127.0.0.1:0")` em vez do `UseTestServer`; endereço em `aplicacao.Urls`) e o endpoint anónimo `GET /v1/teste/corpo-grande`, que lança `BadHttpRequestException("segredo", 413)`.
- **`Limites/LimitesPedidosTests`:** `TentarRegistoChaveAcesso_31NaMesmaHora_RecusaELibertaUmaHoraDepois` (30 `true`; a 31.ª `false` com `esperar` > 0; outra chave `true`; +1 h `true`).
- **`Seguranca/ChavesAcessoTests`** (nos SGBD): `Registar_31TentativasNaHora_Responde429` (30 pedidos com estado de `Forjar` e credencial `{}` dão 400; o 31.º, com credencial e estado reais, dá 429 com `Retry-After`; `/opcoes` 200; outro utilizador 201; o log tem o id e não tem o email); `Registar_EstadoInvalido_NaoGastaOLimite` (30 pedidos com estado alterado, 400; o seguinte, válido, 201).
- **`Limites/LimitesIpTests`** (sem base):
  - `Anonimos_CorpoAcimaDoLimite_Responde413` (Kestrel, `autoRegisto`; `Theory`: `entrar`, `registo` e `convites/aceitar` × `Content-Length` e `chunked`; espaços e `{}`, 65 537 bytes no total, para caberem nos buffers do loopback) confere o `detail`;
  - `Entrar_CorpoNoLimite_NaoResponde413` (Kestrel; email e palavra-passe vazios com espaços até 65 536 bytes: 400 «Indique o email e a palavra-passe.»);
  - `Pedido_ExcepcaoComEstado413_RespondeAMesmaMensagem` (`/v1/teste/corpo-grande`; a resposta não traz «segredo»);
  - `Rotas_AnonimasDoSiGestao_TemLimiteDoCorpo` (`EndpointDataSource`, `autoRegisto`: todo o endpoint em `/v1/seguranca/` com `IAllowAnonymous` e método diferente de GET tem 65 536; a lista inclui os três grupos; `POST eu/palavra-passe` não tem limite);
  - `Metodos_AutenticacaoEsgotada_Responde200`; `Metodos_61PedidosNoMinuto_Responde429ENaoGastaAutenticacao` (com `Retry-After`; `renovar` 400).
- **A actualizar:** `LimitesIpTests.Autenticacao_61PedidosNoMinuto_Responde429ComRetryAfter` perde o caso `metodos`; os `Documento_*` da confirmação anónima, recuperação, registo e aceitação ganham 413. Em `Comunidade.Tests/OpenApiTests`: 413 nas listas exactas de `entrar`, `renovar`, `chave-acesso` e `externo`, 429 no `POST eu/chaves-acesso`, e `InlineData(413)` em `Documento_EstadoSemTextoProprio_GanhaDescricaoGenerica`. `MetodosTests` não muda.

**Membros novos:** `LimiteCorpo`, `LimitesPedidos.Metodos` e `LimitesPedidos.TentarRegistoChaveAcesso`; todos `internal`.

## Ficheiros a tocar

- `Api/Limites/LimitesPedidos.cs`: o contador, o método e a constante; o resumo deixa de dizer só «anónimos». `Api/Limites/LimiteCorpo.cs`: novo.
- `Api/SiGestaoExtensions.cs`: a política `metodos`. `Api/DocumentacaoOpenApi.cs`: o 413.
- `Api/Seguranca/PedidoMiddleware.cs`: o 413 nos dois caminhos.
- `Api/Seguranca/ChavesAcessoEndpoints.cs`: o limite em `RegistarAsync`, o 429 e a descrição.
- `Api/Seguranca/AutenticacaoEndpoints.cs`, `RegistoEndpoints.cs`, `ConvitesEndpoints.cs`: `LimiteCorpo` no grupo anónimo; no primeiro, a política do `metodos`.

## Riscos

- **Segurança:** com estados de 5 minutos, encher os 100 000 lugares pelo registo de chaves passa a pedir mais de 3 300 contas em simultâneo. O contador é por instância, como os outros. Um IP passa a poder fazer 60 `metodos` além dos 60 de autenticação; o `metodos` não lê a base.
- **Regressão:** o `TestServer` ignora o limite do corpo, por isso só os testes em Kestrel provam o 413. Noutro servidor sem `IHttpMaxRequestBodySizeFeature`, o limite não actua. O estado 413 sem corpo de um endpoint de distro passa a levar `ProblemDetails`, como já acontece com o 415.
- **Compatibilidade:** 413 e 429 são respostas novas em rotas existentes; sem mudança de DTO nem de tipos públicos. **AOT:** metadados e delegates estáticos, sem reflexão. **SGBD:** sem consultas novas. **Concorrência:** o `ContadorReservas` já é atómico.
- **ADR 0021:** diz 10 por minuto nos «outros endpoints anónimos», mas o `metodos` já tinha 60; o valor não muda, só o contador. Sem ADR novo.

## Etapas condicionais

- **Revisão de dados: não**; sem modelo nem migrações.
- **Documentação: sim.** `api.md`: «Rotas» (`metodos` e `POST eu/chaves-acesso`), «Registo numa distro» (políticas), «Limites de pedidos» (tabela, política `metodos`, 30 por hora por utilizador, 64 KB do corpo), «Formas de entrar», «Chaves de acesso» (429, que não gasta o estado), a linha do 413 nas tabelas dos endpoints anónimos com corpo, «Erros» (o 413 sai da linha genérica do 408) e «OpenAPI». `glossario.md`: «Limite de pedidos»; `testes.md`: «Limites», com o host Kestrel. `CHANGELOG.md`: uma entrada, porque os clientes passam a poder receber 413 e 429 nestas rotas.
