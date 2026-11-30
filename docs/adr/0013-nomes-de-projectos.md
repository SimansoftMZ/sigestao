# ADR 0013 — Nomes de projectos e pacotes

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O ADR `0009-nomes.md` põe os conceitos de negócio em português e os padrões técnicos do framework em inglês, mas não fala dos nomes de projectos. O primeiro projecto chamou-se `Simansoft.SiGestao.Nucleo`, uma tradução de um nome que tem um padrão universal no .NET: `Core`.

## Decisão

- Os nomes de projectos, assemblies, pacotes e respectivos namespaces que descrevem estrutura seguem o padrão universal do .NET, em inglês: `Core`, `Abstractions`, `Contracts`, `Client`, `Testing`, `Tests`.
- O nome de um módulo de negócio é um conceito de negócio e fica em português, segundo o glossário: `Simansoft.SiGestao.Vendas`.
- Dentro dos projectos mantém-se o ADR 0009: classes, propriedades, campos e variáveis de negócio em português.

`Simansoft.SiGestao.Nucleo` passa a `Simansoft.SiGestao.Core`.

## Alternativas consideradas

- **Traduzir todos os nomes de projectos:** rejeitada; afasta o repositório do que qualquer programador de .NET espera encontrar.
- **Módulos de negócio também em inglês (`Sales`):** rejeitada; o namespace ficaria numa língua e as classes noutra (`Sales.Factura`).

## Consequências

- Quem chega ao repositório reconhece a estrutura pelos nomes.
- A especificação e o plano da fundação, em `docs/especificacoes/` e `docs/planos/`, mantêm o nome antigo: são o registo do que se fez na altura.
- Ainda não houve nenhuma publicação no NuGet, por isso a mudança de nome não parte nenhum consumidor.
