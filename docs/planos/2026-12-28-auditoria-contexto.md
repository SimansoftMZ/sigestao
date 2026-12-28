# Fase 4 da Auditoria — `auditoria-contexto`

Fase 4 do [índice](2026-12-22-auditoria.md); secção 6 (primeira parte) da [especificação](../especificacoes/2026-12-01-auditoria-design.md), com os ADR 0015, 0019, 0021 e 0024. Branch `feat/auditoria-contexto`.

## Objectivo

Os registos que a Auditoria já grava passam a dizer quem fez a acção, de que IP, por que origem e em que pedido ou comando, também quando o pedido abre âmbitos novos. **Fora:** eventos `Seguranca.*` e autor nas entradas (fases 5 a 7), consulta (8) e actividade (9). Sem migração (`Ip` de 45 e `Origem` de 20 já existem), sem pacotes e sem API pública nova.

## Critérios de aceitação

1. `dotnet build` sem avisos nem supressões `IL`; `dotnet format --verify-no-changes` passa; `git diff origin/main -- Directory.Packages.props '*Migrations*'` sai vazio; `HasPendingModelChanges_ModeloDaComunidade_Falso` continua verde.
2. Os testes abaixo passam em todos os `Sgbds`. Nenhum teste actual perde ou muda uma asserção; não encontrei nenhum que a fase obrigue a mudar.
3. Num pedido, todos os registos têm `Origem = Api`, o IP e uma só `Correlacao`, incluindo os dos âmbitos novos e depois de uma repetição; o autor é o utilizador da sessão validada, ou nulo numa rota anónima. `criar-administrador` e `semear` gravam com `Origem = Comando`, sem autor nem IP, e uma só `Correlacao` por execução.

## Desenho

- **Pipeline.** No topo do `TratarAsync`, antes da saída dos anónimos: `Origem = Api` e `Ip`. O `AutorId` só depois de conferidos o estado activo e o carimbo. Antes disso nada grava: corpo ilegível, 429 e autenticação não escrevem na base, e a sessão inválida sai com 401. O IP é o `RemoteIpAddress` de que o limitador parte, já resolvido pelo `UseForwardedHeaders`, que vem antes do `UseSiGestao`.
- **IP.** `internal static string? ChaveIp.Texto(IPAddress?)`: nulo dá nulo; IPv4 mapeado escreve-se como IPv4; IPv6 sai completo (não o /64) e sem zona, reconstruído pelos bytes. Sem zona cabe sempre em 45; com ela podia passar e fazer falhar a gravação.
- **Âmbitos e contextos criados em `src/`**, todos (procura por `CreateScope`, `CreateAsyncScope` e construção de contextos):
  - `EmpresasEndpoints.CriarEmpresaAsync`, âmbitos A e B (também usados pelo `registo/concluir`): `CopiarDe` logo a seguir a criar cada um. Nascem dentro da estratégia, por isso cada tentativa tem âmbitos novos e copia outra vez.
  - `ConvitesEndpoints.AceitarAsync`: `CopiarDe` **uma só vez**, antes da estratégia. O âmbito serve todas as tentativas, e repetir a cópia lançaria na segunda, porque a primeira já marcou a gravação.
  - `Comandos.ExecutarAsync`: não copia; põe `Origem = Comando` a seguir ao `CreateScope`, comum aos três comandos. `migrar` usa um contexto e não grava registos; `criar-administrador`, um; `semear` (`Demonstracao`), 25 (o do âmbito, o raiz e 23 de empresa), que já recebem o mesmo `ContextoAuditoria`. A correlação já é comum.
  - `FilaEmail`, `ServicoEnvioEmail` e `ComunidadeDesignTimeFactory`: nada, não gravam na base.
- **Distros.** Quem usa `UseSiGestao` ganha tudo sem mudar código. Quem não o usa (um *worker*) grava como `Sistema`, sem autor nem IP. Num comando próprio põe `Origem = Comando`; num âmbito novo chama `CopiarDe`, já público.

## Testes a escrever

**Apoio:** `HostApi.LerRegistosAsync(Expression<Func<RegistoAuditoria, bool>>)`, com `IgnoreQueryFilters` e `AsNoTracking`. O IP vai no `IpTeste.Cabecalho`, pelos `DefaultRequestHeaders`. Não há contentores nem bases novas: os testes novos usam a base partilhada, e os outros são asserções a mais em testes actuais. Todos falham hoje, porque `Texto` não existe, a origem é `Sistema` e o IP e o autor são nulos.

| Ficheiro e teste | Entrada | Resultado |
|---|---|---|
| `Api.Tests/Limites/ChaveIpTests.cs`: `Texto_Endereco_DevolveEnderecoCompleto` (sem base) | `203.0.113.7`; `::ffff:203.0.113.7`; `2001:db8:1:2:aaaa::1`; `fe80::1%12`; IPv6 longo com `%4294967295`; nulo | `203.0.113.7` nos dois primeiros; IPv6 completo; `fe80::1`; sem zona e até 45 caracteres; nulo |
| `Api.Tests/Seguranca/AuditoriaContextoTests.cs` (novo): `AlterarEmpresa_DoisPedidos_AutorIpECorrelacaoDeCadaUm` | Dois `PUT empresas/actual`, o primeiro com IPv6, o segundo sem IP | Registos `Api` com o autor; IP completo no primeiro e nulo no segundo; correlações diferentes |
| O mesmo: `DarAcesso_ConvitePendente_CancelamentoComAutorDoPedido` | Convite pela API, conta criada com esse email, `POST acessos` | `Alteracao` do `Convite` e `Criacao` do `Acesso` com o mesmo autor, IP e correlação |
| `RecuperacaoTests.cs`: `Redefinir_TokenDoLink_RegistaIpSemAutor` (novo) | Recuperação anónima, sem e com um bearer válido no cabeçalho | Um registo `Api` do `Utilizador`, com IP e `AutorId` nulo nos dois casos |
| `EmpresasTests`: `CriarEmpresa_Valida_GravaEmpresaPerfilAdministradorEAcesso` (a mais) | O actual, sem e com `X-Empresa`, mais o IP | Registos da `Empresa` (A), do `Perfil` e do `Acesso` (B) com o autor, o IP e uma só correlação |
| `RegistoTests`: `Concluir_RepeticaoDepoisDoCommitFalhado_UmaContaEUmaEmpresa` (a mais) | O actual | Pela correlação da `Empresa`: uma só `Criacao` de `Empresa`, `Utilizador`, `Perfil` e `Acesso`, `Api`, com IP e sem autor |
| `ConvitesAceitarTests`: `Aceitar_RepeticaoDepoisDoCommitFalhado_UmaContaEUmAcesso` (a mais) | O actual, mais o IP | O mesmo para `Utilizador`, `Acesso` e a `Alteracao` do `Convite`; falha se o `CopiarDe` for para dentro da estratégia |
| `Comunidade.Tests/ComandosTests.cs`: `ConstruirHost_ProxiesConfiaveis_IpNaAuditoria` (novo, sem base) | Rota anónima de teste que devolve o `ContextoAuditoria`; com e sem proxy confiável | `Api`, sem autor; o IP do `X-Forwarded-For` só com o proxy confiável |
| `CriarAdministradorTests`: `ExecutarAsync_CriarAdministradorBaseMigrada_EntraComoAdministrador`; `SemearTests`: `ExecutarAsync_SemearDemonstracao_GravaUtilizadoresPerfisEAcessos` (a mais) | Os actuais | Há registos; todos `Comando`, sem autor nem IP; uma só correlação |

## Ficheiros a tocar

**`Api`:** `Limites/ChaveIp.cs` (`Texto`); em `Seguranca/`, `PedidoMiddleware.cs` (origem, IP e autor), `EmpresasEndpoints.cs` (`CriarEmpresaAsync`, interno, recebe o `ContextoAuditoria` do pedido e copia-o para A e B), `RegistoEndpoints.cs` (injecta-o e passa-o) e `ConvitesEndpoints.cs` (injecta-o e copia-o uma vez). **`Comunidade`:** `Comandos.cs` (a origem).

## Riscos

- **Regressão, portabilidade, AOT e concorrência:** só mudam valores de colunas que já existem; respostas e número de consultas ficam iguais (`PedidoTests` conta-as). Nada de novo no modelo, sem reflexão. O contexto é por âmbito, sem estado partilhado, e uma tentativa revertida leva consigo os seus registos.
- **Segurança:** o IP é um dado pessoal, guardado sem prazo (ADR 0024). Sem `UseForwardedHeaders` atrás de um proxy, fica gravado o IP do proxy e não se corrige depois; com proxies mal configurados, o cliente escolhe o IP.

## Etapas condicionais

**Revisão de dados: não:** não toca no modelo nem em migrações. **Documentação: sim:** `criar-uma-distro.md` («é a fase 4» deixa de ser verdade; `Origem = Comando` no exemplo do `semear`; o IP na secção dos proxies; âmbitos e *workers*), `convencoes.md` (âmbito novo no mesmo pedido usa `CopiarDe`, uma vez por âmbito), `api.md` (passos do `UseSiGestao`; a rota anónima só leva origem e IP), `testes.md` (IP e autor) e `CHANGELOG.md`.

## Propostas a decidir

1. **Autor nas rotas anónimas: conta criada por registo ou convite, e pedido com um token no cabeçalho.** **Recomendação:** nulo em todos. A especificação manda-o para os endpoints anónimos; quem convidou está no `Convite` e a pessoa no `AfectadoId`. O middleware não confere a sessão nessas rotas, e fazê-lo custaria uma consulta em cada uma.
2. **`LoginExterno` da associação automática sem autor até à fase 7.** **Recomendação:** aceitar; a especificação manda o endpoint de entrada pô-lo, e esse trabalho é da fase 7.
3. **Esquecer o `CopiarDe` num âmbito novo grava como `Sistema`, em silêncio.** **Recomendação:** documentar. São três âmbitos no repositório; um auxiliar ou uma detecção automática não se justifica.
4. **IP ausente.** **Recomendação:** guardar nulo e aceitar o pedido; é o que acontece no `TestServer` e com sockets Unix.
