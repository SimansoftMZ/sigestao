# Fase 5 da Auditoria — `auditoria-eventos`

Fase 5 do [índice](2026-12-22-auditoria.md) (dúvidas 2, 3 e 14); secção 6 da [especificação](../especificacoes/2026-12-01-auditoria-design.md), com os ADR 0015, 0019 e 0024. Branch `feat/auditoria-eventos`, a partir da `main` em `4d6eb19`.

## Objectivo

Um serviço do `Core` regista eventos que se gravam com a alteração a que pertencem, e as redefinições e recuperações de palavra-passe passam a deixar o seu. **Fora:** `Entrada`, `FalhaEntrada`, `Bloqueio` e o autor nas entradas (fases 6 e 7), consulta (8) e actividade (9). Sem migração, sem pacotes e sem mudança nas respostas HTTP.

## Critérios de aceitação

1. `dotnet build` sem avisos nem supressões `IL`; `dotnet format --verify-no-changes` passa; `git diff origin/main -- Directory.Packages.props '*Migrations*'` sai vazio; `HasPendingModelChanges_ModeloDaComunidade_Falso` continua verde.
2. Os testes abaixo passam em todos os `Sgbds`; nenhum teste actual perde ou muda uma asserção.
3. Uma redefinição aceite deixa um só `Seguranca.PalavraPasseRedefinida` (na empresa do pedido pelo IT; sem empresa pelo administrador da instalação, mesmo com `X-Empresa`), e uma recuperação aceite um só `Seguranca.RecuperacaoConcluida`, sem autor nem empresa. O evento tem a correlação e o `Momento` da `Alteracao` do `Utilizador`, e `Dados` igual a `{}`.
4. Uma operação recusada não deixa evento nem alteração por gravar no contexto do pedido; a gravação repetida pela estratégia deixa um só evento.

## Desenho

- **Serviço.** `GestorAuditoria.Registar(SiGestaoDbContext contexto, string accao, Guid? afectadoId, Guid? empresaId, params (string Nome, object? Valor)[] dados)`, público e estático. Valida, escreve os `Dados` com o `EscritorDados.EscreverValor` e só depois acrescenta o registo: uma recusa não deixa nada pendente. Lê o autor, o IP e a correlação do `ContextoAuditoria` nesse momento, por uma propriedade `internal` nova do contexto; `Entidade` e `EntidadeId` ficam nulos.
- **Recusas do serviço.** Código fora da forma `Area.Evento` (secção 6), com o `Permissao.CodigoValido`, que passa a `internal`: `ArgumentException`. Assim nenhum módulo imita `Criacao`. Tipo sem escrita, incluindo `byte[]`: `NotSupportedException`, sem o valor. Empresa que não é a activa: `InvalidOperationException` (proposta 1).
- **Empresa, captura e isolamento.** As fases 1 e 2 servem como estão: o `Preparar` já dá a `Versao` 1 a um registo novo, a captura salta-o pela marca, e a regra da empresa só vale para `EntidadeDeEmpresa`. Na mesma gravação cabem o evento com empresa e a alteração do `Utilizador` sem ela. O `RedefinirAsync` partilhado recebe `Guid? empresaId`: `contexto.EmpresaActualId` na rota do IT e nulo na do administrador, que aceita `X-Empresa` e por isso não pode usar a empresa activa.
- **`Momento` comum** (secção 4). Com um evento pendente, a captura e o `Registar` seguinte usam o `Momento` dele; sem nenhum, o relógio. É um só método, na `CapturaAuditoria`. Escrever por cima do valor na gravação obrigaria a mudar o `Ler_RegistoGravado_DevolveCampos`.
- **Caminho do Identity.** O `ExigirSoOUtilizador` aceita um `RegistoAuditoria` em `Added` (dúvida 2). O `UpdateSecurityStampAsync` e o `ResetPasswordAsync` fazem um só `SaveChanges`, no `UpdateAsync` do store, e o evento vai nele. Regista-se antes dessa chamada: no `RedefinirAsync` partilhado, depois das validações; na recuperação, antes de o Identity conferir o token, porque ele confere e grava na mesma chamada. A estratégia repete dentro do `SaveChanges`, com as mesmas entradas e o mesmo `Id` do evento, sem voltar ao `Preparar`.
- **Operação recusada.** Em conflito de `Versao` ou erro da base, o `LargarRegistos` já tira o evento. Quando o Identity recusa sem gravar (token, palavra-passe curta, email inválido), ficariam pendentes o evento e, já hoje, o `Utilizador` alterado, desbloqueado em memória. Os dois endpoints passam a fazer `contexto.ChangeTracker.Clear()` em qualquer resultado falhado, como outros já fazem.

## Testes a escrever

**Apoio novo:** `Api.Tests/GravarNoFim.cs`, um `IStartupFilter` registado pelo `configurar`, que chama o `SaveChangesAsync` do contexto do pedido depois do endpoint. É a «operação seguinte do mesmo pedido». Reutilizam-se `LerRegistosAsync`, `AntesDeGravar`, `FalhaNoCommit` e `BloquearAsync`, sem bases novas. Todos em `Sgbds.Todos` ou `Sgbds.Com`. **Guardas que ficam iguais:** `Store_OutraAlteracaoPendente_LancaENaoGrava`, `UpdateAsync_ChaveDeOutroUtilizadorPendente_Lanca` e `UpdateAsync_LoginDeOutroUtilizadorPendente_Lanca`.

| Ficheiro e teste | Entrada | Resultado | Hoje falha porque |
|---|---|---|---|
| `Core.Tests/Auditoria/CapturaAuditoriaPersistenciaTests.cs`: `Registar_ComAlteracao_GravaNaMesmaGravacao` | Empresa A activa, `RelogioQueAvanca`, um `Utilizador` alterado e dois eventos: um de A com texto, número e nulo, outro sem empresa nem dados | Três registos com o mesmo `Momento`, autor e correlação; só o primeiro evento tem empresa (A); `Dados` exactos e `{}` | `GestorAuditoria` não existe (não compila), como nos dois seguintes |
| O mesmo: `Registar_GravacaoFalhadaOuRevertida_SemEvento` | Conflito de `Versao`; transacção revertida | O evento sai do contexto e a gravação seguinte não o leva; registado de novo, fica um só | Idem |
| O mesmo: `Registar_Invalido_LancaSemAcrescentar` | `Criacao`, `seguranca.Prova`, `A.B.C`; empresa B com A activa; empresa sem nenhuma activa; `byte[]` | A excepção de cada caso; nada pendente | Idem |
| `Api.Tests/Seguranca/UtilizadorStoreTests.cs`: `Store_EventoPendente_GravaComOUtilizador` | `CasosGravacao`, com um `RegistoAuditoria` novo no contexto | Gravam-se os dois | O store recusa o evento |
| `RedefinicaoTests.cs`: `RedefinirPalavraPasse_PeloIT_EventoNaEmpresaEAlteracaoSemEmpresa` | `PUT acessos/{id}/palavra-passe`, com IP | Dois registos na correlação, com o IT como autor, o alvo como afectado e o IP; nenhum `Dados` tem a palavra-passe, o hash ou o carimbo, antigos ou novos | Não há evento |
| `UtilizadoresTests.cs`: `RedefinirPalavraPasse_PeloAdministradorInstalacao_EventoSemEmpresa` | Sem e com `X-Empresa` | Evento e alteração sem empresa, com o autor | Não há evento |
| O mesmo: `RedefinirPalavraPasse_RecusadaPeloIdentity_NadaPorGravar` | Alvo com email sem `@`, posto por `AlterarNaBaseAsync`; `GravarNoFim` | 400; hash, carimbo e `Versao` iguais; sem evento | A gravação seguinte leva a palavra-passe recusada |
| `CorridasTests.cs`: `RedefinirPalavraPasse_VersaoAlteradaEntretanto_Responde409` (a mais) | O actual, e depois o mesmo pedido | Sem evento depois do 409; 200 e um só evento na repetição | Não há evento |
| `RecuperacaoTests.cs`: `Redefinir_TokenDoLink_RegistaIpSemAutor` (a mais) | O actual | Um `RecuperacaoConcluida` do utilizador, com o IP e a correlação da alteração, sem autor nem empresa | Não há evento |
| O mesmo: `Redefinir_Recusada_NadaPorGravar` | Conta bloqueada e `GravarNoFim`; token alterado, palavra-passe curta e conflito (`AntesDeGravar`); depois, o pedido válido | 400, 400 e 409; a conta continua bloqueada e sem evento; o válido dá 204 e um só evento | A gravação seguinte desbloqueia a conta; no conflito, não há evento |
| O mesmo: `Redefinir_RepeticaoDepoisDoCommitFalhado_UmSoEvento` | `repeticao: true` e `FalhaNoCommit` | 204, `Armada` falso, um evento e uma alteração | Não há evento |

## Ficheiros a tocar

- **`Core`:** `Auditoria/GestorAuditoria.cs` (novo); `Auditoria/CapturaAuditoria.cs` (`Momento` comum); `Dados/SiGestaoDbContext.cs` (propriedade `internal ContextoAuditoria`, no lugar do campo); `Identidade/Permissao.cs` (`CodigoValido` a `internal`).
- **`Api/Seguranca`:** `UtilizadorStore.cs` (a condição e o comentário); `UtilizadoresEndpoints.cs` (`RedefinirAsync` recebe o contexto e a empresa, regista e limpa na falha); `AcessosEndpoints.cs` (passa-os); `AutenticacaoEndpoints.cs` (`RedefinirAsync` injecta o contexto, regista e limpa na falha).

## Riscos

- **Regressão:** o `Clear` larga também o autor lido pelo `GetUserAsync`; nada o usa depois da falha. Um `GestorAcessos` ou `Numerador` chamado com um evento pendente recusa: regista-se depois deles (dúvida 2). Nas fases 6 e 7, o `AutorId` e o `CopiarDe` vêm antes do `Registar`, que copia os valores.
- **Concorrência:** se a base confirmar e a resposta se perder, a repetição dá 409 com a redefinição já feita, como hoje; o evento fica gravado uma vez.
- **Segurança, portabilidade e AOT:** o serviço não reconhece um segredo passado como texto por um módulo; fica no comentário XML, no guia e na revisão. Só há mais um `INSERT` na mesma gravação, com `switch` por tipo e `Utf8JsonWriter`, sem reflexão.

## Etapas condicionais

**Revisão de dados: não:** não toca no modelo nem em migrações. **Documentação: sim:** `api.md` (os dois eventos), `criar-uma-distro.md` (eventos de um módulo: ordem, recusas, sem segredos, repetir depois de uma falha), `testes.md` (`GravarNoFim`), `glossario.md` (evento) e `CHANGELOG.md` (tipo público novo).

## Propostas a decidir

1. **Evento de uma empresa que não é a activa.** A especificação diz que o evento recebe a empresa que o código lhe dá, e não prevê o engano. **Recomendação:** recusar; nulo passa sempre. É a regra de escrita do ADR 0015: sem ela, um erro num módulo escreve na auditoria de outra empresa, e o registo não se apaga. Nenhum evento das fases 5 a 7 precisa do contrário. Se a resposta for não, sai uma condição e dois casos do teste das recusas.
