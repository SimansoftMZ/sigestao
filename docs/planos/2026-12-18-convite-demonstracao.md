# Fase 10 do auto-registo — `convite-demonstracao`

Fase 10 de `docs/planos/2026-12-16-auto-registo.md`. Contrato: secção 10 («Dados fictícios», «Distro Comunidade», linha `Comunidade.Tests`) e critério 4 de `docs/especificacoes/2026-11-30-auto-registo-design.md`; ADR 0015, 0021 e 0028. **Conferido no código:** o `Semeador` cria os `Utilizador` antes da transacção e, por empresa, os perfis e os acessos num contexto com a empresa activa e a transacção partilhada, com o primeiro acesso Administrador como autor; o `EmailConfirmado` e o construtor do `Convite` são `internal`, e o `Core` já tem `InternalsVisibleTo` para o `SampleData`; o `GestorConvites.ConvidarAsync` é público, valida a transacção e bloqueia como o `DarAcessoAsync`, e devolve o acesso (sem convite) se a conta já existe e está confirmada; o `ContentorMailpit` (arranque preguiçoso, `LerMensagensAsync`), o trait `Contentor=Mailpit` e os filtros do `ci.yml` já existem da fase 3; o `HostComunidade.CriarAsync` aceita configuração, SGBD e cadeia.

## Objectivo

O `semear --cenario Demonstracao` passa a gravar os utilizadores com o email confirmado e um convite `Pendente` para `convidado@exemplo.test`, perfil «Consulta», na primeira empresa fixa, feito pelo seu Administrador e com validade de 7 dias a partir do semear. A Comunidade prova o critério 4 de ponta a ponta com o Mailpit: `registo` entrega o link e `registo/concluir` com esse token devolve tokens que servem para `GET /v1/seguranca/eu`.
**Fora:** modelo, migrações, `Core` e `Api`; as issues #115, #116 e #117; o `ROADMAP.md` (pull request de fecho); páginas web dos links.

## Critérios de aceitação

1. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core src/Simansoft.SiGestao.Api src/*Migrations* Directory.Packages.props .github` vazio.
2. `dotnet build` sem avisos `IL2xxx`/`IL3xxx`; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable|System.Reflection"` vazio.
3. Os testes da tabela passam: os unitários em todas as linhas; os de base em todas as linhas de `Sgbds.Todos`; o do Mailpit só no `ubuntu-latest` e no `azure` (no CI; localmente não há Docker). Os `SemearTests` existentes passam sem mudar as contagens (23 empresas, 28 utilizadores, 29 perfis, 29 acessos).
4. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam.

## Desenho

- **`ConviteFicticio`** (novo, `SampleData/Cenarios/`): `public sealed record ConviteFicticio(string Email, string Perfil)`; `Perfil` é `Administrador` ou um nome de `CriarPerfis`. O autor é o primeiro acesso Administrador da empresa, como nos acessos (sem campo `ConvidadoPor`).
- **`Cenario`:** `public virtual IReadOnlyList<ConviteFicticio> CriarConvites(Empresa empresa) => [];` (só acrescenta API).
- **`Demonstracao.CriarConvites`:** `("MZ", "400000001")` → `[new("convidado@exemplo.test", "Consulta")]`; qualquer outra → `[]`. Constante, sem gerador: igual em cada execução.
- **`Semeador`:** os utilizadores criam-se com `EmailConfirmado = true` (todos os cenários: são contas fictícias em `exemplo.test`); a empresa só se salta se não tiver séries, perfis, acessos **nem convites**; `SemearAcessosAsync` recebe os convites e, depois dos acessos, para cada um resolve o perfil pela mesma regra dos acessos (extraída para uma função local) e chama `GestorConvites.ConvidarAsync(contexto, autor.Id, email, perfilId, TimeProvider.System, ct)`; se devolver acesso em vez de convite (conta confirmada sem acesso) lança `InvalidOperationException` «Um convite do cenário na empresa {NUIT} é para uma conta que já existe.», que o `Comandos` já mostra e a transacção desfaz. Conta com acesso: a recusa do próprio gestor (`InvalidOperationException`).

## Testes a escrever

Testador. O teste do Mailpit vai numa classe nova com `[Trait("Contentor", "Mailpit")]` e `[assembly: AssemblyFixture(typeof(ContentorMailpit))]`, como em `Testing.Tests`. Um só host e 2 pedidos `publico` por teste: o limite de 10/min por IP não chega; não se avança o relógio (o JWT expiraria). O Mailpit é partilhado entre as linhas do `Theory`: cada linha usa um email com `Guid`, e a mensagem procura-se por destinatário, com nova leitura a cada 200 ms até 30 s (a fila envia em segundo plano).

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `SampleData.Tests/Cenarios/DemonstracaoTests.cs` | `CriarConvites_PrimeiraFixa_ConvidadoComConsulta` | empresa `400000001` → `[("convidado@exemplo.test", "Consulta")]`; «Consulta» está em `CriarPerfis`; o email não está em `CriarUtilizadores` |
| idem | `CriarConvites_OutrasEmpresas_Nenhum` | as outras 22 e `Empresa("Empresa PT, Lda", "PT", "400000001", …)` → vazio |
| idem | `CriarConvites_DuasExecucoes_Iguais` | duas instâncias → mesma sequência `(NUIT, convite)`, com 1 elemento |
| `Comunidade.Tests/SemearTests.cs` | `ExecutarAsync_SemearDemonstracao_GravaConvitePendente` | `semear` → um `Convite` (`IgnoreQueryFilters`): empresa `400000001`, `Email` `convidado@exemplo.test`, `Pendente`, perfil «Consulta» dessa empresa, `ConvidadoPorId` = `admin.400000001@exemplo.test`, `ExpiraEm` entre antes+7 d−1 s e depois+7 d+1 s |
| idem (alterar) | `ExecutarAsync_SemearDemonstracao_GravaUtilizadoresPerfisEAcessos` | acrescenta `Assert.True(u.EmailConfirmado)` a todos |
| idem | `SemearAsync_ConviteParaContaExistente_LancaENaoGrava` | `CenarioAcessos` (ganha convites opcionais) com convite para `joao@exemplo.test`, que tem conta sem acesso → `InvalidOperationException`; 0 empresas, 0 utilizadores |
| idem | `SemearAsync_ConviteComPerfilDesconhecido_LancaENaoGrava` | perfil `Inexistente` → idem |
| `Comunidade.Tests/RegistoMailpitTests.cs` (novo) | `RegistoEConcluir_ComMailpit_CriaEmpresaEEuResponde` | base migrada; host com `Identidade:AutoRegisto=true`, `Email:Smtp:Servidor/Porta` do contentor, `Seguranca=Nenhuma`, `Remetente:Endereco`, `UrlCliente`; `POST registo` → 202; mensagem no Mailpit para o email com «Conclua o seu registo» e `…/registo/concluir?token=`; token tirado do texto e `Uri.UnescapeDataString`; `POST registo/concluir` (nome, palavra-passe de 12+, empresa MZ com NUIT novo, `Africa/Maputo`) → 200 com `accessToken`; `GET /v1/seguranca/eu` com ele → 200, a empresa nova com o perfil «Administrador» |

**Membros novos:** `ConviteFicticio`; `Cenario.CriarConvites`; `Demonstracao.CriarConvites`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.SampleData/Cenarios/ConviteFicticio.cs` (novo); `Cenario.cs`: `CriarConvites`; `Demonstracao.cs`: override.
- `src/Simansoft.SiGestao.SampleData/Semeador.cs`: `EmailConfirmado`, condição de salto e convites pelo `GestorConvites`.
- Testes (testador): `DemonstracaoTests.cs`, `SemearTests.cs`, `RegistoMailpitTests.cs`.

## Riscos

- **Regressão:** o semear passa a bloquear a linha do Administrador mais uma vez na primeira empresa, dentro da mesma transacção serializável; o `SemearAsync_DoisEmSimultaneo_SoUmGrava` e os de repetição guardam-no. As contagens existentes não mudam.
- **Portabilidade:** sem SQL nem modelo novos; o `ExpiraEm` compara-se com tolerância de 1 s (precisão do `timestamp` e do `datetime2`).
- **Concorrência / tempo:** o Mailpit é partilhado e assíncrono: email único e espera limitada, nunca `Assert.Single` sobre todas as mensagens.
- **Segurança:** o teste não escreve token, palavra-passe nem email em saída; o `Seguranca=Nenhuma` só existe na configuração do teste. **AOT:** só código de biblioteca, sem reflexão.
- **API pública:** só acrescenta (método virtual e record); o `Semeador.SemearAsync` não muda de assinatura, por isso sem entrada no `CHANGELOG.md`.

## Etapas condicionais

- **Revisão de dados: não.** Nem modelo nem migrações (critério 1); o semear usa o `GestorConvites` revisto na fase 2, na transacção que já tinha.
- **Documentação: sim.** `criar-uma-distro.md`: correr o Mailpit (`axllent/mailpit`, portas 1025 e 8025) e apontar-lhe `Email:Smtp` com `Seguranca=Nenhuma`, só para demonstração. `testes.md`: o convite e os emails confirmados no cenário `Demonstracao`; o teste do Mailpit na Comunidade.

## Decisões para o responsável

1. **Email confirmado:** o `Semeador` liga-o em todos os utilizadores de cenário. **Recomendação:** assim, sem tocar no `UtilizadorFicticio` (um parâmetro novo no record quebra o construtor e pede `CHANGELOG`). Alternativa: campo `EmailConfirmado = true` no record, se um cenário futuro quiser contas por confirmar.
2. **Convite pelo `GestorConvites`**, e não pelo construtor interno: reutiliza as regras e o bloqueio. **Recomendação:** sim, com a recusa de convites para contas existentes, porque o gestor daria o acesso em silêncio.
3. **Relógio:** o `Semeador` usa `TimeProvider.System`. **Recomendação:** assim (o `semear` não injecta relógio, e um parâmetro novo quebraria a assinatura); o teste usa uma janela.
4. **Prova de ponta a ponta numa base só migrada**, sem semear: o critério 4 não precisa do cenário e o teste fica mais curto. **Recomendação:** sim.
