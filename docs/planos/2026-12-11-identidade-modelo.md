# Fase 3 da identidade — `identidade-modelo`

Fase 3 de `docs/planos/2026-12-10-identidade.md`. Contrato: secção 5 («Modelo de dados») e secção 10 (migração `Identidade`, testes) de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0014, 0015, 0019, 0025 e 0028. Decisões do índice: 1 (todas as linhas de `Sgbds.Todos` contam), 4 (um só índice único `IX_PerfilPermissao_PerfilPerm` em `(EmpresaId, PerfilId, Permissao)`), 5 (o `SaveChanges` recusa o perfil Administrador alterado ou eliminado; `Acesso` com setters internos) e 6 (sem regras novas no `IsolamentoInterceptor`). Interpretações 1 (pasta `Core/Identidade/`, configuração no `SiGestaoDbContext`), 3 (uma só migração), 8 (email em maiúsculas invariantes, como o Identity) e 12 (estados não listados seguem a tabela da secção 7). As especificações do 3b e do 3c não pedem campos ao `Utilizador` nesta migração: o `EmailConfirmado` chega na `AutoRegisto` e as passkeys e logins externos em tabelas próprias na `FormasEntrada`.

## Objectivo

O `Core` passa a ter `Utilizador` (global), `Perfil`, `PerfilPermissao` e `Acesso` (de empresa), com a validação dos campos, o email normalizado e o carimbo de segurança renovado quando mudam o estado activo ou a marca de administrador da instalação; o `SiGestaoDbContext` configura-os com os nomes da especificação e recusa alterar ou apagar o perfil Administrador. A Comunidade recebe a migração `Identidade` nos dois provedores.
**Fora:** criar o perfil Administrador de uma empresa e o primeiro acesso, dar, mudar e retirar acessos, mudar `Activo` e `AdministradorInstalacao`, a regra «cabe» e os últimos administradores (fase 4, `GestorAcessos`); os membros com que o `UtilizadorStore` grava hash, carimbo, falhas, bloqueio e `MudarPalavraPasse` (fase 5, que pode alterar `Utilizador.cs`, como o índice prevê); alterar as permissões de um perfil existente (fase 9); `IsolamentoInterceptor.cs`, `ModeloExtensions.cs`, o `SampleData` e o projecto `Comunidade`; validar o formato do email (dúvida 3).

## Critérios de aceitação

1. `dotnet build` passa (avisos como erros, `IsAotCompatible`); `git diff origin/main -- src | rg "SuppressMessage|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGeneric|Regex" src/Simansoft.SiGestao.Core/Identidade` saem vazios.
2. `UtilizadorTests` e `PerfilTests` passam em todas as linhas do CI, também `windows-latest` e `macos-26-intel` (sem SGBD).
3. `IdentidadePersistenciaTests` e o reutilizado `Core.Tests/Dados/ModeloTests.Verificar_ModeloDoContextoTeste_SemViolacoes` (o `ContextoTeste` herda as quatro entidades) passam em todas as linhas de `Sgbds.Todos`.
4. `Comunidade.Tests`: `ComandosTests.ExecutarAsync_MigrarBaseVazia_AplicaTodas` (alterado) e os reutilizados `ModeloTests.HasPendingModelChanges_ModeloDaComunidade_Falso` e `Verificar_ModeloDaComunidade_SemViolacoes` passam em todas as linhas (critério 5 da especificação).
5. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer` lista, em cada projecto, só `*_Identidade.cs`, `*_Identidade.Designer.cs` e o snapshot. Em cada `*_Identidade.cs`, `rg -c "migrationBuilder.CreateTable"` dá 4; `rg '"IX_PerfilPermissao_Perfil"' src` e `rg "filter:" src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer/Migrations/*_Identidade.cs` saem vazios.
6. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core/Dados/IsolamentoInterceptor.cs src/Simansoft.SiGestao.Core/Dados/ModeloExtensions.cs src/Simansoft.SiGestao.SampleData src/Simansoft.SiGestao.Comunidade Directory.Packages.props` sai vazio.
7. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

Padrão da `Empresa` e da `Serie`: `public sealed class`, construtor público ou interno que valida, construtor privado sem validação para o EF, campos de apoio `_camelCase` onde o setter tem lógica (o EF lê e escreve o campo, por isso materializar não valida nem renova o carimbo). Validação por ciclos e comparações, sem `Regex`. Mensagens constantes, sem dados de outra empresa.

**`Utilizador : Entidade`** (`Identidade/Utilizador.cs`):
- `public Utilizador(string nome, string email, bool administradorInstalacao = false)`: `Activo = true`, `HashPalavraPasse = null`, `TentativasFalhadas = 0`, `BloqueadoAte = null`, `MudarPalavraPasse = false`, carimbo novo.
- `string Nome` (setter público, campo `_nome`): `IsNullOrWhiteSpace` ou mais de 200 → `ArgumentException`, `ParamName "nome"`, «O nome deve ter entre 1 e 200 caracteres.» (a da `Empresa`). Não mexe no carimbo.
- `string Email` (`private set`) e `string EmailNormalizado` (`private set`) = `email.Normalize().ToUpperInvariant()`, exactamente o `UpperInvariantLookupNormalizer` do Identity (interpretação 8; o store usa-o também como nome de utilizador normalizado). Email nulo, só espaços, com espaço no início ou no fim (dúvida 1), ou com `Email` ou `EmailNormalizado` acima de 256 → `ArgumentException`, `ParamName "email"`, «O email é obrigatório, com até 256 caracteres e sem espaços no início nem no fim.»
- `bool Activo` e `bool AdministradorInstalacao`: getter público, setter `internal` (dúvida 2), campos `_activo` e `_administradorInstalacao`; um valor diferente do actual renova o carimbo, um igual não.
- `string CarimboSeguranca` (`private set`): `Convert.ToHexString(RandomNumberGenerator.GetBytes(16))`, 32 caracteres, renovado por um método privado.
- `string? HashPalavraPasse`, `int TentativasFalhadas`, `DateTime? BloqueadoAte` (UTC, pelo `UtcConverter` existente), `bool MudarPalavraPasse`: getter público, `private set`; a fase 5 decide o que expõe ao store.

**`Perfil : EntidadeDeEmpresa`** (`Identidade/Perfil.cs`):
- `public Perfil(string nome, IEnumerable<string> permissoes, CatalogoPermissoes catalogo)`: `ThrowIfNull` nos dois últimos; valida o nome; cada código tem de dar `catalogo.Contem(codigo)` (exacto), senão `ArgumentException`, `ParamName "permissoes"`, «A permissão «{codigo}» não existe no catálogo.»; repetido (ordinal) → «A permissão «{codigo}» está repetida no perfil.» Cria um `new PerfilPermissao(Id, codigo)` por código em `internal List<PerfilPermissao> Permissoes { get; } = []`, como a `Serie.Contadores`. Lista vazia é válida («Consulta»). O `Core` não depende do contentor: quem cria o perfil passa o catálogo que resolveu (API, `GestorAcessos`, semeador).
- `string Nome` (setter público, campo `_nome`): `IsNullOrWhiteSpace`, mais de 100 ou espaço nas pontas (dúvida 1) → `ArgumentException`, `ParamName "nome"`, «O nome do perfil deve ter entre 1 e 100 caracteres, sem espaços no início nem no fim.»; num perfil Administrador → `InvalidOperationException`, «O perfil Administrador não se altera nem se apaga.»
- `bool Administrador` (`private set`). `internal static Perfil CriarAdministrador()`: `Nome = "Administrador"`, `Administrador = true`, sem linhas. Só o `Core` o cria (a fase 4 chama-o); o construtor público dá sempre `false`. A unicidade do Administrador por empresa vai para a base sem índice filtrado (próprio de cada SGBD): o `Preparar` só deixa gravar a marca com o nome «Administrador», e o `IX_Perfil_EmpresaId_Nome` recusa o segundo (acrescento aprovado; ver `Preparar`).

**`PerfilPermissao : EntidadeDeEmpresa`** (`Identidade/PerfilPermissao.cs`): `internal PerfilPermissao(Guid perfilId, string permissao)`; `Guid PerfilId` e `string Permissao` com `private set`. O `EmpresaId` vem do perfil pela navegação, como o do contador da continuação.

**`Acesso : EntidadeDeEmpresa`** (`Identidade/Acesso.cs`): `internal Acesso(Guid utilizadorId, Guid perfilId)`; `Guid UtilizadorId { get; private set; }` (não muda) e `Guid PerfilId { get; internal set; }` (dúvida 5 do índice). Sem navegações. Um `Remove` de um acesso fora do `GestorAcessos` não é travado: convenção, verificada pelo `revisor-pr`.

**Estados da secção 7 (interpretação 12):** `ArgumentException` destes construtores e setters → 400 nas fases 8 e 9; perfil Administrador → 409, que a API devolve antes do `SaveChanges`.

## Configuração no `SiGestaoDbContext`

No `OnModelCreating`, depois da numeração, por esta ordem (o `Perfil` antes das referências a ele). Nomes com o comprimento:

| Entidade | Configuração | Identificadores |
|---|---|---|
| `Utilizador` | `modelBuilder.Entity<Utilizador>`, sem filtro; `Nome` 200, `Email` 256, `EmailNormalizado` 256, `HashPalavraPasse` 500 (nulo), `CarimboSeguranca` 100; `HasIndex(EmailNormalizado).IsUnique().HasDatabaseName(...)` | `PK_Utilizador` 13, `IX_Utilizador_EmailNormalizado` 30 |
| `Perfil` | `EntidadeDeEmpresa<Perfil>(this)`; `Nome` 100; `HasIndex([EmpresaId, Nome], "IX_Perfil_EmpresaId_Nome").IsUnique()` | `PK_Perfil` 9, `AK_Perfil_Empresa` 17, `FK_Perfil_Empresa` 17, `IX_Perfil_EmpresaId_Nome` 24 |
| `PerfilPermissao` | `EntidadeDeEmpresa<PerfilPermissao>(this).ReferenciaDeEmpresa<PerfilPermissao, Perfil>(p => p.PerfilId, Cascade, navegacaoInversa: p => p.Permissoes)`; `Permissao` 100; `HasIndex([EmpresaId, PerfilId, Permissao], "IX_PerfilPermissao_PerfilPerm").IsUnique()`, que tira o `IX_PerfilPermissao_Perfil` como em `ContadorSerie` | `PK_PerfilPermissao` 18, `AK_PerfilPermissao_Empresa` 26, `FK_PerfilPermissao_Empresa` 26, `FK_PerfilPermissao_Perfil` 25, `IX_PerfilPermissao_PerfilPerm` 29 |
| `Acesso` | `EntidadeDeEmpresa<Acesso>(this).ReferenciaDeEmpresa<Acesso, Perfil>(a => a.PerfilId, Restrict)`; `HasOne<Utilizador>().WithMany().HasForeignKey(a => a.UtilizadorId).OnDelete(Restrict).HasConstraintName("FK_Acesso_Utilizador")` (chave simples, ADR 0025 «fora da regra»); `HasIndex([EmpresaId, UtilizadorId], "IX_Acesso_Empresa_Utilizador").IsUnique()` | `PK_Acesso` 9, `AK_Acesso_Empresa` 17, `FK_Acesso_Empresa` 17, `FK_Acesso_Perfil` 16, `IX_Acesso_Perfil` 16, `FK_Acesso_Utilizador` 20, `IX_Acesso_UtilizadorId` 22 (por omissão), `IX_Acesso_Empresa_Utilizador` 28 |

Eliminação: só `FK_PerfilPermissao_Perfil` em cascata; as outras `Restrict`. Um só caminho de cascata, por isso sem o erro 1785 do SQL Server. Todas as colunas dos índices únicos são não nulas, por isso o provedor SQL Server não gera índices filtrados (critério 5).

**`Preparar`**, junto das recusas da numeração e antes da `Empresa`: `entrada is { Entity: Perfil perfil, State: Modified or Deleted }` com `Administrador` verdadeiro no valor original ou no actual → `InvalidOperationException`, «O perfil Administrador não se altera nem se apaga.» A criação distingue-se pelo estado: `Added` passa, e só o `CriarAdministrador()` interno produz `Administrador = true`. Recusa também o `Update` de um Administrador desligado, a marca retirada ou dada por `Entry(...).Property(...)`, e o `Remove`. Acrescento aprovado: `entrada is { Entity: Perfil, State: Added }` com `Administrador` verdadeiro e `Nome` diferente de «Administrador» (ordinal) → `InvalidOperationException`, «O perfil Administrador só se cria com o nome «Administrador».» Assim, toda a linha gravada pelo `SaveChanges` com a marca tem esse nome, e o índice único `IX_Perfil_EmpresaId_Nome` garante um só Administrador por empresa nos dois SGBD. O `<summary>` da classe passa a citar as duas regras.

**Colação, sem nada próprio de um SGBD.** PostgreSQL com colação determinística: igualdade byte a byte, espaços finais contam. SQL Server, LocalDB e Azure SQL Database com a colação por omissão (`SQL_Latin1_General_CP1_CI_AS`): ignora maiúsculas, largura e espaços finais. O que cada índice garante de facto:
- `IX_Utilizador_EmailNormalizado`: nos dois, dois emails que só diferem na capitalização ou na composição Unicode, porque o `Core` normaliza antes; o SQL Server recusa ainda pares iguais para a colação (por exemplo, letras de largura total), raros num email. Os espaços nas pontas recusam-se no construtor (dúvida 1).
- `IX_Perfil_EmpresaId_Nome`: o mesmo texto nos dois; «Consulta» e «consulta» só o SQL Server recusa.
- `IX_PerfilPermissao_PerfilPerm`: igual nos dois, porque os códigos vêm do catálogo, sem repetidos na capitalização (fase 2), e o `Contem` é exacto.
- `IX_Acesso_Empresa_Utilizador`: `Guid`, igual nos dois.

Os testes afirmam só o que vale nos dois: email noutra capitalização recusado; nome de perfil com o mesmo texto recusado. Nenhum teste depende de maiúsculas no nome do perfil.

## Migração `Identidade`

Na raiz, como a `Numeracao`, com os comandos de `docs/guias/criar-uma-distro.md` e o nome trocado:

```
dotnet tool restore
dotnet ef migrations add Identidade --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.PostgreSql -- PostgreSql
dotnet ef migrations add Identidade --startup-project src/Simansoft.SiGestao.Comunidade --project src/Simansoft.SiGestao.Comunidade.Migrations.SqlServer -- SqlServer
```

Cada uma cria as tabelas `Utilizador`, `Perfil`, `PerfilPermissao` e `Acesso` com as chaves e índices da tabela acima, e só acrescenta: nenhuma tabela existente muda. Ficheiros gerados, não editados. Confirma-se pelo critério 5, pelo `HasPendingModelChanges()` falso e pelo `VerificadorModelo` sem violações (critério 4).

## Testes a escrever

Unitários em `Core.Tests/Identidade/`, como o `SerieTests` (mensagem exacta e `ParamName`); integração em `Theory` sobre `Sgbds.Todos`, com `BaseTeste` (empresas A e B) e `ContextoTeste`, como o `SeriePersistenciaTests`. Catálogo dos testes: `new CatalogoPermissoes(PermissoesBase.Todas)`, salvo onde se diz. Perfis e acessos gravam-se com `Abrir(empresa)`, utilizadores com `Abrir(null)`; leituras de verificação com `IgnoreQueryFilters().AsNoTracking()`.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `UtilizadorTests.cs` | `Construtor_DadosValidos_ActivoSemPalavraPasseComCarimbo` | «Ana», `ana@exemplo.test`; e nome de 200 com email de 256 → valores guardados; `Activo`, sem hash, 0 falhas, sem bloqueio, sem `MudarPalavraPasse`, sem marca; carimbo de 32 caracteres, diferente entre dois utilizadores |
| idem | `Construtor_AdministradorInstalacao_GuardaMarca` | `administradorInstalacao: true` → marca e `Activo` |
| idem | `Construtor_NomeInvalido_LancaArgumentException` | `""`, `"   "`, `null`, 201 → mensagem do nome, `nome` |
| idem | `Construtor_EmailInvalido_LancaArgumentException` | `""`, `"   "`, `null`, 257, `" ana@exemplo.test"`, `"ana@exemplo.test "` → mensagem do email, `email` |
| idem | `Construtor_Email_NormalizaEmMaiusculasInvariantes` | `Ana.Silva@Exemplo.Test` → `ANA.SILVA@EXEMPLO.TEST`; `jose` + U+0301 + `@exemplo.test` → `JOS` + U+00C9 + `@EXEMPLO.TEST` |
| idem | `Construtor_EmailNaCulturaTurca_MesmaNormalizacao` | `CurrentCulture = tr-TR` (reposta no `finally`), `info@exemplo.test` → `INFO@EXEMPLO.TEST` |
| idem | `Nome_Alterado_GuardaSemMudarCarimbo` / `Nome_Invalido_LancaArgumentException` | «Ana Maria» → guardado, carimbo igual / `""`, 201 → `nome` |
| idem | `Alterar_EstadoOuMarcaDiferente_MudaCarimbo` / `Alterar_EstadoOuMarcaIgual_MantemCarimbo` | `enum Campo { Activo, AdministradorInstalacao }`: valor oposto → carimbo novo / mesmo valor → igual |
| `PerfilTests.cs` | `Construtor_PermissoesDoCatalogo_CriaUmaLinhaPorCodigo` | «Consulta» com `[]`; «IT» com `Acessos.Gerir` e `Utilizadores.RedefinirPalavraPasse`; nome de 100 → `Administrador` falso, linhas com `PerfilId == perfil.Id` e os códigos pela ordem |
| idem | `Construtor_NomeInvalido_LancaArgumentException` | `""`, `"  "`, `null`, 101, `" IT"`, `"IT "` → mensagem do nome, `nome` |
| idem | `Construtor_CodigoForaDoCatalogo_LancaArgumentException` | catálogo sem `Empresa.Alterar`: `Empresa.Alterar`, `perfis.gerir`, `Vendas.Emitir`, `""`, `null` → mensagem com o código, `permissoes` |
| idem | `Construtor_CodigoRepetido_LancaArgumentException` | `Perfis.Gerir` duas vezes → mensagem do repetido, `permissoes` |
| idem | `Construtor_ArgumentoNulo_LancaArgumentNullException` | `permissoes` nulo; `catalogo` nulo |
| idem | `CriarAdministrador_SemArgumentos_ChamaSeAdministradorSemLinhas` | → `Nome == "Administrador"`, `Administrador`, `Permissoes` vazio |
| idem | `Nome_PerfilAdministrador_LancaInvalidOperationException` / `Nome_PerfilNormal_Altera` | atribuir «Outro» → mensagem do Administrador / guardado |
| `IdentidadePersistenciaTests.cs` | `Ler_UtilizadorGravado_DevolveCamposEMesmoCarimbo` | lido num contexto novo → todos os campos, `Versao == 1`, carimbo igual ao gravado (prova os campos de apoio) |
| idem | `SaveChanges_EmailRepetidoNoutraCapitalizacao_LancaDbUpdateException` | `ana@exemplo.test`, depois `ANA@Exemplo.Test` → `DbUpdateException`; um utilizador |
| idem | `SaveChanges_NomeDoPerfilRepetidoNaEmpresa_LancaDbUpdateException` / `SaveChanges_NomeDoPerfilNoutraEmpresa_Grava` | «IT» duas vezes em A → excepção, um perfil / «IT» em A e em B → dois |
| idem | `SaveChanges_PermissaoRepetidaNoPerfil_LancaDbUpdateException` | «IT» com `Perfis.Gerir`; noutro contexto `new PerfilPermissao(perfil.Id, "Perfis.Gerir")` → excepção; uma linha |
| idem | `SaveChanges_PerfilApagado_ApagaPermissoes` | «IT» com duas; `Remove` sem as carregar → perfil e linhas desaparecem (cascata da base) |
| idem | `SaveChanges_SegundoAcessoNaEmpresa_LancaDbUpdateException` / `SaveChanges_AcessoNoutraEmpresa_Grava` | U com P1 em A, depois U com P2 em A → excepção, um acesso / U em A e em B → dois |
| idem | `SaveChanges_AcessoComPerfilDeOutraEmpresa_LancaDbUpdateException` | em A, `new Acesso(u, perfilDeB)` → excepção; nenhum acesso |
| idem | `SaveChanges_PerfilEmUsoApagado_LancaDbUpdateException` / `SaveChanges_UtilizadorComAcessosApagado_LancaDbUpdateException` | `Remove` num contexto novo, sem carregar acessos → excepção; linhas ficam |
| idem | `Ler_PerfisEAcessosNoutraEmpresa_NaoDevolve` | gravados em A; `Abrir(B)` e `Abrir(null)` → `Perfil`, `PerfilPermissao` e `Acesso` vazios; `Abrir(A)` → presentes |
| idem | `SaveChanges_PerfilAdministradorAlteradoOuEliminado_LancaInvalidOperationExceptionEMantemLinha` | `Sgbds.Com(Nome, MarcaRetirada, Eliminado, UpdateDesligado, MarcaDadaAOutro)`: `Entry(...).Property(...)` no nome ou na marca, `Remove`, `Update` de um lido `AsNoTracking`, marca dada a «IT» → mensagem do Administrador; Administrador gravado por `Added` com `Versao == 1`, intacto, e «IT» intacto |
| idem | `SaveChanges_PerfilNovoComMarcaENomeDiferente_LancaInvalidOperationException` | `new Perfil("Outro", [], catalogo)`, `Add`, e `Entry(...).Property(p => p.Administrador).CurrentValue = true` → mensagem do nome do Administrador; nenhum perfil gravado |
| idem | `SaveChanges_SegundoAdministradorNaEmpresa_LancaDbUpdateException` | `Perfil.CriarAdministrador()` em A e em B gravam; um segundo em A, noutro contexto → `DbUpdateException`; um Administrador em cada empresa |
| idem | `SaveChanges_PerfilNormalAlterado_GravaComVersaoSeguinte` | «IT» → «Suporte» → guardado, `Versao == 2` |
| idem | `Model_Identidade_NomesTamanhosEChavesDaEspecificacao` | para as quatro entidades: os identificadores da tabela acima (colunas, unicidade, chave principal, `DeleteBehavior`), todos ≤ 30; tamanhos e nulidade; `Utilizador` sem filtros, as outras com «Empresa»; nenhum `IX_PerfilPermissao_Perfil` |
| `Comunidade.Tests/ComandosTests.cs` | `ExecutarAsync_MigrarBaseVazia_AplicaTodas` (alterado) | também `_Identidade`; `CountAsync()` de `Utilizador`, `Perfil`, `PerfilPermissao` e `Acesso` dá 0 (as tabelas existem) |

Contagem: `UtilizadorTests` 10 métodos, `PerfilTests` 8 métodos (unitários, sem SGBD). `IdentidadePersistenciaTests`: 21 casos por SGBD (17 métodos, um com 5 linhas), 42 no total. `Comunidade.Tests`: 1 caso alterado e 2 reutilizados por SGBD. **Membros novos:** os do desenho. Nos testes, `enum Campo` e `enum Alteracao` e auxiliares privados `GravarUtilizadorAsync`, `GravarPerfilAsync` e `GravarAcessoAsync`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Identidade/Utilizador.cs`, `Perfil.cs`, `PerfilPermissao.cs`, `Acesso.cs` (novos): como no desenho, com comentários XML.
- `src/Simansoft.SiGestao.Core/Dados/SiGestaoDbContext.cs`: configuração das quatro entidades, recusa do Administrador no `Preparar`, `<summary>`.
- `src/Simansoft.SiGestao.Comunidade.Migrations.{PostgreSql,SqlServer}/Migrations/`: `*_Identidade.cs`, `.Designer.cs` e snapshot, gerados.
- Testes (testador): os três ficheiros novos em `Core.Tests/Identidade/` e o `ComandosTests.cs`.
- `docs/arquitectura/visao-geral.md` e `docs/guias/convencoes.md` (documentador).

## Riscos

- **Regressão:** o `ContextoTeste` e o `EnsureCreated` passam a criar quatro tabelas em todos os testes do `Core.Tests` (algum tempo a mais no CI). Sem a migração, `HasPendingModelChanges` fica vermelho: é obrigatória neste pull request. Os testes do modelo existentes só olham para entidades nomeadas, e o `migrar` compara as migrações aplicadas com as do assembly, por isso só o `ComandosTests` muda. O `Semeador` só recusa bases com empresas e não grava identidade até à fase 12. Nenhum código existente grava `Perfil`.
- **EF:** materializar pelo setter renovaria o carimbo; os campos de apoio evitam-no e o `Ler_UtilizadorGravado_...` prova-o. A ausência de `IX_PerfilPermissao_Perfil` depende da convenção que tira o índice coberto; o teste do modelo falha se mudar. Apagar um perfil ou utilizador com dependentes carregados dá antes o erro do `Restrict` do EF: os testes não os carregam.
- **Portabilidade:** sem SQL, sem `HasColumnType`, sem índices filtrados; colação tratada acima. ARM64 e linha `azure` usam o contentor do Azure SQL Database, com a mesma colação por omissão do SQL Server. O nome do perfil com composição Unicode diferente pode colidir no SQL Server e não no PostgreSQL; aceite, sem teste.
- **AOT:** `Entity<Utilizador>()` com tipo concreto, como a `Empresa`; `RandomNumberGenerator` e `string.Normalize` sem reflexão. O `Normalize` precisa de ICU, que o guia de distros já exige (sem `InvariantGlobalization`).
- **Concorrência:** nenhuma nova; o token `Versao` cobre alterações. Os últimos administradores são da fase 4; a unicidade do Administrador por empresa fica na base (acrescento).
- **Segurança:** carimbo de 128 bits criptográficos; mensagens só com o código de permissão que o chamador passou; o hash nunca entra em mensagens. Escritas em lote sobre as tabelas novas e o `Remove` de um `Acesso` fora do `GestorAcessos` ficam por convenção (dúvidas 5 e 6 do índice).

## Etapas condicionais

- **Revisão de dados: sim.** Quatro entidades, duas referências de empresa, uma chave simples, quatro índices únicos e migração nos dois provedores.
- **Documentação: sim.** `visao-geral.md`, «Composição do modelo»: o `SiGestaoDbContext` configura também a identidade; novo ponto sobre `Core/Identidade/` (utilizador global sem filtro, perfil, permissões do perfil e acesso por empresa; o `SaveChanges` recusa alterar ou apagar o perfil Administrador). `convencoes.md`: em «Pastas e namespaces», `Identidade/` passa a existir; em «Modelo de dados», o utilizador é `Entidade` sem filtro e as referências a ele são chaves simples com nome dado à mão quando o por omissão passa de 30; o perfil Administrador só o `Core` o cria e não se altera nem apaga; o perfil só aceita códigos do catálogo, que quem o cria passa; `Acesso`, `Activo` e `AdministradorInstalacao` só o `GestorAcessos` os altera, e um `Remove` de acesso não se faz fora dele; email normalizado e sem espaços nas pontas; o nome do perfil distingue maiúsculas no PostgreSQL e não no SQL Server. Sem ADR novo: o desvio da dúvida 4 do índice é à especificação.
- **`CHANGELOG.md`: não.** Regista só quebras da API pública dos pacotes; esta fase só acrescenta tipos, como a `Numeracao`, que também não teve entrada.

## Dúvidas, decididas

O responsável aprovou o plano em 2026-12-11 com as três recomendações e com um acrescento proposto na conferência do plano: o `Preparar` recusa um perfil novo com a marca `Administrador` e outro nome, para o índice único do nome garantir um só Administrador por empresa (secção «Configuração», `Preparar`).

1. **Espaços nas pontas do email e do nome do perfil.** O SQL Server ignora espaços finais nas comparações e nos índices únicos, o PostgreSQL não; «IT» e «IT » seriam dois perfis num e repetidos no outro. **Recomendação:** recusar (`ArgumentException`), sem aparar em silêncio; o `Nome` do utilizador, fora de índices, segue a `Empresa` e não recusa.
2. **`Activo` e `AdministradorInstalacao` com setters internos.** O índice põe o último administrador da instalação no `GestorAcessos` (fase 4), mas não diz se outro código pode mudar estes campos. **Recomendação:** setters internos, como o `Acesso.PerfilId`, com a marca inicial pelo construtor (para o `criar-administrador` e o `POST utilizadores`). Alternativa: setters públicos e a regra só por convenção.
3. **Formato do email.** A especificação só diz «obrigatório». **Recomendação:** o `Core` não valida o formato; o `UserValidator` do Identity valida-o na fase 5 para quem cria utilizadores pelo `UserManager`. Alternativa: exigir já no `Core` um só `@`, nem no início nem no fim.

## Acertos da revisão

O `guardiao-dados` e o `revisor-pr` não encontraram defeitos de portabilidade nem de integridade nas migrações. Deram estes achados, tratados num regresso ao código:

1. **Nome «Administrador» reservado** (`guardiao-dados`, baixa; `revisor-pr`, N3). A regra do acrescento só ia num sentido: a marca implica o nome. Um perfil normal podia chamar-se «Administrador» (no PostgreSQL também «administrador», que o SQL Server já recusa pelo índice quando o Administrador existe) e ocupar o nome no `IX_Perfil_EmpresaId_Nome`. O construtor público e o setter `Nome` do `Perfil` passam a recusar esse nome, comparado sem distinguir maiúsculas, para os dois SGBD se portarem da mesma forma: `ArgumentException`, `ParamName "nome"`, «O nome «Administrador» está reservado ao perfil Administrador.» Testes: `Construtor_NomeReservado_LancaArgumentException` e `Nome_Reservado_LancaArgumentException`, com «Administrador», «administrador» e «ADMINISTRADOR».
2. **Email que cresce ao normalizar** (`revisor-pr`, N1). O ramo «normalizado acima de 256» não tinha teste. Nova linha em `Construtor_EmailInvalido_LancaArgumentException`: 256 vezes U+0344, que a normalização duplica.
3. **Email com par de substitutos solto** (`revisor-pr`, N1). O `Normalize()` lançava a sua própria `ArgumentException`, em inglês e com `ParamName` «strInput». O construtor passa a responder com a mensagem do email e `ParamName` «email». Nova linha no mesmo teste: `"a\uD800@exemplo.test"`.

Ficam por convenção, como as escritas em lote (dúvida 6 do índice), verificadas pelo `revisor-pr`: escrever o `Id` de um perfil por `Entry(...).Property(...)` para o fazer passar pelo Administrador num `Update` ou `Remove`, e escrever o nome reservado por `Entry(...).Property(...)`. Fechá-las custaria uma leitura à base em cada `SaveChanges` de um perfil. O nome do perfil não é normalizado (composição Unicode); o guia di-lo.

O critério 1 lê-se sem os `*.Designer.cs` das migrações: o `dotnet ef` gera-os com `#pragma warning disable 612, 618`, como os das migrações anteriores.
