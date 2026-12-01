# siGestão — Auditoria (Fase 1, sub-projecto 4): desenho

- **Estado:** aprovada pelo responsável em 2026-12-01
- **Data:** 2026-12-01
- **Âmbito:** sub-projecto 4 da Fase 1, previsto na secção 2 da [especificação da plataforma](2026-11-30-plataforma-design.md), no repositório `sigestao`
- **Depende de:** sub-projectos 1, «Dados e distro», e 3, «Identidade e acessos», com o 3b e o 3c

## 1. Objectivo

Saber quem fez o quê, quando e de onde: cada criação, alteração e eliminação de dados, em qualquer módulo, e os eventos de segurança que não alteram dados, como as entradas e as falhas de entrada. Cumpre o que o ADR 0019 pediu: cada redefinição de palavra-passe fica registada.

## 2. Âmbito

### Dentro

- Registo automático de cada criação, alteração e eliminação gravada pelo `SaveChanges`, em qualquer entidade de qualquer módulo, com os valores antes e depois.
- Eventos de segurança: entradas, falhas de entrada em contas conhecidas, bloqueios, redefinições de palavra-passe e recuperações por email.
- Consulta pela empresa (permissão nova `Auditoria.Consultar`), pelo administrador da instalação (registos sem empresa) e pelo próprio utilizador (actividade da sua conta).
- Migração `Auditoria`, ADR 0024, glossário e `ROADMAP.md`.

### Fora

- Registar leituras (quem viu o quê).
- Limpeza e retenção configurável.
- Cadeia de hashes ou assinatura dos registos.
- Exportação dos registos e alertas.

## 3. Decisões

| ID | Tema | Decisão | ADR |
|---|---|---|---|
| A1 | Âmbito | Alterações automáticas a todas as entidades, mais eventos de segurança. | 0024 |
| A2 | Onde | Na base da instalação, gravados na mesma transacção da alteração. | 0024 |
| A3 | Integridade | Só acrescentar: nada altera nem apaga um registo, nem o `SaveChanges` nem as escritas em lote. | 0024 |
| A4 | Retenção | Sem prazo nesta fase. | 0024 |
| A5 | Valores | Antes e depois. Os campos marcados como ocultos aparecem só como alterados; os marcados como fora da auditoria não aparecem. | 0024 |
| A6 | Forma | Uma linha `RegistoAuditoria` por entidade alterada ou por evento, com os dados num JSON em texto livre. | 0024 |
| A7 | Sempre ligada | Não há configuração nem modo que suspenda a Auditoria, nem para o semeador nem para os comandos. | 0024 |
| A8 | Escritas em lote | Numa entidade auditada, só se aceita o `ExecuteUpdate` que soma 1 à `Versao` (bloqueio); outro `ExecuteUpdate` e qualquer `ExecuteDelete` são recusados, porque escapariam ao registo. | 0024 |
| A9 | Consulta | A empresa, com `Auditoria.Consultar`, vê os seus registos; o administrador da instalação vê os registos sem empresa, e não os das empresas (I6 do sub-projecto 3); cada utilizador vê a actividade da sua conta. | 0024 |

## 4. Modelo de dados

### `RegistoAuditoria : Entidade`

Tabela `RegistoAuditoria`. Não é entidade de empresa: os registos da instalação não têm empresa.

| Coluna | Tipo | Regra |
|---|---|---|
| `Momento` | `DateTime` | UTC, pelo `TimeProvider`; igual em todos os registos de uma gravação |
| `EmpresaId` | `Guid?` | Empresa a que o registo pertence; nulo nos registos da instalação |
| `AutorId` | `Guid?` | Utilizador que fez a acção; nulo nas acções anónimas (registo público, recuperação, falha de entrada) e do sistema |
| `AfectadoId` | `Guid?` | Utilizador cuja conta a acção toca (ver abaixo) |
| `Origem` | `string(20)` | `Api`, `Comando` ou `Sistema` |
| `Ip` | `string(45)`, nulo | O IP do pedido, o mesmo que os limites do sub-projecto 3b usam |
| `Correlacao` | `Guid` | Comum aos registos do mesmo pedido HTTP ou comando |
| `Accao` | `string(100)` | Numa alteração de dados: `Criacao`, `Alteracao` ou `Eliminacao`. Num evento: um código `Area.Evento`, por exemplo `Seguranca.Entrada` |
| `Entidade` | `string(100)`, nulo | Nome da entidade alterada, igual ao da tabela e por isso único no modelo (D5 da plataforma) |
| `EntidadeId` | `Guid?` | `Id` da entidade alterada |
| `Dados` | `TextoLivre` | JSON com os campos alterados ou com os dados do evento |

- Índices: `(EmpresaId, Momento)` com o nome `IX_RegAud_Empresa_Momento`; `(AfectadoId, Momento)` com o nome `IX_RegAud_Afectado_Momento`; `(EntidadeId)` com o nome `IX_RegAud_Entidade`, para o histórico de uma entidade. Os nomes por omissão passariam os 30 caracteres (ADR 0004).
- Sem chaves estrangeiras: a auditoria não depende das tabelas que regista, e nenhuma regra de integridade impede gravar um registo.
- A `Versao` herdada fica sempre 1.

### Empresa e utilizador afectado

- **Empresa do registo:** uma entidade de empresa dá o seu `EmpresaId`; a própria `Empresa` dá o seu `Id`, para a empresa ver quem a criou e alterou; as entidades globais (`Utilizador`, `ChaveAcesso`, `LoginExterno`) ficam sem empresa; um evento recebe a empresa que o código lhe dá (secção 6).
- **Utilizador afectado:** num `Utilizador`, o seu `Id`; noutras entidades, a propriedade que a configuração marca com `.AfectaUtilizador()`. A base marca o `UtilizadorId` de `ChaveAcesso`, `LoginExterno` e `Acesso`.

### Visibilidade

O `RegistoAuditoria` tem o filtro «Empresa», `EmpresaId == contexto.EmpresaActualId`, com a semântica de nulos do C#:

- com empresa activa, vêem-se só os registos dessa empresa;
- sem empresa activa, vêem-se só os registos sem empresa.

É diferente das entidades de empresa, que sem empresa activa não mostram nada (ADR 0015). O EF Core 11 traduz o filtro para `EmpresaId IS NULL` quando não há empresa activa e para `EmpresaId = @p` quando há, nos dois SGBD (secção 12). As regras do ADR 0015 sobre ignorar o filtro aplicam-se.

### Formato de `Dados`

Escreve-se com o `Utf8JsonWriter`, sem reflexão.

| Acção | Exemplo |
|---|---|
| Criação | `{"Nome":{"depois":"A"}}` |
| Alteração | `{"Nome":{"antes":"A","depois":"B"},"HashPalavraPasse":{"oculto":true}}` |
| Eliminação | `{"Nome":{"antes":"A"}}` |
| Evento | Os dados do evento, por exemplo `{"forma":"ChaveAcesso"}` |

- Os valores são os que vão para a base, depois do conversor do EF, por isso são sempre de tipos simples: texto, número, booleano, `Guid`, data. As datas escrevem-se em ISO 8601 (UTC nos `DateTime`).
- Um valor `byte[]` aparece sempre como `{"oculto":true}`.

## 5. Captura automática

### No `SaveChanges`

O `SaveChanges` do `SiGestaoDbContext`, depois das regras de isolamento (ADR 0015) e antes de gravar:

1. Para cada entidade auditada criada, alterada ou eliminada, acrescenta um `RegistoAuditoria` ao contexto, que vai no mesmo comando e na mesma transacção.
   - **Criação:** todos os campos auditados, com o valor «depois».
   - **Alteração:** os campos alterados cujo valor original difere do actual. Se só mudaram campos fora da auditoria, não há registo.
   - **Eliminação:** todos os campos auditados, com o valor «antes».
   - `Id`, `Versao` e `EmpresaId` nunca entram nos `Dados`: estão nas colunas do registo ou nada dizem.
2. Os eventos registados no contexto (secção 6) gravam-se na mesma gravação.
3. Se a gravação falhar (conflito de `Versao`, regra de isolamento, excepção da base), os registos acrescentados saem do `ChangeTracker`, e uma nova tentativa não os duplica.
4. Se a transacção for revertida, os registos desaparecem com ela.

### Marcas no modelo

Anotações do EF, postas na configuração de cada entidade:

| Marca | Onde | Efeito |
|---|---|---|
| `.ForaDaAuditoria()` | Entidade | A entidade não gera registos |
| `.ForaDaAuditoria()` | Propriedade | O campo não aparece; alterar só campos assim não gera registo |
| `.OcultoNaAuditoria()` | Propriedade | O campo aparece como `{"oculto":true}`, sem valor |
| `.AfectaUtilizador()` | Propriedade | O valor vai para o `AfectadoId` |

A base marca:

- **Entidades fora da auditoria:** `RegistoAuditoria`; `ContadorSerie`, que muda em cada documento e cujo número já fica no documento.
- **Campos fora da auditoria**, que mudam em cada entrada e ficam cobertos pelos eventos da secção 6: `Utilizador.TentativasFalhadas` e `BloqueadoAte`; `ChaveAcesso.Contador` e `UltimaUtilizacaoEm`; `LoginExterno.UltimaUtilizacaoEm`.
- **Campos ocultos:** `Utilizador.HashPalavraPasse` e `CarimboSeguranca`. As colunas `byte[]` (chaves, credenciais, atestações) já saem ocultas.

### Só acrescentar (A3)

- O `SaveChanges` recusa um `RegistoAuditoria` alterado ou eliminado.
- O interceptor de escritas em lote (ADR 0015) recusa `ExecuteUpdate` e `ExecuteDelete` sobre `RegistoAuditoria`.

### Escritas em lote (A8)

O mesmo interceptor, numa entidade auditada, só aceita o `ExecuteUpdate` que altera apenas a `Versao`, e recusa antes de ir à base qualquer outro `ExecuteUpdate` e qualquer `ExecuteDelete`. Os bloqueios previstos são todos desses: a série do numerador (sub-projecto 2), o perfil Administrador, que o 3b também usa para os convites, e os administradores da instalação (3), e o utilizador ao retirar formas de entrar (3c). As entidades fora da auditoria seguem só as regras dos ADR 0015 e 0018.

O único `ExecuteUpdate` previsto que mudava outro campo era o cancelamento dos convites pendentes quando se dá um acesso (3b), que passava o `Estado` a `Cancelado`. Esta especificação revê-o: depois do bloqueio do perfil Administrador, a operação lê os convites pendentes (no máximo um por empresa e email) e cancela-os pelo `SaveChanges`, na mesma transacção, e cada cancelamento fica registado. O bloqueio já serializa as operações que dão acessos e criam convites; um conflito de `Versao` com outra operação responde 409, como as restantes.

### Limites

- **Cascatas feitas pela base:** as linhas que a base apaga em cascata e que o contexto não segue (por exemplo, as `PerfilPermissao` de um perfil apagado) não têm registo próprio; fica o registo do pai, com os seus campos.
- **Entidades anexadas sem consulta:** o «antes» é o valor anexado, não o que estava na base. Os módulos já lêem antes de alterar, por causa da `Versao`; o `guardiao-dados` passa a verificá-lo.

## 6. Contexto e eventos de segurança

### `ContextoAuditoria`

Serviço do `Core`, com âmbito por pedido, que o `SaveChanges` lê: `AutorId`, `Ip`, `Origem` (por omissão `Sistema`) e `Correlacao` (`Guid` v7, criado com o âmbito).

- O middleware do `Api` preenche `Origem = Api` e o `Ip` em todos os pedidos e, depois de ler o utilizador (secção 7 da especificação da identidade), o `AutorId`. Nos endpoints anónimos o `AutorId` fica nulo.
- Os endpoints de entrada, que são anónimos, preenchem o `AutorId` com o utilizador logo que validam a credencial, antes de gravar. Assim, o `Seguranca.Entrada` e as alterações gravadas com ele, como o `LoginExterno` criado pela associação automática do 3c, ficam com esse autor. Numa falha, o autor fica nulo.
- Os comandos do host (`criar-administrador`, `semear`, `migrar`) preenchem `Origem = Comando`, sem autor.
- **Âmbitos novos no mesmo pedido ou comando.** Quem abre um âmbito novo para gravar com outra empresa activa (ADR 0015) copia para o `ContextoAuditoria` desse âmbito o `AutorId`, o `Ip`, a `Origem` e a `Correlacao` do âmbito de origem, antes de qualquer gravação, com `ContextoAuditoria.CopiarDe(origem)`. Assim é na criação de uma empresa (sub-projecto 3), na conclusão do registo e na aceitação de um convite (3b) e no semeador. O `CopiarDe` dá excepção se o âmbito novo já tiver gravado.

### Registar um evento

`Auditoria.Registar(accao, afectadoId, empresaId, dados)`, serviço do `Core`, acrescenta o registo ao contexto, que o grava na gravação seguinte, na transacção da operação. Os endpoints de entrada gravam sempre, também quando a entrada falha sem outra alteração.

| Código | Quando | Afectado | Empresa | Dados |
|---|---|---|---|---|
| `Seguranca.Entrada` | Entrada com sucesso, por qualquer forma | O utilizador, que é também o autor | — | Forma de entrar (`PalavraPasse`, `ChaveAcesso`, `Externo`) e fornecedor |
| `Seguranca.FalhaEntrada` | Falha numa conta identificada: palavra-passe errada; conta inactiva, bloqueada ou sem palavra-passe; passkey recusada (por exemplo, pelo contador); login externo removido | A conta | — | Forma e motivo |
| `Seguranca.Bloqueio` | A 5.ª falha bloqueia a conta | A conta | — | Fim do bloqueio |
| `Seguranca.PalavraPasseRedefinida` | Redefinição pelo IT (`PUT /v1/seguranca/acessos/{id}/palavra-passe`) ou pelo administrador da instalação (`PUT /v1/seguranca/utilizadores/{id}/palavra-passe`) | O utilizador | A do pedido, na do IT; nenhuma, na do administrador da instalação | — |
| `Seguranca.RecuperacaoConcluida` | Recuperação por email concluída (3b) | O utilizador | — | — |

- **Falhas em contas desconhecidas** (email inexistente, credencial desconhecida, login externo por associar) não se registam: já contam nos limites do 3b, e registá-las deixaria quem ataca encher a tabela.
- **Renovar os tokens** não se regista: não é uma entrada (P9 do 3c).
- **A redefinição tem evento próprio** porque a alteração automática do `Utilizador`, que é global, fica sem empresa. O evento põe o registo na empresa onde o IT agiu, e a empresa vê quem redefiniu a palavra-passe de quem. O utilizador vê na sua actividade (secção 7), que só tem registos sem empresa, a alteração automática do `Utilizador`, com o IT como autor; o evento da redefinição pelo IT fica só na empresa. O evento da redefinição pelo administrador da instalação, que não tem empresa, aparece também na actividade.
- Um evento nunca leva palavras-passe, tokens, nonces, estados de passkey nem chaves de fornecedor.
- Os códigos têm a forma `Area.Evento`, como as permissões. Um módulo regista eventos próprios com o mesmo serviço; não há catálogo, e a API devolve o código.

## 7. Consulta

| Rota | Exige | Devolve |
|---|---|---|
| `GET /v1/seguranca/auditoria` | `Auditoria.Consultar` (empresa) | Os registos da empresa actual |
| `GET /v1/seguranca/auditoria/instalacao` | Administrador da instalação | Os registos sem empresa |
| `GET /v1/seguranca/eu/actividade` | Autenticação | Os registos sem empresa cujo afectado é o próprio: entradas, falhas, bloqueios, alterações à conta, às passkeys e aos logins externos, redefinições e recuperações |

- **Permissão nova** da base: `Auditoria.Consultar`, «Consultar os registos de auditoria da empresa». O perfil Administrador tem-na, como tem todas.
- **Filtros opcionais:** `de`, `ate`, `autor`, `afectado`, `accao`, `entidade` e `entidadeId`; em `eu/actividade`, só `de` e `ate`.
- **Ordem e páginas:** do mais recente para o mais antigo, por `Momento` e depois por `Id`. Paginação por cursor: a resposta traz os registos e o `cursor` da página seguinte; `limite` de 50 por omissão e no máximo 100. Não se ordena só pelo `Id` porque o SQL Server não ordena um `uniqueidentifier` pela ordem do tempo, mesmo num Guid v7.
- **Cada registo traz:** `id`, `momento`, `origem`, `ip`, `correlacao`, `accao`, `entidade`, `entidadeId`, `autor` e `afectado` (cada um com `id` e nome, lidos do `Utilizador`) e `dados`, como objecto JSON (`JsonElement`, que o gerador de JSON suporta).
- **Leitura:** sempre com `AsNoTracking`. As duas primeiras rotas usam o filtro «Empresa» da secção 4; a rota da instalação não aceita `X-Empresa` (400). `eu/actividade` lê os registos sem empresa mesmo que o pedido traga `X-Empresa`, porque a actividade de uma conta é da instalação.
- **O administrador da instalação** vê, pela sua rota, só os registos sem empresa. Para ver os de uma empresa, precisa de acesso a ela e da permissão, como qualquer pessoa.
- A documentação obrigatória (I14 do sub-projecto 3) aplica-se: resumo, descrição, etiqueta e respostas no OpenAPI.

## 8. Projectos, distro e testes

### Projectos

| Projecto | O que recebe |
|---|---|
| `Core` | `RegistoAuditoria`, `ContextoAuditoria`, `Auditoria`, as marcas, a captura no `SaveChanges`, as regras novas do interceptor e a permissão `Auditoria.Consultar` |
| `Api` | Preenchimento do contexto no middleware, eventos nos endpoints de entrada, de redefinição e de recuperação, e as rotas da secção 7 |
| `Api.Contracts` | DTO do registo e da página de registos |
| `Comunidade` | Migração `Auditoria` nos dois projectos de migrações; `Origem = Comando` nos comandos |

Sem dependências novas.

### Distro Comunidade

- Migração `Auditoria`, em cada provedor: tabela `RegistoAuditoria`.
- O cenário `Demonstracao` passa a ter registos, porque a Auditoria não se desliga (A7).

### Testes

| Projecto | Tipo | O que prova |
|---|---|---|
| `Core.Tests` | Integração, nos dois SGBD | Criação, alteração e eliminação geram registos com os valores certos; alterar só a `Versao` não gera registo; campo oculto sem valor; campo fora da auditoria não aparece; alterar só campos fora não gera registo; entidade fora da auditoria não gera registo; `byte[]` oculto; a `Empresa` criada ou alterada leva o seu `Id`; o `AfectadoId` vem da marca; gravação falhada por conflito de `Versao` não deixa registos e a nova tentativa não os duplica; transacção revertida não deixa registos; `RegistoAuditoria` alterado ou eliminado recusado, e `ExecuteUpdate` e `ExecuteDelete` sobre ele também; em entidade auditada, `ExecuteUpdate` de outro campo e `ExecuteDelete` recusados antes de ir à base, e o bloqueio da `Versao` passa; filtro com empresa activa só mostra os registos dela, e sem empresa só os sem empresa; os registos de uma gravação têm o mesmo `Momento` e a mesma `Correlacao`; um âmbito novo com `CopiarDe` grava com o autor, o IP, a origem e a correlação do de origem, e `CopiarDe` depois de gravar dá excepção |
| `Api.Tests` | Integração, nos dois SGBD | Cada forma de entrar regista `Seguranca.Entrada`, com o IP e o próprio utilizador como autor; o `LoginExterno` criado pela associação automática fica com o mesmo autor; dar um acesso regista o cancelamento do convite pendente; falha numa conta conhecida regista `Seguranca.FalhaEntrada`, numa desconhecida não regista nada; a 5.ª falha regista `Seguranca.Bloqueio`; renovar não regista; a redefinição pelo IT regista o evento na empresa do pedido e a alteração sem empresa, que o utilizador vê em `eu/actividade`; a do administrador da instalação regista o evento sem empresa; a recuperação regista `Seguranca.RecuperacaoConcluida`; a criação de uma empresa e a aceitação de um convite gravam os registos do âmbito novo com o autor, o IP e a correlação do pedido; consulta sem a permissão dá 403; os registos de outra empresa nunca aparecem; o administrador da instalação vê só os registos sem empresa, e `X-Empresa` na sua rota dá 400; filtros e cursor; nenhum hash, carimbo, token ou nonce aparece nos `Dados` |
| `Comunidade.Tests` | Integração, nos dois SGBD | A migração `Auditoria` aplica-se; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações; as rotas novas estão documentadas no OpenAPI |

## 9. Documentação

**Neste pull request:** esta especificação; ADR 0024 (auditoria); glossário com os termos novos; `ROADMAP.md`; e, na especificação do 3b, o cancelamento dos convites pendentes pelo `SaveChanges` (secção 5).

**Na implementação** (etapa do `documentador`):

- `docs/guias/api.md`: as rotas de consulta e os eventos;
- `docs/guias/criar-uma-distro.md`: as marcas `.ForaDaAuditoria()`, `.OcultoNaAuditoria()` e `.AfectaUtilizador()` para os módulos da distro;
- `docs/guias/convencoes.md`: a regra das escritas em lote (A8);
- `docs/guias/testes.md`: como verificar os registos nos testes de um módulo;
- o agente `guardiao-dados`: verificar que nenhum módulo altera entidades anexadas sem as ler.

## 10. Critérios de aceitação

1. `dotnet build` passa com avisos como erros, sem supressões de avisos `IL2xxx` ou `IL3xxx`.
2. Existem testes, verdes nos dois SGBD, para cada linha de `Core.Tests` e de `Api.Tests` da secção 8.
3. A migração `Auditoria` aplica-se em PostgreSQL 19 e em SQL Server 2025; `HasPendingModelChanges()` é falso e o `VerificadorModelo` não encontra violações.
4. No cenário `Demonstracao`, alterar o nome de uma empresa cria um registo com o nome antes e depois, que quem tem `Auditoria.Consultar` nessa empresa vê, e que não aparece noutra empresa nem na rota da instalação.
5. Uma redefinição pelo IT aparece na auditoria da empresa e na actividade do utilizador; uma entrada aparece na actividade do utilizador.
6. Nenhum segredo (hash, carimbo, token, nonce, chave) aparece nos `Dados` nem nos logs capturados pelos testes.
7. Não há dependências novas.
8. `dotnet format --verify-no-changes` passa.
9. O ADR 0024 está aceite; o glossário tem os termos novos; os guias da secção 9 estão actualizados.
10. Nenhuma definição do repositório no GitHub foi alterada e nenhum pacote foi publicado.

## 11. Riscos

| Risco | Mitigação |
|---|---|
| A tabela cresce sem limite | Índices para as consultas; um comando de limpeza com idade mínima entra quando uma instalação real o pedir |
| Quem administra a base pode alterar ou apagar registos | Fora do alcance da aplicação; uma cadeia de hashes guardada na mesma base seria recalculável por essa pessoa |
| Os dados pessoais (nomes, emails, NUIT) ficam nos registos para sempre | A rever quando uma lei de protecção de dados o exigir; só quem tem `Auditoria.Consultar` lê os registos da empresa |
| Cada gravação faz mais inserções | Uma linha por entidade alterada, no mesmo comando; mede-se no primeiro módulo vertical (Fase 2) |
| Cascatas feitas pela base e entidades anexadas sem consulta | Secção 5 |
| Falhas de entrada em massa contra uma conta conhecida enchem a tabela | Os limites do 3b travam cada IP em cerca de 480 falhas por dia; um ataque distribuído fica registado, o que também serve |
| A regra A8 impede actualizações em massa | O módulo lê e grava pelo `SaveChanges`, ou marca a entidade como fora da auditoria, o que fica visível na revisão |

## 12. Evidência

Prova descartável de 2026-12-01, Windows 11 ARM64, SDK 11.0.100, EF Core 11.0.0 com `Microsoft.EntityFrameworkCore.SqlServer` 11.0.0 e `Npgsql.EntityFrameworkCore.PostgreSQL` 11.0.0, com `ToQueryString()`, sem ligação à base:

| Construção | SQL Server | PostgreSQL |
|---|---|---|
| Filtro `r.EmpresaId == EmpresaActualId`, com `Guid?` nulo | `WHERE [r].[EmpresaId] IS NULL` | `WHERE r."EmpresaId" IS NULL` |
| O mesmo filtro, com uma empresa | `WHERE [r].[EmpresaId] = @ef_filter__EmpresaActualId` | `WHERE r."EmpresaId" = @ef_filter__EmpresaActualId` |
| `OrderByDescending(Momento).ThenByDescending(Id).Take(5)` | `ORDER BY [r].[Momento] DESC, [r].[Id] DESC` com `TOP(@p)` | `ORDER BY r."Momento" DESC, r."Id" DESC` com `LIMIT @p` |

O interceptor de escritas em lote vê o `ExecuteUpdate` e o `ExecuteDelete` antes de ir à base e distingue as propriedades atribuídas (secção 14 da especificação da plataforma); a numeração já usa a mesma verificação para aceitar só o `ExecuteUpdate` da `Versao` na `Serie` (ADR 0018).
