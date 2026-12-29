# Fase 2 da Auditoria — `auditoria-captura`

Fase 2 do [índice](2026-12-22-auditoria.md); secções 4 (`Dados`, empresa e afectado) e 5 (sem a A8) da [especificação](../especificacoes/2026-12-01-auditoria-design.md), com os ADR 0014, 0015, 0018, 0024, 0025 e 0028. Branch `feat/auditoria-captura`.

## Objectivo

Fazer cada `SaveChanges` do `SiGestaoDbContext` gravar, na mesma transacção, um `RegistoAuditoria` por entidade auditada criada, alterada ou eliminada, com os valores antes e depois. Uma gravação falhada não deixa registos no contexto, e o `UtilizadorStore` deixa de perder o «antes». **Fora:** a A8 geral (fase 3), o autor, o IP e a origem (fase 4), os eventos (fase 5) e as cascatas que só a base faz. Sem migração.

## Critérios de aceitação

1. `dotnet build` sem avisos nem supressões `IL`; `dotnet format --verify-no-changes` passa; `git diff origin/main -- Directory.Packages.props '*Migrations*'` sai vazio.
2. Os testes abaixo passam em todas as linhas do CI, e os actuais continuam verdes sem mudar nenhuma asserção.
3. `HasPendingModelChanges_ModeloDaComunidade_Falso` passa: a captura não mexe no modelo.
4. O pull request diz a duração do `Core.Tests` e do `Api.Tests` no CI antes e depois. Se um deles subir mais de 10 %, volta ao responsável antes de integrar.

## Tipos e membros novos

- **`Core/Auditoria/CapturaAuditoria.cs`**, `internal static`: `void Registar(DbContext contexto, ContextoAuditoria auditoria, IReadOnlyList<EntityEntry<Entidade>> entradas)`.
  - Lê o `Momento` uma vez, de `auditoria.Relogio`. Salta as entradas sem alteração e os tipos com `ForaDaAuditoria`, vista também nos tipos base (`GetAllBaseTypesInclusive`). É a marca que exclui os próprios registos, sem caso especial.
  - `Accao`: `Criacao`, `Alteracao` ou `Eliminacao`. `Entidade`: `GetTableName()`. `EmpresaId`: o da `EntidadeDeEmpresa`, ou o `Id` da `Empresa`; senão nulo. `AfectadoId`: o `Id` do `Utilizador`, ou a propriedade com `AfectaUtilizador`: valor actual, ou original na eliminação.
  - Põe a `Versao` do registo a 1, porque ele entra depois do ciclo que a preenche.
- **`Core/Auditoria/EscritorDados.cs`**, `internal static`: `string? Escrever(EntityEntry entrada)`, que devolve nulo numa alteração sem campos auditados mudados; e `void EscreverValor(Utf8JsonWriter json, string nome, object? valor)`, que a fase 5 reutiliza.
  - Percorre `Properties` (inclui as propriedades sombra) e `ComplexProperties`, em profundidade, com o nome `Complexo.Campo`. Salta `Id`, `Versao` e `EmpresaId` de topo e os campos com `ForaDaAuditoria`.
  - Na alteração, um campo entra se `IsModified` e se o `GetValueComparer()` disser que o original difere do actual.
  - O valor passa pelo `GetTypeMapping().Converter?.ConvertToProvider`. Campo oculto, ou `byte[]` antes ou depois do conversor: `{"oculto":true}`, mesmo nulo.
  - Escreve texto, `char`, `bool`, inteiros, `float`, `double`, `decimal`, `Guid`, `DateTime`, `DateTimeOffset`, `DateOnly`, `TimeOnly`, `TimeSpan` e nulo. Outro tipo, colecção primitiva (`GetElementType()`), colecção complexa ou propriedade complexa opcional (`IsNullable`): `NotSupportedException` com a entidade e a propriedade (dúvidas 2 e 5).

## Ficheiros a tocar

- **Criar** os dois ficheiros acima.
- **`Core/Dados/SiGestaoDbContext.cs`:**
  - `Preparar()`: a seguir ao `DetectChanges()`, chama `ChangeTracker.CascadeChanges()` (dúvida 3). O ciclo das regras não muda. Só depois de **todas** as entradas passarem, e já com o `EmpresaId` preenchido, chama `CapturaAuditoria.Registar` com a mesma lista. `MarcarGravacao()` continua a última linha.
  - `SaveChanges` e `SaveChangesAsync`: `try { Preparar(); base… } finally { LargarRegistos(); }`. O `LargarRegistos()` põe a `Detached` os `RegistoAuditoria` ainda `Added`, automáticos e eventos. Um só sítio cobre a regra recusada, o conflito, o erro da base, o cancelamento e o `acceptAllChangesOnSuccess: false`, em que a nova gravação volta a capturar. Nunca larga os `Modified` nem os `Deleted`: a A3 tem de continuar a recusá-los.
- **`Api/Seguranca/UtilizadorStore.cs`**, `UpdateAsync`, só no ramo `Detached`: lê a linha guardada com `AsNoTracking`, faz o `Update(user)` actual e copia para os `OriginalValue` os valores guardados, menos `Id` e `Versao`. A `Versao` recebida continua a decidir o conflito. Sem linha guardada, fica como hoje.

**Quem apanha falhas do `SaveChanges` (lido um a um).** Não muda nenhum. O `GestorAcessos`, o `GestorConvites` e o `UtilizadorStore` largam só as suas entidades e depois exigem um contexto sem outras pendentes: é o `finally` que o garante. Os endpoints ou fazem `ChangeTracker.Clear()` ou respondem logo, sem voltar a gravar.

**Testes actuais que contam (procura exaustiva).** Comandos: `FalhasEntradaTests` e `PedidoTests`, nenhum depois de gravar. Entradas do contexto: `GestorAcessosTests` (`RetratoDoChangeTracker`) e `NumeradorTests` (`HasChanges`), que passam pela limpeza; os outros filtram por tipo. Linhas: contam por tipo, e o `ComandosTests` só confere `RegistoAuditoria` vazia depois do `migrar`, que não grava. `FalhaNoCommit`, `AntesDeGravar`, `FalhaGravacao` e `AntesDeConsultar` armam-se por tipo, tabela ou transacção explícita. Não se prevê acertar nenhum.

## Testes a escrever

- **`Core.Tests/Auditoria/ContextoProva.cs`** (apoio, sem base): um `SiGestaoDbContext` só com entidades de prova (enum, `decimal`, datas, `byte[]`, conversor para `byte[]`, sombra, complexa, complexa dentro de complexa, oculto e fora; à parte, um tipo desconhecido, uma colecção e uma complexa opcional), com `UseNpgsql` e `UseSqlServer` e cadeia fictícia, como no `ModeloAuditoriaTests`. O `ContextoTeste` não ganha tabelas.
- **`Core.Tests/Auditoria/EscritorDadosTests.cs`** (sem SGBD, `Theory` pelos dois provedores; compara o JSON lido, não o texto):
  - `Escrever_CadaTipo_ValorQueVaiParaABase`: enum em número, `DateTime` em UTC e ao microssegundo, nulo, sombra e `Complexo.Campo`;
  - `Escrever_CriacaoAlteracaoEliminacao_SoDepoisAmbosOuSoAntes`, com `Id`, `Versao` e `EmpresaId` ausentes;
  - `Escrever_OcultoOuBytes_SemValor`; `Escrever_CampoFora_NaoAparece`;
  - `Escrever_SoCamposForaOuSemMudanca_Nulo`, também com `Update` de valores iguais;
  - `Escrever_TipoDesconhecidoColeccaoOuComplexaOpcional_LancaNotSupportedException`, com o nome da propriedade na mensagem.
- **`Core.Tests/Auditoria/CapturaAuditoriaPersistenciaTests.cs`** (`Sgbds`). Uma só base por SGBD para toda a classe; cada teste lê os registos pela `Correlacao` do seu `ContextoAuditoria`:
  - `SaveChanges_CriarAlterarEliminar_UmRegistoPorEntidade` (síncrono e assíncrono): acção, tabela, `EntidadeId`, `EmpresaId`, `Dados`, `Versao` 1, e o mesmo `Momento` e `Correlacao` em duas entidades da mesma gravação;
  - `SaveChanges_EmpresaCriadaEAlterada_RegistoComOSeuId`; `SaveChanges_UtilizadorEAcesso_AfectadoId`, com o `Utilizador` sem empresa e um `LoginExterno` que muda de dono (o novo no `AfectadoId`, os dois nos `Dados`);
  - `SaveChanges_SoVersaoSoCamposForaOuContadorSerie_SemRegisto`;
  - `SaveChanges_DependentesSeguidos_RegistaCascataENulo`: `LinhaTeste` carregada antes e depois do `Remove`, e a referência `ClientSetNull`;
  - `SaveChanges_FalhaENovaTentativa_UmSoRegisto` (`Theory`: conflito de `Versao`, regra de isolamento, erro da base, cancelamento): sem nenhum `RegistoAuditoria` pendente depois da falha e com um só na base depois da nova tentativa;
  - `SaveChanges_SemAceitarAlteracoes_NovaGravacaoUmSoRegisto`: `false`, `Rollback` e nova gravação;
  - `SaveChanges_TransaccaoRevertida_SemRegistos`.
- **`Core.Tests/Identidade/GestorAcessosTests.cs`**, só asserções a mais, sem bases novas: `DarAcessoAsync_ComConvitesPendentesDoEmail_CancelaOsPendentes` confere o `Estado` antes e depois de cada convite; `ApagarPerfilAsync_SemUso_ApagaEPoeANuloOsConvitesFechados` confere o perfil, as permissões e o `PerfilId` dos convites.
- **`Api.Tests/Seguranca/UtilizadorStoreTests.cs`** (`Sgbds`; filtra por `EntidadeId`): `UpdateAsync_InstanciaNaoSeguida_RegistaAntesEDepois` (`Nome` com os dois valores, carimbo oculto, campos iguais ausentes); `UpdateAsync_InstanciaNaoSeguidaComVersaoAntiga_FalhaSemRegisto`.

## Riscos

- **Regressão:** uma gravação de um só comando passa a ter dois, dentro da transacção implícita do EF. O `SaveChanges` devolve mais linhas (ninguém no repositório usa o valor). Uma distro com `AutoTransactionBehavior.Never` perde a atomicidade.
- **Portabilidade:** o conversor vem do provedor. Uma colecção primitiva é texto no SQL Server e *array* no PostgreSQL, por isso é recusada nos dois. O `decimal` regista-se antes do arredondamento da coluna.
- **AOT:** uma prova descartável de 2026-12-22 (EF Core 11.0.1, com `IsAotCompatible` e sem ligação à base) compilou `CascadeChanges`, `ComplexProperties`, `GetTypeMapping`, `GetValueComparer` e `ConvertToProvider` sem avisos. `PropertyValues.SetValues(object)` e `JsonSerializer` ficam de fora. Com um aviso `IL`, a fase pára.
- **Concorrência:** entre a leitura do store e o `UPDATE` outro pedido pode gravar; a `Versao` dá conflito e não fica registo. **Segurança:** um segredo de um módulo sem `OcultoNaAuditoria` fica em claro para sempre; o `guardiao-dados` passa a conferi-lo.
- **Limites:** um interceptor `SavingChanges` de uma distro que altere entidades corre depois da captura, tal como já corre depois do isolamento.

## Etapas condicionais

- **Revisão de dados: sim**, embora sem migração: muda o que cada gravação escreve. **Documentação: sim**: `testes.md` (verificar os registos num módulo); `guardiao-dados.md` (ponto 6: entidades anexadas ou com `Update` sem as ler, segredos sem marca e a dúvida 4); `criar-uma-distro.md` («Auditoria» diz que a captura ainda não existe) e `CHANGELOG.md` (captura, tipos recusados, valor devolvido).

## Dúvidas, decididas

O responsável aprovou as cinco propostas em 2026-12-22, com o plano.

1. **Registos depois de uma gravação com sucesso.** O índice só decide a falhada. **Proposta:** ficam no contexto como `Unchanged`, como qualquer entidade gravada. Largá-los também pouparia memória num contexto longo.
2. **Tipo da excepção de um valor sem escrita.** **Proposta:** `NotSupportedException`; vários endpoints apanham `InvalidOperationException` e `ArgumentException` e dariam 409 ou 401 em vez de 500.
3. **Dependentes carregados depois do `Remove`.** O EF só os marca dentro do `base.SaveChanges`, depois das regras e da captura. **Proposta:** `CascadeChanges()` antes das regras, que também passam a vê-los; a prova confirmou que o `DetectChanges` não os marca e que o `CascadeChanges` sim. Ignora um `CascadeTiming.Never` da distro.
4. **Tipos que não herdam `Entidade`** (*owned*, ligações N:N automáticas) escapam à captura, como já escapam ao isolamento. **Proposta:** o `guardiao-dados` aponta-os; recusá-los no `VerificadorModelo` fica para um issue.
5. **Complexas opcionais.** A mesma prova mostrou que, com a complexa a nulo, o EF devolve `0` nos campos numéricos dela, e que passar de nula a preenchida com zeros não aparece como mudança: a auditoria guardaria um valor falso. **Proposta:** recusá-las, como os tipos sem escrita conhecida (dúvida 12 do índice). Nenhuma entidade as usa hoje; entram quando um módulo as pedir.
