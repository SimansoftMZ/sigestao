# Kit de testes: autenticador de passkeys falso (fase 4 de [passkeys e fornecedores externos](2026-12-18-passkeys-externos.md))

## Objectivo

Dar ao kit `Simansoft.SiGestao.Testing` um `AutenticadorPasskeyFalso` que, em software, cria uma credencial ES256 e produz a atestação `none` e as asserções que o `PasskeyHandler<TUser>` do ASP.NET Core Identity aceita (secção 9 da [especificação](../especificacoes/2026-11-30-passkeys-externos-design.md), ADR 0023). Serve às fases 5 e 6 e às distros, com o contador e as flags `BE`/`BS` configuráveis.

**Fora:** `IUserPasskeyStore` de produção, opções do handler e endpoints (fase 5); a regra do contador (fase 6); RS256 e outros formatos de atestação; vários autenticadores numa instância (cria-se uma instância por credencial); flags `UP`/`UV` configuráveis (vão sempre ligadas, porque a verificação é `required`).

## Critérios de aceitação

1. `dotnet build` passa com avisos como erros, sem supressões `IL2xxx`/`IL3xxx` nem `CS3003` (o `Testing` tem `IsAotCompatible` e `CLSCompliant`).
2. Os seis testes abaixo passam com `dotnet test --no-build --coverlet`.
3. `dotnet format --verify-no-changes` passa.
4. `git diff --stat main` só mostra o `Testing`, o `Testing.Tests` e `docs/`; o diff do `Simansoft.SiGestao.Testing.csproj` é uma linha acrescentada (`<FrameworkReference Include="Microsoft.AspNetCore.App" />`) e o `Directory.Packages.props` não muda.

## API pública (namespace `Simansoft.SiGestao.Testing.Passkeys`)

`public sealed class AutenticadorPasskeyFalso(string origem) : IDisposable` — gera no construtor um par `ECDsa` P-256 e um `CredencialId` de 16 bytes aleatórios.
- `string Origem { get; }`; `ReadOnlyMemory<byte> CredencialId { get; }`.
- `long Contador { get; set; }` — valor escrito tal qual em cada operação seguinte, sem incremento automático; fora de `0..uint.MaxValue`, `ArgumentOutOfRangeException` (`long` e não `uint`, pelo `CLSCompliant`; igual à `ChaveAcesso.Contador`).
- `bool ElegivelCopia { get; set; }` (`BE`, 0x08) e `bool Copiada { get; set; }` (`BS`, 0x10); não valida combinações, para os testes poderem produzir as inválidas.
- `string CriarCredencial(string opcoesCriacaoJson)` — lê do JSON (`JsonDocument`) `challenge`, `rp.id` (sem ele, o host da origem) e `user.id`; devolve o `RegistrationResponseJSON` (`id`, `rawId`, `type`, `response.clientDataJSON`, `response.attestationObject`, `response.transports`, `clientExtensionResults`, `authenticatorAttachment`), escrito com `Utf8JsonWriter`.
- `string CriarAssercao(string opcoesPedidoJson)` — lê `challenge` e `rpId`; devolve o `AuthenticationResponseJSON` com `authenticatorData`, `signature` e `userHandle` (o `user.id` guardado); sem `CriarCredencial` antes, `InvalidOperationException`.

Conteúdo, pelo WebAuthn nível 3: `clientDataJSON` com `type` (`webauthn.create`/`webauthn.get`), `challenge`, `origin` e `crossOrigin: false`; `authenticatorData` = SHA-256 do RP ID, flags (`UP`|`UV`|`BE`|`BS`, mais `AT` na criação), contador em 4 bytes big-endian e, na criação, AAGUID de zeros, comprimento do id em 2 bytes big-endian, id e chave COSE; chave COSE `{1:2, 3:-7, -1:1, -2:x, -3:y}` e objecto de atestação `{fmt:"none", attStmt:{}, authData}` com `CborWriter(CborConformanceMode.Ctap2Canonical)`, nessa ordem de chaves; assinatura de `authenticatorData ‖ SHA-256(clientDataJSON)` com `SignData(..., HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence)`; base64url com `System.Buffers.Text.Base64Url`.

## Testes a escrever

`tests/Simansoft.SiGestao.Testing.Tests/Passkeys/AutenticadorPasskeyFalsoTests.cs`. Montagem comum: `PasskeyHandler<UtilizadorTeste>` com `UserManager` sobre o store em memória, `IdentityPasskeyOptions { ServerDomain = "sigestao.test", ValidateOrigin = aceita só "https://sigestao.test" }`, `DefaultHttpContext`; opções vindas de `MakeCreationOptionsAsync` e `MakeRequestOptionsAsync(null, ...)`.

| Nome | Entrada | Resultado |
|---|---|---|
| `PerformAttestationAsync_CredencialDoAutenticador_Aceita` | origem configurada, `Contador = 7`, `BE` e `BS` ligados | `Succeeded`; `Passkey.CredentialId` igual a `CredencialId`; `SignCount` 7; `IsBackupEligible` e `IsBackedUp` verdadeiros |
| `PerformAttestationAsync_OrigemDiferente_Recusa` | autenticador com `https://outro.test` | `Succeeded` falso |
| `PerformAssertionAsync_AssercaoDoAutenticador_Aceita` | credencial registada e gravada no store; `Contador = 8` | `Succeeded`; `User` é o registado; `Passkey.SignCount` 8 |
| `PerformAssertionAsync_AssinaturaAlterada_Recusa` | asserção com o último byte de `response.signature` trocado (`JsonNode`) | `Succeeded` falso e `Failure` não nulo |
| `Contador_ForaDoIntervalo_LancaArgumentOutOfRange` | -1 e `uint.MaxValue + 1L` | `ArgumentOutOfRangeException` |
| `CriarAssercao_SemCredencial_LancaInvalidOperation` | instância nova | `InvalidOperationException` |

Tipos novos só de teste, em `tests/Simansoft.SiGestao.Testing.Tests/Passkeys/UtilizadorStoreMemoria.cs`: `UtilizadorTeste` (`Id`, `Nome`) e `UtilizadorStoreMemoria : IUserPasskeyStore<UtilizadorTeste>` (que inclui `IUserStore`), com uma lista em memória; o que o handler não chama lança `NotSupportedException`.

## Ficheiros a tocar

- `src/Simansoft.SiGestao.Testing/Simansoft.SiGestao.Testing.csproj`: mais uma linha, a `FrameworkReference` (dúvida 1).
- `src/Simansoft.SiGestao.Testing/Passkeys/AutenticadorPasskeyFalso.cs`: criar, com documentação XML.
- `tests/Simansoft.SiGestao.Testing.Tests/Passkeys/AutenticadorPasskeyFalsoTests.cs` e `UtilizadorStoreMemoria.cs`: criar.
- `docs/guias/testes.md`: parágrafo **Passkeys** na secção «Kit», com um exemplo.

## Riscos

- **Regressão:** a `FrameworkReference` passa o ASP.NET Core aos consumidores do kit (`Core.Tests`, `Comunidade.Tests`, distros); são executáveis de teste, sem efeito em produção. Conflito de uma linha com a fase 7 no mesmo `.csproj`.
- **Formato:** o handler recusa assinaturas IEEE P1363 (o formato por omissão do `SignData`) e mapas CBOR fora da ordem canónica; o `Ctap2Canonical` lança se a ordem estiver errada. Se o handler exigir campos do JSON além dos listados, acrescentam-se, sem mudar a API.
- **AOT:** `JsonDocument`, `Utf8JsonWriter`, `CborWriter` e `ECDsa` não usam reflexão; não há serialização de tipos, logo nem source generator. Com um aviso `IL`, a fase pára e volta ao responsável.
- **Portabilidade:** sem SGBD. `ECDsa` P-256 existe nas quatro plataformas do CI (Linux, Windows, macOS, ARM64).
- **Concorrência:** a instância não é segura entre threads; documenta-se.
- **Segurança:** só para testes; a chave privada nunca sai da instância.
- **API pública:** entra no pacote `Testing`; mudanças depois do 3c vão ao `CHANGELOG.md`.

## Etapas condicionais

- **Revisão de dados:** não; nem modelo EF Core nem migrações.
- **Documentação:** sim; `docs/guias/testes.md`, porque o autenticador é API pública do kit (secção 10 da especificação).
