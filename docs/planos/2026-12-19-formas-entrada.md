# Fase 3 do 3c — `formas-entrada`

Fase 3 do [índice](2026-12-18-passkeys-externos.md) (dúvidas 3 e 8; P1); secção 8 e linhas «Formas de entrar» do `Core.Tests` e do `Api.Tests` da secção 9 da [especificação](../especificacoes/2026-11-30-passkeys-externos-design.md); ADR 0023 e 0028. Assenta nas fases [1](2026-12-19-formas-entrada-modelo.md) e [2](2026-12-19-sessao-recente.md). Branch `feat/formas-entrada`.

## Objectivo

Contar as formas de entrar com bloqueio no `Core` («nunca a última») e expor `GET eu/metodos`, definir a palavra-passe numa conta sem ela e retirá-la, com sessão recente e os avisos «palavra-passe definida» e «retirada». **Fora:** passkeys e logins externos por endpoint (fases 5 e 8, que reutilizam o gestor e os DTO desta fase); modelo e migrações; o balde do `GET autenticacao/metodos` (#129: esta fase não toca nesse endpoint nem na política `autenticacao`; o `eu/metodos` é autenticado e sem limitador, como o `GET eu`).

## Critérios de aceitação

1. `dotnet build` sem avisos; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` vazio.
2. `git diff --name-only origin/main -- src/*Migrations*` vazio; `HasPendingModelChanges_ModeloDaComunidade_Falso` passa sem alteração.
3. Os testes abaixo passam em todas as linhas de `Sgbds.Todos` (PostgreSQL e SQL Server; o SQLite não está na matriz); os testes existentes de `EuTests`, `AvisosSegurancaTests`, `MetodosTests` e `OpenApiTests` passam só com as mudanças listadas.
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **`GestorFormasEntrada`** (`Core/Identidade/`, `internal static`, dúvida 7), na transacção do chamador e com a ordem do `GestorAcessos` (bloquear, ler, contar, gravar):
  - `const string MensagemUltimaFormaEntrada = "A conta tem de ficar com pelo menos uma forma de entrar.";`
  - `Task<Utilizador> BloquearParaRetirarAsync(SiGestaoDbContext contexto, Guid utilizadorId, bool chavesAcessoActivas, IReadOnlyCollection<string> fornecedoresActivos, CancellationToken ct)`: `GestorAcessos.ValidarContexto(contexto, false, nameof(GestorFormasEntrada))`; `ExecuteUpdateAsync` que soma 1 à `Versao` do utilizador (0 linhas → `ArgumentException` com `utilizadorId`); `GestorAcessos.Largar<Utilizador>`; relê `AsTracking` (dúvida 3 do índice); conta e, com 1 ou menos, `InvalidOperationException(MensagemUltimaFormaEntrada)`; devolve a instância relida, que o chamador grava.
  - Contagem: palavra-passe (`HashPalavraPasse` não nulo) + `ChaveAcesso` do utilizador se `chavesAcessoActivas` + `LoginExterno` do utilizador com `RemovidoEm` nulo e `Fornecedor` em `fornecedoresActivos`. Os fornecedores dos logins activos lêem-se (poucas linhas) e filtram-se em memória, sem `Contains` sobre coleção parametrizada. Regra única para as fases 5 e 8: a forma a retirar conta sempre (o seu endpoint dá 404 se estiver desligada), por isso «1 ou menos» recusa.
  - **O `Core` não conhece o `OpcoesIdentidade`** (`internal` no `Api`): as formas activas chegam por parâmetro. `OpcoesIdentidade` ganha `IReadOnlyList<string> FornecedoresActivos` (os de `LoginExterno.Fornecedores` cuja `FormaEntrada` está activa, por correspondência explícita, sem `Enum.Parse`).
  - **Sem contagem pública para o `eu/metodos`:** a especificação não pede «pode retirar», e o cliente deduz-o da lista; acrescenta-se quando um cliente o pedir.
- **`EuEndpoints`:** um segundo grupo `/seguranca/eu` com `Exigir(new ExigenciaPedido())`, sem `PermitePalavraPasseTemporaria` (dúvida 8 do índice: com o grupo actual, `Any(e => e.PermitePalavraPasseTemporaria)` deixaria passar tudo). Ficam nele `GET metodos` e `DELETE palavra-passe`; o `POST palavra-passe` fica no grupo actual.
- **`GET eu/metodos`** → `RespostaMetodosEu(bool PalavraPasse, IReadOnlyList<RespostaChaveAcesso> ChavesAcesso, IReadOnlyList<RespostaLoginExterno> LoginsExternos)`, só as formas que contam (dúvida 4); `RespostaChaveAcesso(Guid Id, string Nome, DateTime CriadaEm, DateTime? UltimaUtilizacaoEm)` e `RespostaLoginExterno(Guid Id, string Fornecedor, string? Email, DateTime CriadoEm, DateTime? UltimaUtilizacaoEm)`, por `CriadaEm`/`CriadoEm` e `Id`; projecção sem `ChavePublica` nem `ChaveFornecedor`. Estados 200, 401, 403.
- **`POST eu/palavra-passe`**, mesmo endpoint e mesmo contrato; `PedidoMudarPalavraPasse.PalavraPasseActual` passa a `string?` (no fio, igual). O ramo escolhe-se pela conta, depois de a carregar:

| Conta | `palavraPasseActual` | Resultado |
|---|---|---|
| com palavra-passe | indicada | mudar, como hoje (sem sessão recente; `momento_entrada` novo) |
| com palavra-passe | vazia ou ausente | 400 «Indique a palavra-passe actual e a nova.» (como hoje) |
| sem palavra-passe | vazia ou ausente | definir: sessão recente (`PedidoMiddleware.EntrouHaPouco`, que passa a `internal`) ou 403 «Entre de novo para continuar.»; `AddPasswordAsync`; `ConcurrencyFailure` → 409, outros erros → 400; aviso; tokens com `CopiarMomento(quem, novo)` (dúvida 1) |
| sem palavra-passe | indicada | 400 «Esta conta não tem palavra-passe: deixe a actual em branco.», sem contar falha (dúvida 2) |

  Em qualquer ramo, nova vazia → 400 (com palavra-passe, a mensagem actual; sem ela, «Indique a palavra-passe nova.»).
- **`DELETE eu/palavra-passe`** (`.ExigeSessaoRecente()`, corpo `[FromBody] PedidoRetirarPalavraPasse(string? PalavraPasseActual)`): actual vazia → 400 «Indique a palavra-passe actual.»; conta sem palavra-passe → 409 «A conta não tem palavra-passe.» (dúvida 5); bloqueada → 400 como no mudar; actual errada (`VerifyHashedPassword`, fora da transacção) → `AccessFailedAsync` e 400 «A palavra-passe actual está errada.». Depois, na estratégia de execução com `ChangeTracker.Clear()` e transacção (como o `UtilizadoresEndpoints.AlterarAsync`): `BloquearParaRetirarAsync`; hash relido diferente do conferido → 409 «A conta foi alterada entretanto. Tente de novo.»; `RemovePasswordAsync` na instância relida (`ConcurrencyFailure` → 409); commit. `MensagemUltimaFormaEntrada` → 409 com a mensagem; `utilizadorId` → 401. Depois do commit: aviso e tokens com `CopiarMomento` (dúvida 1). Estados 200, 400, 401, 403, 409, 415.
- **`ModelosEmail`:** `PalavraPasseDefinida` (`palavra-passe-definida`, «Foi definida uma palavra-passe na sua conta.») e `PalavraPasseRetirada` (`palavra-passe-retirada`, «A palavra-passe da sua conta foi retirada.»), pelo `Aviso` e pelo `FilaEmail.Avisar` (só emails confirmados).
- **#131** (dúvida 3): `RespostaMetodosAutenticacao.Passkeys` passa a `ChavesAcesso` (JSON `chavesAcesso`).

## Testes a escrever

**`Core.Tests/Identidade/GestorFormasEntradaTests.cs`** (nos SGBD, `BaseTeste` sem empresa, ajudantes do `FormasEntradaPersistenciaTests` e do `GestorAcessosTests`): `BloquearParaRetirarAsync_SoPalavraPasse_LancaUltimaFormaEntrada`; `BloquearParaRetirarAsync_PalavraPasseEChaveAcesso_DevolveUtilizadorRelidoComVersaoMaisUm`; `BloquearParaRetirarAsync_DepoisRetirarHashEGravar_NaoDaConflitoDeVersao` (prova a dúvida 3 do índice); `BloquearParaRetirarAsync_FormaQueNaoConta_LancaUltimaFormaEntrada` (`Theory`: chave com `chavesAcessoActivas` falso; login removido; login de fornecedor fora de `fornecedoresActivos`; formas de outro utilizador); `BloquearParaRetirarAsync_LoginDeFornecedorActivo_DevolveUtilizador`; `BloquearParaRetirarAsync_UtilizadorInexistente_LancaArgumentException`; `BloquearParaRetirarAsync_ContextoInvalido_LancaInvalidOperationException` (sem transacção; com alterações pendentes).

**`Core.Tests/Identidade/GestorFormasEntradaConcorrenciaTests.cs`** (colecção `GestorAcessosConcorrenciaTests`, `Timeout = 300_000`): `BloquearParaRetirarAsync_DuasRemocoesEmSimultaneo_SegundaEsperaERecebeRecusa`: utilizador com palavra-passe e uma chave, cada remoção no seu contexto e transacção; a 1.ª bloqueia, põe o hash a nulo e grava sem confirmar; a 2.ª (a da chave) arranca; `GestorAcessosConcorrenciaTests.EsperarRecusaAsync` confirma que não acaba em 2 s, confirma a 1.ª e exige `InvalidOperationException` com a mensagem; no fim, hash nulo e a chave na base. **Sem flakiness:** com o bloqueio, a 2.ª não pode acabar antes do commit (o `UPDATE` espera pela linha nos dois SGBD, também com RCSI) e, se arrancar tarde, lê o estado confirmado e recusa na mesma; os 2 s só medem a detecção de uma regressão, nunca fazem falhar a implementação certa.

**`Api.Tests/Seguranca/FormasEntradaTests.cs`** (nos SGBD; configuração com `Passkeys` e `Google`): `Metodos_ComFormas_DevolvePalavraPasseChavesELoginsActivos` (sem login removido nem chave pública); `Metodos_FormasDesligadas_NaoAparecem`; `Metodos_PalavraPasseTemporaria_Responde403`; `DefinirPalavraPasse_ContaSemPalavraPasse_DefineEDevolveTokens` (entra com a nova; logs sem ela); `DefinirPalavraPasse_NaoRefrescaOMomento` (+5, definir, +6 → o token novo dá 403 em `/v1/teste/sessao-recente`); `DefinirPalavraPasse_SemSessaoRecente_Responde403ENaoDefine`; `DefinirPalavraPasse_ComActual_Responde400`; `DefinirPalavraPasse_NovaCurta_Responde400`; `MudarPalavraPasse_DepoisDeOnzeMinutos_Muda` (o mudar não exige sessão recente); `RetirarPalavraPasse_ComOutraForma_RetiraEDevolveTokens` (hash nulo, token antigo 401, entrar com a palavra-passe 401, logs sem ela); `RetirarPalavraPasse_SemOutraForma_Responde409ENaoRetira` (`Theory`: só palavra-passe; só login removido; só login de fornecedor desligado; só chave com passkeys desligadas); `RetirarPalavraPasse_SemSessaoRecente_Responde403`; `RetirarPalavraPasse_PalavraPasseTemporaria_Responde403`; `RetirarPalavraPasse_ActualErrada_Responde400EContaFalha`; `RetirarPalavraPasse_SemActual_Responde400`; `RetirarPalavraPasse_ContaSemPalavraPasse_Responde409`.

**Alterados:** `AvisosSegurancaTests` (`Via.Definir` e `Via.Retirar`; `DefinirPalavraPasse_EmailConfirmado_Avisa` e `RetirarPalavraPasse_EmailConfirmado_Avisa`; `Avisos_EmailPorConfirmar_NaoAvisa` com as duas vias); `HostApi` (`RetirarHashNaBaseAsync`, `GravarChaveAcessoAsync`, `GravarLoginExternoAsync(utilizadorId, fornecedor, removido)`); `MetodosTests` e `SiGestaoJsonContextTests` (`chavesAcesso`; ida e volta de `RespostaMetodosEu` e `PedidoRetirarPalavraPasse`); `Comunidade.Tests/OpenApiTests` (`eu/metodos` `[200, 400, 401, 403]`, `DELETE eu/palavra-passe` `[200, 400, 401, 403, 409, 415]`, ambos com `security`).

## Ficheiros a tocar

- criar `src/Simansoft.SiGestao.Core/Identidade/GestorFormasEntrada.cs`; `Core.csproj`: `InternalsVisibleTo` de `Simansoft.SiGestao.Api.Tests` (dúvida 6).
- `Api/Seguranca/EuEndpoints.cs` (grupo novo, `metodos`, definir, retirar); `OpcoesIdentidade.cs` (`FornecedoresActivos`); `PedidoMiddleware.cs` (`EntrouHaPouco` `internal`); `Api/Email/ModelosEmail.cs` (dois avisos); `AutenticacaoEndpoints.cs` (nome `ChavesAcesso`).
- `Api.Contracts`: criar `RespostaMetodosEu.cs`, `RespostaChaveAcesso.cs`, `RespostaLoginExterno.cs`, `PedidoRetirarPalavraPasse.cs`; alterar `PedidoMudarPalavraPasse.cs`, `RespostaMetodosAutenticacao.cs`, `SiGestaoJsonContext.cs`.
- Testes (testador): os acima.

## Riscos

- **Regressão:** o mudar não muda de comportamento com palavra-passe (tabela, `EuTests` intactos); o bloqueio dá 409 a uma alteração do administrador em simultâneo (aceite na secção 12). **SGBD:** `ExecuteUpdate` e LINQ simples, sem SQL à mão nem modelo novo; filtragem dos fornecedores em memória. **Concorrência:** bloquear antes de ler; a conferência do hash relido fecha a corrida entre conferir a actual e bloquear. **AOT:** DTO no `SiGestaoJsonContext`, `[FromBody]` no `DELETE` suportado pelo gerador; nada por reflexão. **Segurança:** palavras-passe fora dos logs (provado nos testes); definir sem a actual só com sessão recente; o carimbo muda ao definir e ao retirar (outras sessões caem). **Fio:** alguns proxies descartam corpo em `DELETE`; se aparecer, `POST eu/palavra-passe/retirar` sem mudar a regra.

## Etapas condicionais

- **Revisão de dados: sim** — o bloqueio por `Versao`, a releitura e a contagem (dúvida 3 do índice).
- **Documentação: sim** — `convencoes.md`: formas de entrar retiram-se pelo `GestorFormasEntrada` (bloquear, reler, contar, gravar; formas activas por parâmetro). `api.md`: `eu/metodos`, a tabela do `POST eu/palavra-passe`, o `DELETE`, os 409, o 403 da palavra-passe temporária e que definir e retirar não refrescam o `momento_entrada`.

## Dúvidas para o responsável

1. **#130, `momento_entrada` ao definir e retirar.** Recomendação: os dois copiam-no com `CopiarMomento` (nenhum é entrar; o caso nasce aqui, não na fase 8). Alternativa: retirar refresca, como o mudar, por provar a actual.
2. **Conta sem palavra-passe e com a actual.** Recomendação: 400 sem contar falha (o cliente enganou-se de estado). Alternativa: ignorar a actual e definir.
3. **#131, nome no fio.** Recomendação: `ChavesAcesso`/`chavesAcesso` já nesta fase, em `RespostaMetodosAutenticacao` e `RespostaMetodosEu`, antes de qualquer pacote publicado; as rotas `eu/passkeys` decidem-se no plano da fase 5. Alternativa: manter `passkeys` e registar a excepção no glossário.
4. **Formas desligadas no `eu/metodos`.** Recomendação: só as que contam, coerente com o 409. Alternativa: todas, com um campo `activa`.
5. **`DELETE` numa conta sem palavra-passe.** Recomendação: 409 «A conta não tem palavra-passe.». Alternativa: 404.
6. **Linhas de `ChaveAcesso`/`LoginExterno` nos `Api.Tests`.** Os construtores são `internal` e o `Core` só os abre aos `Core.Tests`. Recomendação: `InternalsVisibleTo` para os `Api.Tests`. Alternativa: adiar os casos com outra forma para as fases 5 e 8 (falha o critério 2 nesta fase).
7. **Visibilidade do gestor.** Recomendação: `internal` (só o `Api` o chama); abre-se quando uma distro o pedir. Alternativa: `public`, como o `GestorAcessos`.
8. **#129.** Recomendação: fora desta fase, que não toca no `autenticacao/metodos`; fica para uma issue própria.
