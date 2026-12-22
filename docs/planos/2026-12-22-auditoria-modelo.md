# Fase 1 da Auditoria — `auditoria-modelo`

Fase 1 do [índice](2026-12-22-auditoria.md); secções 4, 5 (marcas e A3) e 6 (`ContextoAuditoria`) da [especificação](../especificacoes/2026-12-01-auditoria-design.md), com os ADR 0014, 0015, 0018, 0024 e 0028. Branch `feat/auditoria-modelo`.

## Objectivo

Pôr no modelo o `RegistoAuditoria`, só de acrescentar e visível por empresa, com as marcas da Auditoria e a migração `Auditoria`, e fazer o `SiGestaoDbContext` receber o `ContextoAuditoria`. **Fora:** a captura automática (fase 2), a regra A8 geral (fase 3), o preenchimento do contexto no middleware, nos âmbitos novos e nos comandos (fase 4) e os eventos (fase 5). Nesta fase nenhum código de produção grava registos.

## Critérios de aceitação

1. `dotnet build` sem avisos nem supressões `IL`; `dotnet format --verify-no-changes` passa; `git diff origin/main -- Directory.Packages.props` sai vazio.
2. Os testes novos abaixo passam, os de integração em todas as linhas do CI (`Sgbds.Todos`), e os actuais continuam verdes só com as construções acertadas.
3. `HasPendingModelChanges_ModeloDaComunidade_Falso`, `Verificar_ModeloDaComunidade_SemViolacoes`, `Verificar_ModeloDoContextoTeste_SemViolacoes` e `Model_TodasAsEntidades_IdNuncaGeradoPelaBase` passam sem mudar as asserções.
4. Em cada provedor, `rg "migrationBuilder\." <data>_Auditoria.cs` só mostra um `CreateTable`, três `CreateIndex` e o `DropTable`; a pasta `Migrations` tem só o que o `dotnet ef` gerou.

## Tipos e membros novos

- `Core/Auditoria/OrigemAuditoria.cs`: `public enum OrigemAuditoria { Sistema = 1, Api = 2, Comando = 3 }`, como o `EstadoConvite` (dúvida 1).
- `Core/Auditoria/ContextoAuditoria.cs`: `public sealed class ContextoAuditoria(TimeProvider relogio)`. Públicos: `Guid? AutorId`, `string? Ip` e `OrigemAuditoria Origem` (por omissão `Sistema`), os três com `get; set;`; `Guid Correlacao { get; private set; }`, com `Guid.CreateVersion7()`; e `void CopiarDe(ContextoAuditoria origem)`, que copia os quatro valores e lança `InvalidOperationException` se este contexto já gravou. Internos: `TimeProvider Relogio`, para o `Momento` da fase 2, e `void MarcarGravacao()`.
- `Core/Auditoria/RegistoAuditoria.cs`: `public sealed class RegistoAuditoria : Entidade`, com as colunas da secção 4 em `private set` (`Origem` é `string`) e construtor privado para o EF. Construtor `internal (ContextoAuditoria contexto, DateTime momento, string accao, string dados, Guid? empresaId = null, Guid? afectadoId = null, string? entidade = null, Guid? entidadeId = null)`: tira do contexto o autor, o IP, a origem (`ToString()`) e a correlação. Contexto nulo, `ArgumentNullException`; `accao` ou `dados` vazios, `accao` com mais de 100, ou `entidade` vazia ou com mais de 100, `ArgumentException`. O UTC do `momento` já o garante o `UtcConverter`.
- `ModeloExtensions`: `ForaDaAuditoria()` para `EntityTypeBuilder<T>`, `PropertyBuilder<T>` e `ComplexTypePropertyBuilder<T>`; `OcultoNaAuditoria()` para os dois últimos (dúvida 2); `AfectaUtilizador()` para `PropertyBuilder<T>`, com `InvalidOperationException` se `T` não for `Guid` nem `Guid?`. Cada uma põe `HasAnnotation(..., true)`, como o `TextoLivre`, com os nomes `SiGestao:ForaDaAuditoria`, `SiGestao:OcultoNaAuditoria` e `SiGestao:AfectaUtilizador` em constantes `internal`.

## Ficheiros a tocar

- **Criar:** os três ficheiros de `src/Simansoft.SiGestao.Core/Auditoria/` acima.
- **`Core/Dados/ModeloExtensions.cs`:** as marcas. O `T` do `EntityTypeBuilder<T>` leva `[DynamicallyAccessedMembers(MembrosDoModelo)]`, como no `ReferenciaDeEmpresa`.
- **`Core/Dados/SiGestaoDbContext.cs`:**
  - construtor `(DbContextOptions opcoes, EmpresaActual empresaActual, ContextoAuditoria contextoAuditoria)`, com `ThrowIfNull`;
  - `Entity<RegistoAuditoria>`: `Id` com `ValueGeneratedNever`; `Origem` 20, `Ip` 45, `Accao` 100, `Entidade` 100, `Dados` com `TextoLivre()`; índices com nome `IX_RegAud_Empresa_Momento`, `IX_RegAud_Afectado_Momento` e `IX_RegAud_Entidade`; `HasQueryFilter(ModeloExtensions.FiltroEmpresa, r => r.EmpresaId == EmpresaActualId)`; `ForaDaAuditoria()`; sem chaves estrangeiras;
  - marcas da base: `ContadorSerie` fora; `Utilizador.TentativasFalhadas` e `BloqueadoAte`, `ChaveAcesso.Contador` e `UltimaUtilizacaoEm`, `LoginExterno.UltimaUtilizacaoEm` fora; `Utilizador.HashPalavraPasse` e `CarimboSeguranca` ocultos; `UtilizadorId` de `ChaveAcesso`, `LoginExterno` e `Acesso` com `AfectaUtilizador()`;
  - `Preparar()`: junto à regra da `Serie`, um `RegistoAuditoria` `Modified` ou `Deleted` lança `InvalidOperationException` («Um registo de auditoria não se altera nem se apaga.»); a última linha chama `MarcarGravacao()` (dúvida 3).
- **`Core/Dados/IsolamentoInterceptor.cs`:** no fim do `RecusaDaNumeracao`, um tipo que `IsAssignableFrom(typeof(RegistoAuditoria))` é recusado em qualquer escrita em lote, com a mesma mensagem, também só com a `Versao`. As mensagens da numeração não mudam. O membro passa a `RecusaPorTipo`, porque já não é só da numeração, e actualiza-se o resumo XML.
- **`Api/SiGestaoExtensions.cs`:** `TryAddScoped<ContextoAuditoria>()` ao lado da `EmpresaActual`. O `RegistarServicos` da Comunidade não muda, porque chama o `AddSiGestao`.
- **`Comunidade.Data/ComunidadeDbContext.cs`:** o parâmetro novo, passado à base.
- **`Comunidade/ComunidadeDesignTimeFactory.cs`** (linha 19): `new ContextoAuditoria(TimeProvider.System)`. **`Comunidade/Comandos.cs`** (linha 221): os contextos do `Semeador` recebem todos o `ContextoAuditoria` do âmbito do comando.
- **Migrações** (codificador, depois do modelo e sem edição): `dotnet tool restore`; `dotnet ef migrations add Auditoria --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql -- PostgreSql`; e o mesmo com `Migrations.SqlServer -- SqlServer`.
- **Construções nos testes** (testador; lista completa, por procura de `: SiGestaoDbContext`, `new …Contexto…(` e `.Options`): no `Core.Tests`, `Dados/ContextoTeste.cs`, `Dados/BaseTeste.cs` (o `Abrir` ganha uma sobrecarga com o `ContextoAuditoria`), `Identidade/ModeloIdTests.cs` e `Identidade/PerfilRastreioTests.cs`; no `Api.Tests`, `ContextoApiTeste.cs` e `HostApi.cs` (só o `CriarBaseAsync`, o resto vem do DI); no `Comunidade.Tests`, `ComandosTests.cs` (43), `CriarAdministradorTests.cs` (70 e 111) e `SemearTests.cs` (48 e 242); no `Testing.Tests`, `Contentores/ContentorMailpitTests.cs` (`ContextoMinimo`). O `ContentoresTests` e o `VerificadorModeloTests` derivam do `DbContext` e não mudam; o `Semeador` também não.

## Testes a escrever

- **`Core.Tests/Auditoria/ContextoAuditoriaTests.cs`** (sem SGBD): `Construtor_Novo_OrigemSistemaECorrelacaoV7`, com duas instâncias de correlação diferente; `CopiarDe_ContextoNovo_CopiaOsQuatroValores`.
- **`Core.Tests/Auditoria/RegistoAuditoriaTests.cs`** (sem SGBD): `Construtor_Valido_PreencheCamposDoContexto`; `Construtor_ArgumentoInvalido_LancaArgumentException` (`Theory`, um caso por recusa, com o `ParamName`).
- **`Core.Tests/Dados/ModeloExtensionsTests.cs`** (sem SGBD): `ForaDaAuditoria_EntidadeEPropriedades_PoeAnotacao` e `OcultoNaAuditoria_Propriedades_PoeAnotacao`, com tipo complexo; `AfectaUtilizador_GuidEGuidNulo_PoeAnotacao`; `AfectaUtilizador_PropriedadeQueNaoEGuid_LancaInvalidOperationException`.
- **`Core.Tests/Auditoria/ModeloAuditoriaTests.cs`** (sem SGBD, padrão do `ModeloIdTests`, sobre o `Model` de execução, que é o que as fases 2 e 3 lêem): `Model_RegistoAuditoria_ColunasIndicesEFiltro` (nomes, tamanhos, nulos, `Dados` com `AnotacaoTextoLivre`, filtro «Empresa», os três índices e zero chaves estrangeiras); `Model_MarcasDaBase_SaoSoAsDaEspecificacao` (listas exactas das três marcas, só nas entidades do assembly do `Core`).
- **`Core.Tests/Auditoria/RegistoAuditoriaPersistenciaTests.cs`** (integração, `Sgbds`). Os registos de prova usam `Accao = "Teste.Prova"` e lêem-se por ela ou pelo `Id`, para a captura da fase 2 não os partir:
  - `Ler_RegistoGravado_DevolveCampos`: IP de 45 caracteres, `Dados` com mais de 4000, `Momento` em UTC e `Versao` 1;
  - `Consultar_ComESemEmpresaActiva_SoVeOsRegistosDela`: um registo de A, um de B e um sem empresa; três contextos seguidos vêem um cada, o que prova o `IS NULL` e o filtro reavaliado com o modelo em cache;
  - `SaveChanges_RegistoAlteradoOuEliminado_LancaEMantemLinha`;
  - `EscritaEmLote_RegistoAuditoria_LancaEMantemLinha`: `ExecuteDelete`, `ExecuteDelete` por `Cast<Entidade>()`, `ExecuteUpdate` só da `Versao` e de outro campo. Confere a mensagem, menos no `Cast`, que a regra da `Serie` recusa primeiro;
  - `CopiarDe_DepoisDeGravar_LancaInvalidOperationException`: prova a ligação entre o `SaveChanges` e o contexto.
- **`Api.Tests/SiGestaoExtensionsTests.cs`:** `AddSiGestao_ContextoAuditoria_UmPorAmbito` (a mesma instância no âmbito; outra, com outra correlação, noutro). **`Comunidade.Tests/ComandosTests.cs`:** no `ExecutarAsync_MigrarBaseVazia_AplicaTodas`, a `_Auditoria` aplicada e `RegistoAuditoria` vazia.

O `VerificadorModelo` não muda. No `RegistoAuditoria` confere os nomes até 30 caracteres (o maior, `IX_RegAud_Afectado_Momento`, tem 26), o tamanho de cada texto ou o `TextoLivre()`, e a ausência de construções de SGBD. Só exige o filtro a uma `EntidadeDeEmpresa`: o deste registo prova-o o `ModeloAuditoriaTests`.

## Riscos

- **Regressão:** o construtor quebra todas as distros na compilação, como decidido (dúvida 1 do índice). Quem use `AddDbContext` sem `AddSiGestao` tem de registar o `ContextoAuditoria` e o `TimeProvider`.
- **Portabilidade:** só tipos simples e índices com nome; nenhuma tabela existente muda. O filtro depende dos nulos à C# do EF; uma distro que ligue `UseRelationalNulls` deixa de ver os registos sem empresa.
- **Marcas esquecidas:** que se saiba, o EF não conta anotações próprias como alteração do modelo, por isso o `HasPendingModelChanges` não as guarda; guarda-as o teste das listas exactas.
- **AOT:** filtro em lambda C#, `ToString()` de enum e `IsAssignableFrom`, já usado. Com um aviso `IL`, a fase pára. **Concorrência:** nenhuma; o contexto é por âmbito. **Segurança:** SQL à mão e quem administra a base ficam fora do alcance (ADR 0024).

## Etapas condicionais

- **Revisão de dados: sim**, pelo modelo, filtro e migrações. **Documentação: sim** (documentador): `CHANGELOG.md` (construtor com `ContextoAuditoria` obrigatório, o registo pelo `AddSiGestao` e o antes e depois, também na função do `Semeador`); `criar-uma-distro.md` (o construtor em «Opções do contexto», o exemplo de «Repetição automática» e uma secção com as três marcas, a dizer que a captura chega na fase 2); e uma linha em `api.md` (o que o `AddSiGestao` regista) e em `testes.md` (construtor do `ContextoApiTeste`), que ficariam falsas.

## Dúvidas, decididas

O responsável aprovou as três propostas em 2026-12-22, com o plano.

1. **Tipo da `Origem`.** A especificação só fixa a coluna `string(20)`. **Proposta:** enum no `ContextoAuditoria` e texto na coluna, para não haver valores fora da lista; é um ficheiro a mais do que o índice previa.
2. **Marcas em tipos complexos.** O índice vai registá-los (dúvida 12), mas não diz como se ocultam. **Proposta:** as sobrecargas já aqui; sem elas, um módulo não teria como esconder um segredo num tipo complexo.
3. **O que é «já ter gravado».** **Proposta:** qualquer `SaveChanges` que passe as regras, mesmo vazio ou falhado na base. É mais estrito e basta, porque o `CopiarDe` vem sempre antes da primeira gravação.
4. **Acertos ao índice, sem decisão a tomar:** a fábrica de desenho está em `Comunidade`, não em `Comunidade.Data`; faltavam na lista o `ModeloIdTests` e o `PerfilRastreioTests`; o `CopiarDe` depois de gravar passa a teste de integração, porque precisa de um `SaveChanges`.
