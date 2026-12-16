# Fase 1 do auto-registo — `auto-registo-modelo`

Fase 1 de `docs/planos/2026-12-16-auto-registo.md`; as dúvidas decididas e as interpretações desse índice são contrato (em especial a 5: os cancelamentos fazem-se por entidades carregadas e gravadas pelo `SaveChanges`). Especificação: secções 5 e 10 de `docs/especificacoes/2026-11-30-auto-registo-design.md`. ADR 0021, 0025 (referências de empresa, `ClientSetNull`) e 0028 (portabilidade, identificadores até 30 caracteres). Segue os padrões de `docs/planos/2026-12-11-identidade-modelo.md`.

## Objectivo

O `Utilizador` ganha `EmailConfirmado` e o `Core` ganha a entidade `Convite` (de empresa) com o `EstadoConvite`, configurados no `SiGestaoDbContext` com os nomes da especificação e com a migração `AutoRegisto` nos dois provedores da Comunidade. O `UtilizadorStore` passa a ler e gravar o `EmailConfirmado`.
**Fora:** as regras dos convites, o bloqueio, cancelar, reenviar, aceitar e apagar perfis com convites (fase 2, `GestorConvites`); tokens e endpoints (fases 5 a 9); o cenário `Demonstracao` (fase 10); `ModeloExtensions.cs`, `IsolamentoInterceptor.cs`, `GestorAcessos.cs`, `SampleData`, `Testing` e o projecto `Comunidade`.

## Critérios de aceitação

1. `dotnet build` passa (avisos como erros); `git diff origin/main -- src ':!**/Migrations/**' | rg "SuppressMessage|NoWarn|pragma warning disable"` sai vazio.
2. `UtilizadorTests` e `ConviteTests` passam em todas as linhas do CI, também `windows-latest` e `macos-26-intel`.
3. `ConvitePersistenciaTests`, `IdentidadePersistenciaTests` e o reutilizado `Core.Tests/Dados/ModeloTests.Verificar_ModeloDoContextoTeste_SemViolacoes` passam em todas as linhas de `Sgbds.Todos`.
4. `Comunidade.Tests`: `ComandosTests.ExecutarAsync_MigrarBaseVazia_AplicaTodas` (alterado) e os reutilizados `ModeloTests.HasPendingModelChanges_ModeloDaComunidade_Falso` e `Verificar_ModeloDaComunidade_SemViolacoes` passam em todas as linhas (critério 3 da especificação).
5. `UtilizadorStoreTests` passa em todas as linhas de `Sgbds.Todos`.
6. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer` lista, em cada projecto, só `*_AutoRegisto.cs`, `*_AutoRegisto.Designer.cs` e o snapshot. Em cada `*_AutoRegisto.cs`: `rg -c "migrationBuilder.CreateTable"` dá 1 e `rg -c "migrationBuilder.AddColumn"` dá 1; `rg "filter:"` sai vazio.
7. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core/Dados/ModeloExtensions.cs src/Simansoft.SiGestao.Core/Dados/IsolamentoInterceptor.cs src/Simansoft.SiGestao.Core/Identidade/GestorAcessos.cs src/Simansoft.SiGestao.SampleData src/Simansoft.SiGestao.Testing src/Simansoft.SiGestao.Comunidade Directory.Packages.props` sai vazio.
8. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

**`Utilizador`** (`Core/Identidade/Utilizador.cs`):
- `bool EmailConfirmado`, campo `_emailConfirmado`, getter público, setter `internal`, igual ao `Activo`: valor diferente renova o carimbo, igual não. O construtor deixa-o `false` (não ganha parâmetro).
- A validação e normalização do email do construtor passa, sem mudar comportamento nem mensagem, para `internal static string NormalizarEmail(string email)`, que devolve o normalizado ou lança a `ArgumentException` de `MensagemEmail()` (`ParamName "email"`). O construtor chama-o. O `Convite` reutiliza-o.

**`EstadoConvite`** (`Core/Identidade/EstadoConvite.cs`): `public enum EstadoConvite { Pendente = 1, Aceite = 2, Cancelado = 3 }`, com comentários XML. Grava-se como `int` pela convenção do EF, sem conversão nem `HasColumnType`.

**`Convite : EntidadeDeEmpresa`** (`Core/Identidade/Convite.cs`), `public sealed class`, como o `Acesso`:
- `internal static readonly TimeSpan Validade = TimeSpan.FromDays(7);` (a fase 2 usa-o no reenvio).
- `internal Convite(string email, Guid perfilId, Guid convidadoPorId, TimeProvider relogio)`: `ThrowIfNull(relogio)`; `EmailNormalizado = Utilizador.NormalizarEmail(email)`; `perfilId == Guid.Empty` → `ArgumentException("O perfil do convite é obrigatório.", nameof(perfilId))`; `convidadoPorId == Guid.Empty` → `ArgumentException("Quem convida é obrigatório.", nameof(convidadoPorId))`; `Estado = Pendente`; `ExpiraEm = relogio.GetUtcNow().UtcDateTime + Validade` (UTC). Construtor interno: só o `Core` cria convites (fase 2) e o `SampleData`, que já tem `InternalsVisibleTo` (fase 10).
- Construtor privado sem validação para o EF (`Email` e `EmailNormalizado` a `string.Empty`).
- `string Email`, `string EmailNormalizado`, `Guid ConvidadoPorId`, `DateTime ExpiraEm`: `private set`. `Guid? PerfilId { get; private set; }` (o EF põe-no a nulo pelo `ClientSetNull`). `EstadoConvite Estado { get; internal set; }`. A fase 2 acrescenta o que precisar (reenvio); nada mais agora.
- `public bool Expirado(TimeProvider relogio)`: `ThrowIfNull`; `Estado == Pendente && relogio.GetUtcNow().UtcDateTime >= ExpiraEm`. O convite vale enquanto o instante actual é anterior à `ExpiraEm`. Mesmo padrão do `Empresa.Hoje(TimeProvider)`.

**`SiGestaoDbContext`**, no `OnModelCreating`, depois do `Acesso`:
```csharp
var convite = modelBuilder.EntidadeDeEmpresa<Convite>(this)
    .ReferenciaDeEmpresa<Convite, Perfil>(c => c.PerfilId, DeleteBehavior.ClientSetNull);
convite.Property(c => c.Email).HasMaxLength(256);
convite.Property(c => c.EmailNormalizado).HasMaxLength(256);
convite.HasOne<Utilizador>().WithMany().HasForeignKey(c => c.ConvidadoPorId)
    .OnDelete(DeleteBehavior.Restrict).HasConstraintName("FK_Convite_ConvidadoPor");
convite.HasIndex([nameof(EntidadeDeEmpresa.EmpresaId), nameof(Convite.EmailNormalizado)], "IX_Convite_Empresa_Email");
```
Identificadores: `PK_Convite` 10, `AK_Convite_Empresa` 18, `FK_Convite_Empresa` 18, `FK_Convite_Perfil` 17, `IX_Convite_Perfil` 17 (do `ReferenciaDeEmpresa`), `FK_Convite_ConvidadoPor` 23, `IX_Convite_ConvidadoPorId` 25 (por omissão, como o `IX_Acesso_UtilizadorId`), `IX_Convite_Empresa_Email` 24, não único. O `EmailConfirmado` mapeia-se pela convenção (campo de apoio). O `<summary>` da classe passa a citar os convites. Nada muda no `Preparar`. Sem cascatas novas: nenhum caminho múltiplo no SQL Server.

**`UtilizadorStore`** (`Api/Seguranca/UtilizadorStore.cs`): `GetEmailConfirmedAsync` → `Ler(user, u => u.EmailConfirmado, ...)`; `SetEmailConfirmedAsync` → `Escrever(user, u => u.EmailConfirmado = confirmed, ...)`. Apaga o comentário `ponytail:`. O `ConfirmacaoUtilizador` não muda: a entrada continua a não depender do email confirmado.

## Migração `AutoRegisto`

Na raiz, como a `Identidade` (`docs/guias/criar-uma-distro.md`, nome trocado); não precisa de base:
```
dotnet tool restore
dotnet ef migrations add AutoRegisto --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql -- PostgreSql
dotnet ef migrations add AutoRegisto --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer -- SqlServer
```
Cada `Up` acrescenta a coluna `EmailConfirmado` (`bool` não nulo, `defaultValue: false`, gerado pelo EF: as contas existentes ficam por confirmar, como a secção 5 pede para as criadas pelo administrador) e cria a tabela `Convite` com as chaves e índices acima. Ficheiros gerados, não editados.

## Testes a escrever

Unitários como o `UtilizadorTests` (mensagem e `ParamName`); integração em `Theory` sobre `Sgbds.Todos` com `BaseTeste` (empresas A e B) e `ContextoTeste`, como o `IdentidadePersistenciaTests` (auxiliares `GravarUtilizadorAsync`, `GravarPerfilAsync`, `LerAsync<T>` copiados para o ficheiro novo). Relógio: `new RelogioFixo(new DateTimeOffset(2026, 12, 16, 10, 0, 0, TimeSpan.Zero))` (segundos inteiros, para sobreviver à truncagem ao microssegundo).

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Core.Tests/Identidade/UtilizadorTests.cs` | `Construtor_DadosValidos_ActivoSemPalavraPasseComCarimbo` (alterado) | também `Assert.False(EmailConfirmado)` |
| idem | `Alterar_EstadoOuMarcaDiferente_MudaCarimbo` / `Alterar_EstadoOuMarcaIgual_MantemCarimbo` (alterados) | `enum Campo` ganha `EmailConfirmado`, `Ler`/`Definir` tratam-no; nova `InlineData(Campo.EmailConfirmado)` em cada → carimbo novo / igual |
| `Core.Tests/Identidade/ConviteTests.cs` | `Construtor_DadosValidos_PendenteQueExpiraEmSeteDias` | `Ana.Silva@Exemplo.Test`, dois `Guid` novos, relógio fixo → `Email` igual, `EmailNormalizado == "ANA.SILVA@EXEMPLO.TEST"`, ids guardados, `Pendente`, `ExpiraEm == agora + 7 dias`, `Kind == Utc`; email de 256 aceite |
| idem | `Construtor_EmailInvalido_LancaArgumentException` | `[MemberData(nameof(UtilizadorTests.EmailsInvalidos), MemberType = typeof(UtilizadorTests))]` → mensagem do email, `email` |
| idem | `Construtor_IdVazio_LancaArgumentException` | `perfilId` vazio → «O perfil do convite é obrigatório.», `perfilId`; `convidadoPorId` vazio → «Quem convida é obrigatório.», `convidadoPorId` |
| idem | `Relogio_Nulo_LancaArgumentNullException` | construtor e `Expirado` com `null` → `ArgumentNullException`, `relogio` |
| idem | `Expirado_EstadoEInstante_DevolveSoPendenteVencido` | `Theory` (estado, segundos depois da `ExpiraEm`, esperado): `Pendente,-1,false`; `Pendente,0,true`; `Pendente,1,true`; `Aceite,1,false`; `Cancelado,1,false` (estado pelo setter interno) |
| `Core.Tests/Identidade/ConvitePersistenciaTests.cs` | `Ler_ConviteGravado_DevolveCampos` | gravado em A → todos os campos, `EmpresaId == A`, `Versao == 1`, `ExpiraEm` igual e UTC, `Estado == Pendente` |
| idem | `Model_Convite_NomesTamanhosEChavesDaEspecificacao` | os identificadores da tabela acima, exactamente esses, todos ≤ 30; filtro «Empresa»; `Email` e `EmailNormalizado` 256 e não nulos; `PerfilId` nulo; `IX_Convite_Empresa_Email` em `(EmpresaId, EmailNormalizado)` não único; `FK_Convite_Perfil` em `(EmpresaId, PerfilId)` para `AK_Perfil_Empresa`, `ClientSetNull`; `FK_Convite_ConvidadoPor` em `ConvidadoPorId` para `Utilizador`, `Restrict`; `FK_Convite_Empresa` `Restrict`; `Estado` com conversor para `int` (`GetTypeMapping().Converter!.ProviderClrType`) |
| idem | `SaveChanges_DoisConvitesDoMesmoEmailNaEmpresa_Grava` | dois convites para o mesmo email em A → dois gravados (o índice não é único: histórico) |
| idem | `SaveChanges_PerfilApagadoComConvitesCarregados_PoeReferenciaANulo` | perfil P em A; um convite `Aceite` e um `Cancelado` com P; num contexto novo de A, carrega os convites de P, `Remove(P)` → P apagado; os dois com `PerfilId == null`, `EmpresaId == A`, `Versao == 2` |
| idem | `SaveChanges_PerfilApagadoComConvitesPorCarregar_LancaDbUpdateException` | idem sem carregar os convites → `DbUpdateException`; perfil e convites intactos (a base não faz `SET NULL`) |
| idem | `SaveChanges_ConviteComPerfilDeOutraEmpresa_LancaDbUpdateException` | em A, convite com perfil de B → excepção; nenhum convite |
| idem | `SaveChanges_UtilizadorQueConvidouApagado_LancaDbUpdateException` | `Remove` do autor em `Abrir(null)` → excepção; utilizador e convite ficam (sem cascata) |
| idem | `Ler_ConvitesNoutraEmpresa_NaoDevolve` | gravado em A; `Abrir(B)` e `Abrir(null)` → vazio; `Abrir(A)` → um |
| `Api.Tests/Seguranca/UtilizadorStoreTests.cs` | `EmailConfirmado_LigarEDesligar_GravaELeComCarimboNovo` | `Sgbds.Todos`; store do contentor: `GetEmailConfirmedAsync` falso; `SetEmailConfirmedAsync(true)` + `UpdateAsync` → lido com `EmailConfirmado`, carimbo novo, `Versao + 1`, e `UserManager.IsEmailConfirmedAsync` verdadeiro num âmbito novo; depois `false` + `UpdateAsync` → falso e outro carimbo |
| idem | `Store_OperacaoNaoSuportada_LancaNotSupportedException` (alterado) | sai `Operacao.ConfirmarEmail` do `enum`, do `CasosOperacao` e do `switch` |
| `Comunidade.Tests/ComandosTests.cs` | `ExecutarAsync_MigrarBaseVazia_AplicaTodas` (alterado) | também `_AutoRegisto`; `Set<Convite>().CountAsync()` dá 0; `Set<Utilizador>().CountAsync(u => u.EmailConfirmado)` dá 0 (a coluna existe) |

Contagem: `ConviteTests` 5 métodos; `ConvitePersistenciaTests` 8 métodos por SGBD; 1 método novo e 4 alterados nos outros. **Membros novos:** os do desenho (`EmailConfirmado`, `NormalizarEmail`, `EstadoConvite`, `Convite`, `Validade`, `Expirado`).

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Identidade/Utilizador.cs`: `EmailConfirmado`; `NormalizarEmail` extraído.
- `src/Simansoft.SiGestao.Core/Identidade/EstadoConvite.cs` e `Convite.cs` (novos).
- `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`: configuração do `Convite`; `<summary>`.
- `src/Simansoft.SiGestao.Comunidade.Migrations.{PostgreSql,SqlServer}/Migrations/`: `*_AutoRegisto.cs`, `.Designer.cs` e snapshot, gerados.
- `src/Simansoft.SiGestao.Api/Seguranca/UtilizadorStore.cs`: lê e grava o `EmailConfirmado`.
- Testes (testador): `ConviteTests.cs` e `ConvitePersistenciaTests.cs` (novos); `UtilizadorTests.cs`, `UtilizadorStoreTests.cs`, `ComandosTests.cs`.
- `docs/guias/convencoes.md` (documentador).

## Riscos

- **Regressão:** o `ContextoTeste` passa a criar a tabela `Convite` em todos os testes do `Core.Tests`. O `Verificar` privado do `IdentidadePersistenciaTests` exige `Restrict` em todas as chaves além de `FK_PerfilPermissao_Perfil`: por isso o teste do modelo do `Convite` fica no ficheiro novo, com as suas verificações, e não chama esse auxiliar. Os testes existentes do `Utilizador` e do `Perfil` contam índices só dessas entidades, que não mudam. A entrada não muda: o `ConfirmacaoUtilizador` ignora o email confirmado.
- **Carimbo ao confirmar:** ligar o `EmailConfirmado` renova o carimbo (decisão do índice), por isso a confirmação da fase 5 termina as sessões abertas dessa conta. A fase 5 di-lo no `api.md`.
- **Portabilidade:** sem SQL, sem `HasColumnType`, sem índices filtrados; `IX_Convite_Empresa_Email` não único por o filtro pelo `Estado` não ser portável (ADR 0004). O `ClientSetNull` sobre chave composta foi provado nos dois SGBD (evidência da especificação da plataforma): sem os convites carregados a base recusa, com eles o EF põe a nulo só o `PerfilId`. A comparação do `EmailNormalizado` segue a colação de cada SGBD, como no `Utilizador`.
- **AOT:** tipos concretos no `EntidadeDeEmpresa<Convite>` e no `ReferenciaDeEmpresa`, já anotados; enum como `int` pela convenção; `TimeProvider` sem reflexão.
- **Concorrência:** nenhuma nova nesta fase; a `Versao` cobre alterações. «Um só pendente por empresa e email» e o bloqueio são da fase 2.
- **Segurança:** o email não entra em mensagens de erro. Gravar `Estado` ou um `Convite` fora do `GestorConvites` fica por convenção, como o `Acesso` (o `revisor-pr` verifica-o a partir da fase 2).

## Etapas condicionais

- **Revisão de dados: sim.** Entidade nova com referência de empresa `ClientSetNull`, chave simples para o `Utilizador`, coluna nova numa tabela com dados e migração nos dois provedores.
- **Documentação: sim, `convencoes.md`.** Em «Modelo de dados»: o `Convite` é de empresa, com a referência ao perfil em `ClientSetNull` (quem apaga o perfil carrega antes os convites aceites e cancelados) e a referência a quem convidou numa chave simples com nome à mão (`FK_Convite_ConvidadoPor`); «Expirado» não se guarda, calcula-se com o `TimeProvider`; o `EmailConfirmado` tem setter interno e renova o carimbo, como o `Activo`; o email do convite segue a validação e a normalização do `Utilizador`. Sem ADR novo nem `CHANGELOG.md` (só acrescenta tipos públicos).
