# Fase 1 do 3c — `formas-entrada-modelo`

Fase 1 do [índice](2026-12-18-passkeys-externos.md); secção 5 e linha `Core.Tests` da secção 9 da [especificação](../especificacoes/2026-11-30-passkeys-externos-design.md), com os ADR 0023, 0025 e 0028. Branch `feat/formas-entrada-modelo`.

## Objectivo

Pôr no modelo as entidades `ChaveAcesso` e `LoginExterno`, com as procuras por `byte[]` que comparam também o comprimento, e a migração `FormasEntrada` nos dois provedores. **Fora:** store (`IUserPasskeyStore`, `IUserLoginStore`), endpoints, a contagem «nunca a última» (fase 3) e qualquer código no `Api`.

## Critérios de aceitação

1. `dotnet build` sem avisos; `dotnet format --verify-no-changes` passa.
2. Os testes unitários de `ChaveAcessoTests` e `LoginExternoTests` passam.
3. Os testes de `FormasEntradaPersistenciaTests` passam em todas as linhas do CI (`Sgbds.Todos`).
4. `ExecutarAsync_MigrarBaseVazia_AplicaTodas` passa com a `_FormasEntrada`; `HasPendingModelChanges_ModeloDaComunidade_Falso` e `Verificar_ModeloDaComunidade_SemViolacoes` (já existem, sem alteração) passam.
5. A pasta `Migrations` de cada provedor tem só o que o `dotnet ef` gerou.

## Tipos novos (`Simansoft.SiGestao.Core.Identidade`)

- `public sealed class ChaveAcesso : Entidade`: construtor `internal (Guid utilizadorId, byte[] credencialId, byte[] chavePublica, long contador, string? transportes, byte[] aaguid, bool elegivelCopia, bool comCopia, bool utilizadorVerificado, byte[] objectoAtestacao, byte[] clientDataJson, string nome, DateTime criadaEm)` e construtor privado para o EF, como o `Convite`. Recusa com `ArgumentException`: `utilizadorId` vazio; `credencialId` nulo, vazio ou com mais de 1024 bytes; `chavePublica`, `objectoAtestacao` ou `clientDataJson` nulos ou vazios; `contador` fora de `0..uint.MaxValue`; `transportes` com mais de 200 caracteres; `aaguid` sem 16 bytes; `nome` vazio, só espaços, com espaços nas pontas, com U+0000 ou com mais de 100 (regra do `Perfil`). `Nome` com setter `internal` que valida; `Contador`, `ComCopia`, `UtilizadorVerificado` e `UltimaUtilizacaoEm` com setter `internal` (fases 5 e 6); o resto `private set`.
- `internal static IQueryable<ChaveAcesso> ProcurarPorCredencial(IQueryable<ChaveAcesso> fonte, byte[] credencialId)`: `c.CredencialId == id && c.CredencialId.Length == id.Length`.
- `public sealed class LoginExterno : Entidade`: construtor `internal (Guid utilizadorId, string fornecedor, string chaveFornecedor, string? email, DateTime criadoEm)`. `Fornecedor` entre `internal static readonly string[] Fornecedores = ["Microsoft", "Google", "Apple", "Facebook"]` (ordinal). `chaveFornecedor` não vazia, sem U+0000, codificada com `new UTF8Encoding(false, throwOnInvalidBytes: true)` (um substituto solto é recusado, não trocado por U+FFFD) e com 1024 bytes ou menos; guarda-se em `byte[] ChaveFornecedor`. `email` nulo ou até 256, sem U+0000, sem normalizar.
- `internal void Remover(DateTime momento)`: preenche `RemovidoEm`; já removido, `InvalidOperationException`. `internal void Reactivar(Guid utilizadorId, DateTime momento)`: só se removido (senão `InvalidOperationException`); muda o `UtilizadorId`, limpa o `RemovidoEm`, põe `CriadoEm = momento` (a data de associação que a listagem mostra) e `UltimaUtilizacaoEm = null`; mantém o `Email`.
- `internal static IQueryable<LoginExterno> ProcurarPorChave(IQueryable<LoginExterno> fonte, string fornecedor, string chaveFornecedor)`: codifica como o construtor, compara `Fornecedor`, bytes e `Length`; inclui as linhas removidas.

## Testes a escrever

**`tests/Simansoft.SiGestao.Core.Tests/Identidade/ChaveAcessoTests.cs`** (unitários): `Construtor_Valido_PreencheCampos`; `Construtor_ArgumentoInvalido_LancaArgumentException` (`Theory`, um caso por recusa acima, com o `ParamName`); `Construtor_ContadorUintMax_Aceita`; `Nome_Invalido_LancaArgumentException`.

**`.../Identidade/LoginExternoTests.cs`** (unitários): `Construtor_Valido_GuardaChaveEmUtf8`; `Construtor_ArgumentoInvalido_LancaArgumentException` (`Theory`: fornecedor fora dos quatro ou em minúsculas, chave vazia, com U+0000, com substituto solto, com 1025 bytes; email com 257; utilizador vazio); `Construtor_Chave1024Bytes_Aceita`; `Remover_Activo_PreencheRemovidoEm`; `Remover_JaRemovido_LancaInvalidOperationException`; `Reactivar_Removido_MudaUtilizadorELimpaRemocao`; `Reactivar_Activo_LancaInvalidOperationException`.

**`.../Identidade/FormasEntradaPersistenciaTests.cs`** (integração, `[MemberData(nameof(Sgbds.Todos))]`, padrão do `ConvitePersistenciaTests`, `BaseTeste` sem empresa activa):
- `Model_FormasEntrada_NomesTamanhosEChavesDaEspecificacao`: `PK_ChaveAcesso`, `PK_LoginExterno`; FK `FK_ChaveAcesso_Utilizador` e `FK_LoginExterno_Utilizador`, `Restrict`; índices exactamente `IX_ChaveAcesso_CredencialId` (único), `IX_ChaveAcesso_UtilizadorId`, `IX_LoginExterno_Chave` (único, `Fornecedor` e `ChaveFornecedor`) e `IX_LoginExterno_UtilizadorId` (os dois da FK vêm do EF); todos os nomes com 30 ou menos; sem filtro «Empresa»; tamanhos 1024, 16, 200, 100, 20, 256; `ChavePublica`, `ObjectoAtestacao`, `ClientDataJson` sem tamanho.
- `Ler_ChaveAcessoGravada_DevolveCampos` (com `Contador = uint.MaxValue`, acima de `int.MaxValue`, e datas UTC).
- `SaveChanges_CredencialRepetida_LancaDbUpdateException`; `SaveChanges_ParRepetidoComLinhaRemovida_LancaDbUpdateException`; `SaveChanges_MesmaChaveOutroFornecedor_Grava`.
- `SaveChanges_ChavesQueSoDiferemNoCaso_GravaDuasEProcuraDevolveUma`.
- `Ler_Chave255Caracteres_DevolveInteira` (o `sub` máximo do Google).
- `ProcurarPorCredencial_ValorComZeroADireita_NaoEncontra` (grava `[1, 2]`, procura `[1, 2, 0]`; e o inverso).
- `ProcurarPorChave_LoginRemovido_Encontra`.
- `SaveChanges_UtilizadorComFormasEntradaApagado_LancaDbUpdateException`.

**`tests/Simansoft.SiGestao.Comunidade.Tests/ComandosTests.cs`**: em `ExecutarAsync_MigrarBaseVazia_AplicaTodas`, `_FormasEntrada` aplicada, `ChaveAcesso` e `LoginExterno` vazias, e `TipoDaColunaAsync("LoginExterno", "ChaveFornecedor")` igual a `bytea` (PostgreSQL) ou `varbinary` (SQL Server).

## Ficheiros a tocar

- criar `src/Simansoft.SiGestao.Core/Identidade/ChaveAcesso.cs` e `LoginExterno.cs`: entidades e procuras acima.
- `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`: `Entity<ChaveAcesso>` e `Entity<LoginExterno>` com `Id` `ValueGeneratedNever`, tamanhos, FK com `HasConstraintName` e `Restrict`, índices únicos com nome; resumo XML da classe com as formas de entrar.
- migrações, geradas pelo codificador depois do modelo, sem edição: `dotnet tool restore`, depois `dotnet ef migrations add FormasEntrada --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql -- PostgreSql` e o mesmo com `Migrations.SqlServer -- SqlServer` (criam `<data>_FormasEntrada.cs`, `.Designer.cs` e actualizam o snapshot).
- os quatro ficheiros de teste acima (testador).

## Riscos

- **Portabilidade:** `Length` de `byte[]` traduz-se em `length()` no PostgreSQL e `DATALENGTH` no SQL Server; os testes de zeros à direita provam-no em todas as linhas. O índice único do SQL Server em `varbinary` pode igualar valores com zeros à direita (aceite na secção 5). Chave do índice `IX_LoginExterno_Chave`: 40 + 1024 bytes, abaixo dos 1700 do SQL Server.
- **Regressão:** só tabelas novas; nenhuma coluna existente muda. O `SaveChanges` trata as duas entidades como globais (sem `EmpresaId`), como o `Utilizador`.
- **AOT:** sem reflexão; o `UTF8Encoding` é do BCL. **Concorrência:** nenhuma nesta fase (bloqueio na fase 3). **Segurança:** a comparação pelo comprimento evita devolver a credencial ou o login de outra pessoa.

## Etapas condicionais

- **Revisão de dados: sim** — modelo EF Core e migrações novas.
- **Documentação: sim** — `docs/guias/convencoes.md`, secção «Modelo de dados»: colunas `byte[]` procuram-se pelas procuras do `Core`, que comparam também o comprimento; a `ChaveFornecedor` guarda-se em UTF-8 estrito; os logins removidos ficam na tabela; `ChaveAcesso` e `LoginExterno` são globais, com FK simples para o `Utilizador`.

## Decisões do responsável (2026-12-19)

- **`UtilizadorVerificado`:** coluna `bool` obrigatória na `ChaveAcesso`, além da tabela da secção 5, porque o `UserPasskeyInfo` do .NET 11 tem `IsUserVerified`; evita uma segunda migração na fase 5. O teste `Ler_ChaveAcessoGravada_DevolveCampos` cobre-a.
- **`Reactivar`:** mantém o `Email` da associação anterior; a assinatura fica `Reactivar(utilizadorId, momento)`.
- Confirmadas as decisões do plano: `Transportes` nulo sem transportes; `Nome` com a regra do `Perfil`; `Contador` em `0..uint.MaxValue`.
