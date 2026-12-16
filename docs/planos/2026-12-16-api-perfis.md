# Fase 9 da identidade — `api-perfis`

Fase 9 de `docs/planos/2026-12-10-identidade.md`. Contrato: secções 5 («Perfil», «Permissões», «Sem escalada de privilégios», «Escrita na `Empresa`»), 7 (tabela de erros) e 8 (rotas da empresa actual, do catálogo e dos perfis) de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0015, 0019, 0025 (409 pela leitura antes de gravar), 0028 e 0029. Decisões do índice: 5 (o `SaveChanges` recusa o perfil Administrador alterado ou eliminado; a API responde 409 antes), 8 (409 só com o conflito relido; senão a excepção sobe e dá 500) e 9 (transacções dentro da estratégia); interpretações 4 e 12. Segue os padrões da fase 8 (`docs/planos/2026-12-15-api-instalacao.md`).

**Conferido no código.** O `Perfil` só aceita permissões no construtor: `Permissoes` é interno e não há forma de as mudar; o `Api` vê os internos do `Core` (`InternalsVisibleTo`). Mudar só as linhas de `PerfilPermissao` não marca o `Perfil` como alterado, por isso a `Versao` (token de concorrência) não sobe nem é conferida. O `AddSiGestao` não regista o `CatalogoPermissoes`, e a Comunidade não chama `AddPermissoes`: hoje o catálogo só existe no `HostApi` dos testes. O `AcessoActual.Tem(codigo)` já dá a regra «cabe» para um perfil que não é o Administrador (`codigos.All(acesso.Tem)`). O `Perfil.ValidarNome` aceita U+0000 (deixado pela fase 8). A `RespostaEmpresa` serve à empresa actual. O `DocumentacaoOpenApi` não tem texto para o 204. O `HostApi` já tem `CriarEmpresaAsync`, `DarAcessoAsync` (perfil com permissões dadas) e o interceptor `AntesDeGravar`. **Sem migração e sem mudança no mapeamento.**

## Objectivo

Entregar os sete endpoints da empresa actual, do catálogo e dos perfis (`GET`/`PUT /v1/seguranca/empresas/actual`, `GET /v1/seguranca/permissoes`, `GET`/`POST /v1/seguranca/perfis`, `PUT`/`DELETE /v1/seguranca/perfis/{id}`), com a regra «sem escalada» e o 409 pela `versao`. O catálogo passa a ser registado pelo `AddSiGestao` e o `Perfil` ganha a mudança de permissões e a recusa de U+0000.
**Fora:** acessos e redefinição (fase 10); `Comandos.cs`, `SampleData`, `criar-uma-distro.md`, `testes.md` e glossário (fase 12, em paralelo); paginação; `Location` no 201; bloqueio do autor dentro de uma transacção (dúvida 2).

## Critérios de aceitação

1. `dotnet build` passa; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGenericType|UseMiddleware<|JsonSerializer\.(Serialize|Deserialize)\(" src/Simansoft.SiGestao.Api src/Simansoft.SiGestao.Api.Contracts` saem vazios.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core` só mostra `Identidade/Perfil.cs`; `git diff origin/main -- src/Simansoft.SiGestao.Comunidade src/Simansoft.SiGestao.SampleData Directory.Packages.props docs/guias/criar-uma-distro.md docs/guias/testes.md docs/guias/glossario.md` sai vazio; `ModeloTests.HasPendingModelChanges_ModeloDaComunidade_Falso` continua verde.
3. `rg "\.(Activo|AdministradorInstalacao|PerfilId|HashPalavraPasse|CarimboSeguranca|TentativasFalhadas|BloqueadoAte)\s*=[^=>]|new Acesso\(|new PerfilPermissao\(|\.Permissoes\.(Add|Remove|Clear)\(" src/Simansoft.SiGestao.Api` só encontra o `UtilizadorStore`.
4. `git diff origin/main -- src/Simansoft.SiGestao.Api | rg "BeginTransaction"` sai vazio (cada endpoint grava num só `SaveChanges`, que o EF já corre na estratégia).
5. Os testes da tabela passam em todas as linhas do CI; os de integração têm o trait `Sgbd`; os unitários passam com o Docker parado.
6. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; os testes das fases 5 a 8 e 11 passam sem mudanças.

## Desenho

- **`Core/Identidade/Perfil.cs`:** `ValidarNome` recusa `'\0'` com a mensagem actual. A validação dos códigos do construtor passa a um método privado partilhado. Novo `internal void DefinirPermissoes(IEnumerable<string> permissoes, CatalogoPermissoes catalogo)` (dúvida 4): no Administrador, `InvalidOperationException` com a `MensagemAdministrador` (que passa a `internal const`); valida tudo antes de mudar (mesmas `ArgumentException`, `ParamName` `permissoes`); depois tira de `Permissoes` as linhas que saem e acrescenta as que entram, sem tocar nas que ficam. Pressupõe as permissões carregadas.
- **`Api.Contracts`** (com comentários XML): `PedidoAlterarEmpresa(Nome, Fuso, [property: JsonRequired] int Versao)`; `RespostaPermissao(Codigo, Descricao)`; `PedidoCriarPerfil(Nome, IReadOnlyList<string> Permissoes)`; `PedidoAlterarPerfil(Nome, IReadOnlyList<string> Permissoes, [property: JsonRequired] int Versao)`; `RespostaPerfil(Guid Id, Nome, bool Administrador, IReadOnlyList<string> Permissoes, int Versao)`. Sete `[JsonSerializable]`: os cinco e `IReadOnlyList<RespostaPermissao>` e `IReadOnlyList<RespostaPerfil>`.
- **`SiGestaoExtensions.cs`:** `AddSiGestao` chama `servicos.AddPermissoes()` (dúvida 5; funciona antes ou depois do `AddPermissoes` da distro); `MapSiGestao` chama `MapPerfis()`. **`DocumentacaoOpenApi.cs`:** `["204"] = "Pedido concluído, sem corpo na resposta."`.
- **`Seguranca/EmpresasEndpoints.cs`:** grupo novo `/seguranca/empresas/actual`, `.ExigeEmpresa()`, etiqueta «Segurança — Empresas». `GET`: `AsNoTracking` pela `EmpresaActual.Id` → 200 `RespostaEmpresa`. `PUT` (`.ExigePermissao(PermissoesBase.EmpresaAlterar.Codigo)`): nome ou fuso nulo → 400 «Indique o nome e o fuso.»; lê com `AsTracking`; `Versao` diferente → 409 «A empresa foi alterada entretanto; leia-a de novo.»; `Nome` e `Fuso` pelos setters (`ArgumentException` com `ParamName` `nome` ou `fuso` → 400 `Recusa.Mensagem`; outra sobe); `SaveChangesAsync`; `DbUpdateConcurrencyException` → o mesmo 409; → 200 `RespostaEmpresa`.
- **`Seguranca/PerfisEndpoints.cs`** (novo). `GET /seguranca/permissoes`, `.ExigeEmpresa()`, etiqueta «Segurança — Permissões»: o `CatalogoPermissoes.Todas`, pela ordem do catálogo. Grupo `/seguranca/perfis`, `.ExigePermissao(PermissoesBase.PerfisGerir.Codigo)`, etiqueta «Segurança — Perfis». «Cabe» = `codigos.All(acessoActual.Tem)` (dúvida 2); recusa 403 «O perfil não cabe nas suas permissões.».
  - `GET`: perfis por `Nome` e `Id`, `AsNoTracking`, com os códigos por ordem ordinal; o Administrador com todos os códigos do catálogo (dúvida 1).
  - `POST`: nome ou lista nulos → 400 «Indique o nome e as permissões.»; `new Perfil(…)` (`ParamName` `nome` ou `permissoes` → 400); não cabe → 403; nome existe na empresa → 409 «Já existe um perfil com este nome nesta empresa.»; grava → 201 `RespostaPerfil`. `DbUpdateException` não de concorrência: `ChangeTracker.Clear()`, relê o nome, 409 ou relança.
  - `PUT {id:guid}`: campos nulos → 400; lê com `AsTracking().Include(p => p.Permissoes)`; não existe (ou é de outra empresa) → 404 «O perfil não existe.»; Administrador → 409 «O perfil Administrador não se altera nem se apaga.»; o actual não cabe → 403; `Versao` diferente → 409 «O perfil foi alterado entretanto; leia-o de novo.»; `Nome` e `DefinirPermissoes` (400 como no `POST`); o novo não cabe → 403; nome de outro perfil → 409 do nome; `Entry(perfil).Property(p => p.Versao).IsModified = true` (dúvida 3); grava → 200. `DbUpdateConcurrencyException` → 409 da versão; outra `DbUpdateException`: `Clear()`, relê a versão (409 da versão) e o nome (409 do nome), senão relança.
  - `DELETE {id:guid}`: lê como no `PUT`; 404; Administrador 409; não cabe 403; com acessos → 409 «O perfil está em uso: mude ou retire os acessos que o usam antes de o apagar.»; `Remove` (as linhas carregadas vão em cascata) → 204. `DbUpdateConcurrencyException` → 409 da versão; outra `DbUpdateException`: `Clear()`, relê o uso (409), senão relança.
  - Cada `try` só envolve a construção, os setters ou o `SaveChangesAsync`; o `ProducesProblem` de cada endpoint lista os 404 e 409 que dá; o `DELETE` declara `Produces(204)`.
- **Ordem das recusas:** corpo (400) → existência (404) → Administrador (409) → cabe antes (403) → versão (409) → dados (400) → cabe depois (403) → nome repetido (409). No `POST` o catálogo vem antes do «cabe»: um código desconhecido é 400, como pede o índice.

## Testes a escrever

Testador. Sem infra-estrutura nova: `HostApi` (corpos novos como os da fase 8) e `AntesDeGravar`. Cada teste cria a sua empresa na base partilhada. «Nada muda» confere-se pelo `GET` ou por leitura directa.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Core.Tests/Identidade/PerfilTests.cs` | `Nome_CaracterNulo_LancaArgumentException` | construtor e setter com `I\0T` → mensagem actual do nome |
| idem | `DefinirPermissoes_OutrosCodigos_SoMudaADiferenca` | {`Empresa.Alterar`, `Perfis.Gerir`} → {`Perfis.Gerir`, `Acessos.Gerir`}: códigos certos; a linha de `Perfis.Gerir` é a mesma instância |
| idem | `DefinirPermissoes_CodigoInvalido_LancaENaoMuda` | `Com(ForaDoCatalogo, Repetido)` → mensagens do construtor, `ParamName` `permissoes`; linhas iguais |
| idem | `DefinirPermissoes_PerfilAdministrador_LancaInvalidOperationException` | `CriarAdministrador()` → «O perfil Administrador não se altera nem se apaga.» |
| `Api.Tests/SiGestaoExtensionsTests.cs` | `AddSiGestao_ComOuSemAddPermissoes_RegistaOCatalogo` | sem base; `Com(Sem, Antes, Depois)` → um `CatalogoPermissoes` com as quatro da base (e a do módulo) |
| `Api.Tests/Seguranca/EmpresaActualTests.cs` | `LerEmpresaActual_QualquerAcesso_DevolveAEmpresa` | perfil sem permissões → 200, os seis campos |
| idem | `AlterarEmpresaActual_ComPermissaoEVersao_AlteraNomeEFuso` | `Com(Administrador, PerfilComEmpresaAlterar)` → 200, `versao` + 1, país e NF iguais |
| idem | `AlterarEmpresaActual_SemPermissao_Responde403` | → 403 «O seu perfil nesta empresa não tem a permissão «Empresa.Alterar».»; nada muda |
| idem | `AlterarEmpresaActual_VersaoAntiga_Responde409` | → 409 da empresa; nada muda |
| idem | `AlterarEmpresaActual_AlteradaEntretanto_Responde409` | `AntesDeGravar` (`Empresa` `Modified`): rival muda o nome por outra ligação → 409; fica o nome do rival |
| idem | `AlterarEmpresaActual_DadosInvalidos_Responde400ENaoGrava` | `Com(CampoNulo, NomeVazio, NomeComNulo, FusoDesconhecido)` → 400 com a mensagem do desenho ou do setter, sem «Parameter» |
| `Api.Tests/Seguranca/PerfisTests.cs` | `ListarPermissoes_ComEmpresa_DevolveOCatalogo` | perfil sem permissões → 200: as quatro da base e `Teste.Ler`, por ordem, com descrição |
| idem | `ListarPerfis_ComPerfisGerir_DevolvePerfisComPermissoes` | → 200 por nome; Administrador com `administrador` e o catálogo; outro com os seus códigos ordenados |
| idem | `Perfis_SemPerfisGerir_Responde403` | `Com(Get, Post, Put, Delete)` → 403 «…permissão «Perfis.Gerir».» |
| idem | `CriarPerfil_Valido_GravaComPermissoes` | `Com(SemPermissoes, ComPermissoes)` → 201, `versao` 1; o `GET` mostra-o |
| idem | `CriarPerfil_PedidoInvalido_Responde400ENaoGrava` | `Com(CampoNulo, ForaDoCatalogo, Repetida, NomeReservado, NomeVazio, NomeComNulo)` → 400 com a mensagem do caso |
| idem | `CriarPerfil_NomeRepetido_Responde409EOutraEmpresaAceita` | mesmo texto na mesma empresa → 409; noutra → 201 |
| idem | `CriarPerfil_RivalGravadoAntesDaGravacao_Responde409` | `AntesDeGravar` (`Perfil` `Added`) grava o mesmo nome → 409; um perfil |
| idem | `AlterarPerfil_ComVersao_AlteraEDevolveVersaoNova` | `Com(NomeEPermissoes, SoPermissoes)` → 200, `versao` + 1 nos dois, permissões substituídas |
| idem | `AlterarPerfil_VersaoAntiga_Responde409` | → 409 do perfil; nada muda |
| idem | `AlterarPerfil_AlteradoEntretanto_Responde409` | `AntesDeGravar` (`Perfil` `Modified`): rival soma 1 à `Versao` → 409; permissões iguais |
| idem | `AlterarPerfil_PorCaso_Responde4xx` | `Com(Inexistente, OutraEmpresa, Administrador, NomeRepetido, ForaDoCatalogo, CampoNulo)` → 404, 404, 409, 409, 400, 400 |
| idem | `ApagarPerfil_SemUso_ApagaComAsPermissoes` | → 204; sem o perfil nem as suas `PerfilPermissao` |
| idem | `ApagarPerfil_PorCaso_Responde404Ou409` | `Com(Inexistente, OutraEmpresa, Administrador, EmUso)` → 404, 404, 409, 409; nada apagado |
| idem | `ApagarPerfil_AcessoDadoAntesDaGravacao_Responde409` | `AntesDeGravar` (`Perfil` `Deleted`): rival dá-o pelo `GestorAcessos` → 409 do uso; perfil fica |
| idem | `Perfis_SemEscalada_Responde403ENaoMuda` | autor {`Perfis.Gerir`, `Empresa.Alterar`}: `Com(CriarComOutra, AlterarQueNaoCabe, AcrescentarQueNaoTem, AcrescentarAoProprio, ApagarQueNaoCabe)` → 403 «O perfil não cabe nas suas permissões.» |
| idem | `Perfis_CabeNoAutor_Passa` | o mesmo autor: `Com(Criar, Alterar, RetirarDoProprio, Apagar)` → 201, 200, 200, 204 |
| idem | `PedidosDeAlteracao_SemVersao_Responde400` | JSON sem `versao`: `Com(EmpresaActual, Perfil)` → 400 do corpo ilegível; nada muda |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_<Dto>_MantemValoresEmCamelCase` | um por DTO novo (5) e as duas listas |
| `Comunidade.Tests/OpenApiTests.cs` | `Documento_OperacoesDosPerfis_TemEtiquetasEEstados` | sem base; `GET actual`, `GET permissoes`, `GET perfis` {200,400,401,403}; `PUT actual` {200,400,401,403,409,415}; `POST perfis` {201,400,401,403,409,415}; `PUT perfis/{id}` {200,400,401,403,404,409,415}; `DELETE` {204,400,401,403,404,409}; `X-Empresa` nas sete; três etiquetas |

**Contagem:** integração, 23 métodos e 53 casos por SGBD (106 no total); unitários, 4 no `Core.Tests`, 1 (3 casos) no `Api.Tests`, 7 no `Api.Contracts.Tests` e 1 no `Comunidade.Tests`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Identidade/Perfil.cs`: U+0000 no nome; `DefinirPermissoes`; `MensagemAdministrador` interna.
- `src/Simansoft.SiGestao.Api.Contracts/`: cinco DTO novos; `SiGestaoJsonContext.cs` (sete `[JsonSerializable]`).
- `src/Simansoft.SiGestao.Api/`: `SiGestaoExtensions.cs` (`AddPermissoes()`, `MapPerfis()`); `DocumentacaoOpenApi.cs` (204); `Seguranca/EmpresasEndpoints.cs` (empresa actual); `Seguranca/PerfisEndpoints.cs` (novo).
- Testes (testador): os da tabela e os corpos novos no `HostApi.cs`. `CHANGELOG.md`, «Por publicar»: o `Perfil` recusa U+0000.

## Riscos

- **Regressão:** o `AddPermissoes()` no `AddSiGestao` substitui um `CatalogoPermissoes` que a distro tenha registado à mão (comportamento já documentado do `AddPermissoes`); no repositório ninguém o faz. U+0000 no nome do perfil passa a `ArgumentException`: o `SampleData` (fase 12) usa nomes fixos.
- **Portabilidade:** só LINQ e `SaveChanges`; o nome repetido segue a colação de cada SGBD, na leitura e no índice (risco já aceite no índice; os testes usam o mesmo texto). A remoção de uma linha de `Permissoes` tem de dar `DELETE` (dependente obrigatório, cascata): o teste `SoPermissoes` prova-o nos SGBD. No PostgreSQL a releitura faz-se depois de a transacção do `SaveChanges` se desfazer.
- **Concorrência:** a `Versao` forçada faz de cada `PUT` uma escrita condicionada pela versão lida, também quando só mudam as permissões. O «cabe» usa o `AcessoActual` lido no início do pedido: se as permissões do autor mudarem durante o pedido, a decisão é a de há milissegundos (dúvida 2). Na corrida que escape à leitura, 409 só com o conflito relido (dúvida 8 do índice).
- **AOT:** DTO e listas no `SiGestaoJsonContext`; sem reflexão. **Segurança:** o 404 não distingue um perfil inexistente de um de outra empresa (filtro «Empresa»); a marca de administrador da instalação não dá acesso; as mensagens ecoam só o código de permissão enviado pelo próprio cliente.

## Etapas condicionais

- **Revisão de dados: não.** O diff não toca no mapeamento, no `SiGestaoDbContext` nem nas migrações (critério 2); `Perfil.cs` muda só a validação e o conjunto de linhas em memória. Se o responsável escolher a alternativa da dúvida 3, passa a sim.
- **Documentação: sim.** `docs/guias/api.md`: na tabela de «Rotas», as sete rotas passam às existentes e sai a linha 9 das previstas; em «Registo numa distro», o `AddSiGestao` regista o catálogo de permissões; secção nova «Empresa actual, permissões e perfis» (rotas, exigências, DTO, tabela de estados e mensagens, ordem das recusas, «sem escalada» com o exemplo do autor que não acrescenta ao seu perfil o que não tem, a `versao` que sobe também quando só mudam as permissões, o Administrador com o catálogo inteiro); em «OpenAPI», o 204 na lista dos textos genéricos. `CHANGELOG.md`. ADR: nenhum.

## Dúvidas para o responsável

1. **Permissões do Administrador no `GET perfis`.** Não tem linhas. **Recomendação:** devolver todos os códigos do catálogo, com `administrador: true`: é o que o perfil permite. Alternativa: lista vazia, e o cliente lê a marca.
2. **«Cabe» pelo `AcessoActual` ou relido na transacção.** **Recomendação:** `AcessoActual`, lido pelo middleware no início do pedido, a mesma fotografia que o `.ExigePermissao` usa; o efeito de uma corrida fica limitado (um perfil criado não se dá sem o `GestorAcessos`, que relê o autor com bloqueio). Alternativa: transacção, bloqueio do perfil Administrador e releitura do autor, como o `GestorAcessos`, com mais código e uma transacção por pedido.
3. **`Versao` do perfil quando só mudam as permissões.** **Recomendação:** o endpoint marca a `Versao` como alterada (uma linha), e o `SaveChanges` sobe-a e confere-a. Alternativa: o `Preparar` do `SiGestaoDbContext` sobe a `Versao` do `Perfil` sempre que uma `PerfilPermissao` muda, o que protege também os módulos; toca no `DbContext` e pede revisão de dados.
4. **`DefinirPermissoes` interno ou público.** `Permissoes` é interno, por isso um módulo não consegue carregar as linhas que o método precisa. **Recomendação:** interno, como `Permissoes`. Alternativa: público, com `Permissoes` exposto só para leitura.
5. **Quem regista o catálogo.** Sem registo, na Comunidade o `GET permissoes` e o `POST perfis` dariam 500. **Recomendação:** o `AddSiGestao` chama `AddPermissoes()`, sem mexer na Comunidade. Alternativa: a distro chama-o, o que muda o `Comandos.cs` e o `criar-uma-distro.md`, ambos da fase 12.
6. **Guias fora do âmbito.** Continuam desactualizados a introdução e «Ainda não existe» do `api.md` (dúvida 5 da fase 8). O `testes.md` não ganha nada novo (sem infra-estrutura nova). O `convencoes.md` podia dizer que as permissões de um perfil mudam só por `DefinirPermissoes`. **Recomendação:** tudo no pull request curto de documentação depois das fases 9 e 12. Alternativa: o documentador desta fase acerta o `api.md` inteiro.
7. **Tamanho.** São 9 ficheiros de produção (5 deles DTO) e 106 casos de integração, perto da fase 8; o plano passa das 60 linhas pela tabela. **Recomendação:** não dividir. Se o responsável preferir: 9a = empresa actual, catálogo e `AddPermissoes()`; 9b = perfis, `Perfil.cs` e o 204.

## Primeiro regresso ao código

- **Achado.** As linhas novas de `PerfilPermissao` seguiam como `Modified` em vez de `Added`, porque o `Id` preenchido no cliente tinha chave `ValueGeneratedOnAdd` por convenção: o EF tentava um `UPDATE` em vez de um `INSERT`.
- **Correcção.** `ValueGeneratedNever()` no `Id` em `ModeloExtensions.EntidadeDeEmpresa<T>`, que cobre todas as entidades de empresa. `Empresa` e `Utilizador` já o tinham no `SiGestaoDbContext`. Sem migração: a próxima migração gerada reescreve os snapshots com `ValueGeneratedNever`, sem DDL.
- **Testes novos.** `PerfilRastreioTests`, `ModeloIdTests`, `AlterarPerfil_NomeGravadoPorRivalAntesDaGravacao_Responde409` e `ApagarPerfil_AlteradoEntretanto_Responde409`.
- **Desvios do codificador.** `[FromServices]` em `EmpresaActual` nos dois endpoints da empresa actual; o `GET permissoes` devolve `Ok<IReadOnlyList<RespostaPermissao>>` por CA1859 (tipo concreto em vez de `IResult`).
- **Pendente para o PR curto de documentação:** uma linha em `docs/guias/convencoes.md` a dizer que o `Id` de toda a entidade de empresa tem `ValueGeneratedNever`, porque é o cliente que o gera. Não foi escrita nesta fase, por estar fora do âmbito autorizado (`convencoes.md`).
- **N3 para issue:**
  1. Regra no `VerificadorModelo` que exija `Id` com `ValueGeneratedNever` em toda a entidade derivada de `Entidade`, para cobrir as distros.
  2. `PUT` a um perfil apagado por um rival responde 409 em vez de 404.
  3. `GET /v1/seguranca/perfis` mostra perfis que não cabem nas permissões de quem pede (coerente com a dúvida 1). Documentado em `docs/guias/api.md`.

## Segundo regresso ao código (CI e revisão do Copilot)

- **CI:** o `ApagarPerfil_AcessoDadoAntesDaGravacao_Responde409` falhava nos dois SGBD porque esperava os perfis todos iguais. O `GestorAcessos.DarAcessoAsync` do rival sobe a versão do Administrador para o bloquear, e isso é esperado. O teste passa a comparar os perfis sem o Administrador.
- **Copilot (N1):** no `GET perfis`, as permissões do Administrador saíam pela ordem do catálogo e não pela ordem ordinal que o `RespostaPerfil` e o `api.md` prometem. O ramo passa a ordenar também, e o teste compara a sequência recebida sem a ordenar.
