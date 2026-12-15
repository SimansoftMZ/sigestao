# Fase 11 da identidade — `criar-administrador`

Fase 11 de `docs/planos/2026-12-10-identidade.md`. Contrato: secções 6 («Palavra-passe», «Palavra-passe temporária», «Segredos»), 9 («Comando `criar-administrador`») e 13 (critério 6) de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0019 (I6) e 0028. **Conferido no código:** o `ConstruirHost` já regista o `UserManager<Utilizador>` com as regras da secção 6 (12 caracteres, sem composição) e os erros em português (`DescritorErrosIdentity`); `new Utilizador(nome, email, administradorInstalacao: true)` cria activo e com `MudarPalavraPasse = false`; o `WebApplication.CreateBuilder(args)` ignora argumentos sem `--` nem `=`; há 7 chamadas a `Comandos.ExecutarAsync` nos testes (5 no `ComandosTests`, 2 no `SemearTests`), não 6. **Sem migração, sem mudança no modelo, sem pacotes novos.**

## Objectivo

`criar-administrador --email <email> --nome <nome>` cria o primeiro administrador da instalação, com a palavra-passe lida só da entrada padrão (sem eco num terminal) e validada pelo `UserManager` do host. Recusa, com código 1 e mensagem em português, argumentos em falta, palavra-passe inválida, migrações pendentes e um administrador da instalação activo já existente.
**Fora:** palavra-passe no `semear` (fase 12, que reutiliza o `LerPalavraPasse`); endpoints (fase 8); tudo no `Api`, `Api.Contracts`, `Api.Tests` e `Core`.

## Critérios de aceitação

1. `dotnet build` sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` sai vazio.
2. `git diff --name-only origin/main` só lista `Comandos.cs`, `Program.cs`, os três ficheiros de teste e `docs/guias/criar-uma-distro.md` (mais este plano); nada em `src/Simansoft.SiGestao.Api*`, `tests/Simansoft.SiGestao.Api*`, `Core`, migrações nem `Directory.Packages.props`.
3. Os testes da tabela passam em todas as linhas do CI; os sem base passam localmente com o Docker parado: `dotnet test --no-build --filter-not-trait "Sgbd=PostgreSql" --filter-not-trait "Sgbd=SqlServer"`.
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; os testes existentes do `ComandosTests` e do `SemearTests` só mudam na assinatura (mais o assert do comando desconhecido).

## Desenho

`ExecutarAsync(string[] args, TextReader entrada, TextWriter saida, TextWriter erro)`; `Program.cs` passa `Console.In`. Ordem no `criar-administrador`, tudo antes de ligar à base até ao passo 6: (1) `Sgbd` e cadeia, como hoje; (2) `email` e `nome` da configuração, em branco → «Indique o email com --email.» / «Indique o nome com --nome.»; (3) `new Utilizador(nome, email, administradorInstalacao: true)`, e a `ArgumentException` escreve a frase portuguesa sem o sufixo «(Parameter …)»; (4) `LerPalavraPasse(entrada, erro)`: se `entrada` é `Console.In` e `!Console.IsInputRedirected`, lê com `Console.ReadKey(intercept: true)` até Enter (Backspace apaga), com a pergunta em `erro`, e pede-a duas vezes (dúvida 1); senão `entrada.ReadLine()`; nula ou vazia → «Indique a palavra-passe pela entrada padrão; não se aceita como argumento.»; (5) `ConstruirHost`, e cada `gestor.PasswordValidators` → as `Description` dos erros; (6) migrações pendentes → a mensagem do `semear` (constante partilhada); (7) `AnyAsync(u => u.AdministradorInstalacao && u.Activo)` → «Já existe um administrador da instalação activo; os seguintes criam-se pela API.»; (8) `gestor.CreateAsync(utilizador, palavraPasse)`, erros → `Description`; sucesso → «Administrador da instalação criado: {email}.» e 0. Nenhuma mensagem interpola a palavra-passe. Comando desconhecido: «Comandos válidos: migrar, semear, criar-administrador.».

## Testes a escrever

Testador. Args sem base: `--Sgbd=PostgreSql --ConnectionStrings:SiGestao=Host=ficticio;Database=x`. Entrada: `new StringReader(...)`; nas chamadas existentes, `TextReader.Null`. Em cada teste de `criar-administrador`, `saida + erro` não contém nenhuma palavra-passe usada.

| Ficheiro | Nome | Base | Entrada → resultado esperado |
|---|---|---|---|
| `Comunidade.Tests/CriarAdministradorTests.cs` (novo) | `ExecutarAsync_CriarAdministradorBaseMigrada_EntraComoAdministrador` | Sim | `migrar`; entrada «palavra-passe-do-admin» → 0; um `Utilizador` com marca, activo, sem `MudarPalavraPasse`; `entrar` pelo `HostComunidade` → 200 com tokens; `GET eu` → `administradorInstalacao` verdadeiro, `mudarPalavraPasse` falso (critério 6) |
| idem | `ExecutarAsync_CriarAdministradorSegundaVez_RecusaENaoGrava` | Sim | segundo com outro email → ≠ 0, erro com «administrador da instalação»; 1 utilizador |
| idem | `ExecutarAsync_CriarAdministradorMigracoesPendentes_Recusa` | Sim | base sem `migrar` → ≠ 0, erro com «migrar» |
| idem | `ExecutarAsync_CriarAdministradorPalavraPasseComoArgumento_NaoAUsa` | Sim | args `--palavra-passe=argumento-secreto-1` e `argumento-secreto-2`, entrada «palavra-passe-da-entrada» → 0; `entrar` com cada argumento → 401; com a da entrada → 200 |
| idem | `ExecutarAsync_CriarAdministradorPalavraPasseCurta_Recusa` | Não | «onze-carac.» (11) → ≠ 0, erro com «12 caracteres» |
| idem | `ExecutarAsync_CriarAdministradorEntradaVazia_Recusa` | Não | `Theory` `""` e `"\n"`, com `--palavra-passe=argumento-secreto-1` nos args → ≠ 0, erro com «entrada padrão» |
| idem | `ExecutarAsync_CriarAdministradorSemEmailOuNome_Recusa` | Não | `Theory`: sem `--email`, `--email=`, sem `--nome` → ≠ 0, erro com a opção em falta |
| idem | `ExecutarAsync_CriarAdministradorEmailInvalido_RecusaEmPortugues` | Não | `--email=" a@exemplo.test"` → ≠ 0, erro com «email» e sem «Parameter» |
| `ComandosTests.cs` | `ExecutarAsync_ComandoDesconhecido_SaiComErro` (alterar) | Não | erro contém também «criar-administrador» |

**Contagem:** 4 métodos com base (8 casos); 5 sem base (8 casos), que correm localmente. Membros novos: `Comandos.ExecutarAsync(string[], TextReader, TextWriter, TextWriter)` (substitui a de três parâmetros); privado `LerPalavraPasse`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Comunidade/Comandos.cs`: entrada, ramo `criar-administrador`, `LerPalavraPasse`, constante da mensagem de migrações, lista de comandos.
- `src/Simansoft.SiGestao.Comunidade/Program.cs`: passa `Console.In`.
- `tests/…/Comunidade.Tests/CriarAdministradorTests.cs` (novo); `ComandosTests.cs` e `SemearTests.cs` (entrada nas 7 chamadas; assert do comando desconhecido).
- `docs/guias/criar-uma-distro.md` (documentador): secção nova «Criar o primeiro administrador: `criar-administrador`», depois do `semear`; e a lista de comandos da linha 139.

## Riscos

- **Regressão:** a assinatura do `ExecutarAsync` muda (a Comunidade não é pacote; sem `CHANGELOG`). `migrar` e `semear` ignoram a entrada.
- **Segurança:** a palavra-passe nunca entra em `args` nem em mensagens; o EF não regista valores de parâmetros sem `EnableSensitiveDataLogging`, que a Comunidade não liga (conferido). A leitura sem eco só se prova à mão, num terminal.
- **Concorrência:** dois `criar-administrador` em simultâneo podem passar ambos o passo 7 e criar dois administradores (com o mesmo email, o índice único recusa um). Aceite: comando de instalação, corrido por quem tem acesso à base; o segundo administrador desactiva-se pela API.
- **Portabilidade e AOT:** só LINQ e `UserManager` já usados; `Console.ReadKey` é AOT. Testes com base só no CI (Docker parado).
- **Paralelo com a fase 8:** não toca no `Api`, `Api.Contracts` nem nos seus testes; nos guias só o `criar-uma-distro.md`, que a fase 8 não altera.

## Etapas condicionais

- **Revisão de dados: não.** Sem modelo, migrações nem `DbContext`; grava pelo `UserManager` existente.
- **Documentação: sim.** `criar-uma-distro.md`: o comando, a entrada redireccionada (`echo … |` desaconselhado por ficar no histórico; ficheiro com permissões restritas ou terminal), as recusas por ordem e a primeira entrada pelo `entrar`.

## Decisões do responsável (2026-12-15)

1. **Confirmação num terminal:** pede-se duas vezes e recusa-se se diferirem («As palavras-passe não coincidem.»); com entrada redireccionada, uma linha.
2. **Lista de comandos da linha 139 de `criar-uma-distro.md`:** corrige-se.
