# Fase 8 da identidade — `api-instalacao`

Fase 8 de `docs/planos/2026-12-10-identidade.md`. Contrato: secções 5 (escrita na `Empresa`, último administrador da instalação), 6 (palavra-passe temporária), 7 (tabela de erros) e 8 (rotas da instalação, «Criar uma empresa») de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0015, 0019, 0025 (409 pela leitura antes de gravar), 0028 e 0029. Decisões do índice: 7 (`versao` descontada no `AlterarUtilizadorAsync`), 8 (409 só com o repetido relido; senão a excepção sobe e dá 500) e 9 (transacções dentro de `CreateExecutionStrategy().ExecuteAsync`); interpretação 12 (estados não listados). Herdados (a) e (b) da secção da fase 8 do índice.

**Conferido no código.** O `GestorAcessos` é estático: não há nada a registar no `AddSiGestao` (o índice previa um registo). O `UserValidator` do Identity, com `RequireUniqueEmail`, já lê o email antes de gravar (`DuplicateEmail`/`DuplicateUserName`) e valida o formato (`InvalidEmail`); as descrições desses erros no `DescritorErrosIdentity` trazem o email. O `Semeador` já grava empresas e dados de empresa em dois contextos na mesma ligação (`SetDbConnection` + `UseTransactionAsync`), e o `SemearTests` prova-o com `EnableRetryOnFailure` dentro da estratégia. O contexto do pedido pode ter a `EmpresaActual` definida (o administrador pode mandar `X-Empresa`), e uma `Empresa` nova com empresa activa é recusada pelo `SaveChanges`. O `ArgumentException.Message` acrescenta « (Parameter '…')» ao texto português. O `Api.Tests` partilha uma base por SGBD entre todos os testes. **Sem migração e sem mudança no mapeamento.**

## Objectivo

Entregar os seis endpoints do administrador da instalação (`GET`/`POST /v1/seguranca/empresas`, `GET`/`POST /v1/seguranca/utilizadores`, `PUT /v1/seguranca/utilizadores/{id}` e `PUT …/{id}/palavra-passe`), com a criação da empresa em dois contextos na mesma transacção, dentro da estratégia de execução. Fechar os herdados: U+0000 recusado com 400, e o `UtilizadorStore` deixa de gravar às escondidas o que o pedido tiver pendente.
**Fora:** endpoints das fases 9 e 10; `criar-administrador` e `Comandos.cs` (fase 11, em paralelo); paginação das listas; `Location` no 201 (não há leitura por id); `ExecuteInTransactionAsync` com verificação do commit (ver Riscos); `Perfil.Nome` com U+0000 (fase 9).

## Critérios de aceitação

1. `dotnet build` passa; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGenericType|UseMiddleware<|JsonSerializer\.(Serialize|Deserialize)\(" src/Simansoft.SiGestao.Api src/Simansoft.SiGestao.Api.Contracts` saem vazios.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/Simansoft.SiGestao.Comunidade* src/Simansoft.SiGestao.SampleData` só mostra `Core/Identidade/Utilizador.cs` e `Core/Empresas/Empresa.cs`; `ModeloTests.HasPendingModelChanges_ModeloDaComunidade_Falso` continua verde; `Directory.Packages.props` não muda.
3. `rg "\.(Activo|AdministradorInstalacao|PerfilId|HashPalavraPasse|CarimboSeguranca|TentativasFalhadas|BloqueadoAte)\s*=[^=>]|new Acesso\(" src/Simansoft.SiGestao.Api` só encontra o `UtilizadorStore` (convenção de `convencoes.md`, «Utilizador e API»).
4. `rg -c "BeginTransactionAsync" src/Simansoft.SiGestao.Api` e `rg -c "CreateExecutionStrategy" src/Simansoft.SiGestao.Api` dão os mesmos ficheiros e contagens (cada transacção do `Api` dentro da estratégia); provado pelo teste com repetição.
5. Os testes da tabela passam em todas as linhas do CI; os de integração têm o trait `Sgbd`; os unitários passam com o Docker parado.
6. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; os testes das fases 5 a 7 passam sem mudanças.
7. `git diff origin/main -- docs/guias/convencoes.md docs/guias/criar-uma-distro.md` sai vazio; `rg "O store grava o contexto do pedido" docs/guias/api.md` sai vazio.

## Desenho

- **`Core`:** o `Utilizador` recusa U+0000 no email e no nome (construtor e setter), e a `Empresa` no nome, com as mensagens actuais (dúvida 1).
- **`UtilizadorStore`:** `CreateAsync` e `UpdateAsync` recusam com `InvalidOperationException` («O UtilizadorStore só grava o utilizador: o contexto tem outras alterações pendentes.») se houver entradas `Added`/`Modified`/`Deleted` além do utilizador; `CreateAsync` larga o utilizador do contexto se a gravação falhar (dúvida 2).
- **`Api.Contracts`** (raiz, com comentários XML): `PedidoCriarEmpresa(Nome, Pais, NumeroFiscal, Fuso, Guid AdministradorId)`, `RespostaEmpresa(Id, Nome, Pais, NumeroFiscal, Fuso, int Versao)`, `PedidoCriarUtilizador(Nome, Email, PalavraPasse, bool AdministradorInstalacao)`, `PedidoAlterarUtilizador(Nome, bool Activo, bool AdministradorInstalacao, int Versao)`, `PedidoRedefinirPalavraPasse(PalavraPasse)`, `RespostaUtilizador(Id, Nome, Email, bool Activo, bool AdministradorInstalacao, bool MudarPalavraPasse, int Versao)`; `[JsonSerializable]` de cada um e de `IReadOnlyList<RespostaEmpresa>` e `IReadOnlyList<RespostaUtilizador>`.
- **`Api`:** `Seguranca/Recusa.cs` (novo, `internal static`): `Mensagem(ArgumentException)` devolve a mensagem sem o sufixo do parâmetro, calculado com `new ArgumentException(string.Empty, e.ParamName).Message` (segue a língua do runtime). `MapSiGestao` chama `MapEmpresas()` e `MapUtilizadores()`; cada grupo tem `.ExigeAdministradorInstalacao()`, a etiqueta «Segurança — Empresas»/«Segurança — Utilizadores», e cada endpoint resumo, descrição, `Produces<…>` e `ProducesProblem` dos estados próprios.
- **`Seguranca/EmpresasEndpoints.cs`:** `GET` lista todas (`AsNoTracking`, por `Nome` e `Id`). `POST`: campo nulo → 400 «Indique o nome, o país, o número fiscal e o fuso.»; `contexto.Database.CreateExecutionStrategy().ExecuteAsync`, e em cada tentativa: `new Empresa(…)` (`ArgumentException` → 400 `Recusa.Mensagem`); âmbito A do `IServiceScopeFactory` (contexto sem empresa activa, mesmo com `X-Empresa` no pedido) e transacção; `(Pais, NumeroFiscal)` já existe → 409 «Já existe uma empresa com este número fiscal neste país.»; grava; âmbito B com `EmpresaActual.Definir(id)`, `SetDbConnection` e `UseTransactionAsync`, como o `Semeador`; `GestorAcessos.CriarPerfilAdministradorAsync` (`ArgumentException` → 404 «O utilizador não existe.», dúvida 4); commit → 201 `RespostaEmpresa`. Uma `DbUpdateException` que não seja de concorrência: desfaz, relê sem transacção, 409 se encontrar o repetido, senão relança (500).
- **`Seguranca/UtilizadoresEndpoints.cs`:** `GET` lista (`AsNoTracking`, por `Nome` e `Id`). `POST`: nulo → 400 «Indique o nome, o email e a palavra-passe.»; `new Utilizador(…)` (`ArgumentException` → 400); `MudarPalavraPasse = true`; `UserManager.CreateAsync(u, palavraPasse)`, sem transacção explícita (um só `SaveChanges`, que o EF já corre na estratégia): `Duplicate*` → 409 «Já existe um utilizador com este email.»; `InvalidEmail`/`InvalidUserName` → 400 «O email é inválido.» (sem ecoar o email); outros → 400 com as descrições; `DbUpdateException` → relê o `EmailNormalizado`, 409 ou relança. `PUT {id:guid}`: nome nulo → 400; estratégia + transacção + `GestorAcessos.AlterarUtilizadorAsync` + commit → 200 `RespostaUtilizador`; `ArgumentException` com `ParamName` `utilizadorId` → 404, outra → 400; `InvalidOperationException` → 409 com a mensagem do gestor; `DbUpdateConcurrencyException` → 409 «O utilizador foi alterado entretanto; leia-o de novo.». `PUT {id:guid}/palavra-passe`: nula ou vazia → 400 «Indique a palavra-passe.»; `FindByIdAsync` → 404; `PasswordValidators` → 400 com as descrições; pelo store: hash novo, tentativas a zero e fim do bloqueio nulo (dúvida 3); `MudarPalavraPasse = true`; `UpdateSecurityStampAsync` grava tudo num `SaveChanges` e termina as sessões; `ConcurrencyFailure` → 409; sucesso → 200 `RespostaUtilizador`.

## Testes a escrever

Testador. **Infra-estrutura** do `Api.Tests`: o `HostApi.CriarAsync` passa as opções do contexto por `(sp, o)` e junta os `IInterceptor` registados no `configurar`; ganha `repeticao` (provedor com `EnableRetryOnFailure`, como o `AbrirComRepeticao` do `SemearTests`) e `baseNova` (base própria, para o teste do último administrador). Novo `FalhaGravacao : SaveChangesInterceptor`: armado com um tipo, lança `DbUpdateException` no `SavingChangesAsync` quando há uma entidade desse tipo `Added`. A base é partilhada: as listas conferem-se por «contém» e ordem relativa.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Core.Tests/Identidade/UtilizadorTests.cs` | `Utilizador_CaracterNulo_LancaArgumentException` | sem base; email `a\0@exemplo.test` e nome `Ana\0` no construtor, nome no setter → mensagens actuais |
| `Core.Tests/Empresas/EmpresaTests.cs` | `Nome_CaracterNulo_LancaArgumentException` | sem base; construtor e setter → mensagem actual do nome |
| `Api.Tests/Seguranca/InstalacaoTests.cs` | `Instalacao_SemMarca_Responde403` | `Com` das seis rotas → 403 «Só um administrador da instalação pode fazer este pedido.» |
| idem | `Instalacao_XEmpresaSemAcesso_Responde403` | administrador, `GET empresas` com `X-Empresa` de empresa sem acesso → 403 «Não tem acesso a esta empresa.» |
| idem | `Instalacao_RepeticaoAutomatica_GravaDentroDaEstrategia` | `repeticao`; `Com(CriarEmpresa, RetirarMarca)` → 201 / 200, gravado |
| idem | `Instalacao_FalhaDaBaseSemRepetido_SobeAExcepcao` | `FalhaGravacao`; `Com(CriarEmpresa, CriarUtilizador)` → `DbUpdateException` propagada pelo `TestServer` (500 num host real), não 409; nada gravado |
| `Api.Tests/Seguranca/EmpresasTests.cs` | `ListarEmpresas_Administrador_DevolveTodasPorNome` | duas empresas, uma sem acesso do administrador → 200, ambas com os seis campos, pela ordem do nome |
| idem | `CriarEmpresa_Valida_GravaEmpresaPerfilAdministradorEAcesso` | `Com(SemXEmpresa, ComXEmpresa)` → 201, NF em maiúsculas, `versao` 1; `GET eu` do indicado mostra a empresa como Administrador |
| idem | `CriarEmpresa_UtilizadorInexistente_Responde404ENaoGrava` | → 404 «O utilizador não existe.»; nenhuma empresa com esse NF (o segundo passo falhou) |
| idem | `CriarEmpresa_NumeroFiscalRepetido_Responde409` | mesmo país, NF noutra capitalização → 409 |
| idem | `CriarEmpresa_EmSimultaneo_UmCriaEOutroResponde409` | dois pedidos com o mesmo NF → {201, 409}; uma empresa |
| idem | `CriarEmpresa_DadosInvalidos_Responde400ENaoGrava` | `Com(CampoNulo, PaisInvalido, NumeroFiscalInvalido, FusoDesconhecido, NomeComNulo)` → 400 com a mensagem do desenho / do construtor, sem «Parameter» |
| `Api.Tests/Seguranca/UtilizadoresTests.cs` | `ListarUtilizadores_Administrador_DevolveSemSegredos` | 200; os sete campos; o JSON não tem hash, carimbo nem tentativas |
| idem | `CriarUtilizador_Valido_FicaComPalavraPasseTemporaria` | `Com(Comum, AdministradorInstalacao)` → 201, `mudarPalavraPasse` e marca; `entrar` 200; `/v1/teste/autenticado` 403 «Tem de mudar…»; logs sem a palavra-passe |
| idem | `CriarUtilizador_EmailRepetido_Responde409` | outra capitalização → 409 «Já existe um utilizador com este email.»; corpo sem o email |
| idem | `CriarUtilizador_EmSimultaneo_UmCriaEOutroResponde409` | → {201, 409}; um utilizador |
| idem | `CriarUtilizador_PedidoInvalido_Responde400ENaoGrava` | `Com(CampoNulo, PalavraPasseCurta, EmailSemArroba, EmailComNulo, NomeComNulo)` → 400 com a mensagem do caso (descrição de `PasswordTooShort`; «O email é inválido.»; mensagens do construtor); `EmailComNulo` dava 500 no PostgreSQL |
| idem | `AlterarUtilizador_ComVersao_AlteraEDevolveVersaoNova` | nome e marca → 200 com os valores e a `versao` nova |
| idem | `AlterarUtilizador_VersaoAntiga_Responde409` | → 409 «O utilizador foi alterado entretanto; leia-o de novo.»; nada muda |
| idem | `AlterarUtilizador_Desactivar_TerminaSessoesNoPedidoSeguinte` | token do alvo: `GET eu` 200; `PUT activo=false` 200; o mesmo token → 401 |
| idem | `AlterarUtilizador_UltimoAdministradorInstalacao_Responde409` | `baseNova`; `Com(Desactivar, RetirarMarca)` do próprio → 409 «A instalação tem de ficar com pelo menos um administrador activo.» |
| idem | `AlterarUtilizador_PorCaso_Responde404Ou400` | `Com(Inexistente, NomeVazio, NomeComNulo)` → 404 / 400 com a mensagem do nome |
| idem | `RedefinirPalavraPasse_QualquerUtilizador_FicaTemporariaETerminaSessoes` | `Com(SemEmpresa, AdministradorDeEmpresa, Bloqueado)` → 200, `mudarPalavraPasse`; token antigo 401; `entrar` com a nova 200 (também o bloqueado), com a antiga 401; logs sem a palavra-passe |
| idem | `RedefinirPalavraPasse_PorCaso_Responde400Ou404` | `Com(Nula, Curta, Inexistente)` → 400 / 400 / 404; hash e carimbo iguais |
| `Api.Tests/Seguranca/UtilizadorStoreTests.cs` | `Store_OutraAlteracaoPendente_LancaENaoGrava` | `Com(Create, Update)` com uma `Empresa` adicionada → `InvalidOperationException` do desenho; nada gravado |
| idem | `CreateAsync_FalhaNaBase_LargaOUtilizador` | store directo, email repetido → `DbUpdateException`; entrada `Detached` |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_<Dto>_MantemValoresEmCamelCase` | um por DTO novo (6) e as duas listas |
| `Comunidade.Tests/OpenApiTests.cs` | `Documento_OperacoesDaInstalacao_TemEtiquetasEEstados` | sem base; `GET`s {200,400,401,403}; `POST empresas` {201,400,401,403,404,409,415}; `POST utilizadores` {201,400,401,403,409,415}; os dois `PUT` {200,400,401,403,404,409,415}; as duas etiquetas |

**Contagem:** integração, 24 métodos e 49 casos por SGBD (98 no total); unitários, 2 no `Core.Tests`, 8 no `Api.Contracts.Tests` e 1 no `Comunidade.Tests`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Identidade/Utilizador.cs` e `Empresas/Empresa.cs`: recusa de U+0000.
- `src/Simansoft.SiGestao.Api.Contracts/`: seis DTO novos; `SiGestaoJsonContext.cs` (oito `[JsonSerializable]`).
- `src/Simansoft.SiGestao.Api/`: `SiGestaoExtensions.cs` (dois `Map…` no `MapSiGestao`); `Seguranca/EmpresasEndpoints.cs`, `Seguranca/UtilizadoresEndpoints.cs` e `Seguranca/Recusa.cs` (novos); `Seguranca/UtilizadorStore.cs` (guarda e largar na falha).
- Testes (testador): os da tabela, `HostApi.cs` e `FalhaGravacao.cs`. Não se toca em `src/Simansoft.SiGestao.Comunidade/Comandos.cs`.

## Riscos

- **Regressão:** a guarda do store recusa o que antes gravava em silêncio; no repositório ninguém usa o `UserManager` com outras alterações pendentes (conferido: `entrar`, `eu/palavra-passe`, `HostApi`). O `criar-administrador` da fase 11 passa a receber `ArgumentException` para um email com U+0000, o que lhe convém.
- **Portabilidade:** só LINQ; `SetDbConnection`/`UseTransactionAsync` já provados pelo `Semeador` nos SGBD. No PostgreSQL um erro deixa a transacção abortada: a releitura do 409 faz-se depois de desfazer.
- **Concorrência:** um commit que falhe de forma transitória e seja repetido pode responder 409 a uma empresa que ficou gravada (tecto aceite; o caminho é o `ExecuteInTransactionAsync` com verificação). Na base partilhada dos testes, o bloqueio dos administradores activos faz esperar outros testes por instantes.
- **Âmbitos novos:** a criação da empresa resolve contextos em âmbitos próprios; a distro tem de registar o contexto e a `EmpresaActual` com âmbito, como o `api.md` já exige (um `AddDbContextPool` não servia antes nem agora). Não contraria o ADR 0029: o contexto continua a ser o da distro.
- **AOT:** `IServiceScopeFactory`, `ExecuteAsync` e as listas no `SiGestaoJsonContext`, sem reflexão. **Segurança:** as respostas não ecoam o email nem a palavra-passe; a marca continua a não dar `X-Empresa` (teste); a redefinição serve para qualquer conta, de propósito (I6).

## Etapas condicionais

- **Revisão de dados: não.** O diff não toca no mapeamento, no `SiGestaoDbContext` nem nas migrações; em `Utilizador.cs` e `Empresa.cs` muda só a validação (critério 2). As transacções seguem o padrão do `Semeador` e do `GestorAcessos`, revistas pelo `revisor-pr`.
- **Documentação: sim.** `docs/guias/api.md`, só em três secções: «Administrador da instalação» (nova: as seis rotas, DTO, estados e mensagens, a transacção da empresa e a estratégia de execução), «Recuperação de uma empresa» (nova: redefinição pelo administrador da instalação, palavra-passe temporária, desbloqueio) e o item do store em «Limites conhecidos» (passa a: grava pelo contexto do pedido e recusa com outras alterações pendentes; a criação concorrente responde 409 pela releitura). `docs/guias/testes.md`: `repeticao`, `baseNova`, interceptores do `HostApi` e `FalhaGravacao`. `CHANGELOG.md`, «Por publicar»: `Utilizador` e `Empresa` recusam U+0000. ADR: nenhum.

## Dúvidas para o responsável

1. **U+0000 também nos nomes.** O `Utilizador.Nome` e a `Empresa.Nome` dão o mesmo 500 no PostgreSQL que o email. **Recomendação:** recusá-lo no `Core`, no construtor e nos setters, com as mensagens actuais; o `Perfil.Nome` fica para a fase 9. Alternativa: só o email, como o índice diz.
2. **O store e o contexto do pedido (herdado b).** **Recomendação:** o store continua no contexto do pedido, mas recusa gravar com outras alterações pendentes e larga o utilizador quando a gravação falha; o `POST utilizadores` fica sem transacção explícita (o `SaveChanges` único já corre na estratégia) e o 409 da corrida vem da releitura (dúvida 8 do índice). Alternativa: um contexto próprio no store, que quebra as instâncias seguidas que o `UserManager` devolve.
3. **A redefinição desbloqueia a conta?** **Recomendação: sim** (tentativas a zero e fim do bloqueio nulo), porque é o caminho de recuperação e a palavra-passe antiga deixa de valer. Alternativa: o utilizador espera os 15 minutos.
4. **Primeiro administrador inexistente ao criar a empresa.** **Recomendação:** 404 «O utilizador não existe.», como o email desconhecido do `POST acessos` (fase 10). Alternativa: 400, por vir no corpo.
5. **Secções dos guias fora das três.** Ficam desactualizadas no `api.md` a introdução, «Rotas», «Erros» (erros do Identity), «Palavra-passe», «DTO e JSON» e «Ainda não existe», e no `convencoes.md` a frase «nenhum endpoint chama ainda o `GestorAcessos`». **Recomendação:** um pull request curto de documentação depois de fundidas a 8 e a 11. Alternativa: o pull request que fundir em segundo lugar acerta-as no rebase.
6. **Tamanho.** São 13 ficheiros de produção (6 deles DTO) e 98 casos de integração, perto da fase 6; o plano passa das 60 linhas pela tabela. **Recomendação:** não dividir. Se o responsável preferir: 8a = U+0000, store e utilizadores (`UtilizadoresTests`, testes do store, `Instalacao_SemMarca` só com as quatro rotas) e 8b = empresas, repetição, falha da base e OpenAPI.

## Primeiro regresso ao código

Depois do primeiro regresso (commits `a37047a` e os anteriores da branch), o código ficou com estes pontos que o desenho não fixava:

- **Corridas deterministas.** `tests/Simansoft.SiGestao.Api.Tests/Seguranca/CorridasTests.cs` provoca as corridas no ponto exacto antes da gravação, com o interceptor `AntesDeGravar`: um rival gravado por outra ligação dá o 409 da empresa e do utilizador, e uma versão mudada entretanto dá o 409 da redefinição. Dois testes provam que uma `ArgumentException` ou uma `InvalidOperationException` de outra origem sobe, em vez de virar 404 ou 409.
- **Filtro do 404 em `EmpresasEndpoints`.** O `catch` da `ArgumentException` de `GestorAcessos.CriarPerfilAdministradorAsync` só responde 404 quando `when (e.ParamName == "utilizadorId")`; outra `ArgumentException` sobe (500).
- **Filtro do 409 em `UtilizadoresEndpoints`.** A `InvalidOperationException` de `GestorAcessos.AlterarUtilizadorAsync` só responde 409 quando a mensagem é a constante `GestorAcessos.MensagemUltimoAdministradorInstalacao`; outra sobe (500).

Desvios do código em relação ao desenho:

- **Descrição do 201.** `DocumentacaoOpenApi.Descricoes` tem a entrada `"201"` («Recurso criado; o corpo traz o resultado.»), que o desenho não previa. Sem ela, o 201 do documento não tem texto em português.
- **`Empresa` por tentativa.** A `Empresa` é construída dentro de cada tentativa da estratégia, e não fora dela: uma repetição nunca reutiliza uma instância que já passou por um contexto que falhou.
- **Texto do 409 de versão.** «O utilizador foi alterado entretanto; leia-o de novo.» é também o texto do 409 de `ConcurrencyFailure` na redefinição de palavra-passe, que o desenho deixava sem texto.

## Segundo regresso ao código (revisão do Copilot)

Autorizado pelo responsável («Sim, corrige os quatro»).

1. `PedidoAlterarUtilizador`: `Activo`, `AdministradorInstalacao` e `Versao` com `[property: JsonRequired]`. Sem um deles, o `PUT utilizadores/{id}` responde 400 (corpo ilegível) em vez de desactivar o utilizador ou tirar-lhe a marca.
2. `UtilizadoresEndpoints.AlterarAsync`: o `catch (ArgumentException)` só trata `utilizadorId` (404) e `nome` (400); as outras sobem (500).
3. `Instalacao_RepeticaoAutomatica_GravaDentroDaEstrategia` com `baseNova`: tirar a marca a um administrador muda a `Versao` de todos os administradores activos e interferia com testes em paralelo.
4. A redefinição recusa uma palavra-passe igual à actual com 400 «A palavra-passe nova tem de ser diferente da actual.», verificada com o `PasswordHasher` sem gravar, para não contar como tentativa falhada.

N3 registado: `PedidoCriarUtilizador.AdministradorInstalacao` e `PedidoCriarEmpresa.AdministradorId` continuam sem `JsonRequired`; a omissão nega o privilégio ou dá 404, por isso o efeito é benigno.
