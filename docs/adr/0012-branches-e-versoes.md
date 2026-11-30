# ADR 0012 — Branches e versões

- **Estado:** aceite
- **Data:** 2026-11-30

## Contexto

O repositório é público e aceita contribuições de fora. A base publica pacotes com SemVer e as distros consomem-nos (ADR `0006-pacotes-nuget.md`). Faltava dizer que branches existem, quem as altera e por que ordem passa uma alteração.

## Decisão

Tronco único: a `main` é a única branch permanente.

| Branch ou tag | Para quê | Quem altera | Como entra |
|---|---|---|---|
| `main` | Única branch permanente; sempre compilável e com os testes verdes | Ninguém directamente | Só por pull request, com squash e o check «Compilar e testar» verde |
| `<tipo>/<tema>` | Trabalho curto; nasce da `main` e apaga-se depois do merge | Quem tem escrita no repositório; quem não tem usa um fork | Pull request para a `main` |
| `release/X.Y` | Manutenção de uma versão já publicada; só se cria quando for preciso | Mantenedores | Só por pull request, com as regras da `main` |
| `dependabot/**` | Actualizações automáticas de dependências | O Dependabot | Pull request para a `main` |
| Tag `vX.Y.Z` | Marca o commit de cada versão publicada | Mantenedores | Criada na `main` ou em `release/X.Y`; nunca se move nem se apaga |

Ordem das alterações:

1. Toda a alteração entra primeiro na `main`.
2. Cada versão publicada é uma tag `vX.Y.Z`. A publicação lança-se a partir dessa tag.
3. Uma correcção a uma versão já publicada entra primeiro na `main` e só depois se copia (cherry-pick) para `release/X.Y`. Se a `main` já não tiver o código afectado, a correcção entra directamente em `release/X.Y` e o pull request diz porquê.
4. As distros consomem pacotes publicados, nunca branches. O que for da base entra primeiro neste repositório.

Antes da versão 1.0 só a última versão publicada tem suporte e não se criam branches `release/X.Y`.

## Alternativas consideradas

- **Git Flow (`develop` e `main`):** rejeitada; com squash e pacotes SemVer, uma segunda branch de integração só acrescenta um passo.
- **Branches de funcionalidade de longa duração:** rejeitada; divergem da `main` e adiam a integração.
- **Uma branch `release/X.Y` por versão desde o início:** rejeitada; antes da 1.0 não há versões antigas a manter.

## Consequências

- Trabalho incompleto entra em pull requests pequenos que não partem o que já existe; não fica à espera numa branch.
- Os pull requests vindos de forks não têm revisão por IA: o workflow salta quem não tem escrita. A revisão é do dono do código.
- No GitHub, `release/**` tem as regras da `main`, e só mantenedores criam branches `release/**` e tags `v*`. Uma tag `v*` criada por engano só se remove desactivando primeiro a regra que impede apagá-la.
- O workflow `publicar` ainda não verifica que a versão pedida corresponde à tag. Essa verificação acrescenta-se antes da primeira publicação.
- A política de suporte a versões antigas reavalia-se na versão 1.0.
