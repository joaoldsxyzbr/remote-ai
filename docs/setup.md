# Configuração

## Pré-requisitos

- Windows 10 ou 11 para o aplicativo.
- .NET 8 SDK para compilar o projeto.
- Node.js 22 para o Worker.
- Conta Cloudflare com Workers e Durable Objects disponíveis.
- Vibe Work com permissão de administrador para adicionar um connector MCP personalizado.

## 1. Gerar tokens

Gere valores aleatórios distintos para o cliente MCP e para cada PC. Não reutilize senhas nem envie os valores por chat. Em PowerShell 7:

```powershell
$bytes = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
$token = [Convert]::ToHexString($bytes).ToLowerInvariant()
$hash = [Convert]::ToHexString(
  [System.Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($token))
).ToLowerInvariant()
```

Guarde o token no gerenciador de segredos adequado. O hash é o valor colocado na configuração do Worker.

## 2. Configurar segredos do Worker

No diretório `worker`, configure os segredos com `npx wrangler secret put`:

- `MCP_TOKENS_JSON`: objeto que mapeia hash do token MCP para ID do dispositivo.
- `DEVICE_TOKENS_JSON`: objeto que mapeia ID do dispositivo para hash do token do PC.

Formatos, com valores apenas ilustrativos:

```json
{"<hash-do-token-mcp>":"pc-pessoal"}
```

```json
{"pc-pessoal":"<hash-do-token-do-pc>"}
```

Não commite `.dev.vars` nem os valores reais.

## 3. Publicar o Worker

A publicação é uma operação separada e deve ser autorizada explicitamente:

```bash
cd worker
npm ci
npm run build
npx wrangler deploy
```

A URL pública terá o formato `https://<worker>.<conta>.workers.dev`.

## 4. Configurar o Windows

Execute `src/RemoteAi.Windows` e preencha na primeira execução:

- URL WebSocket: `wss://<worker>.<conta>.workers.dev/agent`.
- ID do dispositivo: o mesmo ID usado nos segredos.
- Token do dispositivo: o token correspondente ao hash configurado.

O aplicativo cria `%LOCALAPPDATA%\RemoteAi\apps.json` com o Bloco de Notas allowlistado e aprovação obrigatória. A credencial fica em `agent-credential.json`, com o token protegido por DPAPI.

## 5. Configurar o Vibe Work

Adicione um Custom MCP Connector com:

- URL: `https://<worker>.<conta>.workers.dev/mcp`.
- Autenticação: HTTP Bearer Token com o token MCP.
- Permissões: aprovação manual para `open_app`.

## Allowlist

Cada entrada possui `id`, `name`, `executablePath`, `allowedArgumentSets`, `requiresApproval` e `enabled`. O caminho deve ser completo, em unidade local e terminar em `.exe`. Argumentos são comparações exatas; `[[]]` permite somente a chamada sem argumentos.

## Desenvolvimento

```bash
dotnet test tests/RemoteAi.Core.Tests/RemoteAi.Core.Tests.csproj --configuration Release
dotnet build remote-ai.sln --configuration Release
cd worker
npm ci
npm run typecheck
npm test
npm run build
```

Para executar o smoke test somente em loopback, rode `npm run smoke:setup` no diretório `worker`, inicie `npm run dev -- --port 8787` e, em outro terminal, execute `npm run test:smoke`. O setup cria um `.dev.vars` com tokens sintéticos e permissão de leitura somente para o usuário. Nunca use esse procedimento contra um Worker de produção.
