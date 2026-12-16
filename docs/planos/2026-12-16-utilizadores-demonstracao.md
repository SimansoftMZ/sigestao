# Fase 12 da identidade — `utilizadores-demonstracao`

Fase 12 de `docs/planos/2026-12-10-identidade.md` (dúvida 10; interpretações 9 a 11). Contrato: secções 6 («Palavra-passe», «Palavra-passe temporária», «Segredos»), 10 («Dados fictícios») e 13 (critério 6) de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0019 e 0028. **Conferido no código:** o `Acesso` tem construtor `internal`, o `Perfil` exige um `CatalogoPermissoes` e o `HashPalavraPasse` tem setter `internal` (o `Core` só dá `InternalsVisibleTo` ao `Api` e aos testes); o `GestorAcessos` (público) cria o perfil Administrador e dá acessos dentro da transacção do chamador; nenhum código regista hoje o `CatalogoPermissoes` no DI (a fase 9 pode registá-lo no `AddSiGestao`; o `AddPermissoes()` substitui um já registado, por isso não colidem). **Sem migração, sem mudança no modelo, sem pacotes novos, nada no `Api` nem nos `Api.Tests`.**

## Objectivo

O cenário `Demonstracao` passa a descrever 28 utilizadores, 29 perfis e 29 acessos (secção 10), e o `Semeador` grava-os na mesma transacção das empresas, com o hash calculado pelo host e sem `MudarPalavraPasse`. O `semear` lê a palavra-passe da entrada padrão quando o cenário tem utilizadores, valida-a como o `criar-administrador`, e o `Semeador` recusa uma base que já tenha utilizadores.
**Fora:** perfil «IT» com utilizadores (interpretação 10); endpoints; `SiGestaoJsonContext`, registo de endpoints e base dos `Api.Tests` (fase 9 em paralelo); `ROADMAP.md` (PR de fecho).

## Critérios de aceitação

1. `dotnet build` sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` sai vazio.
2. `git diff --name-only origin/main` não lista nada em `src/Simansoft.SiGestao.Api*`, `tests/Simansoft.SiGestao.Api*`, migrações nem `Directory.Packages.props`; o `.csproj` do `SampleData` continua só com a referência ao `Core`.
3. Os testes da tabela passam em todas as linhas do CI; os sem base passam localmente com o Docker parado (`--filter-not-trait "Sgbd=PostgreSql" --filter-not-trait "Sgbd=SqlServer"`); o `GerarEmpresa_Semente42_PrimeiroNuitFixo` e o `CriarEmpresas_Sempre_TresFixasEVinteGeradas` continuam verdes sem alteração.
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

**Cenário** (registos como o `SerieFicticia`, em `Cenarios/`): `UtilizadorFicticio(string Nome, string Email, bool AdministradorInstalacao = false)`, `PerfilFicticio(string Nome, IReadOnlyList<string> Permissoes)`, `AcessoFicticio(string Email, string Perfil)`; nenhum tem palavra-passe. No `Cenario`, três virtuais que por omissão devolvem `[]`: `CriarUtilizadores()`, `CriarPerfis(Empresa)` (sem o Administrador, que é implícito) e `CriarAcessos(Empresa)` (`Perfil` = `"Administrador"` ou um nome de `CriarPerfis`).
**`Demonstracao`:** nomes de um `GeradorDadosFicticios(42)` próprio (`GerarNomePessoa()`, nome próprio de uma lista nova e apelido da `_apelidos`), pedidos sempre pela mesma ordem; emails `admin@exemplo.test` (instalação), `admin.<nuit>@`, `operador.<nuit>@` (fixas), `contabilista@` e `admin.<nuit>@` (geradas). Perfis nas fixas: «IT» (`Acessos.Gerir`, `Utilizadores.RedefinirPalavraPasse`) e «Consulta» (`[]`). Acessos: fixas → admin «Administrador», operador e contabilista «Consulta»; geradas → admin «Administrador»; outra empresa → `[]`.
**`Semeador.SemearAsync(criarContexto, cenario, CatalogoPermissoes catalogo, Func<string>? calcularHash, ct)`:** (1) com utilizadores e `calcularHash` nulo → `ArgumentNullException`; cria os `Utilizador` e põe `HashPalavraPasse = calcularHash()` em cada um **antes** de abrir a transacção (o PBKDF2 não fica a segurar bloqueios); (2) na transacção `Serializable`, recusa empresas (mensagem actual) e depois utilizadores: «A base já tem utilizadores; o semear só corre numa base vazia.»; (3) grava empresas e utilizadores no `raiz`; (4) por empresa, no contexto próprio: séries (como hoje); se houver perfis ou acessos, o primeiro acesso «Administrador» → `GestorAcessos.CriarPerfilAdministradorAsync`, sem ele → `InvalidOperationException` «A empresa {NumeroFiscal} do cenário não tem acesso com o perfil Administrador.»; `new Perfil(nome, permissoes, catalogo)` e grava; os outros acessos por `GestorAcessos.DarAcessoAsync` com esse administrador como autor; email ou perfil desconhecido → `InvalidOperationException`.
**`Comandos`:** `RegistarServicos` chama `servicos.AddPermissoes()`. No `semear`, se `escolhido.CriarUtilizadores()` não for vazio, `LerPalavraPasseAsync` antes do host; depois do host, os `PasswordValidators` (o ciclo do `criar-administrador` passa a método privado partilhado `ValidarPalavraPasseAsync`), com um `Utilizador` do primeiro do cenário; `calcularHash = () => gestor.PasswordHasher.HashPassword(modelo, palavraPasse)`; o `catalogo` do DI. Nenhuma mensagem interpola a palavra-passe.

## Testes a escrever

Testador. Palavra-passe dos testes: «palavra-passe-demo» (18). Nas chamadas a `SemearAsync` existentes (5, no `SemearTests`), acrescentar o catálogo e `() => "hash-ficticio"`; no `ExecutarAsync` do `SemearTests`, entrada com a palavra-passe. Em cada teste do `semear`, `saida + erro` não contém a palavra-passe.

| Ficheiro | Nome | Base | Entrada → resultado esperado |
|---|---|---|---|
| `SampleData.Tests/Cenarios/DemonstracaoTests.cs` | `CriarUtilizadores_Sempre_VinteOitoComEmailsUnicosEmExemploTest` | Não | 28; emails distintos sem distinguir maiúsculas, todos `@exemplo.test`; só `admin@exemplo.test` com `AdministradorInstalacao` |
| idem | `CriarUtilizadores_DuasExecucoes_Iguais` | Não | duas instâncias → mesma sequência (nome, email) |
| idem | `CriarPerfis_EmpresasFixas_ITEConsulta` / `CriarPerfis_EmpresasGeradasOuOutra_Nenhum` | Não | fixas → «IT» com os dois códigos e «Consulta» vazio; geradas e empresa de outro cenário → `[]` |
| idem | `CriarAcessos_Cenario_VinteNoveCoerentes` | Não | soma 29; cada email existe em `CriarUtilizadores`; cada perfil é «Administrador» ou de `CriarPerfis`; cada empresa com acessos tem um «Administrador»; contabilista com «Consulta» nas 3 fixas |
| `SampleData.Tests/GeradorDadosFicticiosTests.cs` | `GerarNomePessoa_MesmaSemente_MesmosNomes` / `GerarNomePessoa_Sempre_NomeProprioEApelido` | Não | semente 7, 20 nomes iguais; cada nome com duas palavras, ≤ 200 caracteres |
| `Comunidade.Tests/SemearTests.cs` | `ExecutarAsync_SemearDemonstracao_GravaUtilizadoresPerfisEAcessos` | Sim | 28 utilizadores com hash, `MudarPalavraPasse` falso; 29 perfis (23 Administrador); 29 acessos; por NUIT, os pares (email, perfil) esperados (`IgnoreQueryFilters`) |
| idem | `ExecutarAsync_SemearDemonstracao_AdministradorEntraEContabilistaVeTresEmpresas` | Sim | `HostComunidade`: `entrar` com `admin@` → 200; `contabilista@` → `GET /v1/seguranca/eu` com os 3 NUIT fixos e perfil «Consulta» |
| idem | `ExecutarAsync_SemearPalavraPasseCurta_RecusaSemGravar` | Sim | «onze-carac.» → ≠ 0, «12 caracteres»; 0 empresas e 0 utilizadores |
| idem | `ExecutarAsync_SemearEntradaVazia_Recusa` | Não | entrada vazia → ≠ 0, «entrada padrão» |
| idem | `ExecutarAsync_SemearBaseSoComAdministrador_RecusaENaoAltera` | Sim | `migrar`, `criar-administrador`, `semear` → ≠ 0, «já tem utilizadores»; 1 utilizador, 0 empresas |
| idem | `SemearAsync_AcessoSemAdministrador_LancaENaoGrava` | Sim | cenário de teste com acesso «Consulta» só → `InvalidOperationException`; 0 empresas, 0 utilizadores |
| idem | `SemearAsync_UtilizadoresSemHash_LancaArgumentNull` | Não | `calcularHash` nulo com `Demonstracao` → `ArgumentNullException`, sem abrir contexto |
| idem | `SemearAsync_DoisEmSimultaneo_SoUmGrava` (alterar) | Sim | também utilizadores: 28 se ganhou a `Demonstracao`, 0 se ganhou a `CenarioPt` |

**Membros novos:** `UtilizadorFicticio`, `PerfilFicticio`, `AcessoFicticio`; `Cenario.CriarUtilizadores()`, `CriarPerfis(Empresa)`, `CriarAcessos(Empresa)`; `GeradorDadosFicticios.GerarNomePessoa()`; `Semeador.SemearAsync` com `catalogo` e `calcularHash`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Simansoft.SiGestao.Core.csproj`: `InternalsVisibleTo` do `SampleData` (dúvida 2).
- `src/Simansoft.SiGestao.SampleData/`: `Cenarios/Cenario.cs` (três virtuais), `Cenarios/Demonstracao.cs`, três registos novos em `Cenarios/`, `GeradorDadosFicticios.cs` (`GerarNomePessoa`), `Semeador.cs`.
- `src/Simansoft.SiGestao.Comunidade/Comandos.cs`: `AddPermissoes()`, palavra-passe e hash no `semear`, `ValidarPalavraPasseAsync`.
- Testes: os três ficheiros da tabela.
- Documentador: `CHANGELOG.md` (nova assinatura do `SemearAsync`), `criar-uma-distro.md`, `testes.md`, glossário (`Cenário`, `Semeador`).

## Riscos

- **Regressão:** o `SemearAsync` muda de assinatura (pacote; `CHANGELOG`). Cenários de distros sem utilizadores comportam-se como hoje, mas passam a exigir o catálogo.
- **Segurança:** a palavra-passe fica só no `Comandos` (o `SampleData` recebe uma função); o mesmo segredo nas 28 contas é de demonstração, com sal distinto por conta; o `semear` recusa bases com utilizadores. O `InternalsVisibleTo` abre ao `SampleData` os membros internos do `Core`; só se usa o setter do `HashPalavraPasse` (o revisor confere).
- **Concorrência:** transacção `Serializable` como hoje; o `ExecuteUpdate` do `GestorAcessos` corre numa só transacção; o teste dos dois em simultâneo continua.
- **Portabilidade e AOT:** só LINQ e `GestorAcessos` já provados nos quatro motores; sem reflexão. Tempo: 28 hashes por `semear` (≈ 2 s no CI por execução).

## Etapas condicionais

- **Revisão de dados: não.** Grava pelo modelo e pelo `GestorAcessos` existentes; sem modelo nem migrações.
- **Documentação: sim.** `semear` com palavra-passe pela entrada; cenários próprios com utilizadores, perfis e acessos (e o catálogo); o cenário com utilizadores nos testes; `Semeador` recusa bases com utilizadores; `CHANGELOG.md`.

## Decisões do responsável (2026-12-16)

1. A função do hash é `Func<string>`: devolve o hash da palavra-passe já lida, com sal novo em cada chamada; a palavra-passe nunca entra no `SampleData`.
2. O `Core` declara `InternalsVisibleTo` para o `SampleData`, como já faz para o `Api`; o `Semeador` grava o `HashPalavraPasse` e cria o `Acesso` pelos membros internos.
