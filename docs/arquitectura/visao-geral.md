# Visão geral da arquitectura

## O que é

O siGestão é um ERP aberto, escrito em .NET, que fornece uma base de módulos e contratos. As distros compõem essa base com os seus próprios módulos e dão origem aos produtos que se instalam.

## Repositórios

| | `sigestao` | `sigestao-pro` |
|---|---|---|
| Visibilidade | Pública | Privada |
| Produto | siGestão (base e distro Comunidade) | siGestão Pro |
| Licença | AGPL-3.0 | Proprietária |
| Conteúdo | Núcleo, módulos base, contratos, kit de testes | Host da distro, módulos e personalizações da Simansoft, migrações, deploy |
| Depende de | — | Pacotes `Simansoft.SiGestao.*` |

## Módulos

O siGestão é um monólito modular: há um módulo por área de negócio e cada módulo expõe contratos públicos explícitos. O projecto host compõe os módulos em tempo de compilação. Justificação em [ADR 0005](../adr/0005-monolito-modular.md).

## Dados

Há um só modelo de dados. Cada módulo contribui com a configuração do seu modelo, e as migrações vivem na distro, num projecto por provedor. A base inclui uma distro de referência, a Comunidade, usada no CI e em demonstrações. Ver [ADR 0028](../adr/0028-sgbd-e-azure.md) e [ADR 0007](../adr/0007-migracoes.md).

### Composição do modelo

- `Simansoft.SiGestao.Core` tem o `SiGestaoDbContext`, abstracto. Configura a `Empresa`, as séries e os contadores de série, a identidade e as convenções (datas em UTC ao microssegundo, `Versao`). No `SaveChanges` põe a `Versao` e aplica o isolamento: a entidade nova sem `EmpresaId` recebe a empresa actual, e a que pertence a outra empresa é recusada. Recusa também a alteração ou a eliminação de uma série e a eliminação de um contador. O filtro «Empresa» limita as leituras à empresa actual. Os tipos base são `Entidade` (`Id`, `Versao`) e `EntidadeDeEmpresa` (`EmpresaId`).
- A numeração está na pasta `Numeracao/` do `Core`: `Serie` (tipo de documento e código, com a continuação do software anterior), `ContadorSerie` (último número e última data de cada série, por ano) e `NumeroDocumento` (o número formatado, como `FT A2026/15`). O `SiGestaoDbContext` configura as duas entidades como a `Empresa`. O `Numerador` atribui o número seguinte de uma série dentro da transacção do chamador: bloqueia a série com um `ExecuteUpdate` do EF, que segura o bloqueio até ao commit ou ao rollback, e avança ou cria o contador do ano. Ver [convenções](../guias/convencoes.md#numeração-de-documentos).
- A identidade está na pasta `Identidade/` do `Core`: `Utilizador` (global, sem filtro «Empresa»), `Perfil` com as suas permissões (`PerfilPermissao`) e `Acesso` (um utilizador numa empresa, com um perfil). O `SiGestaoDbContext` configura as quatro entidades. O perfil Administrador só o `Core` cria, e o `SaveChanges` recusa alterá-lo ou apagá-lo; a unicidade por empresa vem do índice do nome, porque o `SaveChanges` só deixa criar a marca de administrador com esse nome. As operações de acessos, e as mudanças de `Activo` e `AdministradorInstalacao`, ficam no `GestorAcessos` (na pasta `Identidade/`), que cria o perfil Administrador e dá, muda e retira acessos dentro da transacção do chamador. Ver [convenções](../guias/convencoes.md#acessos).
- Cada módulo expõe `AddXxx(this ModelBuilder, SiGestaoDbContext)`, que regista as suas entidades. As entidades de empresa usam `EntidadeDeEmpresa<T>`, que acrescenta o filtro, a chave estrangeira para `Empresa` e a chave alternativa `(EmpresaId, Id)`, que ocupa o lugar do índice em `EmpresaId`.
- As referências entre entidades de empresa usam `ReferenciaDeEmpresa`, que configura uma chave estrangeira composta `(EmpresaId, XId)` para a chave alternativa da entidade referida. A base recusa assim uma referência a uma linha de outra empresa, quer a escrita venha da aplicação, de um `ExecuteUpdate` ou de fora. Nomes e regras de eliminação estão em [convenções](../guias/convencoes.md#modelo-de-dados).
- Cada distro tem o seu `DbContext`, derivado do `SiGestaoDbContext`. Chama `base.OnModelCreating` e os `AddXxx` dos módulos que inclui.
- Ainda não existem módulos no repositório.

Ver [ADR 0014](../adr/0014-composicao-do-modelo-de-dados.md), [ADR 0015](../adr/0015-isolamento-entre-empresas.md) e [ADR 0025](../adr/0025-referencias-entre-entidades-de-empresa.md).

## Consumidores

A base pode ser usada a partir de qualquer linguagem .NET e de qualquer framework de interface. Regras:

- contratos e cliente HTTP ficam em pacotes sem dependências de interface;
- a API pública dos pacotes segue as regras CLS;
- a API HTTP publica OpenAPI, que serve também consumidores fora do .NET;
- os pacotes visam só `net11.0`; não há suporte para .NET Framework.

Ver [ADR 0011](../adr/0011-interface-e-consumidores.md).

## API HTTP

A API HTTP está em dois projectos, e o cliente está previsto:

- `Simansoft.SiGestao.Api`: biblioteca do servidor, com os endpoints, o store do Identity sobre o `SiGestaoDbContext` e os tokens bearer. Depende do `Core` e do `Api.Contracts`. A distro chama `AddSiGestao<TContexto>()`, `UseSiGestao()` e `MapSiGestao()`. O `UseSiGestao()` inclui os limites de pedidos por IP, em memória e por instância.
- `Simansoft.SiGestao.Api.Contracts`: DTO e `SiGestaoJsonContext`, sem pacotes nem projectos de referência.
- `Simansoft.SiGestao.Api.Client`: cliente HTTP tipado para as aplicações, previsto para a Fase 3 (ADR 0029). Ainda não existe.

Os endpoints de autenticação estão em `src/Simansoft.SiGestao.Api/Seguranca/`. As rotas e os erros estão em [API HTTP](../guias/api.md). Ver [ADR 0029](../adr/0029-api-http.md), que substitui o [ADR 0020](../adr/0020-api-http.md).

## Diagrama

```mermaid
flowchart TD
    subgraph base["sigestao (AGPL-3.0)"]
        nucleo[Núcleo]
        modulos[Módulos base]
        api["Api: endpoints, Identity e tokens"]
        apiContratos["Api.Contracts: DTO e JSON"]
        apiCliente["Api.Client, previsto na Fase 3"]
        subgraph comunidade["Distro Comunidade"]
            comHost[Host Comunidade]
            comData[Comunidade.Data]
            migPg[Migrações PostgreSQL]
            migMs[Migrações SQL Server]
        end
    end
    subgraph pro["sigestao-pro (proprietária)"]
        host[Host siGestão Pro]
        proprios[Módulos Simansoft]
        migracoes[Migrações por SGBD]
    end
    nucleo --> modulos
    nucleo --> api
    api --> apiContratos
    nucleo --> comData
    modulos --> comData
    comData --> migPg
    comData --> migMs
    comHost --> comData
    comHost --> migPg
    comHost --> migMs
    base -- pacotes NuGet --> host
    proprios --> host
    host --> migracoes
    api -- HTTP / OpenAPI --> clientes[MAUI, ASP.NET, Blazor, outros]
    apiCliente -.-> clientes
```
