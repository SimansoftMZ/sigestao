# Fase 2 do auto-registo — `gestor-convites`

Fase 2 de `docs/planos/2026-12-16-auto-registo.md`; as dúvidas 4, 5 e 8 e as interpretações desse índice são contrato. Especificação: secções 5 e 6 de `docs/especificacoes/2026-11-30-auto-registo-design.md`. ADR 0019, 0021, 0024 (cancelamentos pelo `SaveChanges`), 0025 e 0028. A fase 1 (`Convite`, `EstadoConvite`, `EmailConfirmado`) já está na `main`.

## Objectivo

As regras dos convites (convidar, cancelar, reenviar, aceitar) ficam num `GestorConvites` estático no `Core`, dentro da transacção do chamador e com o bloqueio do perfil Administrador do `GestorAcessos`; dar um acesso passa a cancelar os convites pendentes desse email. Apagar um perfil passa para o `GestorAcessos`, com o bloqueio, e o `DELETE /v1/seguranca/perfis/{id}` chama-o numa transacção dentro da estratégia de execução.
**Fora:** endpoints de convites, tokens e emails (fases 7 e 8); tradução das recusas do `GestorConvites` em HTTP (fase 7); qualquer mudança ao modelo EF ou migração; `CriarPerfilAdministradorAsync` (empresa nova, sem convites).

## Critérios de aceitação

1. `dotnet build` passa (avisos como erros); `git diff origin/main -- src | rg "SuppressMessage|NoWarn|pragma warning disable"` sai vazio.
2. `GestorConvitesTests`, `GestorConvitesConcorrenciaTests`, `GestorAcessosTests` e `GestorAcessosConcorrenciaTests` (`Core.Tests`) passam em todas as linhas de `Sgbds.Todos`.
3. `PerfisTests` e `AcessosTests` (`Api.Tests`) passam em todas as linhas de `Sgbds.Todos`.
4. Dúvida 5: `rg -n "ExecuteUpdate|ExecuteDelete" src/Simansoft.SiGestao.Core/Identidade` dá só as duas linhas que já existem, ambas `x.Versao + 1`; `rg "\.(Estado|ExpiraEm)\s*=[^=>]|new Convite\(" src/Simansoft.SiGestao.Api` sai vazio.
5. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core/Dados src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer` sai vazio.
6. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

**`GestorAcessos`** (`Core/Identidade/GestorAcessos.cs`). Recusas como hoje: excepções com constantes `internal` e `ParamName`.
- Passam de `private` a `internal`: `BloquearAdministradorAsync`, `LerPermissoesAsync`, `LerAutorAsync`, `NaoCabe()`, `Largar<T>`. `ValidarContexto` passa a `internal` com `string gestor = nameof(GestorAcessos)` no fim, usado nas duas mensagens «O {gestor} exige …» (as do `GestorAcessos` não mudam).
- Novo `internal static Task<Acesso> ConcederAsync(SiGestaoDbContext contexto, (bool Administrador, HashSet<string> Codigos)? autor, Guid utilizadorId, string emailNormalizado, Guid perfilId, Convite? aceite, CancellationToken ct)`, chamado depois do bloqueio: utilizador com acesso → `InvalidOperationException(MensagemJaTemAcesso)`; lê com `AsTracking` os convites `Pendente` com esse `EmailNormalizado` (excepto o `aceite`); com `autor`, o perfil de cada um tem de caber (`NaoCabe`); põe-nos `Cancelado`, acrescenta o `Acesso`, põe o `aceite` (se houver) `Aceite` e grava num só `SaveChanges`. Em qualquer excepção larga o acesso e os convites que leu.
- `DarAcessoAsync`: a verificação do utilizador passa a ler o `EmailNormalizado` (mesma `ArgumentException`) e o resto passa a `ConcederAsync(…, autor, …, aceite: null)`. Assinatura igual.
- Novo `public static Task ApagarPerfilAsync(SiGestaoDbContext contexto, Guid autorId, Guid perfilId, CancellationToken ct)`, `[CLSCompliant(false)]`: valida, bloqueia, lê o autor; lê o perfil com `AsTracking` e `Include(Permissoes)` (`Largar` antes) → `ArgumentException("O perfil não existe na empresa activa.", perfilId)`; Administrador → `InvalidOperationException(MensagemPerfilAdministrador = "O perfil Administrador não se apaga.")`; não cabe → `NaoCabe`; com acessos → `MensagemPerfilComAcessos = "O perfil tem acessos."`; com convites `Pendente`, expirados ou não → `MensagemPerfilComConvites = "O perfil tem convites pendentes."`; lê com `AsTracking` os convites desse perfil (aceites e cancelados), `Remove(perfil)` e um `SaveChanges`, que põe o `PerfilId` deles a nulo (`ClientSetNull`). A versão do perfil lido protege o `DELETE` (`DbUpdateConcurrencyException`). Em qualquer excepção larga tudo o que leu.

**`Convite`**: `ExpiraEm` passa a `internal set` (reenvio).

**`GestorConvites`** (`Core/Identidade/GestorConvites.cs`, novo), `public static class`, métodos `[CLSCompliant(false)]`, ordem «validar, bloquear, ler, contar, gravar»; todos chamam `ValidarContexto(…, exigeEmpresa: true, nameof(GestorConvites))` e `BloquearAdministradorAsync`, e largam o que leram em qualquer excepção. Constantes `internal`: `MensagemNaoPendente = "O convite não está pendente."`, `MensagemExpirado = "O convite expirou."`, `MensagemPerfilApagado = "O perfil do convite foi apagado."`, `MensagemEmailPorConfirmar = "A conta tem o email por confirmar."`, `MensagemConviteAlterado = "O convite foi alterado entretanto; leia-o de novo."`. Convite que não existe na empresa activa: `ArgumentException("O convite não existe na empresa activa.", "conviteId")`.
- `Task<(Convite? Convite, Acesso? Acesso)> ConvidarAsync(contexto, Guid autorId, string email, Guid perfilId, TimeProvider relogio, CancellationToken ct)`: `Utilizador.NormalizarEmail(email)` antes do bloqueio (`ArgumentException` `email`); autor; perfil (`ArgumentException` `perfilId`) a caber; conta com esse email com acesso → `MensagemJaTemAcesso`, confirmada ou não; conta confirmada → `(null, ConcederAsync(autor, …))`; senão lê os pendentes desse email, que têm de caber no autor, põe-nos `Cancelado`, acrescenta `new Convite(email, perfilId, autorId, relogio)` e grava → `(convite, null)`.
- `Task<Convite> CancelarAsync(contexto, Guid autorId, Guid conviteId, CancellationToken ct)` e `Task<Convite> ReenviarAsync(contexto, Guid autorId, Guid conviteId, TimeProvider relogio, CancellationToken ct)`: autor; convite com `AsTracking` (`Largar` antes); não `Pendente` → `MensagemNaoPendente`; perfil a caber (`NaoCabe`); `Cancelado`, ou `ExpiraEm = agora + Convite.Validade`, expirado ou não; grava.
- `Task<Acesso> AceitarAsync(contexto, Guid conviteId, int versao, Guid utilizadorId, TimeProvider relogio, CancellationToken ct)`: sem autor (a fase 8 cria a conta antes, se não existir). Convite com `AsTracking`; `Versao != versao` → `DbUpdateConcurrencyException(MensagemConviteAlterado)`; não `Pendente` → `MensagemNaoPendente`; `Expirado(relogio)` → `MensagemExpirado`; `PerfilId` nulo ou perfil que não existe → `MensagemPerfilApagado`; utilizador que não existe → `ArgumentException("O utilizador não existe.", utilizadorId)`, com outro `EmailNormalizado` → `ArgumentException("O utilizador não é o do convite.", utilizadorId)`; email por confirmar → `MensagemEmailPorConfirmar` (o convite fica `Pendente`); depois `ConcederAsync(null, …, aceite: convite)`.

**`Api`**: `AcessosEndpoints.EscreverAsync` passa a `internal`, com `string mensagemVersao` para o 409 da `DbUpdateConcurrencyException`, e ganha três `catch`: `MensagemPerfilAdministrador` → 409 «O perfil Administrador não se altera nem se apaga.»; `MensagemPerfilComAcessos` → 409 com a `MensagemEmUso` actual; `MensagemPerfilComConvites` → 409 «O perfil tem convites pendentes: cancele-os antes de o apagar.». `PerfisEndpoints.ApagarAsync(Guid id, ClaimsPrincipal quem, SiGestaoDbContext contexto, UserManager<Utilizador> utilizadores, CancellationToken ct)` só chama `AcessosEndpoints.EscreverAsync(contexto, MensagemVersao, ct => GestorAcessos.ApagarPerfilAsync(contexto, autorId, id, ct) → NoContent)`; saem `EmUso` e o `catch` de `DbUpdateException` (todas as escritas passam pelo bloqueio; no PostgreSQL a transacção abortada não deixaria reler). A descrição OpenAPI do `DELETE` diz «nem convites pendentes».

## Testes a escrever

Padrões e auxiliares de `GestorAcessosTests` (`RecusarAsync`, `ExecutarAsync`, `CriarCenarioAsync`, `AssertArgumento`), `Theory` sobre `Sgbds.Com`/`Sgbds.Todos`. Em `GestorAcessosTests`: `GravarUtilizadorAsync` ganha `bool emailConfirmado = false`; novo `internal static Task<Convite> GravarConviteAsync(BaseTeste bd, Guid empresa, string email, Guid perfilId, Guid convidadoPorId, EstadoConvite estado = Pendente, TimeProvider? relogio = null)`; `internal static readonly RelogioFixo Relogio` (2026-12-16 10:00 UTC); `LerEstadoAsync` acrescenta `C {Id} {EmpresaId} {EmailNormalizado} {PerfilId} {Estado} {ExpiraEm:O} {Versao}`. Expirado: gravado com o relógio 8 dias antes. Em `GestorAcessosConcorrenciaTests`: `EsperarRecusaAsync` passa a `internal`, sobre um novo `internal static Task<Exception?> EsperarAposCommitAsync(…)` (nulo se a segunda acaba sem erro).

| Ficheiro | Nome | Entrada → resultado |
|---|---|---|
| `GestorConvitesTests.cs` (novo) | `ConvidarAsync_EmailSemContaOuPorConfirmar_CriaConvitePendente` | `Theory` {SemConta, PorConfirmar}, Admin com «Consulta» → `(convite, null)`; gravado `Pendente`, `ConvidadoPorId` do autor, `ExpiraEm` = relógio + 7 dias, `Versao` 1; sem acesso novo |
| idem | `ConvidarAsync_ContaConfirmadaSemAcesso_DaOAcessoSemConvite` | → `(null, acesso)` com o perfil; nenhum convite |
| idem | `ConvidarAsync_ContaComAcesso_LancaInvalidOperationException` | `Theory` {Confirmada, PorConfirmar} → `MensagemJaTemAcesso` (`RecusarAsync`); nenhum convite |
| idem | `ConvidarAsync_PendenteDoMesmoEmail_CancelaESubstitui` | `Theory` {PorExpirar, Expirado}; pendentes do mesmo email em B e de outro email em A → o anterior `Cancelado` e `Versao` 2, o novo `Pendente`; os outros intactos |
| idem | `ConvidarAsync_PerfilQueNaoCabe_LancaUnauthorizedAccessException` | autor «IT»; `Theory` {NovoAdministrador, SubstituidoDeAdministrador (novo «Consulta»)} → `NaoCabe`; nada muda |
| idem | `ConvidarAsync_EmailOuPerfilInvalido_LancaArgumentException` | `Theory` {EmailInvalido → `email`, Perfil e PerfilDeOutraEmpresa → `perfilId`} |
| idem | `CancelarOuReenviar_Pendente_Grava` | `Theory` (operação × {PorExpirar, Expirado}); reenviar com o relógio 3 dias depois → `Cancelado`, ou `Pendente` com `ExpiraEm` = novo agora + 7 dias; `Versao` 2 |
| idem | `CancelarOuReenviar_PorCaso_Lanca` | `Theory` (operação × {Aceite, Cancelado → `InvalidOperationException` `MensagemNaoPendente`; NaoCabe (autor «IT», convite de Administrador) → `UnauthorizedAccessException`; Inexistente e DeOutraEmpresa → `ArgumentException` `conviteId`}) |
| idem | `AceitarAsync_ContaConfirmadaDoEmail_DaOAcessoEMarcaAceite` | acesso com o perfil do convite; convite `Aceite`, `Versao` 2 |
| idem | `AceitarAsync_ConviteNaoAceitavel_LancaInvalidOperationException` | `Theory` {Cancelado, Aceite → `MensagemNaoPendente`; Expirado; PerfilApagado (preparado no teste com `ExecuteUpdate` do `PerfilId` a nulo e `Remove` do perfil)} → mensagem; sem acesso |
| idem | `AceitarAsync_ConviteSubstituido_LancaDbUpdateConcurrencyException` | convida de novo o mesmo email; aceita o primeiro com `versao` 1 → `MensagemConviteAlterado` |
| idem | `AceitarAsync_ContaPorConfirmar_LancaInvalidOperationExceptionEFicaPendente` | → `MensagemEmailPorConfirmar`; convite `Pendente`, `Versao` 1 |
| idem | `AceitarAsync_UtilizadorQueNaoEDoConvite_LancaArgumentException` | `Theory` {Inexistente, OutroEmail} → `utilizadorId` |
| idem | `Operar_SemTransaccao/ComAlteracoesPendentes/SemEmpresaActiva_LancaInvalidOperationException` (três métodos) | `Theory` {Convidar, Cancelar, Reenviar, Aceitar} → «O GestorConvites exige uma transacção activa.», «… sem alterações pendentes.», «Não há empresa activa para gerir acessos.» |
| `GestorAcessosTests.cs` | `DarAcessoAsync_ComConvitesPendentesDoEmail_CancelaOsPendentes` | pendente do alvo em A (cancelado, `Versao` 2); do alvo em B, de outro email em A e um `Aceite` do alvo em A ficam |
| idem | `DarAcessoAsync_PendenteQueNaoCabeNoAutor_LancaUnauthorizedAccessException` | pendente de Administrador do alvo; autor «IT» dá «Consulta» → `NaoCabe`; sem acesso, convite `Pendente` |
| idem | `ApagarPerfilAsync_SemUso_ApagaEPoeANuloOsConvitesFechados` | perfil com permissões, um convite `Aceite` e um `Cancelado` → perfil e permissões apagados; convites com `PerfilId` nulo, `EmpresaId` A, `Versao` 2 |
| idem | `ApagarPerfilAsync_PorCaso_Lanca` | `Theory` {Administrador, ComAcesso, ComPendente, ComPendenteExpirado → `InvalidOperationException` e mensagem; NaoCabe (autor «IT», perfil com `Perfis.Gerir`) → `UnauthorizedAccessException`; Inexistente e DeOutraEmpresa → `ArgumentException` `perfilId`} |
| idem | `Operar_*` (alterados) | `Operacao.ApagarPerfil` em `CasosOperacao` e `CasosOperacaoDeAcessos`; `ChamarAsync` apaga `cen.PerfilIt` |
| `GestorConvitesConcorrenciaTests.cs` (novo, colecção `GestorAcessosConcorrenciaTests`, `Timeout = 300_000`) | `EscritasEmSimultaneo_PendenteDoMesmoEmail_SegundaEsperaECancelaOPendente` | `Theory` {DoisConvites, ConviteEDarAcesso (conta por confirmar)}: a segunda não acaba em 2 s com a primeira aberta; depois do commit acaba sem erro; fica o segundo convite `Pendente` / o acesso, e o primeiro `Cancelado` |
| idem | `EscritasEmSimultaneo_PerfilOuContaDisputados_SegundaEsperaERecebeRecusa` | `Theory` {ApagarPerfilEConvidar e ApagarPerfilEDarAcesso → `ArgumentException` `perfilId`, sem convite nem acesso órfão; ConvidarEApagarPerfil → `MensagemPerfilComConvites`, perfil e pendente ficam; DarAcessoEConvidar → `MensagemJaTemAcesso`, sem pendente} |
| `Api.Tests/Seguranca/PerfisTests.cs` | `ApagarPerfil_PorCaso_Responde404Ou409` (alterado) | novo `CasoApagar.ComConvitePendente` (convite gravado pelo `GestorConvites` num âmbito com a empresa, como o `DarAcessoDeRivalAsync`) → 409 «O perfil tem convites pendentes: cancele-os antes de o apagar.»; perfis iguais |
| idem | `ApagarPerfil_AcessoDadoAntesDaGravacao_Responde409` (apagado) | com o bloqueio, o rival esperaria pela transacção do pedido dentro do interceptor; a corrida passa a `ApagarPerfilEDarAcesso` acima. Sai o `DarAcessoDeRivalAsync` se ficar sem uso |

**Membros novos:** `GestorConvites` e os quatro métodos; `GestorAcessos.ApagarPerfilAsync`, `ConcederAsync` e as três constantes; `Convite.ExpiraEm` com `internal set`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Identidade/GestorConvites.cs` (novo); `GestorAcessos.cs` (ajudantes `internal`, `ConcederAsync`, `DarAcessoAsync`, `ApagarPerfilAsync`); `Convite.cs` (`ExpiraEm`).
- `src/Simansoft.SiGestao.Api/Seguranca/PerfisEndpoints.cs` (`ApagarAsync` sobre o `Core`); `AcessosEndpoints.cs` (`EscreverAsync` partilhado e três recusas).
- Testes (testador): `GestorConvitesTests.cs` e `GestorConvitesConcorrenciaTests.cs` (novos); `GestorAcessosTests.cs`, `GestorAcessosConcorrenciaTests.cs`, `PerfisTests.cs`.
- `docs/guias/convencoes.md` (documentador).

## Riscos

- **Regressão:** o `DarAcessoAsync` faz mais uma leitura; o `Semeador` não tem convites. O `DELETE` de perfis passa a esperar pelo bloqueio do Administrador da empresa e a subir a sua `Versao`, como os acessos. Um pendente expirado também impede apagar o perfil (a especificação conta os `Pendente`); cancela-se antes.
- **Portabilidade:** sem SQL nem `ExecuteUpdate` novos; o `ClientSetNull` em chave composta já provado na fase 1. Depois de uma excepção da base nada se relê na mesma transacção (PostgreSQL).
- **Concorrência:** todas as escritas de convites, acessos e perfis apagados passam pelo mesmo bloqueio por empresa; a aceitação confere a `Versao` lida. Com isolamento acima de READ COMMITTED vale a observação do `GestorAcessos`.
- **AOT:** só LINQ e `ValueTuple`; nada novo de reflexão.
- **Segurança:** o email nunca entra nas mensagens; «sem escalada» em convidar, substituir, cancelar, reenviar e no cancelamento ao dar acesso; a aceitação não muda o `EmailConfirmado` e recusa contas por confirmar ou de outro email.
- **Tamanho:** cabe num `/fluxo`, no limite (cerca de 20 métodos de teste novos, três ficheiros de produção). Se o responsável preferir, divide-se em 2a (`GestorAcessos`, `PerfisEndpoints`) e 2b (`GestorConvites`), com os mesmos testes.

## Etapas condicionais

- **Revisão de dados: sim.** Sem mudança ao modelo, mas com bloqueio partilhado, `ClientSetNull` ao apagar perfis e cancelamentos que têm de passar pelo `SaveChanges` (dúvida 5, critério 4).
- **Documentação: sim, `convencoes.md`.** Os convites só se alteram pelo `GestorConvites` (estado e validade com setters internos, por convenção); o bloqueio do perfil Administrador serve acessos, convites e eliminação de perfis; dar um acesso cancela os pendentes desse email pelo `SaveChanges`; apagar um perfil é do `GestorAcessos`. Sem ADR novo nem `CHANGELOG.md` (só tipos e membros públicos novos).
