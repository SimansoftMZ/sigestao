# Licença do SNI — Plano

Pedido do responsável (2026-12-02): admitir, por excepção nominal, a DLL nativa de `Microsoft.Data.SqlClient.SNI.runtime` 7.1.0, de licença proprietária da Microsoft e fora da lista do ADR 0017, para manter a rede nativa do SqlClient em Windows. Branch `docs/licenca-sni`.

## Objectivo
O ADR 0026 substitui o 0017: mantém o modelo comercial e a lista MIT, Apache-2.0, BSD e PostgreSQL, e acrescenta uma excepção fechada para o SNI enquanto transitiva do provedor SQL Server. Os documentos vivos passam a citar o ADR 0026 e a mencionar a excepção onde repetem a lista.

**Fora:** qualquer alteração a código, `Directory.Build.props`, `Directory.Packages.props` ou testes (sem `ExcludeAssets` nem interruptor de rede gerida); parecer jurídico; CI em vários sistemas operativos (outro pull request).

## Critérios de aceitação
1. `dotnet build` sem avisos e `dotnet format --verify-no-changes` passa.
2. `docs/adr/0026-licenciamento.md` existe, com estado «aceite» e «Substitui: ADR `0017-licenciamento.md`»; o `0017-licenciamento.md` tem «**Estado:** substituído por ADR 0026».
3. `grep -rn "ADR 0017" AGENTS.md CONTRIBUTING.md LICENCIAMENTO.md docs/guias docs/arquitectura src` sem resultados.
4. `grep -n "SNI" AGENTS.md CONTRIBUTING.md docs/especificacoes/2026-11-30-plataforma-design.md` mostra a excepção nas linhas da lista de licenças e na linha «Licenças» da especificação.
5. `git diff --stat main` só mostra os ficheiros da secção «Ficheiros a tocar».

## Testes a escrever
Nenhum. A alteração é só de documentação e de um comentário XML; o critério 1 cobre o comentário. As etapas 2 (testes que falham), 3 (código) e 4 (suites) do fluxo ficam sem trabalho e não fazem commit; o testador pode correr as suites só para confirmar o critério 1.

## Ficheiros a tocar
Todos na etapa do documentador, a única que altera ficheiros:
- `docs/adr/0026-licenciamento.md` (novo): ver conteúdo abaixo.
- `docs/adr/0017-licenciamento.md`: estado «substituído por ADR 0026».
- `AGENTS.md` (linha «Dependências»): «ADR 0026» e «excepção: a DLL do `Microsoft.Data.SqlClient.SNI.runtime`, transitiva do provedor SQL Server».
- `CONTRIBUTING.md` (linha 33): o mesmo, com ligação a `docs/adr/0026-licenciamento.md`.
- `src/Simansoft.SiGestao.Core/InformacaoProduto.cs`: só o comentário XML, de «ADR 0017» para «ADR 0026».
- `docs/especificacoes/2026-11-30-plataforma-design.md`, linha «Licenças» (~374): o `Microsoft.Data.SqlClient` é MIT, mas traz o `Microsoft.Data.SqlClient.SNI.runtime`, de licença proprietária, admitido pela excepção do ADR 0026. A D15 e as outras menções históricas ao 0017 ficam como estão.
- Sem alteração: `LICENCIAMENTO.md` (não cita ADR nem dependências), ADR 0021 e planos históricos.

Conteúdo do ADR 0026 (formato do `0000-modelo.md`):
- **Contexto:** o provedor `Microsoft.EntityFrameworkCore.SqlServer` 11.0.0 traz `Microsoft.Data.SqlClient` 7.1.1 (MIT), que depende de `Microsoft.Data.SqlClient.SNI.runtime` [7.1.0, 8.0.0), com a licença «MICROSOFT SOFTWARE LICENSE TERMS – MICROSOFT.DATA.SQLCLIENT.SNI LIBRARY». O pacote só tem a DLL nativa para `win-x86`, `win-x64` e `win-arm64`; em Linux o SqlClient usa a rede gerida e a DLL não é usada nem publicada com RID Linux.
- **Decisão:** modelo comercial e lista iguais aos do 0017. Excepção nominal e fechada: `Microsoft.Data.SqlClient.SNI.runtime`, só enquanto transitiva de `Microsoft.EntityFrameworkCore.SqlServer` → `Microsoft.Data.SqlClient`, e só a DLL nativa de Windows. Qualquer outra licença fora da lista continua a exigir um ADR que substitua este.
- **O que dizem os termos** (resumo, não é parecer jurídico): permitem distribuir a DLL em forma de objecto dentro de uma aplicação; obrigam a impor a distribuidores e utilizadores externos termos que a protejam pelo menos tanto; obrigam a indemnizar a Microsoft; proíbem a engenharia inversa e a distribuição isolada.
- **Consequências:** o repositório e os pacotes `Simansoft.SiGestao.*` distribuem só código-fonte e metadados; é o NuGet que entrega a DLL a quem restaura. Distribuir binários Windows com a DLL (por exemplo uma publicação `win-*` da distro Comunidade) junta termos proprietários a uma obra AGPL-3.0. Isto fica em aberto e tem de ser validado por jurista antes de a Simansoft distribuir binários Windows. A excepção reavalia-se quando o SqlClient mudar a licença ou o pacote do SNI.
- **Alternativas rejeitadas:** excluir a DLL e usar a rede gerida em Windows (`Switch.Microsoft.Data.SqlClient.UseManagedNetworkingOnWindows`): o responsável prefere a rede nativa, e a rede gerida não tem Shared Memory nem LocalDB. Excepção só no restauro: na prática a DLL vai para a saída de compilação e para as publicações Windows, por isso não descreveria a realidade.

## Riscos
- **Regressão, portabilidade entre SGBD, AOT, concorrência:** sem efeito; não muda código executável nem o modelo EF.
- **Jurídico:** a excepção não resolve se os binários Windows com a DLL podem ser distribuídos sob AGPL-3.0. Fica em aberto no ADR e bloqueia a distribuição de binários `win-*` pela Simansoft até haver validação.
- **Desvio de versão:** se o SqlClient passar a pedir outra versão ou licença do SNI, a excepção (nominal) tem de ser revista; o revisor confirma a licença ao actualizar o provedor.
- **Papel:** o comentário de `InformacaoProduto.cs` está em `src/`, fora de `docs/`; fica com o documentador porque não muda comportamento.

## Etapas condicionais
- **Testes e código (etapas 2 a 4):** sem trabalho, ver «Testes a escrever».
- **Revisão de dados:** não; o diff não toca no modelo EF Core nem em migrações.
- **Documentação:** sim, e é a única etapa que altera ficheiros (lista acima).
