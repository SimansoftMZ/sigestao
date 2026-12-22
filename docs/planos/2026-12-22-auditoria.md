# Auditoria — índice das fases

Implementação do sub-projecto 4 da Fase 1, desenhado na [especificação da auditoria](../especificacoes/2026-12-01-auditoria-design.md) e decidido no [ADR 0024](../adr/0024-auditoria.md), com os ADR 0014, 0015, 0018, 0019 e 0028 (que substituiu o 0004). Assenta no que os sub-projectos 1, 2, 3 ([índice](2026-12-10-identidade.md)), 3b ([índice](2026-12-16-auto-registo.md)) e 3c ([índice](2026-12-18-passkeys-externos.md)) deixaram na `main`, lida no commit `f8d54b3`: o `SaveChanges` do `SiGestaoDbContext`, o `IsolamentoInterceptor`, o `UtilizadorStore`, o `PedidoMiddleware` e os endpoints de entrada. São nove fases, pela ordem das dependências. Cada uma tem plano (escrito pelo `/fluxo`), branch `feat/<tema>` e pull request próprios, e deixa sozinha `dotnet build`, `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` verdes. Nenhuma altera definições do repositório no GitHub nem publica pacotes.

## Objectivo

Saber quem fez o quê, quando e de onde: cada criação, alteração e eliminação de dados, em qualquer módulo, e os eventos de segurança que não alteram dados. A empresa consulta os seus registos, o administrador da instalação os que não têm empresa, e cada utilizador a actividade da sua conta.

## Âmbito, segundo a especificação

**Dentro:** `RegistoAuditoria`, com o filtro «Empresa» que compara com nulos, e a migração `Auditoria`; as marcas `.ForaDaAuditoria()`, `.OcultoNaAuditoria()` e `.AfectaUtilizador()`; a captura no `SaveChanges`; a regra das escritas em lote (A8); o `ContextoAuditoria` no middleware, nos âmbitos novos e nos comandos; os cinco eventos `Seguranca.*`; a permissão `Auditoria.Consultar` e as três rotas de consulta; guias, agente `guardiao-dados` e `ROADMAP.md`.

**Fora:** registar leituras; limpeza e retenção; cadeia de hashes ou assinatura; exportação e alertas.

**Já na `main`, sem fase:**

- o ADR 0024 (aceite), os termos do glossário e o sub-projecto 4 no `ROADMAP.md`;
- **o cancelamento dos convites pendentes pelo `SaveChanges`** (secção 5 da especificação): o 3b já o fez assim no `GestorAcessos` e no `GestorConvites`. Falta só provar que fica registado (fases 2 e 4);
- **os bloqueios por `Versao`**: os quatro `ExecuteUpdate` de `src/` só somam 1 à `Versao` e não há nenhum `ExecuteDelete`, por isso a A8 não obriga a mudar código de produção (ver a tabela seguinte).

## A especificação contra a `main`

A especificação foi escrita antes do código dos sub-projectos 2, 3, 3b e 3c. O que se verificou:

| Ponto | Na `main` | Consequência |
|---|---|---|
| `ExecuteUpdate` e `ExecuteDelete` em `src/` | Quatro `ExecuteUpdate`, todos só `Versao + 1`: `GestorAcessos` (administradores da instalação e perfil Administrador), `GestorFormasEntrada` (utilizador) e `Numerador` (série). Nenhum `ExecuteDelete` | Conformes à A8 |
| `ExecuteUpdate` e `ExecuteDelete` em `tests/` | Cerca de vinte alteram outros campos ou apagam em entidades auditadas (`HostApi`, `AcessosTests`, `ConvitesAceitarTests`, `PedidoTests`, `EscritasEmLoteTests`, `ReferenciaTests`, entre outros) | A A8 passa a recusá-los: a fase 3 é própria e reescreve-os |
| `IsolamentoInterceptor` | Regras fixas por tipo para `Serie` (só `Versao`) e `ContadorSerie` (nada em lote); não consulta o modelo | A regra geral absorve a da `Serie`; a do `ContadorSerie` mantém-se (dúvida 13) |
| Nomes a marcar | `Utilizador` (`TentativasFalhadas`, `BloqueadoAte`, `HashPalavraPasse`, `CarimboSeguranca`), `ChaveAcesso` (`UtilizadorId`, `Contador`, `UltimaUtilizacaoEm`), `LoginExterno` (`UtilizadorId`, `UltimaUtilizacaoEm`) e `Acesso` (`UtilizadorId`) existem tal e qual | Nenhuma |
| Quem grava com o `UtilizadorStore` | Recusa gravar com outras entidades pendentes no contexto | Um evento pendente seria recusado (dúvida 2) |
| `UtilizadorStore.UpdateAsync` com uma instância que o contexto não segue | Usa `contexto.Update(user)`: todos os campos ficam alterados e com o original igual ao actual | A alteração passaria **sem registo nenhum** (dúvida 4) |
| Entrada com palavra-passe | O `PasswordSignInAsync` escreve os tokens na resposta antes de devolver o resultado | O evento já não podia impedir a entrada se falhasse (dúvida 5) |
| `eu/palavra-passe` (POST e DELETE) | A palavra-passe actual errada conta como falha e pode bloquear a conta | `Seguranca.Bloqueio` nasce também aqui (dúvida 7) |
| Âmbitos novos no mesmo pedido | `EmpresasEndpoints.CriarEmpresaAsync` (dois, partilhados com `registo/concluir`) e `ConvitesEndpoints.AceitarAsync` (um) | O `CopiarDe` entra nestes dois sítios |
| Semeador | Recebe uma função que cria contextos; não abre âmbitos de DI | Os contextos recebem o mesmo `ContextoAuditoria`, sem `CopiarDe` |
| Rota só para administrador da instalação | Aceita hoje um pedido com `X-Empresa` | O 400 da especificação pede uma exigência nova (dúvida 11) |
| IP dos limites do 3b | A chave é o IPv4 ou o prefixo /64 do IPv6, não o endereço | «O mesmo IP que os limites» não serve à letra (dúvida 10) |
| «Dois SGBD» e ADR 0004 | O ADR 0028 pôs o PostgreSQL 19 e 18, o SQL Server 2025, o Azure SQL Database e o LocalDB | «Nos SGBD» é a matriz toda |
| «Passkey» | O código e as rotas usam `ChaveAcesso` e `chave-acesso` | Os planos usam os nomes do código |

## Fases

| Ordem | Tema | Entrega | Depende de |
|---|---|---|---|
| 1 | `auditoria-modelo` | `RegistoAuditoria`, `ContextoAuditoria`, marcas, filtro, só acrescentar e a migração `Auditoria` | — |
| 2 | `auditoria-captura` | Registo automático no `SaveChanges`, com `Dados` e gravações falhadas | 1 |
| 3 | `auditoria-lote` | A regra A8 no interceptor e os testes que a violavam | 2 |
| 4 | `auditoria-contexto` | Autor, IP, origem e correlação no middleware, nos âmbitos novos e nos comandos | 2 |
| 5 | `auditoria-eventos` | O serviço de eventos, com `PalavraPasseRedefinida` e `RecuperacaoConcluida` | 4 |
| 6 | `auditoria-entrada` | `Entrada`, `FalhaEntrada` e `Bloqueio` com a palavra-passe | 5 |
| 7 | `auditoria-entradas-externas` | Os mesmos eventos com chave de acesso, fornecedor externo, registo e convite | 6 |
| 8 | `auditoria-consulta` | `Auditoria.Consultar`, `GET auditoria` e `GET auditoria/instalacao`, com filtros e cursor | 4 |
| 9 | `auditoria-actividade` | `GET eu/actividade` e os critérios 4 a 6 de ponta a ponta | 7 e 8 |

Podem correr em paralelo:

- **A 3 com a 4.** A 3 fica no interceptor e nos testes; a 4 no `Api`, na `Comunidade` e nos testes. O ficheiro comum provável é o `HostApi.cs`: a segunda a integrar acerta-o.
- **A 8 com a 5, a 6 e a 7.** A 8 cria endpoints e DTO próprios e grava os seus registos de teste directamente; as outras ficam nos endpoints de autenticação.
- **A 5, a 6 e a 7 são em série:** partilham o serviço, o `UtilizadorStore` e o `AutenticacaoEndpoints`.

Sem pacotes novos (critério 7). Depois da fase 9, um pull request de documentação marca no `ROADMAP.md` o sub-projecto 4 e, com ele, a Fase 1 como concluídos.

São nove pull requests. Se o responsável preferir menos, as fusões que não criam um pull request demasiado grande são a 6 com a 7 e a 8 com a 9. A 1 e a 2 não se juntam: a primeira muda o construtor do contexto em todo o repositório e a segunda muda o que cada gravação faz.

«Nos SGBD» quer dizer, como nos sub-projectos anteriores, as `Theory` por SGBD em todas as linhas do CI.

### Fase 1 — `auditoria-modelo`

**Entrega:** a secção 4 da especificação, sem captura.

- `RegistoAuditoria : Entidade` em `Core/Auditoria/`, com as colunas da secção 4 e `Dados` em `TextoLivre`; os índices `IX_RegAud_Empresa_Momento`, `IX_RegAud_Afectado_Momento` e `IX_RegAud_Entidade`; sem chaves estrangeiras;
- o filtro «Empresa» `EmpresaId == EmpresaActualId`, com nulos;
- `ContextoAuditoria` (`AutorId`, `Ip`, `Origem` por omissão `Sistema`, `Correlacao` em Guid v7), com `CopiarDe`, registado por âmbito; o construtor do `SiGestaoDbContext` passa a recebê-lo (dúvida 1);
- as marcas em `ModeloExtensions`, com as da base aplicadas às entidades da tabela acima, e `RegistoAuditoria` e `ContadorSerie` fora da auditoria. Entram já aqui porque ficam no snapshot da migração;
- só acrescentar (A3): o `SaveChanges` recusa um `RegistoAuditoria` alterado ou eliminado, e o interceptor recusa qualquer `ExecuteUpdate` e `ExecuteDelete` sobre ele;
- a migração `Auditoria` nos dois projectos de migrações.

**Ficheiros:**

- criar `RegistoAuditoria.cs` e `ContextoAuditoria.cs` em `src/Simansoft.SiGestao.Core/Auditoria/`;
- alterar `SiGestaoDbContext.cs`, `ModeloExtensions.cs` e `IsolamentoInterceptor.cs` em `Core/Dados/`; `SiGestaoExtensions.cs` no `Api`; `ComunidadeDbContext` e a fábrica de desenho em `Comunidade.Data`; `Comandos.cs` na `Comunidade`;
- criar a migração nos dois projectos `Comunidade.Migrations.*`;
- acertar as construções do contexto nos testes (`BaseTeste`, `ContextoTeste`, `ContextoApiTeste`, `HostApi`, `ComandosTests`, `SemearTests`, `CriarAdministradorTests` e os do `Testing.Tests`); testes novos em `Core.Tests/Auditoria/`;
- `CHANGELOG.md`: a quebra do construtor.

**Testes:**

- unitários: `CopiarDe` copia os quatro valores; `CopiarDe` depois de uma gravação dá excepção; as marcas põem as anotações;
- integração, nos SGBD (`Core.Tests`): um registo alterado ou eliminado é recusado, tal como `ExecuteUpdate` (também só da `Versao`) e `ExecuteDelete`; com empresa activa vêem-se só os registos dela e, sem empresa, só os sem empresa;
- integração, nos SGBD (`Comunidade.Tests`): `migrar` aplica a `Auditoria`; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações.

**Etapas condicionais:** revisão de dados, sim. Documentação: `criar-uma-distro.md` (o construtor novo e as marcas).

### Fase 2 — `auditoria-captura`

**Entrega:** a secção 5 da especificação, sem a A8.

- depois das regras de isolamento e antes de gravar, um `RegistoAuditoria` por entidade auditada criada, alterada ou eliminada, com o mesmo `Momento` e a mesma `Correlacao` em toda a gravação;
- `Dados` pelo `Utf8JsonWriter`, com o valor que vai para a base (depois do conversor), `byte[]` e campos marcados como `{"oculto":true}`; `Id`, `Versao` e `EmpresaId` nunca entram; propriedades complexas e tipos sem escrita conhecida pela dúvida 12;
- na alteração, só os campos cujo valor muda; se nenhum campo auditado mudar, não há registo;
- `EmpresaId` do registo pela entidade de empresa, ou o `Id` da própria `Empresa`; `AfectadoId` pelo `Utilizador` ou pela marca;
- numa gravação falhada, os registos saem do contexto (dúvida 3);
- o `UtilizadorStore.UpdateAsync` deixa de perder o «antes» (dúvida 4).

**Ficheiros:** criar em `Core/Auditoria/` a captura e o escritor de `Dados`; alterar `SiGestaoDbContext.cs` e `UtilizadorStore.cs`; testes em `Core.Tests/Auditoria/` e `UtilizadorStoreTests.cs`; acertar os testes que contam comandos ou entradas do contexto.

**Testes** (integração, nos SGBD):

- `Core.Tests`: as linhas da secção 8 da especificação sobre criação, alteração e eliminação; só a `Versao`; campo oculto; campo e entidade fora da auditoria; `byte[]`; a `Empresa` com o seu `Id`; o `AfectadoId`; conflito de `Versao` sem registos e nova tentativa sem duplicados; transacção revertida; `Momento` e `Correlacao` comuns. Também: gravação síncrona e assíncrona; `acceptAllChangesOnSuccess: false`; o convite pendente cancelado ao dar um acesso fica registado;
- `Api.Tests`: gravar pelo store uma instância que o contexto não segue regista o valor antes e depois.

**Etapas condicionais:** revisão de dados, sim. Documentação: `testes.md` (verificar os registos num módulo) e o agente `guardiao-dados` (entidades anexadas sem as ler).

### Fase 3 — `auditoria-lote`

**Entrega:** a A8 no `IsolamentoInterceptor`:

- numa entidade auditada só passa o `ExecuteUpdate` que atribui apenas a `Versao`; outro `ExecuteUpdate` e qualquer `ExecuteDelete` são recusados antes de ir à base, com uma mensagem que diz para ler e gravar pelo `SaveChanges`;
- a entidade é auditada ou não segundo o modelo do contexto (`eventData.Context.Model`), também quando a query usa um tipo base;
- a regra do `ContadorSerie` e as mensagens actuais mantêm-se (dúvida 13);
- os testes que alteravam ou apagavam em lote passam a fazê-lo pelo `SaveChanges`. As entidades de prova dos ADR 0015 e 0025 (`RegistoTeste`, `LinhaTeste`) ganham uma variante fora da auditoria, para continuarem a provar as regras do isolamento.

**Ficheiros:** alterar `IsolamentoInterceptor.cs`; `EscritasEmLoteTests`, `HistoricoLoteTests`, `ModeloTests`, `ReferenciaTests` e `GestorConvitesTests` no `Core.Tests`; `HostApi.cs`, `AcessosTests`, `ConvitesAceitarTests`, `ConvitesAceitarExternoTests`, `EmpresaActualTests`, `EntradaExternaTests`, `LoginsExternosTests`, `PedidoTests` e `RenovarTests` no `Api.Tests`.

**Testes** (integração, nos SGBD, `Core.Tests`): em entidade auditada, outro campo, a `Versao` com outro campo e `ExecuteDelete` recusados sem nenhum comando à base; o bloqueio da `Versao` passa; entidade fora da auditoria segue só os ADR 0015 e 0018; tipo base recusado; os quatro bloqueios de produção continuam a passar (testes actuais).

**Etapas condicionais:** revisão de dados, sim. Documentação: `convencoes.md` (a A8, no lugar do «até à Auditoria»).

### Fase 4 — `auditoria-contexto`

**Entrega:** a primeira parte da secção 6.

- o middleware preenche `Origem = Api` e o `Ip` em todos os pedidos, incluindo os anónimos (hoje sai cedo neles), e o `AutorId` depois de ler o utilizador;
- `CopiarDe` nos dois âmbitos do `CriarEmpresaAsync` e no do `convites/aceitar`, em cada tentativa, antes de qualquer gravação;
- os comandos `migrar`, `criar-administrador` e `semear` com `Origem = Comando`, sem autor, e com a mesma `Correlacao` em todos os contextos do comando.

**Ficheiros:** alterar `PedidoMiddleware.cs`, `EmpresasEndpoints.cs` e `ConvitesEndpoints.cs`; `Comandos.cs`; testes no `Api.Tests` e no `Comunidade.Tests`.

**Testes** (integração, nos SGBD):

- `Api.Tests`: uma alteração autenticada leva autor, IP e correlação; uma anónima (recuperação) fica sem autor e com IP; a criação de uma empresa, o `registo/concluir` e a aceitação de um convite gravam os registos do âmbito novo com o autor, o IP e a correlação do pedido; dar um acesso regista o cancelamento do convite pendente; IPv6, e IPv4 mapeado em IPv6;
- `Comunidade.Tests`: `semear` e `criar-administrador` deixam registos com origem `Comando`, sem autor, com uma só correlação.

**Etapas condicionais:** revisão de dados, não. Documentação: `convencoes.md` (âmbito novo no mesmo pedido usa o `CopiarDe`).

### Fase 5 — `auditoria-eventos`

**Entrega:**

- o serviço que regista um evento no contexto, para a gravação seguinte (nome pela dúvida 14), com os dados em pares de nome e valor simples, escritos pelo escritor da fase 2;
- o `UtilizadorStore` aceita um `RegistoAuditoria` novo entre as entidades pendentes (dúvida 2);
- `Seguranca.PalavraPasseRedefinida`, na empresa do pedido quando é o IT e sem empresa quando é o administrador da instalação;
- `Seguranca.RecuperacaoConcluida`, sem autor;
- o evento e a alteração do `Utilizador` na mesma gravação; uma redefinição recusada não deixa evento.

**Ficheiros:** criar o serviço em `Core/Auditoria/`; alterar `UtilizadorStore.cs`, `UtilizadoresEndpoints.cs`, `AcessosEndpoints.cs` e `AutenticacaoEndpoints.cs` (recuperação); testes no `Core.Tests` e em `RedefinicaoTests.cs`, `RecuperacaoTests.cs` e `UtilizadorStoreTests.cs`.

**Testes** (integração, nos SGBD): evento gravado com a operação e revertido com ela; a redefinição pelo IT deixa o evento na empresa e a alteração do `Utilizador` sem empresa, ambos com o IT como autor; a do administrador da instalação deixa os dois sem empresa; a recuperação regista o evento, sem autor; palavra-passe recusada, token inválido e conflito de `Versao` não deixam evento; o store continua a recusar outras entidades pendentes.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (os eventos) e `criar-uma-distro.md` (eventos próprios de um módulo).

### Fase 6 — `auditoria-entrada`

**Entrega:** a entrada com palavra-passe.

- a entrada passa a verificar a palavra-passe, registar o evento, gravar e só depois emitir os tokens (dúvida 5);
- `Seguranca.Entrada` com `{"forma":"PalavraPasse"}` e o próprio como autor;
- `Seguranca.FalhaEntrada` com o motivo, por uma lista fechada (dúvida 9), sem mudar a resposta, que continua a mesma para todos os casos; email desconhecido não regista;
- `Seguranca.Bloqueio`, com o fim do bloqueio, na entrada e em `eu/palavra-passe` (dúvida 7);
- a falha grava-se mesmo que o cliente cancele o pedido (dúvida 6).

**Ficheiros:** alterar `AutenticacaoEndpoints.cs` e `EuEndpoints.cs`; testes em `EntrarTests.cs`, `EuTests.cs`, `FormasEntradaTests.cs`, `RenovarTests.cs` e `CorridasTests.cs`.

**Testes** (integração, nos SGBD, com `RelogioAjustavel`): entrar regista o IP e o autor; cada motivo de falha; email desconhecido, 400 e 429 não registam; a 5.ª falha regista um só `Bloqueio`, também por `eu/palavra-passe`; renovar não regista; se a gravação do evento falhar, não saem tokens; as respostas de falha continuam iguais entre si; a palavra-passe não aparece nos `Dados`.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (motivos de falha).

### Fase 7 — `auditoria-entradas-externas`

**Entrega:** os mesmos eventos nas outras formas.

- chave de acesso: `Entrada`, na gravação que actualiza o contador; `FalhaEntrada` só depois de uma asserção válida (dúvida 8);
- fornecedor externo: `Entrada` com o fornecedor; o `LoginExterno` da associação automática com o próprio como autor; `FalhaEntrada` com login removido ou dono inactivo; login por associar, 202 e corrida (409) não registam;
- conta nova no `registo/concluir` e no `convites/aceitar`, que devolvem tokens: `Entrada` na mesma transacção (dúvida 7).

**Ficheiros:** alterar `AutenticacaoEndpoints.cs` (`chave-acesso`), `EntradaExternaEndpoints.cs`, `RegistoEndpoints.cs` e `ConvitesEndpoints.cs`; testes em `EntradaChaveAcessoTests.cs`, `EntradaExternaTests.cs`, `FacebookTests.cs`, `RegistoTests.cs`, `RegistoExternoTests.cs`, `ConvitesAceitarTests.cs` e `ConvitesAceitarExternoTests.cs`.

**Testes** (integração, nos SGBD): cada forma regista a `Entrada` com o IP, o autor e a forma; a associação automática fica com o mesmo autor; contador recusado, estado reutilizado, conta inactiva e login removido registam a falha, sem autor; credencial desconhecida, asserção inválida e token do fornecedor recusado não registam; aceitar um convite com uma conta que já existe não regista entrada; nenhum token, nonce, estado nem chave de fornecedor aparece nos `Dados` nem nos logs.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (eventos por forma de entrar).

### Fase 8 — `auditoria-consulta`

**Entrega:** a secção 7 da especificação, para a empresa e para a instalação.

- a permissão `Auditoria.Consultar` em `PermissoesBase`;
- `GET /v1/seguranca/auditoria` e `GET /v1/seguranca/auditoria/instalacao`, esta com 400 se o pedido trouxer `X-Empresa` (dúvida 11);
- os filtros `de`, `ate`, `autor`, `afectado`, `accao`, `entidade` e `entidadeId`; o cursor por `(Momento, Id)`; `limite` de 50, no máximo 100; cursor ou limite inválido, 400;
- os DTO do registo e da página, com `dados` em `JsonElement` e os nomes do autor e do afectado lidos do `Utilizador`.

**Ficheiros:** criar `AuditoriaEndpoints.cs` em `Api/Seguranca/` e os DTO no `Api.Contracts`; alterar `PermissoesBase.cs`, `ExigenciaPedido.cs`, `ExigenciasExtensions.cs`, `PedidoMiddleware.cs`, `SiGestaoExtensions.cs` e o `SiGestaoJsonContext`; testes em `Api.Tests/Seguranca/AuditoriaTests.cs`, `Api.Contracts.Tests` e `OpenApiTests.cs`.

**Testes** (integração, nos SGBD): sem a permissão, 403; com o perfil Administrador, 200; nunca aparecem registos de outra empresa nem sem empresa; o administrador da instalação vê só os sem empresa, e `X-Empresa` na sua rota dá 400; cada filtro; páginas sem repetidos nem falhas com vários registos no mesmo `Momento`; registos novos entre duas páginas não a desarrumam; autor e afectado nulos; as rotas estão documentadas no OpenAPI.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (rotas, filtros e cursor).

### Fase 9 — `auditoria-actividade`

**Entrega:** `GET /v1/seguranca/eu/actividade`, com `de`, `ate`, `cursor` e `limite`: os registos sem empresa cujo afectado é o próprio, também com `X-Empresa` no pedido. Fecha os critérios 4 a 6 de ponta a ponta.

**Ficheiros:** alterar `EuEndpoints.cs`, com a query e a paginação da fase 8; testes no `Api.Tests` e no `Comunidade.Tests`.

**Testes** (integração, nos SGBD): só os registos do próprio, com e sem `X-Empresa`; a redefinição pelo IT aparece na empresa e, pela alteração do `Utilizador`, na actividade; a do administrador da instalação aparece com o evento; entradas, falhas e bloqueios aparecem; no cenário `Demonstracao`, mudar o nome de uma empresa aparece a quem tem a permissão nela, e não noutra empresa nem na rota da instalação; uma passagem por todas as formas de entrar não deixa nenhum segredo nos `Dados` nem nos logs.

**Etapas condicionais:** revisão de dados, não. Documentação: `api.md` (actividade da conta).

## Requisitos da especificação, por fase

| Requisito | Fase |
|---|---|
| A1, alterações e eventos | 2; 5, 6 e 7 |
| A2, mesma base e mesma transacção | 2 e 5 |
| A3, só acrescentar | 1 |
| A4, sem prazo | Nada a fazer |
| A5, antes e depois, ocultos e fora | 1 (marcas) e 2 |
| A6, uma linha com JSON | 1 e 2 |
| A7, sempre ligada | 1 (parâmetro obrigatório) e 4 (comandos e semeador) |
| A8, escritas em lote | 3; sobre `RegistoAuditoria`, 1 |
| A9, consulta | 8 e 9 |
| Secção 4: modelo, visibilidade e `Dados` | 1; `Dados`, empresa e afectado na 2 |
| Secção 5: captura, marcas e lote | 1, 2 e 3 |
| Secção 5: cancelamento dos convites | Já na `main`; prova nas 2 e 4 |
| Secção 6: `ContextoAuditoria` | 1 e 4; `AutorId` nas entradas, 6 e 7 |
| Secção 6: eventos | 5, 6 e 7 |
| Secção 7: consulta | 8 e 9 |
| Secção 8: `Core.Tests` | 1, 2, 3 e 5 |
| Secção 8: `Api.Tests` | 4 a 9 |
| Secção 8: `Comunidade.Tests` | 1 (migração), 4 (comandos), 8 e 9 (OpenAPI) |
| Secção 9: guias e `guardiao-dados` | Documentador de cada fase; `ROADMAP.md` no fecho |
| Critérios 1, 7, 8 e 10 | Todas |
| Critério 2 | 1 a 9 |
| Critério 3 | 1 |
| Critérios 4 e 5 | 9 |
| Critério 6 | 2, 6, 7 e 9 |
| Critério 9 | ADR e glossário já na `main`; guias pelo documentador das fases |

## Dúvidas e contradições, decididas

O responsável aprovou as quinze recomendações em 2026-12-22; valem como contrato para os planos das fases.

1. **O construtor do `SiGestaoDbContext`.** A especificação diz que o `SaveChanges` lê o `ContextoAuditoria` e o `TimeProvider`, mas não como lá chegam. **Recomendação:** um só parâmetro novo e obrigatório, o `ContextoAuditoria`, que recebe o `TimeProvider`. Obrigatório porque a Auditoria não se desliga (A7). É uma quebra para as distros, registada no `CHANGELOG.md`; ainda não há versão publicada. Alternativa: um parâmetro opcional, que deixaria gravar sem autor por esquecimento.
2. **Evento pendente e as gravações do Identity.** O `UtilizadorStore` recusa gravar com outras entidades pendentes, e o evento da redefinição tem de ir na mesma gravação. **Recomendação:** o store aceita também um `RegistoAuditoria` novo. O `GestorAcessos` e o `Numerador`, que exigem um contexto sem alterações, ficam como estão: o evento regista-se depois deles, na mesma transacção.
3. **O que sai do contexto numa gravação falhada.** A especificação fala dos «registos acrescentados»; não diz se os eventos pedidos pelo código contam. **Recomendação:** saem todos, automáticos e eventos; quem tenta de novo repete a operação, incluindo o evento, como as escritas actuais já fazem a cada tentativa.
4. **Alterações que o contexto não vê.** Quando o `UtilizadorStore` grava um utilizador que o contexto não segue, o valor original fica igual ao actual, e a comparação da secção 5 não encontra nada: não é só o «antes» que se perde, é o registo. Uma prova descartável confirmou-o. **Recomendação:** nesse caminho, o store lê a linha guardada e usa-a como valores originais, mantendo a `Versao` recebida para o conflito. Custa uma leitura num caminho raro.
5. **Gravar o evento antes de entregar os tokens.** O `PasswordSignInAsync` escreve a resposta antes de o endpoint poder gravar o evento. **Recomendação:** `CheckPasswordSignInAsync`, autor, evento, gravação e só depois `TypedResults.SignIn`, como as outras formas já fazem. Sem evento gravado não há entrada. Se o Identity refizer o hash nessa verificação, essa alteração fica sem autor, mas com a correlação da entrada.
6. **A falha grava-se em duas vezes.** O Identity grava a tentativa falhada antes de se saber se bloqueou. **Recomendação:** uma segunda gravação com o evento, sem o cancelamento do pedido, para que fechar a ligação não evite o registo. Se o processo parar entre as duas, perde-se o evento, não a contagem.
7. **Entradas e bloqueios que a tabela da secção 6 não prevê.** **Recomendação:** `Seguranca.Bloqueio` também em `eu/palavra-passe`, sem `FalhaEntrada`, porque não é uma entrada; `Seguranca.Entrada` na conta nova do `registo/concluir` e do `convites/aceitar`, porque devolvem tokens; nada nos tokens que `eu/*` volta a emitir, tal como no `renovar`. A criação da conta continua sem autor, como a especificação manda no registo público; só o evento da entrada o leva.
8. **Quando é que uma chave de acesso recusada identifica a conta.** A credencial não é secreta: quem a conhecer pode enviar asserções inválidas e encher a actividade da vítima. **Recomendação:** registar só depois de a assinatura ser válida (estado reutilizado, contador, conta inactiva). Alternativa: registar sempre que a credencial exista, o que mostra tentativas falsas mas deixa um anónimo escrever na tabela. A falta de sinal ao operador continua no issue [#146](https://github.com/SimansoftMZ/sigestao/issues/146).
9. **Os motivos da falha.** A especificação dá exemplos, não uma lista. **Recomendação:** códigos fechados: `PalavraPasseErrada`, `ContaInactiva`, `ContaBloqueada`, `SemPalavraPasse`, `EstadoReutilizado`, `ContadorRecusado` e `LoginRemovido`. Só aparecem na auditoria; a resposta HTTP não muda. A gravação torna estas falhas um pouco mais lentas do que as de um email desconhecido, o que já acontece hoje com a palavra-passe errada; aceita-se, com os limites por IP a travar a enumeração.
10. **Que IP se guarda.** «O mesmo que os limites usam» é, em IPv6, só o prefixo /64. **Recomendação:** o endereço completo de que os limites partem (`RemoteIpAddress`), com o IPv4 mapeado escrito como IPv4 e sem o identificador de zona do IPv6, para caber nos 45 caracteres.
11. **`X-Empresa` na rota da instalação.** Hoje as rotas do administrador da instalação aceitam o cabeçalho. **Recomendação:** uma exigência nova, «sem empresa», só nesta rota e verificada antes de ler o acesso, para o 400 não depender de a pessoa ter acesso àquela empresa. As outras rotas não mudam.
12. **Propriedades complexas e tipos sem escrita conhecida.** A especificação só fala de valores simples, mas o modelo aceita propriedades complexas. **Recomendação:** registá-las como `Complexo.Campo` e, num tipo que o escritor não conheça, dar excepção com o nome da propriedade. Assim, um módulo descobre-o no primeiro teste, em vez de perder o registo em silêncio.
13. **«Soma 1 à `Versao`» e o `ContadorSerie`.** O interceptor verifica que só se atribui a `Versao`, e não que o valor é `Versao + 1`. **Recomendação:** manter essa verificação, a mesma da `Serie`: a `Versao` nunca entra nos `Dados`, por isso nada escapa ao registo. O `ContadorSerie` fica fora da auditoria, mas continua a recusar qualquer escrita em lote (ADR 0018).
14. **O nome `Auditoria`.** A especificação chama `Auditoria` ao serviço, e as convenções prevêem a pasta `Core/Auditoria/`, com o namespace igual; uma classe com o nome do seu namespace obriga a qualificá-la em todo o lado. **Recomendação:** manter a pasta e chamar ao serviço `GestorAuditoria`, estático e com o contexto como primeiro parâmetro, como o `GestorAcessos`: `GestorAuditoria.Registar(contexto, accao, afectadoId, empresaId, dados)`.
15. **Login externo que muda de dono.** Reactivar um login removido noutra conta muda o `UtilizadorId` da linha (issue [#156](https://github.com/SimansoftMZ/sigestao/issues/156)). **Recomendação:** o afectado é o dono novo, e os `Dados` guardam o dono antes e depois. O histórico que o issue pedia fica na auditoria, mas o dono anterior não o vê na sua actividade.

## Interpretações

Aprovadas com o plano, em 2026-12-22.

1. **Enums** (por exemplo, `Convite.Estado`) saem nos `Dados` como número, porque é o valor que vai para a base.
2. **`Dados` de uma `ChaveAcesso`:** `ComCopia` e `UtilizadorVerificado` também se gravam em cada entrada, mas só dão registo quando mudam, o que é raro e interessa saber.
3. **`PerfilPermissao`** é uma entidade: mudar as permissões de um perfil dá um registo por permissão acrescentada ou retirada, quando o contexto segue as linhas. A cascata da base ao apagar o perfil não dá registos, como a especificação diz.
4. **Cada fase acrescenta a sua documentação**, e não um pull request de guias no fim.

## Riscos

- **O que já está provado.** Uma prova descartável de 2026-12-22 (EF Core 11.0.0, SQL Server e Npgsql, com `ToQueryString()` e sem ligação à base) mostrou que as anotações próprias se lêem no modelo em execução, que o interceptor as consulta pelo contexto, que as propriedades complexas indicam o que mudou e que a condição do cursor com `Guid` se traduz nos dois provedores. Falta prová-lo contra bases reais (fases 2, 3 e 8).
- **AOT.** A captura lê valores pelo `ChangeTracker` e pelos conversores, em `object`. Com um aviso `IL2xxx` ou `IL3xxx`, a fase pára e volta ao responsável, sem supressões.
- **Trabalho em curso nos mesmos ficheiros.** A robustez da autenticação, noutra sessão, pode tocar no `UtilizadorStore` e nos endpoints das fases 5 a 7. Por isso integra-se antes delas; as fases 1 a 4 não esperam. O issue [#157](https://github.com/SimansoftMZ/sigestao/issues/157) (um `LoginExterno` sujo que fica no contexto depois de um conflito) interessa à fase 7: gravar um evento nesse contexto gravaria também o login. Se não estiver fechado até lá, a fase limpa o contexto antes.
- **Tempo do CI.** Cada gravação passa a fazer mais inserções em todos os testes. Se a fase 2 aumentar de forma notória o tempo actual, o plano diz como o reduzir.
- **Tamanho.** A fase 2 é a de maior risco, e a 3 e a 7 as de mais ficheiros. Se um plano não couber num `/fluxo`, divide-se antes de começar (na 7, a chave de acesso de um lado, o fornecedor, o registo e o convite do outro) e o responsável é avisado.
- **Nova tentativa e autor.** As operações com estratégia de execução repetem-se por inteiro. Nas contas novas, o `AutorId` tem de voltar a nulo no início de cada tentativa; a fase 7 prova-o com uma falha no commit.
