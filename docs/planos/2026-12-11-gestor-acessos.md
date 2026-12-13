# Fase 4 da identidade — `gestor-acessos`

Fase 4 de `docs/planos/2026-12-10-identidade.md`. Contrato: secção 5 («Sem escalada de privilégios» e «Último administrador») e secção 10 (testes do `Core.Tests`) de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0018 (bloqueio por `ExecuteUpdate` da `Versao`), 0019, 0021 («criar convites, dar acessos e apagar perfis partilham o mesmo bloqueio») e 0028. Decisões do índice: 1 (todas as linhas de `Sgbds.Todos` contam), 5 (o `Acesso` só se altera pelo `GestorAcessos`, por convenção), 6 (sem regras novas no `IsolamentoInterceptor`) e 7 (bloquear primeiro, ler depois, descontar o próprio incremento; só bloquear ao desactivar ou retirar a marca). Interpretações 4 (as regras ficam no `Core`; os endpoints traduzem em 403 e 409) e 12.

**Conferido no código.** O `IsolamentoInterceptor` deixa passar, sem alterações, um `ExecuteUpdate` sobre `Perfil` ou `Utilizador` que só faz `SetProperty(x => x.Versao, x => x.Versao + 1)` com uma fonte só com `Where`: a `RecusaDaNumeracao` só recusa tipos atribuíveis a partir de `Serie` ou `ContadorSerie`; o `TocaEmpresaId` vê um seletor de membro sobre o parâmetro que não é `EmpresaId`; o `FonteSemProjeccao` aceita o `Where`; e, sem `IgnoreQueryFilters`, o filtro «Empresa» limita o do `Perfil` à empresa activa. O `ExecuteUpdate` não passa pelo `Preparar`, por isso a recusa do perfil Administrador alterado não o trava, como a especificação pede. O que a fase 3 deixou serve sem mudanças: `Perfil.CriarAdministrador()`, `new Acesso(...)`, `Acesso.PerfilId`, `Utilizador.Activo` e `Utilizador.AdministradorInstalacao` são internos e o `GestorAcessos` fica no mesmo assembly; os dois últimos renovam o carimbo sozinhos. **Sem migração e sem mudança no modelo.**

**Empresas sem perfil Administrador numa base migrada:** nenhuma fase trata disso, porque o índice não o pede e a secção 10 da especificação diz que ainda não há bases em produção (as de demonstração recriam-se com `migrar` e `semear`, que a fase 12 põe a criar o Administrador). Nesta fase as operações de acessos recusam essa empresa com mensagem clara, e o `CriarPerfilAdministradorAsync` só exige que a empresa não tenha Administrador, não que seja nova; serve de reparação se um dia for preciso, sem trabalho novo agora.

## Objectivo

O `Core` passa a ter o `GestorAcessos`, que, dentro da transacção do chamador, cria o perfil Administrador e o primeiro acesso de uma empresa, dá, muda e retira acessos com a regra «cabe», e altera o estado activo e a marca de um utilizador. Protege o último Administrador de cada empresa e o último administrador da instalação activo com bloqueios por `ExecuteUpdate` da `Versao`, como o `Numerador`.
**Fora:** os endpoints e a tradução em 400, 403, 404 e 409 (fases 8 e 10); a regra «cabe» nos perfis (fase 9) e na redefinição entre empresas (fase 10), que reutilizam o auxiliar desta fase, tornando-o público se precisarem; a estratégia de execução com repetição (fase 8, dúvida 9); convites (3b); o modelo, as migrações, o `SiGestaoDbContext` e o `IsolamentoInterceptor`.

## Critérios de aceitação

1. `dotnet build` passa (avisos como erros, `IsAotCompatible`); `git diff origin/main -- src | rg "SuppressMessage|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGeneric|FromSql|SqlQuery|ExecuteSql" src/Simansoft.SiGestao.Core/Identidade` saem vazios.
2. `git diff --name-only origin/main -- src` lista só `src/Simansoft.SiGestao.Core/Identidade/GestorAcessos.cs` (novo) e `Identidade/Perfil.cs`; `git diff origin/main -- src/Simansoft.SiGestao.Core/Dados src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer Directory.Packages.props` sai vazio.
3. `rg -l "new Acesso\(|CriarAdministrador\(\)" src` lista só `Perfil.cs` (a definição) e `GestorAcessos.cs`.
4. `GestorAcessosTests` e `GestorAcessosConcorrenciaTests` passam em todas as linhas de `Sgbds.Todos` do CI (check «Compilar e testar»).
5. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; nenhum teste existente muda, salvo a visibilidade do `CancelarAsync` (abaixo).

## Desenho

**`public static class GestorAcessos`** (`Identidade/GestorAcessos.cs`), sem estado (dúvida 1). Métodos `[CLSCompliant(false)]`, como o `NumerarAsync`, com comentários XML que repetem as regras do `<remarks>` do `Numerador`: READ COMMITTED; depois de qualquer excepção o chamador desfaz a transacção. Todos gravam com `SaveChangesAsync` e, se a gravação falhar, largam do `ChangeTracker` o que acrescentaram ou seguiram.

```
Task<Acesso> CriarPerfilAdministradorAsync(SiGestaoDbContext contexto, Guid utilizadorId, CancellationToken ct)
Task<Acesso> DarAcessoAsync(SiGestaoDbContext contexto, Guid autorId, Guid utilizadorId, Guid perfilId, CancellationToken ct)
Task<Acesso> MudarAcessoAsync(SiGestaoDbContext contexto, Guid autorId, Guid acessoId, int versao, Guid perfilId, CancellationToken ct)
Task RetirarAcessoAsync(SiGestaoDbContext contexto, Guid autorId, Guid acessoId, CancellationToken ct)
Task<Utilizador> AlterarUtilizadorAsync(SiGestaoDbContext contexto, Guid utilizadorId, int versao, string nome, bool activo, bool administradorInstalacao, CancellationToken ct)
```

**Permissões do autor:** sem tipo novo (dúvida 4). O `autorId` (termo «Autor» do glossário) é o utilizador que pede; o gestor lê, depois do bloqueio, o acesso dele na empresa activa, o perfil e os códigos. Não verifica se o autor tem `Acessos.Gerir`: isso é do metadado do endpoint.

**Auxiliares privados:**
- `ValidarContexto(contexto, exigeEmpresa)`: `ThrowIfNull`; `Database.CurrentTransaction` nulo → recusa; `DetectChanges` e `HasChanges` → recusa; sem `EmpresaActualId`, quando exigido → recusa.
- `BloquearAdministradorAsync`: `Set<Perfil>().Where(p => p.Administrador && p.Nome == Perfil.NomeAdministrador).ExecuteUpdateAsync(Versao + 1)`; 0 linhas → recusa. O `Nome` está na condição para o SQL Server procurar pela igualdade completa do `IX_Perfil_EmpresaId_Nome` e só tocar na linha dessa empresa; com o `Where` só na marca podia percorrer a tabela e esperar pela linha bloqueada de outra empresa. Por isso a constante `NomeAdministrador` do `Perfil` passa de `private` a `internal` (única mudança em `Perfil.cs`). O nome está reservado e a marca exige-o (fase 3), por isso a condição dá sempre a linha do Administrador e só essa.
- `LerPermissoesAsync(perfilId)` → `(bool Administrador, HashSet<string> Codigos)` ou nulo, por `AsNoTracking` sobre `Perfil` e `PerfilPermissao`. `Cabe(perfil, autor)` = `autor.Administrador || (!perfil.Administrador && perfil.Codigos.IsSubsetOf(autor.Codigos))`. Num autor Administrador cabe tudo; o Administrador só cabe num Administrador, mesmo que o autor tenha todos os códigos.
- Antes de ler com tracking um `Acesso` ou `Utilizador`, larga a instância já seguida com o mesmo `Id`, como o `Numerador` faz com o contador.

**Ordem de cada operação** (as leituras de verificação são `AsNoTracking`; o alvo é `AsTracking`):
1. `CriarPerfilAdministradorAsync`: validar (com empresa) → o utilizador existe → a empresa activa não tem Administrador → `Add(Perfil.CriarAdministrador())` e `Add(new Acesso(utilizadorId, perfil.Id))` → gravar. Sem bloqueio nem autor: não há linha para bloquear, o índice único do nome recusa um segundo Administrador e quem cria a empresa (fase 8) é o administrador da instalação.
2. `DarAcessoAsync`: validar → **bloquear** → autor → o perfil existe na empresa activa → cabe → o utilizador existe → ainda não tem acesso à empresa → `Add` → gravar. O bloqueio também aqui segue o ADR 0021 e dá a todas as operações a mesma primeira linha bloqueada, sem impasse entre elas na mesma empresa.
3. `MudarAcessoAsync`: validar → **bloquear** → autor → o acesso existe → o perfil actual cabe → o novo existe e cabe → `versao` igual à do acesso → se o actual é o Administrador e o novo não, **contar** os acessos com o perfil Administrador; com 1, recusa → `PerfilId` → gravar (o mesmo perfil não grava nada).
4. `RetirarAcessoAsync`: validar → **bloquear** → autor → o acesso existe → o perfil cabe → se é o Administrador, **contar**; com 1, recusa → `Remove` → gravar.
5. `AlterarUtilizadorAsync`, com ou sem empresa activa: validar (sem empresa) → ler o alvo; não existe, recusa → `perde` = o alvo está activo e com a marca, e o pedido tira-lhe um dos dois → se `perde`, **bloquear** os administradores da instalação activos (`Set<Utilizador>().Where(u => u.AdministradorInstalacao && u.Activo).ExecuteUpdateAsync(Versao + 1)`) → reler o alvo com tracking → se `perde` e o alvo continua activo e com a marca, **contar** os outros administradores activos; 0, recusa → versão esperada = `versao` + 1 se bloqueou e o alvo continua activo e com a marca (estava no conjunto bloqueado), senão `versao` → diferente, recusa → `Nome`, `Activo` e `AdministradorInstalacao` → gravar. Conta-se antes de comparar a versão: quando dois administradores se desactivam um ao outro em simultâneo, o bloqueio do primeiro já subiu a `Versao` do alvo do segundo, e o segundo deve receber a recusa do último administrador, não a da versão. Com três ou mais, o segundo recebe a recusa da versão e repete o pedido (dúvida 7 do índice). Fica com a `Versao` lida + 1; os outros administradores ficam com mais 1, como a dúvida 7 do índice aceita. O `nome` entra para o `PUT utilizadores/{id}` gravar uma vez (dúvida 2).

**Recusas** (sem dados de outra empresa):

| Situação | Excepção | Mensagem |
|---|---|---|
| Sem transacção | `InvalidOperationException` | «O GestorAcessos exige uma transacção activa.» |
| Alterações pendentes | `InvalidOperationException` | «O GestorAcessos exige um contexto sem alterações pendentes.» |
| Sem empresa activa | `InvalidOperationException` | «Não há empresa activa para gerir acessos.» |
| Empresa sem Administrador (bloqueio com 0 linhas) | `InvalidOperationException` | «A empresa activa não tem perfil Administrador.» |
| Empresa já com Administrador | `InvalidOperationException` | «A empresa activa já tem perfil Administrador.» |
| Utilizador já com acesso | `InvalidOperationException` | «O utilizador já tem acesso à empresa activa.» |
| Último Administrador da empresa | `InvalidOperationException` | «A empresa tem de ficar com pelo menos um acesso com o perfil Administrador.» |
| Último administrador da instalação activo | `InvalidOperationException` | «A instalação tem de ficar com pelo menos um administrador activo.» |
| Utilizador, perfil ou acesso inexistente | `ArgumentException` (`utilizadorId`, `perfilId`, `acessoId`) | «O utilizador não existe.» / «O perfil não existe na empresa activa.» / «O acesso não existe na empresa activa.» |
| Autor sem acesso à empresa activa | `UnauthorizedAccessException` (dúvida 3) | «O autor não tem acesso à empresa activa.» |
| Perfil actual ou novo que não cabe | `UnauthorizedAccessException` | «O perfil não cabe nas permissões do autor.» |
| `versao` diferente | `DbUpdateConcurrencyException`, o mesmo tipo do conflito do EF | «O acesso foi alterado entretanto; leia-o de novo.» / «O utilizador foi alterado entretanto; leia-o de novo.» |

Nome inválido no `AlterarUtilizadorAsync`: a `ArgumentException` do setter do `Utilizador`.

## Testes a escrever

Integração em `Core.Tests/Identidade/`, `Theory` sobre `Sgbds.Todos` ou `Sgbds.Com(...)`, com `BaseTeste` (empresas A e B) e `ContextoTeste`. Cada caso abre a transacção (`BeginTransactionAsync`), chama o gestor e faz commit; nas recusas confere a mensagem exacta (e o `ParamName`) e, num contexto novo com `IgnoreQueryFilters().AsNoTracking()`, que nada mudou (`PerfilId`, `Versao`, carimbo). Os perfis normais gravam-se com `new Perfil(nome, códigos, new CatalogoPermissoes(PermissoesBase.Todas))`. O Administrador cria-se com o `CriarPerfilAdministradorAsync`. Auxiliares `internal static` no `GestorAcessosTests` (cenário com Administrador, «IT» = `Acessos.Gerir` e `Utilizadores.RedefinirPalavraPasse`, «Consulta» = sem códigos), usados também pelos de concorrência, como o `NumeradorTests.GravarSerieAsync`.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `GestorAcessosTests.cs` | `CriarPerfilAdministradorAsync_EmpresaSemAdministrador_GravaPerfilEAcesso` | A, utilizador U → um perfil «Administrador» com a marca, sem `PerfilPermissao`, e um acesso de U a ele, ambos com `Versao == 1` |
| idem | `CriarPerfilAdministradorAsync_EmpresaJaTemAdministrador_LancaInvalidOperationException` | segunda chamada → um perfil e um acesso |
| idem | `CriarPerfilAdministradorAsync_UtilizadorInexistente_LancaArgumentException` | `Guid.CreateVersion7()` → `utilizadorId`; nada gravado |
| idem | `DarAcessoAsync_PerfilQueCabeNoAutor_Grava` | `Sgbds.Com`: autor «IT» dá {`Acessos.Gerir`}, «Consulta» e «IT»; autor Administrador dá o Administrador e um perfil com as quatro → acesso gravado |
| idem | `DarAcessoAsync_PerfilQueNaoCabeNoAutor_LancaUnauthorizedAccessException` | `Sgbds.Com`: «IT» dá {`Acessos.Gerir`, `Perfis.Gerir`}; «IT» dá o Administrador; autor com as quatro dá o Administrador → sem acesso |
| idem | `DarAcessoAsync_UtilizadorJaTemAcesso_LancaInvalidOperationException` | um acesso só |
| idem | `DarAcessoAsync_PerfilOuUtilizadorInexistente_LancaArgumentException` | `Sgbds.Com(Perfil, PerfilDeOutraEmpresa, Utilizador)` → `ParamName` certo |
| idem | `DarAcessoAsync_AutorSemAcessoNaEmpresa_LancaUnauthorizedAccessException` | autor só com acesso em B |
| idem | `MudarAcessoAsync_PerfilQueNaoCabe_LancaUnauthorizedAccessException` | `Sgbds.Com`: «IT» muda um Administrador para «Consulta»; «IT» muda «Consulta» para Administrador; «IT» muda o seu para Administrador; «IT» muda o seu para um com `Perfis.Gerir` → acesso intacto |
| idem | `RetirarAcessoAsync_PerfilQueNaoCabe_LancaUnauthorizedAccessException` | `Sgbds.Com`: «IT» retira um Administrador; retira um com `Perfis.Gerir` → acesso intacto |
| idem | `MudarAcessoAsync_PerfilQueCabe_GravaComVersaoSeguinte` | «IT» muda «Consulta» para {`Acessos.Gerir`} → `PerfilId` novo, `Versao == 2` |
| idem | `RetirarAcessoAsync_PerfilQueCabe_Apaga` | `Sgbds.Com(Outro, Proprio)`: «IT» retira um «Consulta»; «IT» retira o seu → apagado |
| idem | `MudarOuRetirarAcesso_AcessoInexistente_LancaArgumentException` | `Sgbds.Com(Mudar, Retirar)` com o acesso de B → `acessoId` |
| idem | `MudarAcessoAsync_VersaoAntiga_LancaDbUpdateConcurrencyException` | `versao` 0 → acesso intacto |
| idem | `MudarOuRetirarAcesso_UltimoAdministrador_LancaInvalidOperationException` | `Sgbds.Com(Mudar, Retirar)`: o único Administrador, sobre o próprio acesso (só ele cabe) → acesso intacto |
| idem | `MudarOuRetirarAcesso_DoisAdministradores_Grava` | `Sgbds.Com(Mudar, Retirar)`: um tira o outro → fica um acesso com o Administrador |
| idem | `AlterarUtilizadorAsync_UltimoAdministradorInstalacaoActivo_LancaInvalidOperationException` | `Sgbds.Com(Desactivar, RetirarMarca, Ambos)`, `Abrir(null)` → `Activo`, marca, carimbo e `Versao` intactos |
| idem | `AlterarUtilizadorAsync_DoisAdministradoresInstalacao_GravaDescontandoOBloqueio` | `Sgbds.Com(Desactivar, RetirarMarca)` com `versao` 1 → grava, carimbo novo, `Versao == 3`; o outro com `Versao == 2` |
| idem | `AlterarUtilizadorAsync_VersaoAntiga_LancaDbUpdateConcurrencyException` | `Sgbds.Com(ComBloqueio, SemBloqueio)`: `versao` 0 a desactivar um de dois administradores; e a mudar o nome de um utilizador normal → intacto |
| idem | `AlterarUtilizadorAsync_UtilizadorSemMarca_NaoBloqueiaAdministradores` | desactivar um utilizador normal → grava; administradores com `Versao == 1` |
| idem | `AlterarUtilizadorAsync_UtilizadorInexistente_LancaArgumentException` | → `utilizadorId` |
| idem | `Operar_SemTransaccao_LancaInvalidOperationException` | `Sgbds.Com` das cinco operações → mensagem da transacção; nada gravado |
| idem | `Operar_ComAlteracoesPendentes_LancaInvalidOperationException` | `Sgbds.Com` das cinco, com um `Perfil` acrescentado ao contexto → mensagem das alterações; nada gravado |
| idem | `Operar_SemEmpresaActiva_LancaInvalidOperationException` | `Sgbds.Com` das quatro de acessos, `Abrir(null)` → mensagem da empresa |
| `GestorAcessosConcorrenciaTests.cs` | `MudarOuRetirarAcesso_DoisAdministradoresEmSimultaneo_SegundoEsperaERecebeRecusa` | `Sgbds.Com(RetirarProprio, MudarProprio, RetirarUmAoOutro)`: a 1.ª transacção opera e fica aberta; a 2.ª não acaba em 2 s; depois do commit acaba em 10 s com a recusa do último Administrador (`InvalidOperationException`) ou, no terceiro caso, a do autor sem acesso (`UnauthorizedAccessException`); fica um Administrador |
| idem | `RetirarAcessoAsync_EmpresaAComTransaccaoAberta_EmpresaBNoPrazo` | A e B com dois Administradores cada; retirar em A sem commit; retirar em B acaba em 5 s |
| idem | `AlterarUtilizadorAsync_DoisAdministradoresInstalacaoEmSimultaneo_SegundoEsperaERecebeRecusa` | como o primeiro, a desactivar cada um o outro → a 2.ª recebe a `InvalidOperationException` do último administrador da instalação; fica um activo |
| idem | `AlterarUtilizadorAsync_DuasDesactivacoesLargadasJuntas_FicaUmAdministradorActivo` | duas tarefas com `largada`, como o teste das 50 do `Numerador` → exactamente um sucesso e um administrador activo; a outra falha com a recusa do último administrador da instalação ou com um impasse (risco do índice), e o teste não exige qual |

Contagem: `GestorAcessosTests`, 24 métodos e 55 casos por SGBD (110 no total); `GestorAcessosConcorrenciaTests`, 4 métodos e 6 casos por SGBD (12), numa colecção com `DisableParallelization = true`, `Timeout = 300_000` e o `CancelarAsync` do `NumeradorConcorrenciaTests`, que passa de `private` a `internal`. **Membros novos:** os do desenho, e `Perfil.NomeAdministrador` interno; nos testes, os enums dos casos e os auxiliares do cenário.

## Acertos da revisão

Depois das revisões do `guardiao-dados` e do `revisor-pr`, em 2026-12-11. Nenhum achado pediu mudança em `src`; os testes ganharam asserções e casos.

- **Recusas:** o `RecusarAsync` dos testes passa a conferir que o `ChangeTracker` fica como estava antes da operação. A comparação do estado da base só prova que nada ficou confirmado, porque a transacção se desfaz.
- **Testes novos**, fora da tabela acima: `AlterarUtilizadorAsync_NomeInvalido_LancaArgumentException`, `CriarPerfilAdministradorAsync_UtilizadorJaTemAcesso_LancaDbUpdateExceptionELargaOQueAcrescentou`, `MudarAcessoAsync_MesmoPerfil_NaoGravaNemSobeAVersao`, `MudarAcessoAsync_AcessoJaSeguidoPeloChamador_GravaEDevolveOutraInstancia`, `AlterarUtilizadorAsync_SemPerderEstadoNemMarca_NaoBloqueiaAdministradores` (quatro casos) e, na concorrência, `CriarPerfilAdministradorAsync_EmpresaAComTransaccaoAberta_EmpresaBNoPrazo`. A contagem passa a 29 métodos e 63 casos por SGBD no `GestorAcessosTests`, e a 5 métodos e 7 casos por SGBD no `GestorAcessosConcorrenciaTests`.

**Da revisão do pull request (Copilot), no mesmo dia:**

- **Alvo promovido entre as leituras.** O `AlterarUtilizadorAsync` decide se bloqueia pela primeira leitura do alvo. Se outra transacção o tornar administrador activo antes da releitura e o pedido trouxer a `versao` que a releitura encontra, a operação tirava-lhe o estado ou a marca sem bloquear nem contar, e podia ser o último. Passa a recusar com a `DbUpdateConcurrencyException` do utilizador quando a releitura pede um bloqueio que não se fez. Teste: `AlterarUtilizadorAsync_AlvoPromovidoEntreAsLeituras_LancaDbUpdateConcurrencyException`, com um interceptor de comandos que intercala as escritas.
- **Bloqueio com zero linhas:** teste novo `DarMudarOuRetirarAcesso_EmpresaSemAdministrador_LancaInvalidOperationException` (três casos).
- **Impasse:** o teste das desactivações largadas juntas só aceita o erro 1205 do SQL Server ou o SQLSTATE `40P01` do PostgreSQL, e não qualquer `DbException`.
- **Perfil novo inexistente no `MudarAcessoAsync`:** teste novo `MudarAcessoAsync_PerfilNovoInexistente_LancaArgumentException` (inexistente e de outra empresa), pedido pela segunda revisão.
- **Alvo fora do bloqueio** (2026-12-13, terceiro regresso, autorizado pelo responsável). Se outra transacção desactivasse o alvo entre a primeira leitura e o bloqueio, ele ficava fora do conjunto bloqueado e podia ser reactivado antes da releitura; a operação descontava então um incremento que não tinha feito. O bloqueio passa a incluir sempre o alvo, além dos administradores activos, e a versão esperada passa a ser `versao` + 1 sempre que houve bloqueio. É um desvio ao desenho acima, que bloqueava só os administradores activos. Teste: `AlterarUtilizadorAsync_AlvoDesactivadoAntesDoBloqueio_FicaBloqueadoAteAoFim`.
- A contagem final é de 31 métodos e 68 casos por SGBD no `GestorAcessosTests`, e de 7 métodos e 9 casos por SGBD no `GestorAcessosConcorrenciaTests`.

**Limites conhecidos, que ficam como estão:**

- **Espera na tabela `Utilizador`.** O bloqueio e a contagem dos administradores da instalação procuram por `AdministradorInstalacao` e `Activo`, e a tabela não tem índice por essas colunas. No SQL Server com READ COMMITTED por bloqueios (contentor e LocalDB; não no Azure SQL Database, que usa RCSI, nem no PostgreSQL), desactivar ou retirar a marca a um administrador pode esperar por uma escrita pendente noutro utilizador qualquer, e o inverso. Não perde dados. Fechar isto pede um índice novo, ou seja, uma migração, que esta fase não faz; fica para decisão do responsável.
- **`CriarPerfilAdministradorAsync` com um utilizador que já tem acesso à empresa, ou duas chamadas em simultâneo:** os índices únicos recusam a gravação com `DbUpdateException`, fora da tabela «Recusas». Só acontece no caminho de reparação; a fase 8 cria o perfil numa empresa nova e trata a `DbUpdateException` como a dúvida 8 do índice manda.
- **Autor desactivado:** o gestor não lê o `Activo` do autor; recusar um utilizador inactivo é do pedido autenticado (fase 6).
- **`acessoId` de outra empresa:** recebe a recusa de um acesso inexistente; no SQL Server sem RCSI, a leitura pode antes esperar pela linha, se outra transacção a tiver bloqueada.
- A mensagem «O perfil do acesso não existe na empresa activa.» é defensiva: a chave estrangeira impede o caso, por isso não tem teste.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Identidade/GestorAcessos.cs` (novo): como no desenho, com comentários XML.
- `src/Simansoft.SiGestao.Core/Identidade/Perfil.cs`: `NomeAdministrador` passa de `private` a `internal`.
- Testes (testador): `Core.Tests/Identidade/GestorAcessosTests.cs` e `GestorAcessosConcorrenciaTests.cs` (novos); `Core.Tests/Numeracao/NumeradorConcorrenciaTests.cs` (visibilidade do `CancelarAsync`).
- `docs/guias/convencoes.md`, `docs/guias/glossario.md` e `docs/arquitectura/visao-geral.md` (documentador).

## Riscos

- **Regressão:** só código novo; ninguém chama o gestor até à fase 8. A mudança no `Perfil` é só de visibilidade.
- **Portabilidade:** só LINQ; `ExecuteUpdate` e `CountAsync` traduzem-se nos dois provedores, como no `Numerador`. No SQL Server com READ COMMITTED por bloqueios (contentor e LocalDB; o Azure SQL Database usa RCSI), uma leitura que percorra a tabela espera pelas linhas bloqueadas de outra empresa. Por isso o bloqueio procura pela igualdade completa de um índice único, e as contagens e leituras usam índices que as cobrem (`IX_Acesso_Perfil`, `IX_Acesso_Empresa_Utilizador`, `IX_PerfilPermissao_PerfilPerm`, chaves primárias). O teste de A e B prova-o; se falhar no SQL Server, a fase pára e volta ao responsável, sem dicas de índice (próprias de um SGBD).
- **Concorrência:** com o perfil Administrador, uma linha por empresa bloqueada sempre primeiro, logo sem impasse entre operações da mesma empresa. Com os administradores da instalação são várias linhas, por isso pode haver impasse em vez de espera (risco do índice): o teste das largadas aceita-o e os testes sequenciais provam a espera. Com isolamento acima de READ COMMITTED, o SGBD recusa a segunda transacção, como no `Numerador`. A `versao` que um cliente tenha dos outros administradores fica desactualizada depois de uma desactivação (dúvida 7 do índice).
- **AOT:** sem reflexão; `ExecuteUpdate` com lambdas, como no `Numerador`.
- **Segurança:** o autor lê-se da base dentro da transacção, depois do bloqueio, não do chamador. O `Remove` de um `Acesso` e as escritas em lote fora do gestor continuam por convenção (dúvidas 5 e 6 do índice), verificadas pelo `revisor-pr`. As mensagens não têm dados de outra empresa.

## Etapas condicionais

- **Revisão de dados: sim**, como o índice diz: bloqueios, contagens e portabilidade entre SGBD, embora o modelo não mude.
- **Documentação: sim.** `convencoes.md`: substituir a frase «que ainda não existe» por uma secção «### Acessos», depois de «Permissões»: o perfil Administrador, os acessos, `Activo` e `AdministradorInstalacao` só se alteram pelo `GestorAcessos`, dentro da transacção do chamador, num contexto sem alterações pendentes; a regra «cabe»; a ordem bloquear → ler → contar → gravar; as excepções e o que significam (403, 404 e 409 na API); o desconto da `Versao`; a mesma linha de bloqueio que o 3b vai partilhar. `glossario.md`: «Gestor de acessos | `GestorAcessos` | Classe do `Core` que cria o perfil Administrador de uma empresa, dá, muda e retira acessos sem escalada de privilégios e protege os últimos administradores». `visao-geral.md`: tirar «que ainda não existe». Sem ADR novo; `CHANGELOG.md` não, porque esta fase só acrescenta um tipo.

## Dúvidas, decididas

O responsável aprovou o plano em 2026-12-11 com as quatro recomendações e com a ordem «contar antes de comparar a versão» no `AlterarUtilizadorAsync`.

1. **Classe estática ou serviço registado.** O índice diz, na fase 8, «registo do `GestorAcessos` no `AddSiGestao`», mas o gestor não precisa de nada do contentor (a regra «cabe» não usa o catálogo), ao contrário do `Numerador`, que é uma classe selada porque guarda o relógio. Uma classe sem estado com métodos de instância pode ainda dar o aviso CA1822 (não confirmado com um build), que o build trataria como erro. **Recomendação:** `public static class`; a fase 8 chama-o directamente e não regista nada. Alternativa: classe selada registada como singleton.
2. **O `AlterarUtilizadorAsync` recebe também o nome.** O `PUT utilizadores/{id}` muda nome, estado e marca com uma só `versao`, e o gestor exige um contexto sem alterações pendentes. **Recomendação:** receber `nome`, `activo` e `administradorInstalacao` e gravar uma vez. Alternativa: só estado e marca, e o gestor passa a aceitar o nome já alterado no utilizador seguido.
3. **Tipo da recusa «não cabe».** As fases 8 a 10 têm de distinguir 403 de 409. **Recomendação:** `UnauthorizedAccessException` do .NET para 403, `InvalidOperationException` para 409, `ArgumentException` para 404 e `DbUpdateConcurrencyException` para o conflito de versão. As validações do contexto também dão `InvalidOperationException`, como no `Numerador`, mas os endpoints nunca as provocam. Alternativa: uma excepção nova no `Core`, por exemplo `AcessoRecusadoException`, com o motivo; mais um tipo público.
4. **Como chegam as permissões do autor.** **Recomendação:** o gestor recebe o `autorId` e lê o acesso do autor na base, depois do bloqueio. Sem tipo novo, e o chamador não pode errar as permissões; custa duas ou três leituras por chave. Alternativa: um tipo público com a marca de Administrador e os códigos, preenchido pelo `AcessoActual` da fase 6, sem leituras, mas lido antes do bloqueio e confiado ao chamador.
