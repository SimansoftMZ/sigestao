# Fase 10 da identidade — `api-acessos`

Fase 10 de `docs/planos/2026-12-10-identidade.md`, a última do sub-projecto 3. Contrato: secções 5 («Sem escalada de privilégios», «Último administrador»), 6 («Palavra-passe temporária»), 7 (tabela de erros) e 8 (rotas dos acessos, «Redefinir a palavra-passe») de `docs/especificacoes/2026-11-30-identidade-design.md`; ADR 0015, 0019, 0025, 0028 e 0029. Decisões do índice: 5, 8 (409 só pelo conflito relido; senão 500) e 9 (transacções dentro de `CreateExecutionStrategy().ExecuteAsync`); interpretações 4, 10 e 12. Segue os padrões e os regressos das fases 8 e 9 (`2026-12-15-api-instalacao.md`, `2026-12-16-api-perfis.md`) e a tradução de excepções já escrita em `convencoes.md` («Acessos»).

**Conferido no código.** O `GestorAcessos` já tem `DarAcessoAsync`, `MudarAcessoAsync` (com a `versao`) e `RetirarAcessoAsync`, que bloqueiam o perfil Administrador, relêem o autor e aplicam «cabe» e o último Administrador; as mensagens são literais privados, salvo `MensagemUltimoAdministradorInstalacao`, e o `Cabe` é privado. Não há nada no `Core` para a redefinição: a da fase 8 está em `UtilizadoresEndpoints.RedefinirPalavraPasseAsync` (igual à actual, validadores, hash, desbloqueio, `MudarPalavraPasse`, `UpdateSecurityStampAsync`). O `AutenticacaoEndpoints.PodePesquisar` já trata o email com U+0000 ou que o normalizador recusa. O `AcessoActual` não tem o `Id` do autor: vem do `ClaimsPrincipal` (`UserManager.GetUserId`, como em `EuEndpoints`). O `Acesso` não tem navegações (junções por LINQ). O `HostApi` já tem `CriarEmpresaAsync`, `DarAcessoAsync`, `CriarPerfilAsync`, `AntesDeGravar`, `repeticao` e `baseNova`; o `DocumentacaoOpenApi` já tem o 204. **Sem migração e sem mudança no mapeamento.**

## Objectivo

Entregar `GET`/`POST /v1/seguranca/acessos`, `PUT`/`DELETE /v1/seguranca/acessos/{id}` sobre o `GestorAcessos`, e `PUT /v1/seguranca/acessos/{id}/palavra-passe`, que redefine a palavra-passe só se o perfil do utilizador couber no autor em todas as empresas a que tem acesso. O «sem escalada» responde 403, o último Administrador e a `versao` 409.
**Fora:** criar utilizadores (só o administrador da instalação, fase 8); paginação; `Location` no 201; `ROADMAP.md` (pull request de documentação do índice, dúvida 8); bloquear a janela «ganha acesso a outra empresa durante a redefinição» (risco aceite na secção 14).

## Critérios de aceitação

1. `dotnet build` passa; `git diff origin/main -- src | rg "SuppressMessage|UnconditionalSuppress|NoWarn|pragma warning disable"` e `rg "System.Reflection|Activator|MakeGenericType|UseMiddleware<|JsonSerializer\.(Serialize|Deserialize)\(" src/Simansoft.SiGestao.Api src/Simansoft.SiGestao.Api.Contracts` saem vazios.
2. `git diff --name-only origin/main -- src/Simansoft.SiGestao.Core` só mostra `Identidade/GestorAcessos.cs`, e `git diff origin/main -- src/Simansoft.SiGestao.Core | rg "^\+.*\bpublic\b"` sai vazio; `git diff origin/main -- src/Simansoft.SiGestao.Comunidade src/Simansoft.SiGestao.SampleData src/*Migrations* Directory.Packages.props CHANGELOG.md` sai vazio; `HasPendingModelChanges_ModeloDaComunidade_Falso` continua verde.
3. A regex do critério 3 da fase 9 só encontra o `UtilizadorStore`; `rg "\.(Add|Remove|Update|Attach)\(" src/Simansoft.SiGestao.Api/Seguranca/AcessosEndpoints.cs` sai vazio (acessos só pelo `GestorAcessos`).
4. `rg -c "BeginTransactionAsync" src/Simansoft.SiGestao.Api` e `rg -c "CreateExecutionStrategy" src/Simansoft.SiGestao.Api` dão os mesmos ficheiros e contagens; provado pelo teste com `repeticao`.
5. Os testes da tabela passam em todas as linhas do CI; os de integração têm o trait `Sgbd`; os unitários passam com o Docker parado.
6. `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` passam; os testes das fases 5 a 9, 11 e 12 passam sem mudanças (o `UtilizadoresTests` prova a redefinição da fase 8 depois da extracção).
7. `rg -i "fase 10|ainda não (têm|existem)" docs/guias/api.md` sai vazio.

## Desenho

- **`Core/Identidade/GestorAcessos.cs`** (dúvida 6): as mensagens de «não cabe», «autor sem acesso», «já tem acesso» e «último Administrador» passam a `internal const` (`MensagemNaoCabe`, `MensagemSemAcesso`, `MensagemJaTemAcesso`, `MensagemUltimoAdministrador`), com o mesmo texto; `Cabe` passa de `private` a `internal`. Nada mais muda.
- **`Api.Contracts`** (raiz, comentários XML): `PedidoDarAcesso(string Email, [property: JsonRequired] Guid PerfilId)`; `PedidoMudarAcesso([property: JsonRequired] Guid PerfilId, [property: JsonRequired] int Versao)`; `RespostaAcesso(Guid Id, Guid UtilizadorId, string Nome, string Email, Guid PerfilId, string Perfil, bool Administrador, int Versao)`. A redefinição reutiliza `PedidoRedefinirPalavraPasse` (o `<summary>` passa a citar as duas rotas). Quatro `[JsonSerializable]`: os três e `IReadOnlyList<RespostaAcesso>`.
- **Reutilização no `Api`:** `AutenticacaoEndpoints.PodePesquisar` passa a `internal`. O corpo de `UtilizadoresEndpoints.RedefinirPalavraPasseAsync`, a partir da palavra-passe igual à actual, sai para `internal static Task<ProblemHttpResult?> RedefinirAsync(Utilizador, string palavraPasse, UserManager<Utilizador>, IUserStore<Utilizador>, CancellationToken)` (nulo = sucesso), sem mudar textos nem ordem; o endpoint da fase 8 chama-o.
- **`Seguranca/AcessosEndpoints.cs`** (novo), grupo `/seguranca/acessos`, etiqueta «Segurança — Acessos»; os quatro primeiros com `.ExigePermissao(PermissoesBase.AcessosGerir.Codigo)`, a redefinição com `.ExigePermissao(PermissoesBase.UtilizadoresRedefinirPalavraPasse.Codigo)`; `ProducesProblem` com os 404 e 409 de cada um. Uma consulta `IQueryable<RespostaAcesso>` (acesso ⋈ utilizador ⋈ perfil) serve o `GET` e as respostas. As escritas correm em estratégia + transacção + `GestorAcessos` + leitura da resposta + commit; os `catch` só traduzem: `ArgumentException` por `ParamName` (`perfilId` → 404 «O perfil não existe.», `acessoId` → 404 «O acesso não existe.», `utilizadorId` → 404 do email); `UnauthorizedAccessException` por constante (`MensagemNaoCabe` → 403 «O perfil não cabe nas suas permissões.», `MensagemSemAcesso` → 403 «Não tem acesso a esta empresa.»); `InvalidOperationException` por constante (`MensagemJaTemAcesso` → 409 «O utilizador já tem acesso a esta empresa.», `MensagemUltimoAdministrador` → 409 com o texto da constante); `DbUpdateConcurrencyException` → 409 «O acesso foi alterado entretanto; leia-o de novo.». O resto sobe (500).
  - `GET`: os acessos da empresa por nome do utilizador e `Id`, `AsNoTracking` → 200; todos, também os que não cabem no autor (como o `GET perfis`).
  - `POST`: `email` nulo → 400 «Indique o email e o perfil.»; `PodePesquisar` falso ou email inexistente (`NormalizeEmail` + `EmailNormalizado`, sem tracking) → 404 «Não existe um utilizador com este email.»; `DarAcessoAsync` → 201. Ordem: corpo → email → autor sem acesso → perfil → não cabe → já tem acesso. Dois pedidos com o mesmo email esperam no bloqueio do Administrador: o segundo lê o acesso do primeiro e responde 409.
  - `PUT {id:guid}`: `MudarAcessoAsync` → 200. Ordem do `Core`: acesso (404) → perfil actual não cabe (403) → perfil novo (404) → não cabe (403) → `versao` (409) → último Administrador (409).
  - `DELETE {id:guid}`: `RetirarAcessoAsync` → 204. Ordem: acesso (404) → não cabe (403) → último Administrador (409).
  - `PUT {id:guid}/palavra-passe`: palavra-passe nula ou vazia → 400 «Indique a palavra-passe.»; o acesso na empresa actual (`AsNoTracking`) → 404; o utilizador é o autor → 403 «Para mudar a sua palavra-passe use POST /v1/seguranca/eu/palavra-passe.» (dúvida 2); lê os acessos do alvo e do autor em todas as empresas (`IgnoreQueryFilters([FiltroEmpresa])`, `AsNoTracking`, perfil e permissões, um método privado chamado duas vezes); 403 «Não pode redefinir a palavra-passe deste utilizador.» (dúvida 3) se o alvo for administrador da instalação ou se, em alguma empresa do alvo, o autor não tiver acesso, não for Administrador nem tiver `Utilizadores.RedefinirPalavraPasse`, ou o perfil do alvo não couber (`GestorAcessos.Cabe`); `FindByIdAsync` e `RedefinirAsync` (400 igual à actual ou regras, 409 versão) → 204 (dúvida 4). As recusas 403 vêm antes de conferir a palavra-passe: quem não pode redefinir não sabe se acertou na actual.

## Testes a escrever

Testador. Sem infra-estrutura nova. No `HostApi`: `CorpoDarAcesso(email?, perfilId)`, `CorpoMudarAcesso(perfilId, versao)`, `DarAcessoComPerfilAsync(empresaId, autorId, utilizadorId, perfilId)` (pelo `GestorAcessos`), `PerfilAdministradorAsync(empresaId)` e `InstantaneoDosAcessosAsync(empresaId)` (`id|utilizador|perfil|versao`). Cenário comum: empresa E com Administrador A, perfil «IT» {`Acessos.Gerir`, `Utilizadores.RedefinirPalavraPasse`} dado a I, «Consulta» {} dado a C (interpretação 10). «Nada muda» compara acessos, hashes e carimbos, nunca a `Versao` do perfil Administrador, que o bloqueio sobe.

| Ficheiro | Nome | Entrada → resultado esperado |
|---|---|---|
| `Api.Tests/Seguranca/AcessosTests.cs` | `ListarAcessos_ComAcessosGerir_DevolveUtilizadoresComPerfil` | → 200 por nome, os oito campos; nada de outra empresa |
| idem | `Acessos_SemPermissao_Responde403` | C: `Com(Listar, Dar, Mudar, Retirar, Redefinir)` → 403 «…permissão «Acessos.Gerir».» / «…«Utilizadores.RedefinirPalavraPasse».» |
| idem | `DarAcesso_PorEmail_GravaEResponde201` | `Com(MesmaCapitalizacao, OutraCapitalizacao)` → 201 `RespostaAcesso`, `versao` 1; `GET eu` do utilizador mostra E com o perfil |
| idem | `DarAcesso_PorCaso_Responde4xxENaoGrava` | `Com(EmailNulo, EmailDesconhecido, EmailComNulo, PerfilInexistente, PerfilDeOutraEmpresa, JaTemAcesso)` → 400, 404, 404, 404, 404, 409 com as mensagens do desenho |
| idem | `DarAcesso_EmSimultaneo_UmCriaEOutroResponde409` | dois `POST` iguais → {201, 409}; um acesso |
| idem | `MudarAcesso_ComVersao_MudaOPerfil` | → 200, perfil novo, `versao` + 1 |
| idem | `MudarAcesso_PorCaso_Responde4xxENaoMuda` | `Com(Inexistente, OutraEmpresa, PerfilInexistente, VersaoAntiga, UltimoAdministrador)` → 404, 404, 404, 409, 409 |
| idem | `MudarAcesso_AlteradoEntretanto_Responde409` | `AntesDeGravar` (`Acesso` `Modified`): rival soma 1 à `Versao` por outra ligação → 409 da versão; perfil igual |
| idem | `RetirarAcesso_PerfilQueCabe_Responde204` | → 204; `GET eu` do utilizador sem E |
| idem | `RetirarAcesso_PorCaso_Responde404Ou409` | `Com(Inexistente, OutraEmpresa, UltimoAdministrador)` → 404, 404, 409 |
| idem | `RetirarAcesso_DoisAdministradoresRetiramSeEmSimultaneo_FicaUm` | A e A2 apagam o próprio acesso ao mesmo tempo → {204, 409}; um Administrador |
| idem | `Acessos_SemEscalada_Responde403ENaoMuda` | I: `Com(DarAdministrador, DarPerfilComOutraPermissao, MudarParaAdministrador, MudarOProprioParaAdministrador, MudarAcessoDeAdministrador, RetirarAdministrador)` → 403 «O perfil não cabe nas suas permissões.» |
| idem | `Acessos_PerfilQueCabeNoAutor_Passa` | I: `Com(Dar, Mudar, Retirar)` com «Consulta» e {`Acessos.Gerir`} → 201, 200, 204 |
| idem | `Acessos_RepeticaoAutomatica_GravaDentroDaEstrategia` | `repeticao`; `Com(Dar, Mudar, Retirar)` → 201, 200, 204 |
| idem | `Acessos_ExcepcaoDeOutraOrigem_Sobe` | `AntesDeGravar` (`Acesso` `Added`) lança `Com(InvalidOperation, UnauthorizedAccess)` com outra mensagem → a excepção chega ao `TestServer`; nada gravado |
| idem | `PedidosDeAcesso_SemCamposObrigatorios_Responde400` | JSON `Com(DarSemPerfil, MudarSemPerfil, MudarSemVersao)` → 400 do corpo ilegível |
| `Api.Tests/Seguranca/RedefinicaoTests.cs` | `RedefinirPalavraPasse_CabeEmTodasAsEmpresas_FicaTemporariaETerminaSessoes` | `Com(ITSobreConsulta, AdministradorSobreAdministrador, OutraEmpresaOndeOAutorPode, AlvoBloqueado)` → 204; `mudarPalavraPasse`, carimbo novo; token antigo 401; `entrar` com a nova 200, com a antiga 401; logs sem a palavra-passe |
| idem | `RedefinirPalavraPasse_SemEscalada_Responde403ENaoMuda` | `Com(ITSobreAdministrador, ITSobreAdministradorComAActual, OutraEmpresaSemAcessoDoAutor, OutraEmpresaSemPermissao, OutraEmpresaPerfilQueNaoCabe, AdministradorInstalacao)` → 403 «Não pode redefinir a palavra-passe deste utilizador.»; hash, carimbo e tentativas iguais |
| idem | `RedefinirPalavraPasse_PropriaConta_Responde403` | I sobre o próprio acesso → 403 da dúvida 2; nada muda |
| idem | `RedefinirPalavraPasse_PorCaso_Responde400Ou404ENaoMuda` | `Com(Nula, Curta, IgualAActual, AcessoInexistente, AcessoDeOutraEmpresa)` → 400, 400, 400, 404, 404; a igual não conta tentativa |
| `Api.Contracts.Tests/SiGestaoJsonContextTests.cs` | `IdaEVolta_<Dto>_MantemValoresEmCamelCase` | os três DTO e a lista |
| `Comunidade.Tests/OpenApiTests.cs` | `Documento_OperacoesDosAcessos_TemEtiquetasEEstados` | sem base; `GET` {200,400,401,403}; `POST` {201,400,401,403,404,409,415}; `PUT {id}` {200,400,401,403,404,409,415}; `DELETE` {204,400,401,403,404,409}; `PUT {id}/palavra-passe` {204,400,401,403,404,409,415}; `X-Empresa` nas cinco; etiqueta «Segurança — Acessos» |

**Contagem:** integração, 20 métodos e 60 casos por SGBD (120 no total); unitários, 4 no `Api.Contracts.Tests` e 1 no `Comunidade.Tests`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Core/Identidade/GestorAcessos.cs`: quatro `internal const` e `Cabe` interno.
- `src/Simansoft.SiGestao.Api.Contracts/`: `PedidoDarAcesso.cs`, `PedidoMudarAcesso.cs`, `RespostaAcesso.cs` (novos); `PedidoRedefinirPalavraPasse.cs` (comentário); `SiGestaoJsonContext.cs` (quatro linhas).
- `src/Simansoft.SiGestao.Api/`: `Seguranca/AcessosEndpoints.cs` (novo); `SiGestaoExtensions.cs` (`MapAcessos()`); `Seguranca/UtilizadoresEndpoints.cs` (`RedefinirAsync` extraído); `Seguranca/AutenticacaoEndpoints.cs` (`PodePesquisar` interno).
- Testes (testador): os da tabela e os auxiliares do `HostApi.cs`.

## Riscos

- **Regressão:** a extracção da redefinição da fase 8 (coberta pelo `UtilizadoresTests` e `CorridasTests`, critério 6). Mensagens do `Core` iguais: os `GestorAcessosTests` continuam verdes.
- **Portabilidade:** só LINQ e o `GestorAcessos`, já provados nos quatro motores; `IgnoreQueryFilters` como o middleware. No SQL Server com READ COMMITTED por bloqueios, o rival do `AntesDeGravar` só toca na linha do `Acesso`, que a transacção leu sem a prender; o teste tem tempo limite.
- **Concorrência:** todas as escritas de acessos de uma empresa esperam umas pelas outras no bloqueio do Administrador (desenho da fase 4). A redefinição lê sem transacção: um acesso a outra empresa ganho durante o pedido não é visto (aceite na secção 14).
- **AOT:** DTO e lista no `SiGestaoJsonContext`; sem reflexão. **Segurança:** a verificação lê o autor da base, não do cliente; o 403 da redefinição não diz porquê (não revela outras empresas nem a marca) e vem antes da comparação com a palavra-passe actual; o 404 do email não ecoa o email (o `POST` revela se um email existe a quem tem `Acessos.Gerir`, aceite na secção 14).

## Etapas condicionais

- **Revisão de dados: não.** O diff não toca no mapeamento, no `SiGestaoDbContext`, nas migrações nem nas consultas do `GestorAcessos` (critério 2).
- **Documentação: sim.** `docs/guias/api.md`: introdução e «Rotas» com as cinco rotas (sai a frase da fase 10); secção nova «Acessos e redefinição» (DTO, estados e mensagens, ordem das recusas, «sem escalada» com o exemplo do «IT», a redefinição em todas as empresas, a própria conta, o 204, o `GET` que lista tudo e só com `Acessos.Gerir`); «Ainda não existe» sem a fase 10. `docs/guias/convencoes.md`, «Acessos»: a tradução que a fase 10 fez (dúvida 7). `docs/guias/testes.md`: os auxiliares novos do `HostApi`. `CHANGELOG.md`: não (nada público muda). ADR: nenhum.

## Dúvidas para o responsável

1. **«Nem a si próprio».** **Recomendação:** o próprio acesso segue a regra «cabe» como os outros: o «IT» não se dá o Administrador (403), mas pode reduzir ou retirar o seu; um Administrador retira-se se houver outro. Alternativa: recusar qualquer operação sobre o próprio acesso.
2. **Redefinir a própria palavra-passe por esta rota.** Contornaria a palavra-passe actual que o `eu/palavra-passe` exige (um token roubado tomaria a conta). **Recomendação:** 403 a apontar para `eu/palavra-passe`. Alternativa: permitir.
3. **Mensagem do 403 da redefinição.** **Recomendação:** uma só para o alvo administrador da instalação, outra empresa e perfil que não cabe, para não revelar empresas que o autor não vê. Alternativa: uma por causa.
4. **Resposta da redefinição.** **Recomendação:** 204 (o acesso não muda; o `RespostaUtilizador` traria a `versao` do utilizador global). Alternativa: 200 com `RespostaAcesso`.
5. **`GET acessos` só com `Acessos.Gerir`.** Quem só tem `Utilizadores.RedefinirPalavraPasse` não descobre o `id` do acesso. **Recomendação:** manter a especificação (o «IT» tem as duas) e dizê-lo no `api.md`. Alternativa: o `GET` aceita qualquer das duas.
6. **Constantes e `Cabe` internos.** **Recomendação:** `internal` (o `Api` vê os internos), sem API pública nova. Alternativa: `public`, como a `MensagemUltimoAdministradorInstalacao`; ou comparar literais no `Api`, frágil.
7. **Empresa sem perfil Administrador.** O `convencoes.md` traduz em 409; pela API é um estado impossível. **Recomendação:** sobe (500) e o documentador acerta a frase. Alternativa: mais uma constante e 409.
8. **`ROADMAP.md`.** **Recomendação:** no pull request de documentação que o índice prevê depois desta fase. Alternativa: o documentador desta fase marca já o sub-projecto 3 como concluído.
9. **Tamanho.** 10 ficheiros de produção (3 DTO novos) e 120 casos de integração, como a fase 9; o plano passa das 60 linhas pela tabela. **Recomendação:** não dividir. Alternativa: 10a = acessos (16 métodos), 10b = redefinição e extracção da fase 8.

## Correcção do teste depois da revisão

O `revisor-pr` encontrou que `RedefinirPalavraPasse_PorCaso_Responde400Ou404ENaoMuda` (`tests/Simansoft.SiGestao.Api.Tests/Seguranca/RedefinicaoTests.cs`) dava ao alvo acesso a uma outra empresa em todos os casos. Nessa empresa o autor (o «IT») não tinha acesso, por isso o 403 da redefinição, que é o correcto pelo plano, vinha antes dos 400 esperados em `Curta` e `IgualAActual`. O teste passou a dar esse acesso só no caso `AcessoDeOutraEmpresa`, o único em que a resposta esperada é o 404 do acesso de outra empresa. Sem mudança de código.

## Achado N3 (para issue)

- **Ordenação do `GET /v1/seguranca/acessos` (N3, decisão de produto).** A listagem ordena por `u.Nome` e depois por `a.Id`. A ordem por nome depende da colação de cada SGBD: por omissão, o PostgreSQL distingue maiúsculas e o SQL Server não, e os acentos também dependem da colação. A mesma lista pode vir em ordem diferente nos dois SGBD. Decidir se o contrato fixa a ordenação (por exemplo, por um nome normalizado, ou só por `Id`) ou se a ordem por nome fica como apresentação. Não bloqueia esta fase. O `GET /v1/seguranca/utilizadores` ordena por `u.Nome` do mesmo modo.
