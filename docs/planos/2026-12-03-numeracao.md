# Numeração de documentos — índice das fases

Implementação do sub-projecto 2 da Fase 1, desenhado na [especificação da numeração](../especificacoes/2026-11-30-numeracao-design.md) e decidido no ADR 0018, com os ADR 0014, 0015, 0025 e 0028. São cinco fases, pela ordem das dependências. Cada uma tem plano (escrito pelo `/fluxo`), branch `feat/<tema>` e pull request próprios, e deixa sozinha `dotnet build`, `dotnet test --no-build --coverlet` e `dotnet format --verify-no-changes` verdes. Nenhuma altera definições do repositório no GitHub nem publica pacotes.

## Objectivo

Dar a todos os módulos uma forma única de numerar documentos: sequencial, sem buracos, sem números repetidos com escritas em simultâneo, e igual em todos os SGBD do Nível 1. Substitui o `MAX + 1` do V1.

## Âmbito, segundo a especificação

**Dentro:** `Serie`, `ContadorSerie`, `Numerador` e `NumeroDocumento` no `Core`; coluna `Fuso` e `Empresa.Hoje`; protecções do histórico no `SaveChanges` e no interceptor de escritas em lote; migração na distro Comunidade; séries no cenário `Demonstracao`; testes de concorrência nos SGBD; guias e `ROADMAP.md`.

**Fora:** os documentos (`Factura` e outros, Fase 2); assinatura, hash fiscal e certificação; anulação de documentos; desactivar uma série e dar-lhe descrição (Fase 3); reserva de números para pontos de venda sem ligação. O ADR 0018 e o glossário já estão na `main`.

## Fases

| Ordem | Tema | Entrega | Depende de |
|---|---|---|---|
| 1 | `fuso-empresa` | `Empresa.Fuso` e `Empresa.Hoje`, relógio fixo no kit, `Fuso` nos dados fictícios, migração `FusoEmpresa` | — |
| 2 | `series` | `Serie`, `ContadorSerie` e `NumeroDocumento`, continuação, protecções do `SaveChanges`, migração `Numeracao` | 1 |
| 3 | `numerador` | `Numerador`, com as recusas, o bloqueio, as datas e o recomeço anual, provado com escritas em simultâneo | 1 e 2 |
| 4 | `historico-lote` | Regras da numeração no interceptor de escritas em lote | 2 |
| 5 | `series-demonstracao` | Séries no cenário `Demonstracao`, `Semeador` com dados por empresa, `TimeProvider` e `Numerador` no host | 2 e 3 |

As fases 3 e 4 podem correr em paralelo: não tocam nos mesmos ficheiros. Não há pacotes novos. Depois da fase 5, um pull request de documentação marca o sub-projecto como concluído no `ROADMAP.md`, como o #38 fez no sub-projecto 1.

«Nos SGBD» quer dizer, em todas as fases, as `Theory` por SGBD (`Sgbds.Todos`), que correm em PostgreSQL 19 e SQL Server 2025 (linha `ubuntu-latest`), em PostgreSQL 18 e Azure SQL Database (linha `azure`, e o SQL Server local em ARM64) e no LocalDB (linha `windows-latest`). Ver a dúvida 2.

### Fase 1 — `fuso-empresa`

**Entrega:** a `Empresa` passa a ter `Fuso`, obrigatório, com um identificador IANA que o sistema conhece (`TimeZoneInfo.TryFindSystemTimeZoneById`), até 50 caracteres, validado na criação e na alteração. `Empresa.Hoje(TimeProvider)` dá o dia local.

**Ficheiros:**
- alterar `src/Simansoft.SiGestao.Core/Empresas/Empresa.cs` (construtor com `fuso`, propriedade validada, `Hoje`) e `Dados/SiGestaoDbContext.cs` (`HasMaxLength(50)`);
- criar `src/Simansoft.SiGestao.Testing/RelogioFixo.cs`, uma subclasse de `TimeProvider` com a hora fixa (interpretação 2);
- alterar `src/Simansoft.SiGestao.SampleData/GeradorDadosFicticios.cs` e `Cenarios/Demonstracao.cs` (`Africa/Maputo`);
- criar a migração `FusoEmpresa` nos dois projectos de migrações (dúvida 1);
- testes: `Core.Tests/Empresas/EmpresaTests.cs`, `Core.Tests/Dados/BaseTeste.cs` e `ModeloTests.cs`, `SampleData.Tests`, `Testing.Tests`, `Comunidade.Tests/SemearTests.cs`; o exemplo de `docs/guias/criar-uma-distro.md`. São 15 chamadas a `new Empresa(` a acertar.

**Testes:**
- unitários, que correm também em Windows e macOS: `Fuso` válido aceite; desconhecido, vazio e com mais de 50 caracteres recusado, na criação e na alteração, com mensagem em português; `Hoje` às 22:30 UTC de 31/12/2026 dá 1/1/2027 em `Africa/Maputo`; o `RelogioFixo` devolve a hora dada; o gerador e as três empresas fixas têm `Africa/Maputo`;
- integração, nos SGBD: o `Fuso` grava-se e lê-se (`Core.Tests`); `migrar` aplica a `FusoEmpresa`, `HasPendingModelChanges()` é falso, o `VerificadorModelo` não encontra violações e `semear` grava as 23 empresas com o fuso (`Comunidade.Tests`).

**Etapas condicionais:** revisão de dados, sim (modelo e migração). Documentação: `criar-uma-distro.md` (hosts sem `InvariantGlobalization` e imagens com tzdata) e `testes.md` (relógio fixo).

### Fase 2 — `series`

**Entrega:** as entidades da numeração em `Core/Numeracao/`, configuradas pelo `SiGestaoDbContext`, com a validação do tipo e do código, a continuação do software anterior (N6) e as recusas do `SaveChanges` (N10).

**Ficheiros:**
- criar `src/Simansoft.SiGestao.Core/Numeracao/Serie.cs`, `ContadorSerie.cs` (construtor e setters internos) e `NumeroDocumento.cs`;
- alterar `Dados/SiGestaoDbContext.cs`: configuração das duas entidades (`EntidadeDeEmpresa<T>()`, índices únicos, `ReferenciaDeEmpresa` de `ContadorSerie.SerieId` com `Restrict`) e, no `Preparar`, a recusa de uma `Serie` alterada ou eliminada e de um `ContadorSerie` eliminado;
- alterar `Dados/ModeloExtensions.cs`: navegação inversa opcional no `ReferenciaDeEmpresa` (dúvida 3);
- criar a migração `Numeracao` nos dois projectos de migrações;
- testes: criar `Core.Tests/Numeracao/SerieTests.cs`, `NumeroDocumentoTests.cs` e `SeriePersistenciaTests.cs`; alterar `Core.Tests/Dados/ModeloTests.cs` e `Comunidade.Tests/ComandosTests.cs`.

**Testes:**
- unitários: tipo com 1 a 5 letras A–Z e código com 1 a 10 letras A–Z ou algarismos aceites; minúsculas, acentos, vazio e tamanho a mais recusados; continuação com número inferior a 1, ou só com um dos dois valores, recusada; com os dois, a série fica com o contador do ano da data; `NumeroDocumento.ToString()` dá `FT A2026/15`, sem zeros à esquerda e igual em qualquer cultura;
- integração, nos SGBD (`Core.Tests`): a série grava-se na empresa activa e não se vê noutra; a base recusa um segundo `(EmpresaId, TipoDocumento, Codigo)`, e aceita o mesmo par noutra empresa; a série com continuação grava o contador no mesmo `SaveChanges`; a base recusa um segundo contador da mesma série e ano, e um contador com a série de outra empresa; `SaveChanges` com série alterada, série eliminada ou contador eliminado dá excepção e deixa a linha intacta; o modelo tem `IX_Serie_Empresa_Tipo_Codigo`, `FK_ContadorSerie_Serie` e o índice único do contador, que cobre a chave estrangeira (não há `IX_ContadorSerie_Serie`), e o `VerificadorModelo` não encontra violações;
- integração, nos SGBD (`Comunidade.Tests`): `migrar` aplica a `Numeracao` e cria as duas tabelas, com `UltimaData` em `date`; `HasPendingModelChanges()` é falso; o `VerificadorModelo` não encontra violações.

**Etapas condicionais:** revisão de dados, sim. Documentação: `visao-geral.md` (a numeração no `Core`) e `convencoes.md` (séries e contadores não se alteram nem se apagam).

### Fase 3 — `numerador`

**Entrega:** `Numerador.NumerarAsync(SiGestaoDbContext, Guid serieId, DateOnly data, CancellationToken)`, com um `TimeProvider` no construtor, pelos passos da secção 5 da especificação.

**Ficheiros:**
- criar `src/Simansoft.SiGestao.Core/Numeracao/Numerador.cs`;
- testes: criar `Core.Tests/Numeracao/NumeradorTests.cs` e `NumeradorConcorrenciaTests.cs`.

**Testes** (integração, nos SGBD, com a base real e o `RelogioFixo`):
- 50 tarefas em simultâneo na mesma série, cada uma com o seu contexto e a sua transacção, recebem os números 1 a 50, sem repetições nem buracos;
- um rollback não gasta número, e numerar de novo no mesmo contexto, numa transacção nova, dá o número que o rollback devolveu;
- com a transacção da série A aberta depois de numerar, a série B numera dentro de um prazo curto;
- o primeiro documento de 2027 recebe o 1, e 2026 continua a sua contagem;
- data anterior à última recusada, data igual aceite; data posterior ao dia local da empresa recusada, com a viragem do ano (às 22:30 UTC de 31/12 aceita-se 1 de Janeiro e recusa-se 2 de Janeiro);
- a continuação do 1234 dá o 1235;
- são recusados, com mensagem em português e sem dados de outra empresa: numerar sem transacção, com alterações pendentes, sem empresa activa, com a série de outra empresa e com uma série que não existe;
- o contador fica com o último número, a última data e a `Versao` certos.

**Etapas condicionais:** revisão de dados, sim, pelo bloqueio e pela portabilidade, embora o diff não toque no modelo. Documentação: `convencoes.md` (numerar antes de adicionar o documento, um documento por transacção, índice único `(SerieId, Ano, Numero)` nas entidades numeradas, data a partir de `Empresa.Hoje`) e `testes.md` (o teste de concorrência).

### Fase 4 — `historico-lote`

**Entrega:** o `IsolamentoInterceptor` recusa, antes de ir à base, `ExecuteDelete` sobre `Serie` e `ContadorSerie`, qualquer `ExecuteUpdate` sobre `ContadorSerie`, e na `Serie` qualquer `ExecuteUpdate` que não altere apenas a `Versao`.

**Ficheiros:**
- alterar `src/Simansoft.SiGestao.Core/Dados/IsolamentoInterceptor.cs`;
- testes: criar `Core.Tests/Numeracao/HistoricoLoteTests.cs`.

**Testes** (integração, nos SGBD; em cada recusa, as linhas ficam intactas): `ExecuteDelete` sobre `Serie` e sobre `ContadorSerie`; `ExecuteUpdate` sobre `ContadorSerie`, também só da `Versao`; `ExecuteUpdate` sobre `Serie` que altere o `Codigo`, sozinho ou com a `Versao`; o `ExecuteUpdate` só da `Versao` da `Serie` é aceite e limita-se à empresa activa; os testes do `EscritasEmLoteTests` e os do numerador, se já estiverem na `main`, continuam verdes.

**Etapas condicionais:** revisão de dados, não. Documentação: `convencoes.md` (escritas em lote sobre séries e contadores).

### Fase 5 — `series-demonstracao`

**Entrega:** o cenário `Demonstracao` ganha as séries da secção 7 da especificação; o `Semeador` grava os dados de cada empresa com um contexto próprio, na mesma ligação e na mesma transacção, como a especificação da plataforma previa (acaba o desvio 2 do sub-projecto 1); o host regista `TimeProvider.System` e o `Numerador`.

**Ficheiros:**
- alterar `src/Simansoft.SiGestao.SampleData/Cenarios/Cenario.cs` (dados por empresa), `Cenarios/Demonstracao.cs` e `Semeador.cs` (fábrica de contextos);
- alterar `src/Simansoft.SiGestao.Comunidade/Comandos.cs` (fábrica para o `semear`; registo dos dois serviços) e, se for preciso, `Sgbd.cs` (configurar a partir de uma ligação aberta);
- testes: `SampleData.Tests/Cenarios/DemonstracaoTests.cs`, `Comunidade.Tests/SemearTests.cs` e `ComandosTests.cs`.

**Testes:**
- unitários (`SampleData.Tests`): séries `FT A` e `NC A` nas três empresas fixas e `FT A` nas vinte geradas; a `FT A` da primeira fixa continua do 1234, com a última data 2026-06-30; tudo igual em cada execução;
- integração, nos SGBD (`Comunidade.Tests`): `migrar` e `semear --cenario Demonstracao` deixam as 23 empresas, as 26 séries, cada uma na sua empresa, e o contador da continuação; numerar a `FT A` da primeira empresa fixa com a data 2026-07-01 e o relógio fixo numa data posterior dá `FT A2026/1235`; o `semear` continua a gravar tudo ou nada, e dois em simultâneo deixam só os dados de um; o host resolve o `Numerador` e o `TimeProvider`.

**Etapas condicionais:** revisão de dados, não (grava dados pelo modelo que já existe). Documentação: `criar-uma-distro.md` (registar `TimeProvider.System` e o `Numerador`), `testes.md` (o cenário com séries) e o glossário, se a definição do `Semeador` mudar.

## Requisitos da especificação, por fase

| Requisito | Fase |
|---|---|
| N1, série e contador por série e ano | 2 (modelo), 3 (recomeço anual) |
| N2, data do documento em `DateOnly` | 3 |
| N3, `Fuso` e `Empresa.Hoje` | 1 |
| N4, formato `FT A2026/15` | 2 |
| N5, datas que não recuam nem passam do dia local | 3 |
| N6, continuação | 2 (criação e gravação), 3 (numerar a partir dela), 5 (cenário) |
| N7, atribuição explícita com bloqueio | 3 |
| N8, localização no `Core` | 2 e 3 |
| N9, tipos de documento | 2 |
| N10, histórico | 2 (`SaveChanges`, setters internos), 4 (interceptor) |
| Secção 4: `FK_{Tabela}_Empresa` | Já na `main` (fase 3 do sub-projecto 1) |
| Secção 5: registo do `Numerador` e do `TimeProvider` | 5 |
| Secção 6: regra para os documentos da Fase 2 | 3 (convenções) |
| Secção 7: dados fictícios e distro | 1 (`Fuso`), 2 (migração), 5 (séries e host) |
| Secção 8: testes do `Core.Tests` | 1 a 4 |
| Secção 8: testes do `SampleData.Tests` e do `Comunidade.Tests` | 1, 2 e 5 |
| Secção 9: guias | Documentador de cada fase; `ROADMAP.md` no fecho |
| Critérios 1, 7 e 9 | Todas |
| Critério 2 | 3 |
| Critério 3 | 3, com 2 e 4 nas protecções |
| Critério 4 | 1 |
| Critério 5 | 1 e 2 |
| Critério 6 | 5 |
| Critério 8 | ADR e glossário já na `main`; guias pelo documentador das fases 1 a 5 |

## Dúvidas e contradições, decididas

O responsável aprovou as sete recomendações em 2026-12-03; valem como contrato para os planos das fases.

1. **Uma migração ou duas.** A especificação tem uma só migração, `Numeracao`, com o `Fuso` e as duas tabelas. O `Comunidade.Tests` exige `HasPendingModelChanges()` falso, por isso cada pull request que mude o modelo do `Core` leva a sua migração. **Recomendação:** duas migrações, `FusoEmpresa` (fase 1) e `Numeracao` (fase 2), para ter dois pull requests pequenos; o resultado na base é o mesmo. Alternativa, se preferir uma só: as fases 1 e 2 fundem-se num pull request maior.
2. **«Os dois SGBD» são hoje quatro motores.** A especificação e o ADR 0018 são de 2026-11-30 e citam o ADR 0004; o ADR 0028, de 2026-12-02, pôs no Nível 1 o PostgreSQL 18 e o Azure SQL Database, e o check obrigatório exige também a linha `azure` e o LocalDB. O Azure SQL Database tem por omissão o RCSI e o *optimized locking*, e o bloqueio por `UPDATE` só foi pensado para o PostgreSQL e o SQL Server. É de esperar que o segundo `UPDATE` da mesma linha continue a esperar pelo fim da primeira transacção, mas isso não foi provado nem confirmado na documentação da Microsoft. **Recomendação:** os testes da fase 3 correm em todas as linhas e todas contam; se a linha `azure` falhar o teste das 50 tarefas, a fase pára e a decisão volta ao responsável, sem contornar com SQL próprio de um SGBD (ADR 0018).
3. **Como se grava o contador da continuação «com a série».** O construtor da `Serie` cria o contador, mas o `ReferenciaDeEmpresa` não tem navegação inversa (`WithMany()` sem argumentos), por isso o EF não chega ao contador a partir da série que o módulo adiciona. **Recomendação:** acrescentar ao `ReferenciaDeEmpresa` o parâmetro opcional da navegação inversa, que o plano das referências já previa «quando um módulo a pedir», e dar à `Serie` uma colecção interna de contadores. Alternativa: o `SaveChanges` adicionar o contador de uma série nova, o que põe mais uma regra no `Preparar`.
4. **Índice único do contador.** A especificação pede `(SerieId, Ano)`. O `ReferenciaDeEmpresa` cria além dele o índice `IX_ContadorSerie_Serie` em `(EmpresaId, SerieId)`: dois índices numa tabela escrita em cada documento. **Recomendação:** um só índice único `(EmpresaId, SerieId, Ano)`, com o nome `IX_ContadorSerie_Serie_Ano`. Garante o mesmo, porque a chave estrangeira já prende o `EmpresaId` ao da série, cobre a chave estrangeira e é o índice que a leitura do numerador usa. É um desvio à letra da secção 4.
5. **Falha na gravação do contador.** Se o `SaveChangesAsync` do passo 4 falhar (ligação perdida, por exemplo), o contador fica pendente no contexto, e a recusa «alterações pendentes» impede numerar de novo nesse contexto. A especificação só trata o rollback depois de uma gravação com sucesso. **Recomendação:** o numerador larga o contador quando a gravação falha e deixa passar a excepção.
6. **N10 diz que só o `Core` altera os contadores, mas a secção 6 não recusa um `ContadorSerie` alterado.** Tem de o aceitar, porque é assim que o numerador grava. Os setters internos travam o código normal; um módulo que use `Entry(...).Property(...)` altera o contador. **Recomendação:** ficar como a especificação, com os setters internos e o `revisor-pr`; fechar a porta exigiria um sinal do numerador para o `SaveChanges`.
7. **Impasses: o chamador não tem como os reconhecer de forma portável.** A especificação diz que o chamador repete. No SQL Server, a estratégia de execução por omissão do EF embrulha o impasse numa `InvalidOperationException` (já se vê no `SemearTests`); no PostgreSQL chega a excepção do provedor. **Recomendação:** fica fora deste sub-projecto, que não tem módulos a numerar; decide-se na Fase 2, com o primeiro módulo. As convenções levam já a regra de um documento por transacção.

## Interpretações

Aprovadas com o plano, em 2026-12-03.

1. **Tipo e código no `NumeroDocumento`:** os passos da secção 5 não dizem de onde vêm. O numerador lê-os da `Serie`, sem tracking, depois do bloqueio.
2. **Relógio fixo no kit:** o `RelogioFixo` fica público no `Testing`, porque o usam o `Core.Tests`, o `Comunidade.Tests` e, depois, as distros. Não entra o pacote `Microsoft.Extensions.TimeProvider.Testing`.
3. **Empresas fixas do cenário:** também com `Africa/Maputo`; a especificação só fala das geradas.
4. **Empresas que já existam:** a migração `FusoEmpresa` dá-lhes `Fuso` vazio, que não é válido. A especificação aceita-o: não há bases em produção, e as de demonstração recriam-se.
5. **Pasta e namespace:** `Core/Numeracao/`, como as convenções já prevêem.

## Riscos

- **Fusos no CI:** a prova da especificação foi em Windows ARM64. Os testes unitários da fase 1 passam a prová-lo nos runners de Linux, Windows e macOS; um runner sem dados IANA falha logo aí.
- **Ligações no teste das 50 tarefas:** o PostgreSQL aceita 100 ligações por omissão, e as outras classes de teste correm em paralelo no mesmo contentor. O plano da fase 3 decide se o teste corre isolado. No LocalDB do Windows pode haver tempos limite (ADR 0027).
- **Séries independentes no SQL Server:** com READ COMMITTED por bloqueios, a leitura do contador da série B não pode passar pela linha que a série A alterou. Depende de o motor procurar pelo índice; o teste das séries independentes prova-o.
- **Interceptor:** as regras novas dependem do tipo da entidade e da forma da árvore de expressão do EF. Os testes das recusas falham se o interceptor deixar de as ver, e uma forma desconhecida continua recusada.
- **`Semeador` com vários contextos** (fase 5): é a parte com mais desenho por fazer, porque muda a assinatura pública do `SampleData` e o teste dos dois `semear` em simultâneo.
- **API pública:** o construtor da `Empresa` e o `Semeador.SemearAsync` mudam de assinatura. Ainda não há versão publicada com compromisso de compatibilidade.
- **AOT e CLS:** sem reflexão nova; os membros públicos que recebem o `SiGestaoDbContext` levam `[CLSCompliant(false)]`, como os que já existem. Nenhum aviso `IL2xxx` ou `IL3xxx` se suprime.
