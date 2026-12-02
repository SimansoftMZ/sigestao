# ADR 0026 — Licenciamento e excepção do SNI

- **Estado:** aceite
- **Data:** 2026-12-02
- **Substitui:** ADR `0017-licenciamento.md`

## Contexto

O provedor `Microsoft.EntityFrameworkCore.SqlServer` 11.0.0 traz `Microsoft.Data.SqlClient` 7.1.1 (MIT), que depende de `Microsoft.Data.SqlClient.SNI.runtime` [7.1.0, 8.0.0), com a licença «MICROSOFT SOFTWARE LICENSE TERMS – MICROSOFT.DATA.SQLCLIENT.SNI LIBRARY». Essa licença é proprietária e fica fora da lista do ADR 0017. O pacote só tem a DLL nativa para `win-x86`, `win-x64` e `win-arm64`; em Linux o SqlClient usa a rede gerida e a DLL não é usada nem publicada com RID Linux.

## Decisão

Licenciamento duplo, sem alterações face ao ADR 0017: **AGPL-3.0-only** para todos, e **licença comercial** com partilha de receitas para quem quer comercializar sem abrir o seu código ou usar a marca siGestão. Aplica-se só a versão 3 da licença, sem a cláusula «ou posterior». Contribuições externas exigem **CLA** assinado, para a Simansoft poder licenciar o código comercialmente.

O modelo comercial resume-se assim:

- **AGPL-3.0** para todos: uso, modificação e distribuição livres, com a obrigação de publicar o código de qualquer versão distribuída ou servida em rede.
- **Licença comercial** (acordo de parceiro com partilha de receitas) para quem quer comercializar sem publicar o seu código.
- **Marca:** só parceiros podem comercializar com o nome e o logótipo siGestão.
- **Limite aceite:** quem cumprir a AGPL por inteiro e não usar a marca pode comercializar sem acordo.

`LICENCIAMENTO.md` explica este modelo em linguagem simples. O texto do acordo de parceiro, do CLA e o registo da marca são tratados fora do repositório, com apoio jurídico.

Só entram dependências com uma destas licenças permissivas: **MIT, Apache-2.0, BSD ou PostgreSQL**.

Acrescenta-se uma **excepção nominal e fechada**: o `Microsoft.Data.SqlClient.SNI.runtime`, só enquanto for transitivo de `Microsoft.EntityFrameworkCore.SqlServer` → `Microsoft.Data.SqlClient`, e só a DLL nativa de Windows. Qualquer outra licença fora da lista continua a exigir um ADR que substitua este.

O que dizem os termos da Microsoft (resumo, não é parecer jurídico): permitem distribuir a DLL em forma de objecto dentro de uma aplicação; obrigam a impor a distribuidores e utilizadores externos termos que a protejam pelo menos tanto; obrigam a indemnizar a Microsoft; proíbem a engenharia inversa e a distribuição isolada.

## Alternativas consideradas

- **Excluir a DLL e usar a rede gerida em Windows** (`Switch.Microsoft.Data.SqlClient.UseManagedNetworkingOnWindows`): rejeitada pelo responsável, que prefere a rede nativa; a rede gerida não tem Shared Memory nem LocalDB.
- **Excepção só no restauro:** rejeitada; na prática a DLL vai para a saída de compilação e para as publicações Windows, por isso não descreveria a realidade.
- **Critério geral em vez de excepção nominal:** rejeitada, pelas mesmas razões do ADR 0017.

## Consequências

- O repositório e os pacotes `Simansoft.SiGestao.*` distribuem o código-fonte e as suas próprias assemblies, e não incluem a DLL do SNI; é o NuGet que a entrega a quem restaura.
- Distribuir binários Windows com a DLL (por exemplo uma publicação `win-*` da distro Comunidade) junta termos proprietários a uma obra AGPL-3.0. Isto fica em aberto e tem de ser validado por jurista antes de a Simansoft distribuir binários Windows.
- A excepção reavalia-se quando o SqlClient mudar a licença ou o pacote do SNI. Se o SqlClient passar a pedir outra versão ou licença do SNI, a excepção nominal tem de ser revista; o revisor confirma a licença ao actualizar o provedor.
- As listas de licenças de `AGENTS.md`, `CONTRIBUTING.md` e da especificação de plataforma acompanham este ADR.
