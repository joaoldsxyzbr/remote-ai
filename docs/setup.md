# Configuração

## Pré-requisitos

- Windows 10 ou 11 para o aplicativo.
- .NET 8 SDK para compilar o projeto.
- Node.js 22 e npm 12.2.3 para o Worker; os comandos abaixo usam `npx` para fixar essa versão do npm.
- Conta Cloudflare com Workers e Durable Objects disponíveis.
- Vibe Work com permissão de administrador para adicionar um connector MCP personalizado.

## Configuração guiada (recomendada)

O assistente não publica o Worker nem altera segredos na Cloudflare automaticamente. Você mantém o controle dessas duas operações e o aplicativo apenas gera e valida a configuração local.

1. Publique o Worker com a branch que contém `worker/wrangler.jsonc` e `worker/package-lock.json`. No Workers Builds, use **Root directory `worker`**, **Build command `npx --yes npm@12.2.3 ci`** e **Deploy command `npx wrangler deploy`**.
2. Execute `RemoteAi.Windows.exe`. Na primeira execução, o **Assistente de conexão** abre automaticamente. Depois, ele também fica disponível no menu da bandeja como **Assistente de conexão**; **Configurar** mantém o fluxo manual.
3. Informe somente a URL base, como `https://remote-ai.conta.workers.dev`, e clique em **1. Testar Worker**. O assistente valida `/health` e só libera a etapa seguinte se a resposta for `{"ok":true,"service":"remote-ai"}`.
4. Clique em **2. Gerar acesso**. O aplicativo cria localmente um ID e tokens MCP/PC distintos. Copie `MCP_TOKENS_JSON` e `DEVICE_TOKENS_JSON` para **Workers & Pages → `remote-ai` → Settings → Variables and Secrets**, como segredos do tipo **Secret**.
5. Copie a URL `/mcp` e o token MCP para o Custom MCP Connector do Vibe Work. O token MCP aparece somente nesta tela e não é salvo no PC. O token do PC não precisa ser copiado: somente ele será cifrado com DPAPI ao concluir.
6. Depois de salvar os segredos e configurar o Vibe Work, volte ao assistente e clique em **3. Testar conexão**. O teste abre um WebSocket autenticado e o fecha sem enviar `hello`, comandos ou alterar capacidades.
7. Clique em **Concluir**. O token do PC é salvo com DPAPI e o agente inicia. O ícone deve ficar verde em **Conectado**.
8. Em **Status → Gerenciar pastas**, libere somente uma pasta específica com arquivos sintéticos. As roots continuam vazias por padrão e as aprovações locais continuam obrigatórias.

Ao copiar tokens, faça isso somente no seu PC e limpe a área de transferência depois de colar. Não envie tokens, hashes reais ou capturas dessas telas para outras pessoas.

## Configuração manual (alternativa)

### 1. Gerar tokens

Gere valores aleatórios distintos para o cliente MCP e para cada PC. Não reutilize senhas nem envie os valores por chat. Em PowerShell 7:

```powershell
$bytes = [System.Security.Cryptography.RandomNumberGenerator]::GetBytes(32)
$token = [Convert]::ToHexString($bytes).ToLowerInvariant()
$hash = [Convert]::ToHexString(
  [System.Security.Cryptography.SHA256]::HashData([Text.Encoding]::UTF8.GetBytes($token))
).ToLowerInvariant()
```

Guarde o token no gerenciador de segredos adequado. O hash é o valor colocado na configuração do Worker.

### 2. Configurar segredos do Worker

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

### 3. Publicar o Worker

A publicação é uma operação separada e deve ser autorizada explicitamente:

```bash
cd worker
npx --yes npm@12.2.3 ci
npx --yes npm@12.2.3 audit --audit-level=high
npm run build
npx wrangler deploy
```

A URL pública terá o formato `https://<worker>.<conta>.workers.dev`.

### 4. Configurar o Windows

Use o artefato `remote-ai-win-x64` publicado pelo CI ou compile localmente:

```powershell
dotnet publish src/RemoteAi.Windows/RemoteAi.Windows.csproj --configuration Release --runtime win-x64 --self-contained true -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=None -p:DebugSymbols=false -p:NuGetLockFilePath=packages.publish.lock.json -p:RestoreLockedMode=true --output artifacts/win-x64
Compress-Archive -Path artifacts/win-x64/* -DestinationPath artifacts/remote-ai-win-x64.zip -Force
$hash = (Get-FileHash artifacts/remote-ai-win-x64.zip -Algorithm SHA256).Hash.ToLowerInvariant()
"$hash  remote-ai-win-x64.zip" | Set-Content artifacts/remote-ai-win-x64.zip.sha256 -Encoding ascii -NoNewline
```

O publish local também deve conter somente `RemoteAi.Windows.exe`; o CI bloqueia qualquer arquivo adicional e gera build info e notas junto com o hash.

Extraia o ZIP e execute `RemoteAi.Windows.exe`. Preencha na primeira execução:

- URL WebSocket: `wss://<worker>.<conta>.workers.dev/agent`.
- ID do dispositivo: o mesmo ID usado nos segredos.
- Token do dispositivo: o token correspondente ao hash configurado.

O aplicativo cria `%LOCALAPPDATA%\RemoteAi\apps.json` com o Bloco de Notas allowlistado e aprovação obrigatória. A credencial fica em `agent-credential.json`, com o token protegido por DPAPI.

As operações de arquivo começam bloqueadas. Abra **Status → Gerenciar pastas** para adicionar pastas específicas de teste em `files.json`; o limite é de 20 roots. Cada alteração reconecta o agente para atualizar as capacidades anunciadas ao Worker. Não libere a raiz da unidade, pastas do Windows, `Program Files`, `ProgramData`, a pasta de dados do Remote AI, UNC ou reparse points.

### 5. Configurar o Vibe Work

Adicione um Custom MCP Connector com:

- URL: `https://<worker>.<conta>.workers.dev/mcp`.
- Autenticação: HTTP Bearer Token com o token MCP.
- Aprovação manual no connector para `open_app`, `stop_process`, `read_file`, `write_file` e `delete_file`.

A aprovação do connector não substitui a aprovação local do Windows para essas cinco ações.

## Ferramentas

- `list_allowed_apps`: presença, aplicativos, operações e roots anunciadas pelo PC.
- `open_app`: abre um aplicativo allowlistado após as validações e a aprovação aplicáveis.
- `get_system_info`: consulta SO, CPU, memória e interfaces de rede.
- `list_processes`: lista ID, nome e sessão, sem linha de comando.
- `stop_process`: encerra somente um processo não protegido da sessão atual, com aprovação local.
- `list_directory`: lista até 200 entradas não sensíveis de um diretório permitido e informa truncamento.
- `read_file`: lê UTF-8 de até 1 MiB, com aprovação local.
- `write_file`: cria ou substitui UTF-8 de até 1 MiB, com aprovação local.
- `delete_file`: exclui somente um arquivo, nunca um diretório recursivo, com aprovação local.
- `get_request_status`: consulta `pending`, `succeeded`, `denied` ou `failed` e o resultado disponível.

Consultas somente leitura aguardam o resultado por até 2 segundos no Worker. Ações que exigem aprovação retornam `pending`; use `get_request_status` com o `requestId` para acompanhar.

## Limites operacionais

Os padrões são 256 requisições armazenadas, 32 pendências, 64 MiB de payloads, TTL de 24 horas e limpeza a cada 15 minutos por dispositivo. Pendências expiram como `failed` sem apagar o registro; somente resultados concluídos/expirados são removidos na limpeza. `list_allowed_apps` retorna esses contadores em `usage`.

Opcionalmente, `REMOTE_AI_LIMITS_JSON` permite ajustar `maxRequests`, `maxPending`, `maxPayloadBytes`, `requestTtlMs` e `cleanupIntervalMs` dentro de intervalos validados. Uma configuração inválida volta aos padrões, nunca a um estado sem limites. Não reduza as cotas em produção sem avaliar capacidade e custo.

## Allowlist de aplicativos

Cada entrada possui `id`, `name`, `executablePath`, `allowedArgumentSets`, `requiresApproval` e `enabled`. O caminho deve ser completo, em unidade local e terminar em `.exe`. Argumentos são comparações exatas; `[[]]` permite somente a chamada sem argumentos.

## Desenvolvimento

```bash
dotnet restore remote-ai.sln --locked-mode
dotnet build remote-ai.sln --configuration Release --no-restore
dotnet test tests/RemoteAi.Core.Tests/RemoteAi.Core.Tests.csproj --configuration Release --no-restore
dotnet test tests/RemoteAi.Windows.Tests/RemoteAi.Windows.Tests.csproj --configuration Release --no-restore
cd worker
npx --yes npm@12.2.3 ci
npx --yes npm@12.2.3 audit --audit-level=high
npm run typecheck
npm test
npm run test:e2e
npm run build
```

O comando `npm run test:e2e` inicia o Wrangler automaticamente em `127.0.0.1`, com porta livre e credenciais únicas sintéticas. A suíte usa o cliente MCP oficial e um agente Windows simulado para cobrir autenticação, dez ferramentas, presença, aprovação, negação, allowlist, reconexão, idempotência, limite de comandos, fragmentação Unicode, arquivos de exatamente 1 MiB, identidade, capacidades, cotas e expiração por alarm. Os processos e o `.dev.vars` temporário são removidos ao final. Nunca execute essa suíte contra um Worker de produção.

No Windows, a partir do diretório `worker`, o E2E com o agente real usa o harness de teste, handlers e transporte reais, e somente aprovação sintética:

```powershell
cd ..
dotnet publish tests/RemoteAi.AgentHarness/RemoteAi.AgentHarness.csproj --configuration Release --output artifacts/agent-harness --no-restore
cd worker
$env:REMOTE_AI_AGENT_HARNESS = (Resolve-Path ..\artifacts\agent-harness\RemoteAi.AgentHarness.exe)
npm run test:real-agent
```

Essa suíte também usa somente `127.0.0.1`, portas livres e tokens aleatórios. Ela cria um processo harness com `--sleep` e o encerra pelo PID identificado; sem a variável de ambiente, o script fica pulado. O harness não faz parte do pacote de produção.

## Atualizar dependências

Depois de alterar versões no `package.json` ou nos arquivos `.csproj`, atualize os lockfiles com npm 12.2.3 e com restore sem locked mode. Para o grafo específico de publish, use o mesmo comando de publicação trocando `-p:RestoreLockedMode=true` por `-p:RestoreForceEvaluate=true`. Revise todos os `packages.lock.json` e `packages.publish.lock.json`, rode as auditorias e só então volte ao CI com locked mode. Uma divergência de lockfile deve bloquear a entrega, nunca ser contornada com `--force-evaluate` no CI.

Para validar o produto completo, siga o [Roteiro de aceite](acceptance.md).
