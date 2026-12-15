# Identidade e acessos — índice das fases

Implementação do sub-projecto 3 da Fase 1, desenhado na [especificação da identidade e acessos](../especificacoes/2026-11-30-identidade-design.md), com as rotas revistas pela [especificação do auto-registo](../especificacoes/2026-11-30-auto-registo-design.md), e decidido nos ADR 0019 e 0020, com os ADR 0014, 0015, 0022, 0025 e 0028. São doze fases, pela ordem das dependências. Cada uma tem plano (escrito pelo `/fluxo`), branch `feat/<tema>` e pull request próprios, e deixa sozinha `dotnet build`, `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` verdes. Nenhuma altera definições do repositório no GitHub nem publica pacotes.

## Objectivo

Dar ao siGestão utilizadores, autenticação com palavra-passe e permissões por empresa, e a primeira API HTTP, em `/v1`, com OpenAPI. A empresa actual passa a vir do utilizador autenticado e do cabeçalho `X-Empresa`, e a `Empresa` ganha regras de escrita, o que fecha a pendência do ADR 0015.

## Âmbito, segundo a especificação

**Dentro:** `Utilizador`, `Perfil`, `PerfilPermissao`, `Acesso`, `Permissao`, `CatalogoPermissoes` e `GestorAcessos` no `Core`; regras de escrita na `Empresa`; projectos `Simansoft.SiGestao.Api` e `Simansoft.SiGestao.Api.Contracts`, com os seus testes; autenticação com o Identity sobre um store próprio e tokens bearer; tratamento de cada pedido e autorização; as 22 rotas de `/v1/seguranca`; OpenAPI com documentação obrigatória; migração `Identidade` e comando `criar-administrador` na Comunidade; utilizadores no cenário `Demonstracao`; guias e `ROADMAP.md`.

**Fora:** o auto-registo (3b) e as passkeys e fornecedores externos (3c), que têm especificação própria; 2FA; endpoints de séries e de negócio (Fase 2); o pacote `Simansoft.SiGestao.Api.Client` e o CORS (Fase 3); terminar sessões sem mudar a palavra-passe. Os ADR 0019, 0020 e 0022, os termos do glossário e os sub-projectos 3, 3b e 3c no `ROADMAP.md` já estão na `main`.

## Fases

| Ordem | Tema | Entrega | Depende de |
|---|---|---|---|
| 1 | `escrita-empresa` | Regras de escrita na `Empresa` no `SaveChanges` (I7) | — |
| 2 | `permissoes` | `Permissao`, `CatalogoPermissoes`, `AddPermissoes` e as quatro permissões da base | — |
| 3 | `identidade-modelo` | `Utilizador`, `Perfil`, `PerfilPermissao` e `Acesso`, com a migração `Identidade` | 1 (mesmo ficheiro) e 2 |
| 4 | `gestor-acessos` | `GestorAcessos`: perfil Administrador da empresa nova, acessos, regra «cabe», último Administrador e último administrador da instalação | 3 |
| 5 | `api-autenticacao` | Projectos `Api` e `Api.Contracts`, `UtilizadorStore`, Identity, tokens bearer, `entrar` e `renovar` | 3 |
| 6 | `api-pedido` | Middleware do pedido, `AcessoActual`, metadados de autorização, `GET eu` e `POST eu/palavra-passe` | 5 |
| 7 | `api-openapi` | Documento OpenAPI `v1`, teste da documentação obrigatória, API ligada na Comunidade, chaves da Data Protection | 6 |
| 8 | `api-instalacao` | Endpoints do administrador da instalação: empresas e utilizadores | 4 e 7 |
| 9 | `api-perfis` | Empresa actual, catálogo de permissões e perfis | 8 |
| 10 | `api-acessos` | Acessos e redefinição da palavra-passe | 9 |
| 11 | `criar-administrador` | Comando `criar-administrador`, com a palavra-passe pela entrada padrão | 7 |
| 12 | `utilizadores-demonstracao` | Utilizadores, perfis e acessos no cenário `Demonstracao`; `semear` com palavra-passe | 4 e 11 |

Podem correr em paralelo, por não tocarem nos mesmos ficheiros de código:

- **1 e 2:** a 1 altera o `SiGestaoDbContext`; a 2 só cria ficheiros em `Core/Identidade/`.
- **4 e a sequência 5 → 6 → 7:** a 4 fica no `Core`; as outras criam e alteram os projectos `Api`, `Api.Contracts` e a Comunidade.
- **A sequência 8 → 9 → 10 e a sequência 11 → 12,** depois da 7 (e da 4): a primeira fica no `Api`, no `Api.Contracts` e nos seus testes; a segunda na Comunidade e no `SampleData`.

Dentro de cada sequência a ordem é obrigatória: a 1 e a 3 alteram o `SiGestaoDbContext.cs`; a 8, a 9 e a 10 alteram o `SiGestaoJsonContext`, o registo dos endpoints e a base dos `Api.Tests`; a 11 e a 12 alteram o `Comandos.cs`. As fases em paralelo só se cruzam nos guias (`convencoes.md`, `api.md`, `criar-uma-distro.md`), em secções diferentes.

Pacotes novos, todos MIT e com a versão em `Directory.Packages.props`: `Microsoft.AspNetCore.OpenApi` (fase 7) e `Microsoft.AspNetCore.TestHost` (fase 5); o `Microsoft.AspNetCore.Mvc.Testing` só entra se o plano de uma fase precisar dele (interpretação 6). Depois das fases 10 e 12, um pull request de documentação marca o sub-projecto como concluído no `ROADMAP.md`.

São doze pull requests, contra cinco na numeração, porque a especificação é maior: dois projectos novos, quatro tabelas e 22 rotas. Se o responsável preferir menos, as fusões que não criam um pull request demasiado grande são a 2 com a 3 e a 9 com a 10.

«Nos SGBD» quer dizer, em todas as fases, as `Theory` por SGBD. O `Sgbds.Todos` tem dois valores, PostgreSQL e SQL Server, e é a linha do CI que decide o motor de cada um: na `ubuntu-latest`, o PostgreSQL 19 e o SQL Server 2025; na `azure`, que também corre num runner `ubuntu-latest`, o PostgreSQL 18 e o contentor do Azure SQL Database; na `windows-latest`, só o SQL Server, no LocalDB. A linha `macos-26-intel` não corre estes testes. Numa máquina ARM64, o kit usa o contentor do Azure SQL Database no lugar do SQL Server 2025. Ver a dúvida 1.

### Fase 1 — `escrita-empresa`

**Entrega:** o `SaveChanges` do `SiGestaoDbContext` aplica à `Empresa` as regras da secção 5: uma empresa nova com empresa activa dá excepção; uma alterada cujo `Id` não é o da empresa activa dá excepção; uma alterada só pode mudar o `Nome` e o `Fuso`; uma eliminada dá excepção. As mensagens são em português e não incluem dados de outra empresa.

**Ficheiros:**
- alterar `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs` (`Preparar`);
- testes: criar `Core.Tests/Empresas/EmpresaEscritaTests.cs`.

Conferido no código: hoje só gravam empresas o `BaseTeste.CriarAsync`, o `ModeloTests`, os cenários dos testes e o `Semeador`, sempre empresas novas e com um contexto sem empresa activa; nenhum altera nem apaga uma `Empresa` pelo `SaveChanges`. As regras não partem código existente.

**Testes** (integração, nos SGBD; em cada recusa a linha fica intacta): empresa nova com empresa activa recusada, e sem empresa activa gravada; `Nome` e `Fuso` alterados com a própria empresa activa gravam e sobem a `Versao`; alteração com outra empresa activa, ou sem nenhuma, recusada; `Pais` ou `NumeroFiscal` alterados por `Entry(...).Property(...)` recusados; eliminação recusada.

**Etapas condicionais:** revisão de dados, sim (toca no `DbContext`, sem mudar o modelo). Documentação: `convencoes.md` (escrita na `Empresa`).

### Fase 2 — `permissoes`

**Entrega:** `Permissao` (record com `Codigo` e `Descricao`, com o código validado na forma `Area.Accao`, até 100 caracteres), `CatalogoPermissoes` (junta as permissões registadas e recusa um código repetido no arranque), `services.AddPermissoes(...)` e as quatro permissões da base: `Empresa.Alterar`, `Perfis.Gerir`, `Acessos.Gerir` e `Utilizadores.RedefinirPalavraPasse`.

**Ficheiros:**
- criar em `src/Simansoft.SiGestao.Core/Identidade/`: `Permissao.cs`, `CatalogoPermissoes.cs` e o ficheiro com as permissões da base e o `AddPermissoes` (interpretação 2);
- testes: criar `Core.Tests/Identidade/PermissaoTests.cs` e `CatalogoPermissoesTests.cs`.

**Testes** (unitários, que correm também em Windows e macOS): códigos válidos aceites; sem ponto, com minúscula inicial, com algarismos, acentos ou símbolos, vazio e com mais de 100 caracteres recusados, com mensagem em português; dois registos com códigos distintos juntam-se no catálogo; um código repetido dá excepção ao construir o catálogo; o catálogo diz se um código existe; as quatro permissões da base estão lá.

**Etapas condicionais:** revisão de dados, não. Documentação: `convencoes.md` (como um módulo declara as suas permissões).

### Fase 3 — `identidade-modelo`

**Entrega:** as quatro entidades da secção 5 em `Core/Identidade/`, configuradas pelo `SiGestaoDbContext`, com a validação dos campos, a normalização do email e a migração `Identidade`.

**Ficheiros:**
- criar `src/Simansoft.SiGestao.Core/Identidade/Utilizador.cs`, `Perfil.cs`, `PerfilPermissao.cs` e `Acesso.cs`;
- alterar `Dados/SiGestaoDbContext.cs`: `Utilizador` como `Entidade` sem filtro, com `IX_Utilizador_EmailNormalizado`; `Perfil`, `PerfilPermissao` e `Acesso` com `EntidadeDeEmpresa<T>()`; `ReferenciaDeEmpresa` de `PerfilPermissao.PerfilId` (`Cascade`) e de `Acesso.PerfilId` (`Restrict`); chave estrangeira simples `FK_Acesso_Utilizador`, sem cascata (ADR 0025, «fora da regra»); os índices únicos com os nomes da especificação (dúvida 4); a recusa de um perfil Administrador alterado ou eliminado, no `Preparar` (dúvida 5);
- criar a migração `Identidade` nos dois projectos de migrações;
- testes: criar `Core.Tests/Identidade/UtilizadorTests.cs`, `PerfilTests.cs` e `IdentidadePersistenciaTests.cs`; alterar `Comunidade.Tests/ComandosTests.cs`.

**Testes:**
- unitários: nome e email obrigatórios e dentro do tamanho; `EmailNormalizado` em maiúsculas invariantes; utilizador novo activo, sem palavra-passe, com carimbo de segurança preenchido; o carimbo muda quando mudam o estado activo ou a marca de administrador da instalação; nome do perfil com 1 a 100 caracteres; um perfil só aceita códigos do catálogo; o perfil Administrador chama-se «Administrador» e não tem linhas de permissões;
- integração, nos SGBD (`Core.Tests`): a base recusa um segundo utilizador com o mesmo email noutra capitalização; recusa um segundo perfil com o mesmo nome na empresa e aceita-o noutra; recusa a mesma permissão duas vezes no perfil; apagar um perfil apaga as suas permissões; recusa um segundo acesso do mesmo utilizador à mesma empresa e aceita-o noutra; recusa um acesso com o perfil de outra empresa; um perfil em uso não se apaga; um utilizador com acessos não se apaga; perfis e acessos não se vêem noutra empresa; o modelo tem os nomes de índices e de chaves da especificação, todos com 30 caracteres ou menos, e o `VerificadorModelo` não encontra violações;
- integração, nos SGBD (`Comunidade.Tests`): `migrar` aplica a `Identidade` e cria as quatro tabelas; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações.

**Etapas condicionais:** revisão de dados, sim. Documentação: `visao-geral.md` (a identidade no `Core`) e `convencoes.md` (pasta `Identidade/`, utilizador global).

### Fase 4 — `gestor-acessos`

**Entrega:** `GestorAcessos`, no `Core`, dentro da transacção do chamador, como o `Numerador`:
- cria o perfil Administrador e o primeiro acesso de uma empresa nova;
- dá, muda e retira acessos, com a regra «cabe» (secção 5, «Sem escalada de privilégios»);
- protege o último Administrador da empresa: antes de contar, bloqueia a linha do perfil Administrador com um `ExecuteUpdate` que soma 1 à `Versao`;
- protege o último administrador da instalação activo, com o bloqueio das linhas dos administradores activos (dúvida 7).

**Ficheiros:**
- criar `src/Simansoft.SiGestao.Core/Identidade/GestorAcessos.cs` e, se o plano da fase o pedir, o tipo que descreve as permissões do autor;
- testes: criar `Core.Tests/Identidade/GestorAcessosTests.cs` e `GestorAcessosConcorrenciaTests.cs`.

O `IsolamentoInterceptor` não precisa de mudar: aceita o `ExecuteUpdate` que só altera a `Versao` de um `Perfil` ou de um `Utilizador` (conferido: só tem regras próprias para `Serie` e `ContadorSerie`).

**Testes** (integração, nos SGBD):
- a empresa nova fica com o perfil Administrador e com o acesso do primeiro administrador;
- «cabe»: um perfil cujas permissões o autor tem cabe; um com uma permissão a mais não cabe; o Administrador só cabe num Administrador, e num Administrador cabe qualquer perfil;
- dar, mudar e retirar um acesso com um perfil que não cabe no autor é recusado, também no próprio acesso;
- retirar ou mudar o acesso do último Administrador é recusado; com dois, passa;
- duas remoções em simultâneo, cada uma com o seu contexto e a sua transacção, deixam um Administrador: uma passa e a outra recebe a recusa;
- o bloqueio de uma empresa não faz esperar a operação de outra empresa;
- desactivar ou retirar a marca ao último administrador da instalação activo é recusado; com dois, passa; duas operações em simultâneo deixam um;
- operar sem transacção activa ou sem empresa activa é recusado, com mensagem em português.

**Etapas condicionais:** revisão de dados, sim, pelo bloqueio e pela portabilidade, embora o diff não toque no modelo. Documentação: `convencoes.md` (os acessos alteram-se pelo `GestorAcessos`; os bloqueios).

### Fase 5 — `api-autenticacao`

**Entrega:** os projectos `Simansoft.SiGestao.Api.Contracts` (sem dependências, CLS-compliant, com o `SiGestaoJsonContext` em camelCase) e `Simansoft.SiGestao.Api` (biblioteca com `EnableRequestDelegateGenerator=true`), com:
- `UtilizadorStore` sobre o `SiGestaoDbContext`, com os interfaces de utilizador, palavra-passe, email, bloqueio e carimbo de segurança;
- `AddIdentityCore<Utilizador>()` com o `SignInManager`, palavra-passe de 12 caracteres sem regras de composição, bloqueio de 15 minutos às 5 falhas, `IUserConfirmation<Utilizador>` pelo `Activo` e erros em português;
- tokens bearer com acesso de 1 hora e renovação de 14 dias;
- `AddSiGestao<TContexto>` e `MapSiGestao` (dúvida 2), com o grupo `/v1`, o JSON por source generator e os erros em `ProblemDetails`;
- `POST /v1/seguranca/autenticacao/entrar` e `POST /v1/seguranca/autenticacao/renovar`, os únicos endpoints anónimos.

**Ficheiros:**
- criar `src/Simansoft.SiGestao.Api.Contracts/` e `src/Simansoft.SiGestao.Api/`;
- criar `tests/Simansoft.SiGestao.Api.Contracts.Tests/` e `tests/Simansoft.SiGestao.Api.Tests/`, este com o seu `Sgbds.cs`, um contexto de teste e um host mínimo sobre o `TestServer` (interpretação 6);
- alterar `SiGestao.slnx` e `Directory.Packages.props`;
- alterar `Core/Identidade/Utilizador.cs`, se o store precisar de membros que a fase 3 não expôs.

**Testes:**
- unitários (`Api.Contracts.Tests`): ida e volta em JSON de cada DTO pelo `SiGestaoJsonContext`, com as propriedades em camelCase;
- integração, nos SGBD (`Api.Tests`): entrar com sucesso devolve o `AccessTokenResponse` com `expiresIn` de 3 600; palavra-passe errada, utilizador inexistente, inactivo e sem palavra-passe respondem 401 com a mesma mensagem; 5 falhas bloqueiam, também um utilizador novo; durante o bloqueio a resposta é a genérica com a palavra-passe certa ou errada, sem a conferir (decisão do responsável em 2026-12-13, que mudou a secção 6 da especificação); renovar devolve tokens novos; renovar recusa um token expirado, um utilizador inactivo e um carimbo diferente; uma palavra-passe de 11 caracteres é recusada e uma de 12 só com letras é aceite; os erros do Identity saem em português; os logs capturados não contêm palavras-passe nem tokens; o store grava e lê cada campo que o Identity lhe pede.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (novo: autenticação, erros e versionamento), `visao-geral.md` (projectos `Api`, `Api.Contracts` e `Api.Client` no diagrama), `testes.md` (testes da API com o `TestServer`) e um ADR novo que substitui o 0020, com as três chamadas e o `AddSiGestao<TContexto>()` (dúvida 2).

### Fase 6 — `api-pedido`

**Entrega:** o tratamento de cada pedido da secção 7 e os endpoints do próprio:
- middleware, com no máximo duas queries sem tracking: lê o utilizador do token (401 se não existir, estiver inactivo ou tiver outro carimbo), aplica a palavra-passe temporária e, havendo `X-Empresa`, lê o acesso, define a `EmpresaActual` uma vez e preenche o `AcessoActual`;
- autorização por metadados: autenticação por omissão, `.ExigeEmpresa()`, `.ExigePermissao("Codigo")` e `.ExigeAdministradorInstalacao()`;
- `GET /v1/seguranca/eu` e `POST /v1/seguranca/eu/palavra-passe`;
- `UseSiGestao()`, que põe por ordem a autenticação, o middleware e a autorização (dúvida 2);
- as recusas de JSON inválido em `ProblemDetails` com `detail` em português, para todas as rotas: hoje um corpo `null` ou vazio responde 400 sem corpo, e um JSON malformado ou com um tipo errado responde `problem+json` em inglês (achado da revisão do pull request da fase 5, adiado pelo responsável em 2026-12-13).

**Ficheiros:**
- criar no `Api` o middleware, o `AcessoActual`, os metadados e os dois endpoints; alterar o registo e o mapa da fase 5;
- alterar o `Api.Contracts` (DTO do `eu` e da mudança de palavra-passe; `SiGestaoJsonContext`);
- testes: `Api.Tests` e `Api.Contracts.Tests`.

**Testes** (integração, nos SGBD, salvo os dos DTO):
- carimbo mudado e utilizador desactivado dão 401 no pedido seguinte, sem esperar que o token expire;
- com `MudarPalavraPasse` ligado só passam as duas rotas do `eu`; as outras respondem 403 e a mensagem diz que tem de mudar a palavra-passe;
- mudar a palavra-passe devolve tokens novos, desliga o `MudarPalavraPasse` e termina as outras sessões; a palavra-passe actual errada é recusada;
- `X-Empresa` que não é um `Guid` responde 400; em falta num endpoint com `.ExigeEmpresa()` responde 400 e diz qual cabeçalho falta; sem acesso responde 403, igual para uma empresa que não existe; um pedido anónimo ignora o cabeçalho;
- `.ExigePermissao`: 403 sem a permissão e 200 com ela; o perfil Administrador passa em qualquer permissão, incluindo uma registada só pelo teste; `.ExigeAdministradorInstalacao`: 403 e 200; um endpoint sem metadados exige autenticação;
- `GET eu` devolve os dados do utilizador e as empresas a que tem acesso, com o nome do perfil e se é Administrador;
- um pedido autenticado com empresa faz duas queries antes do endpoint, contadas por um interceptor de comandos;
- corpo `null`, vazio, malformado e com um tipo errado, no `entrar` e no `renovar`, respondem 400 em `application/problem+json` com `detail` em português.

Os endpoints com `.ExigePermissao` e `.ExigeAdministradorInstalacao` só chegam nas fases 8 a 10; aqui provam-se com endpoints que o teste mapeia no grupo `/v1` (interpretação 7).

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (`X-Empresa` e palavra-passe temporária) e `convencoes.md` (metadados de autorização).

### Fase 7 — `api-openapi`

**Entrega:** o documento OpenAPI `v1` e a API ligada na Comunidade:
- `AddOpenApi("v1")` no `Api`, com o esquema bearer, o parâmetro `X-Empresa` nas operações com `.ExigeEmpresa()` ou `.ExigePermissao(...)`, as respostas `ProblemDetails`, os comentários XML dos DTO e as etiquetas «Módulo — Recurso» (ADR 0022);
- decidir se o 401 leva `WWW-Authenticate: Bearer`, que a fase 6 não põe (limite em `docs/guias/api.md`);
- a Comunidade chama `AddSiGestao<ComunidadeDbContext>()`, que regista o seu contexto também como `SiGestaoDbContext` (dúvida 2), `UseSiGestao()`, `MapSiGestao()` e `MapOpenApi()`, e guarda as chaves da Data Protection na pasta de `ProteccaoDados:Pasta`, ou no local por omissão se a chave não existir;
- o teste da documentação obrigatória (I14) e o das rotas debaixo de `/v1`.

**Ficheiros:**
- alterar o `Api` (OpenAPI; resumo, descrição, etiqueta e respostas nos quatro endpoints que já existem) e o seu `.csproj`; `Directory.Packages.props`;
- alterar `src/Simansoft.SiGestao.Comunidade/Comandos.cs` (registo, pipeline, chaves, e uma forma de os testes construírem o host sem o arrancar) e o `.csproj` (referência ao `Api`);
- testes: criar `Comunidade.Tests/OpenApiTests.cs`; alterar o `.csproj` e o `ComandosTests.cs`.

**Testes** (`Comunidade.Tests`):
- sem base de dados, por isso também em Windows e macOS: o `/openapi/v1.json` tem o esquema bearer; o `X-Empresa` está nas operações que exigem empresa, e só nessas; todas as operações têm resumo, descrição, etiqueta e as respostas de erro que podem dar; o teste falha com um endpoint de prova sem documentação; os esquemas dos DTO trazem as descrições dos comentários XML; todas as rotas da API estão debaixo de `/v1/seguranca`; o host resolve os serviços do `Api` com validação de âmbitos;
- integração, nos SGBD: depois de `migrar`, um utilizador gravado entra pelo host da Comunidade; com `ProteccaoDados:Pasta`, um token emitido por um host é aceite por outro host com a mesma pasta.

**Etapas condicionais:** revisão de dados, não. Documentação: `criar-uma-distro.md` (as três chamadas do `Api`, com `AddSiGestao<TContexto>()` e o contexto da distro; `ProteccaoDados:Pasta` e HTTPS) e `convencoes.md` (documentação obrigatória dos endpoints, rotas por módulo e etiquetas).

### Fase 8 — `api-instalacao`

**Entrega:** os endpoints com `.ExigeAdministradorInstalacao()`: `GET` e `POST /v1/seguranca/empresas`; `GET` e `POST /v1/seguranca/utilizadores`; `PUT /v1/seguranca/utilizadores/{id}`; `PUT /v1/seguranca/utilizadores/{id}/palavra-passe`. A criação da empresa grava a `Empresa` num contexto sem empresa activa e, na mesma ligação e transacção, o perfil Administrador e o acesso num contexto com a empresa nova activa, pelo `GestorAcessos`.

**Ficheiros:** endpoints no `Api`; DTO e `SiGestaoJsonContext` no `Api.Contracts`; registo do `GestorAcessos` no `AddSiGestao`; testes no `Api.Tests` e no `Api.Contracts.Tests`.

**Testes** (integração, nos SGBD):
- sem a marca, os seis endpoints respondem 403; a marca não dá acesso aos dados de uma empresa (com `X-Empresa` de uma empresa sem acesso, 403);
- criar uma empresa grava a empresa, o perfil Administrador e o acesso; se o segundo passo falhar, não fica nada gravado; número fiscal repetido responde 409 (dúvida 8); o utilizador indicado tem de existir;
- criar um utilizador com palavra-passe temporária liga o `MudarPalavraPasse`; email repetido responde 409; dois pedidos em simultâneo com o mesmo email dão um 201 e um 409; uma `DbUpdateException` que o teste provoca com um interceptor, sem repetido na base, responde 500 e não 409 (dúvida 8); palavra-passe curta responde 400;
- `PUT utilizadores/{id}` altera o nome, o estado activo e a marca com a `versao`; `versao` antiga responde 409; desactivar termina as sessões no pedido seguinte; desactivar ou retirar a marca ao último administrador da instalação activo responde 409;
- a redefinição serve para qualquer utilizador, incluindo o Administrador de uma empresa: a palavra-passe fica temporária e as sessões dele terminam no pedido seguinte;
- com a repetição automática do EF ligada no contexto de teste, a criação da empresa grava (dúvida 9).

**Herdado das fases 5 e 6** (registado na fase 7; sem código nesta fase):

- (a) O construtor do `Utilizador` aceita um email com `U+0000`, e a gravação falha no PostgreSQL (no SQL Server grava). A fase 8 recusa-o, no construtor ou no endpoint, com 400 e teste. O `entrar` já trata esse email como inexistente.
- (b) O `UtilizadorStore` grava o contexto do pedido: `CreateAsync` e `UpdateAsync` chamam o `SaveChangesAsync` partilhado, que grava tudo o que o pedido tiver pendente, como o [guia da API](../guias/api.md#limites-conhecidos) diz. A fase 8 trata disto (dúvidas 8 e 9).

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (administrador da instalação e recuperação de uma empresa).

### Fase 9 — `api-perfis`

**Entrega:** `GET` e `PUT /v1/seguranca/empresas/actual`; `GET /v1/seguranca/permissoes`; `GET` e `POST /v1/seguranca/perfis`; `PUT` e `DELETE /v1/seguranca/perfis/{id}`.

**Ficheiros:** endpoints no `Api`; DTO e `SiGestaoJsonContext` no `Api.Contracts`; testes no `Api.Tests` e no `Api.Contracts.Tests`.

**Testes** (integração, nos SGBD):
- empresa actual: lê-se com qualquer acesso; altera-se com `Empresa.Alterar` e a `versao`; sem a permissão, 403; `versao` antiga, 409; fuso desconhecido, 400;
- o catálogo devolve o código e a descrição de cada permissão;
- perfis: listar com as permissões; criar com nome e permissões; código fora do catálogo, 400; nome repetido, 409; alterar com a `versao`; `PUT` e `DELETE` do Administrador, 409; apagar um perfil em uso, 409; um perfil de outra empresa, 404;
- sem escalada: quem tem `Perfis.Gerir` não cria, não altera e não apaga um perfil que não lhe cabe, antes ou depois da alteração, nem acrescenta ao seu uma permissão que não tem (403).

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (perfis e permissões).

### Fase 10 — `api-acessos`

**Entrega:** `GET` e `POST /v1/seguranca/acessos`; `PUT` e `DELETE /v1/seguranca/acessos/{id}`; e `PUT /v1/seguranca/acessos/{id}/palavra-passe`, sobre o `GestorAcessos`. A redefinição lê todos os acessos do utilizador e do autor, ignorando o filtro «Empresa» com `AsNoTracking`.

**Ficheiros:** endpoints no `Api`; DTO e `SiGestaoJsonContext` no `Api.Contracts`; testes no `Api.Tests` e no `Api.Contracts.Tests`.

**Testes** (integração, nos SGBD):
- listar os utilizadores com acesso e o perfil; dar acesso pelo email; email desconhecido, 404; utilizador que já tem acesso, 409; mudar o perfil com a `versao`; retirar; o último Administrador, 409 em `PUT` e em `DELETE`;
- sem escalada: quem tem `Acessos.Gerir` não dá, não muda e não retira o perfil Administrador, nem a si próprio (403); um perfil «IT» (com `Acessos.Gerir` e `Utilizadores.RedefinirPalavraPasse`) gere quem tem perfis que lhe cabem;
- redefinição: o «IT» não redefine a palavra-passe de um Administrador, e um Administrador redefine-a; utilizador com acesso a outra empresa onde o autor não tem a permissão, 403; utilizador que é administrador da instalação, 403; no caso válido a palavra-passe fica temporária, o carimbo muda e as sessões terminam no pedido seguinte.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (acessos, redefinição e «sem escalada»).

### Fase 11 — `criar-administrador`

**Entrega:** `criar-administrador --email <email> --nome <nome>` no executável da Comunidade. Lê a palavra-passe da entrada padrão, sem eco quando é um terminal, e nunca a aceita como argumento. Valida-a com as regras da secção 6 e cria o utilizador com `AdministradorInstalacao = true` e `MudarPalavraPasse = false`. Recusa, com código de saída diferente de zero, se houver migrações pendentes ou se já existir um administrador da instalação activo.

**Ficheiros:**
- alterar `src/Simansoft.SiGestao.Comunidade/Comandos.cs` (o `ExecutarAsync` passa a receber a entrada) e `Program.cs`;
- testes: criar `Comunidade.Tests/CriarAdministradorTests.cs`; acertar as 6 chamadas a `Comandos.ExecutarAsync` no `ComandosTests.cs` e no `SemearTests.cs`.

**Testes** (integração, nos SGBD, salvo os de argumentos):
- numa base vazia, `migrar`, `criar-administrador` com a palavra-passe pela entrada e `entrar` pelo host devolvem tokens (critério 6);
- um segundo `criar-administrador` é recusado e não grava; com migrações pendentes é recusado;
- palavra-passe curta, entrada vazia, e `--email` ou `--nome` em falta são recusados, com mensagem em português;
- uma palavra-passe passada como argumento não é usada;
- a saída e o erro nunca contêm a palavra-passe; a mensagem de comando desconhecido lista os três comandos.

**Etapas condicionais:** revisão de dados, não. Documentação: `criar-uma-distro.md` (o comando e a primeira entrada).

### Fase 12 — `utilizadores-demonstracao`

**Entrega:** o cenário `Demonstracao` ganha os utilizadores, perfis e acessos da secção 10; o `GeradorDadosFicticios` gera nomes de pessoas; o `Semeador` grava-os e recebe do host a função que calcula o hash; o `semear` lê a palavra-passe da entrada padrão e aplica-a a todos os utilizadores do cenário, sem `MudarPalavraPasse`; o `Semeador` passa a recusar também uma base que já tenha utilizadores (dúvida 10). O `SampleData` continua a depender só do `Core`.

Pelas contas da secção 10: 28 utilizadores (1 administrador da instalação, 6 nas empresas fixas, 1 contabilista e 20 nas geradas), 29 perfis (23 Administrador, 3 «IT» e 3 «Consulta») e 29 acessos (6, mais 3 do contabilista, mais 20).

**Ficheiros:**
- alterar `src/Simansoft.SiGestao.SampleData/Cenarios/Cenario.cs`, `Cenarios/Demonstracao.cs`, `GeradorDadosFicticios.cs` e `Semeador.cs`; criar os registos fictícios de utilizador, perfil e acesso, como o `SerieFicticia`;
- alterar `src/Simansoft.SiGestao.Comunidade/Comandos.cs` (palavra-passe do `semear` e função de hash);
- alterar `CHANGELOG.md` (assinatura do `Semeador.SemearAsync`);
- testes: `SampleData.Tests/Cenarios/DemonstracaoTests.cs` e `GeradorDadosFicticiosTests.cs`; `Comunidade.Tests/SemearTests.cs`.

**Testes:**
- unitários (`SampleData.Tests`): os utilizadores, perfis e acessos da secção 10, com emails únicos em `exemplo.test`; tudo igual em cada execução; as vinte empresas geradas ficam como estavam (o `GerarEmpresa_Semente42_PrimeiroNuitFixo` continua verde); nenhuma palavra-passe no cenário;
- integração, nos SGBD (`Comunidade.Tests`): `migrar` e `semear --cenario Demonstracao`, com a palavra-passe pela entrada, gravam os 28 utilizadores, os 29 perfis e os 29 acessos, cada um na sua empresa; o administrador de demonstração entra pelo host; o contabilista vê as três empresas fixas em `GET eu`; palavra-passe curta recusada sem gravar; numa base só com o administrador criado pelo `criar-administrador`, sem empresas, o `semear` é recusado com código de saída diferente de zero e mensagem em português, e a base fica só com esse utilizador (dúvida 10); o `semear` continua a gravar tudo ou nada, e dois em simultâneo deixam só os dados de um.

**Etapas condicionais:** revisão de dados, não (grava dados pelo modelo que já existe). Documentação: `criar-uma-distro.md` (`semear` com palavra-passe; cenários próprios com utilizadores), `testes.md` (o cenário com utilizadores) e o glossário (`Cenário` e `Semeador`).

## Requisitos da especificação, por fase

| Requisito | Fase |
|---|---|
| I1, Identity com store próprio | 5 |
| I2, utilizador global e acesso | 3 (modelo), 4 (acessos) |
| I3, empresa do pedido | 6 |
| I4, permissões, perfis e «sem escalada» | 2 (catálogo), 3 (perfis), 4 («cabe»), 9 e 10 (endpoints) |
| I5, termos | Glossário já na `main`; 3 (nomes) |
| I6, administrador da instalação | 3 (marca), 4 (último), 8 (endpoints), 11 (comando) |
| I7, escrita na `Empresa` | 1; 8 (criação pela API) e 9 (alteração pela API) |
| I8, tokens | 5; 7 (chaves na Comunidade) |
| I9, palavra-passe | 3 (opcional), 5 (regras e bloqueio), 6 (temporária), 8 e 10 (quem a liga) |
| I10, redefinição | 10 |
| I11, revogação | 6 |
| I12, projectos | 5; o `Api.Client` fica fora |
| I13, versionamento | 5 (grupo `/v1`), 7 (teste das rotas) |
| I14, documentação obrigatória | 7 (teste); 8 a 10 (cada endpoint novo) |
| I15 e I16 | Fora: 3b e 3c |
| Secção 4: projectos e pacotes | 5; a Comunidade na 7 e na 11 |
| Secção 5: modelo e permissões | 2 e 3 |
| Secção 5: sem escalada e último administrador | 4; 9 e 10 pela API |
| Secção 5: escrita na `Empresa` | 1 |
| Secção 6: Identity, tokens, `entrar` e `renovar` | 5 |
| Secção 6: palavra-passe do próprio e temporária | 6 |
| Secção 6: chaves da Data Protection | 7 |
| Secção 6: segredos fora de logs e de argumentos | 5, 11 e 12 |
| Secção 7: middleware, autorização e erros | 6; os `ProblemDetails` na 5 |
| Secção 8: rotas | 5 (2), 6 (2), 8 (6), 9 (7), 10 (5) |
| Secção 9: OpenAPI e documentação | 7 |
| Secção 9: versionamento e JSON | 5 e 7 |
| Secção 9: `criar-administrador` | 11 |
| Secção 10: dados fictícios | 12 |
| Secção 10: migração `Identidade` | 3 |
| Secção 10: testes do `Core.Tests` | 1 a 4 |
| Secção 10: testes do `Api.Tests` e do `Api.Contracts.Tests` | 5, 6, 8, 9 e 10 |
| Secção 10: testes do `Comunidade.Tests` | 3, 7, 11 e 12 |
| Secção 11: espaço para o 3b e o 3c | 3 (`HashPalavraPasse` nulo), 5 (ponto único de emissão) |
| Secção 12: guias | Documentador de cada fase; `ROADMAP.md` no fecho |
| Critérios 1, 8 e 10 | Todas; o gerador de delegates na 5 |
| Critério 2 | 5 |
| Critério 3 | 1 e 4 (`Core.Tests`); 5, 6, 8, 9 e 10 (`Api.Tests`) |
| Critério 4 | 7; 8 a 10 em cada endpoint novo |
| Critério 5 | 3 |
| Critério 6 | 11 (administrador e entrada), 12 (`semear`) |
| Critério 7 | 5, 11 e 12 |
| Critério 9 | ADR e glossário já na `main`; guias pelo documentador das fases |

## Dúvidas e contradições, decididas

O responsável aprovou as dez recomendações em 2026-12-10; valem como contrato para os planos das fases. A revisão do pull request acertou depois a 2 (o ADR que substitui o 0020) e a 8 (o 409 limitado ao repetido), e o responsável confirmou os dois acertos no mesmo dia.

1. **«Os dois SGBD» são hoje quatro motores.** A especificação e o ADR 0019 são de 2026-11-30: falam em «dois SGBD», no critério 5 em «PostgreSQL 19 e SQL Server 2025», e citam os 30 caracteres do ADR 0004. O ADR 0028 substituiu o 0004 e pôs no Nível 1 o PostgreSQL 18 e o Azure SQL Database; o check obrigatório exige também a linha `azure` e o LocalDB. **Recomendação:** como na numeração, os testes correm em todas as linhas e todas contam. O bloqueio por `ExecuteUpdate` da `Versao` é o do `Numerador`, que já passa nas quatro.
2. **Duas chamadas ou três, e o contexto da distro.** A especificação e o ADR 0020 dizem que a distro chama `AddSiGestao()` e `MapSiGestao()`, e o ADR 0020 conta «duas chamadas». Mas a secção 7 pede um middleware entre a autenticação e a autorização, e isso põe-se no pipeline, não no mapa de endpoints. Além disso, o `Api` precisa do contexto da distro como `SiGestaoDbContext`, e o host só regista o `ComunidadeDbContext` (`Comandos.RegistarServicos`). **Recomendação:** uma terceira chamada, `UseSiGestao()`, que põe por ordem a autenticação, o middleware e a autorização; e `AddSiGestao<TContexto>()`, que regista o contexto da distro também como `SiGestaoDbContext`. O guia de distros passa a dizer três chamadas. O ADR 0020 diz que o `Api` expõe `AddSiGestao()` e `MapSiGestao()` e conta «duas chamadas»; para não o contrariar sem o substituir (`AGENTS.md`), a fase 5, a primeira que cria a API pública do `Api`, traz na etapa de documentação um ADR novo que substitui o 0020, com as três chamadas e o `AddSiGestao<TContexto>()`. Fica assim decidido antes da fase 6, que cria o `UseSiGestao()`. Alternativa: fazer tudo em filtros do grupo `/v1` dentro do `MapSiGestao()`, o que mantém as duas chamadas mas deixa sem tratamento um endpoint mapeado fora do grupo.
3. **O documento OpenAPI é público?** A especificação diz que só `entrar` e `renovar` são anónimos e que o resto exige autenticação por omissão. O `/openapi/v1.json` é mapeado pela distro com `MapOpenApi()`, fora do grupo `/v1`, e a especificação não diz se exige autenticação. **Recomendação:** a autenticação por omissão vale para o grupo `/v1`; o documento é decisão da distro, e na Comunidade fica público, por ser a distro de referência e de demonstração. O guia de distros diz como o proteger ou não o servir em produção.
4. **Índice único do `PerfilPermissao`.** A especificação pede `(PerfilId, Permissao)`. O `ReferenciaDeEmpresa` cria além dele o índice `IX_PerfilPermissao_Perfil` em `(EmpresaId, PerfilId)`: dois índices. **Recomendação:** um só índice único `(EmpresaId, PerfilId, Permissao)`, com o nome da especificação, `IX_PerfilPermissao_PerfilPerm`. Garante o mesmo e cobre a chave estrangeira, como o `IX_ContadorSerie_Serie_Ano` da numeração. É um desvio à letra da secção 5. No `Acesso` ficam o índice único da especificação e os dois das chaves estrangeiras, porque servem leituras diferentes.
5. **Onde se garante que o perfil Administrador não muda, e os acessos fora do `GestorAcessos`.** A secção 5 diz que o perfil Administrador não se altera nem se apaga, mas só lista recusas do `SaveChanges` para a `Empresa`; na API é um 409. Um módulo que altere o perfil pelo contexto não é travado. O mesmo vale para um `Acesso` retirado sem passar pelo `GestorAcessos`, que podia deixar uma empresa sem Administrador. **Recomendação:** o `SaveChanges` recusa um perfil Administrador alterado ou eliminado, como faz com a `Serie`, e só o `Core` o cria; a API responde 409 antes de lá chegar. No `Acesso`, setters internos e a regra de que só o `GestorAcessos` o altera, verificada pelo `revisor-pr`: o `SaveChanges` não consegue contar administradores sem ir à base.
6. **Escritas em lote sobre `Empresa`, `Utilizador`, `Perfil` e `Acesso`.** As regras novas são do `SaveChanges` e do `GestorAcessos`. Um `ExecuteDelete` sobre `Empresa` ou `Acesso`, ou um `ExecuteUpdate` do `Pais`, passa ao lado delas; a `Empresa` nem tem filtro que limite a escrita à empresa activa. A especificação da Auditoria (A8) fecha isto no sub-projecto 4: numa entidade auditada só se aceita o `ExecuteUpdate` que soma 1 à `Versao`. **Recomendação:** não acrescentar regras ao interceptor agora; até à Auditoria fica como convenção, verificada pelo `guardiao-dados` e pelo `revisor-pr`. Alternativa: as fases 1 e 3 recusam já essas escritas no `IsolamentoInterceptor`; o teste `Ler_EmpresaQueOConstrutorRecusaria_Materializa`, que usa um `ExecuteUpdate` sobre a `Empresa`, teria de mudar.
7. **O bloqueio dos administradores da instalação mexe na `versao`.** A especificação bloqueia as linhas dos administradores activos com um `ExecuteUpdate`, e a da Auditoria diz que é o que soma 1 à `Versao`. O `PUT /v1/seguranca/utilizadores/{id}` recebe a `versao` do cliente. Se o utilizador a alterar é um administrador activo, o bloqueio sobe-lhe a `Versao` antes da comparação, e sobe também a dos outros administradores. No perfil Administrador não há este problema, porque ninguém o altera pela API. **Recomendação:** manter o bloqueio pela `Versao`, que é o provado. A operação bloqueia primeiro e lê depois, e desconta o seu próprio incremento ao comparar com a `versao` do cliente; só bloqueia quando vai desactivar ou retirar a marca. Aceita-se que a `versao` que um cliente tenha de outro administrador fique desactualizada depois de uma destas operações.
8. **409 por índice único, sem conhecer o provedor.** A especificação responde 409 a um nome de perfil repetido e a um perfil em uso, e é de esperar o mesmo para um email, um acesso ou um número fiscal repetidos. O código de erro da violação é próprio de cada provedor, e o `Api` não os refere. **Recomendação:** o endpoint lê antes de gravar, dentro da transacção, e é dessa leitura que vem a mensagem; é o caminho que o ADR 0025 já segue para as referências. Na corrida que escape à leitura, a `DbUpdateException` não diz de forma portável se a causa foi o índice único, uma chave estrangeira, uma restrição ou um tempo esgotado. Por isso o endpoint desfaz a transacção e repete a leitura: responde 409 só se a leitura encontrar agora o repetido ou o perfil em uso; se não encontrar, a excepção segue e o pedido responde 500. A recomendação aprovada respondia 409 a qualquer `DbUpdateException` que não fosse de concorrência; a revisão do pull request, em 2026-12-10, limitou-a assim.
9. **Transacções abertas pela base e a repetição automática.** O `Api` é o primeiro código da base, além do `Semeador`, a abrir transacções (criar empresa, acessos, último administrador). Com `EnableRetryOnFailure`, o EF recusa uma transacção aberta fora da estratégia de execução (o `SemearTests` prova-o), e o guia deixa hoje esse cuidado à distro. **Recomendação:** todas as transacções que o `Api` abre correm dentro de `CreateExecutionStrategy().ExecuteAsync`, com um teste com a repetição ligada, a partir da fase 8. Um impasse sem repetição ligada continua a chegar como 500; reconhecê-lo de forma portável ficou para a Fase 2 (dúvida 7 da numeração).
10. **`semear`: base que já tem utilizadores.** O `Semeador` recusa uma base com empresas. Com a identidade, uma base pode ter o administrador criado pelo `criar-administrador` e nenhuma empresa; o `semear` gravaria ali um segundo administrador da instalação e 27 contas com uma palavra-passe de demonstração. **Recomendação:** o `Semeador` recusa também uma base que já tenha utilizadores; o critério 6 já fala em «outra base vazia». Muda a definição de `Semeador` no glossário.

## Interpretações

Aprovadas com o plano, em 2026-12-10.

1. **Pasta e namespace:** `Core/Identidade/`, como as convenções já prevêem. As entidades configuram-se no `SiGestaoDbContext.OnModelCreating`, como as da numeração, porque são do `Core` e existem em todas as distros.
2. **`AddPermissoes` no `Core`:** a especificação não diz onde fica. O `IServiceCollection` chega ao `Core` pelo `Microsoft.EntityFrameworkCore.Relational`, sem pacote novo, e o `Core` continua sem depender do Identity nem do ASP.NET Core.
3. **Uma só migração:** as quatro tabelas chegam na fase 3, por isso a migração `Identidade` é única, como a especificação diz.
4. **Regras no `Core`:** a regra «cabe», o último Administrador e o último administrador da instalação ficam no `GestorAcessos`, para o 3b os reutilizar; os endpoints traduzem as recusas em 403 e 409.
5. **Empresa alterada sem empresa activa:** também é recusada. A secção 5 pede que o `Id` seja o da empresa activa, e o ADR 0019 diz que só se grava «com ela própria activa».
6. **Host dos testes da API:** o `Api.Tests` tem um host mínimo sobre o `TestServer`, com um contexto de teste criado por `EnsureCreated`, como o `ContextoTeste` do `Core.Tests`; não refere a Comunidade. O `Comunidade.Tests` testa o host real. O `Microsoft.AspNetCore.Mvc.Testing`, que a especificação lista, só entra se uma fase precisar da `WebApplicationFactory`.
7. **Endpoints de prova:** na fase 6 os metadados provam-se com endpoints que o teste mapeia no grupo `/v1`. Prova também que uma distro acrescenta os seus endpoints ao mesmo grupo (ADR 0020).
8. **Email normalizado:** o `Core` normaliza com maiúsculas invariantes, como o normalizador por omissão do Identity, e o store usa o `EmailNormalizado` também como nome de utilizador normalizado.
9. **`semear` sem utilizadores:** só pede a palavra-passe se o cenário tiver utilizadores, e valida-a com as regras do `criar-administrador`.
10. **Perfil «IT» do cenário:** fica sem utilizadores, porque a secção 10 não lhe dá nenhum. Os testes da fase 10 criam o seu.
11. **Nomes de pessoas:** geram-se sem mudar a sequência das empresas do `GeradorDadosFicticios`, que os testes fixam.
12. **Estados que a especificação não lista** (por exemplo, o primeiro administrador inexistente ao criar uma empresa, ou um código fora do catálogo): seguem a tabela da secção 7, e o plano de cada fase diz qual.

## Riscos

- **AOT fora da evidência:** a secção 15 provou o `AddIdentityApiEndpoints` com os stores do EF, os tokens, o `AddOpenApi` e o `MapGet`/`MapPost` com o gerador. Não provou o `AddIdentityCore` com store próprio, o `AddSignInManager`, nem filtros e metadados nos endpoints. A fase 5 prova-o no primeiro build; se aparecer um aviso `IL2xxx` ou `IL3xxx`, a fase pára e a decisão volta ao responsável, sem supressões.
- **CLS:** o `Api` é empacotável e recebe `[assembly: CLSCompliant(true)]` do `Directory.Build.props`. Os membros públicos com tipos do ASP.NET Core ou do EF podem pedir `[CLSCompliant(false)]`, como os do `Core`.
- **Comentários XML no OpenAPI:** a especificação já avisa que o gerador não foi provado em AOT. A fase 7 confirma; se der avisos, as descrições ficam só nos metadados dos endpoints.
- **Host da Comunidade nos testes:** o `Comandos.ExecutarAsync` constrói e arranca o host no mesmo método. A fase 7 tem de o deixar construir sem arrancar, sem mudar o comportamento de `migrar` e `semear`.
- **Tempo do CI:** em Linux os módulos de teste correm um de cada vez. Entram dois módulos, e os testes da API criam bases novas. A fase 5 decide como partilhar bases entre testes da mesma classe.
- **Bloqueio de várias linhas:** o dos administradores da instalação escreve em mais de uma linha. Duas operações em simultâneo podem acabar em impasse em vez de esperar; o teste de concorrência da fase 4 mostra-o em cada SGBD.
- **Unicidade e colação:** o `IX_Perfil_EmpresaId_Nome` distingue maiúsculas no PostgreSQL e não no SQL Server com a colação por omissão. O email não sofre, porque se normaliza. Os testes do nome repetido usam o mesmo texto.
- **Leitura sem eco:** só se prova à mão, num terminal. Os testes cobrem a entrada redireccionada.
- **API pública:** o `Semeador.SemearAsync` muda de assinatura outra vez (fase 12), com entrada no `CHANGELOG.md`. O `Comandos.ExecutarAsync` também muda, mas a Comunidade não é pacote.
- **Interfaces do Identity:** uma versão nova do .NET pode mudá-los; os testes do `UtilizadorStore` da fase 5 falham nesse caso.
- **Tamanho:** as fases 5 e 6 são as maiores. Se o plano de uma delas não couber num `/fluxo`, divide-se antes de começar e o responsável é avisado.
