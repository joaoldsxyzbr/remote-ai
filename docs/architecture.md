# Arquitetura

## Fluxo

```text
Vibe Work
   │ HTTPS + Bearer token
   ▼
Worker /mcp
   │
   ▼
Durable Object por dispositivo
   ▲
   │ WebSocket seguro iniciado pelo Windows
   │
Aplicativo Windows → allowlist/root guard → aprovação → execução → auditoria
```

O Worker expõe o endpoint exigido pelo Vibe Work. O Durable Object mantém a conexão com o PC, os estados pendentes, a presença e o limite de comandos. O Windows valida novamente cada comando, aplicativo e caminho antes de qualquer execução.

## Componentes

- `src/RemoteAi.Core`: allowlist, validação, aprovação, idempotência, processador de módulos, auditoria e lógica do assistente de conexão.
- `src/RemoteAi.Windows`: bandeja, assistente e diálogos, DPAPI, WebSocket, processos, roots e operações de arquivos.
- `src/RemoteAi.Windows/FilePathGuard.cs`: normalização e bloqueio de traversal, UNC, ADS, reparse points e dados sensíveis.
- `worker/src/index.ts`: autenticação do cliente MCP e dez ferramentas MCP.
- `worker/src/device.ts`: conexão do agente, comandos pendentes, capacidades e consulta de status.
- `worker/src/storage.ts`: fragmentação e reconstrução de valores grandes no Durable Object.
- `worker/src/auth.ts`: hash SHA-256 e comparação de tokens.
- `tests/RemoteAi.Core.Tests`: regras de aprovação, idempotência e auditoria independentes de interface.
- `tests/RemoteAi.Windows.Tests`: integração real de DPAPI, aplicativos, paths, arquivos e processos no Windows.
- `tests/RemoteAi.AgentHarness`: harness exclusivo de teste com o agente, transporte e handlers reais; somente a aprovação é sintética.
- `worker/test`: testes unitários, fuzzing determinístico, E2E com cliente MCP oficial e agente simulado e sete cenários E2E com o agente Windows real em loopback.

## Assistente de conexão

O assistente recebe somente a URL base do Worker e deriva `/health`, `/agent` e `/mcp`. HTTPS é obrigatório fora de loopback. A geração usa aleatoriedade criptográfica para criar um ID `pc-` e tokens MCP/PC distintos; somente os hashes são serializados nos JSONs da Cloudflare. A interface Windows exibida na primeira execução e no menu da bandeja controla a ordem das etapas, limita respostas de health a 4 KiB e testa o WebSocket sem enviar `hello` ou comandos. Ao concluir, somente a credencial do dispositivo é persistida com DPAPI; o token MCP não é salvo.

## Ferramentas MCP

- `list_allowed_apps`: presença, aplicativos, operações e roots anunciadas.
- `open_app`: solicita a abertura de um aplicativo allowlistado.
- `get_system_info`: informações de SO, CPU, memória e rede.
- `list_processes`: ID, nome e sessão, sem linha de comando.
- `stop_process`: encerramento de processo não protegido, com aprovação.
- `list_directory`: até 200 entradas não sensíveis, com indicador de truncamento.
- `read_file`: leitura UTF-8 de até 1 MiB, com aprovação.
- `write_file`: escrita UTF-8 de até 1 MiB, com aprovação.
- `delete_file`: exclusão de um único arquivo, com aprovação.
- `get_request_status`: consulta `pending`, `succeeded`, `denied` ou `failed` e o resultado disponível.

Ações com aprovação são assíncronas para não manter a requisição HTTP aberta. Um `requestId` pode ser fornecido pelo cliente; repetições com o mesmo ID retornam o estado existente sem executar novamente. Consultas somente leitura aguardam até 2 segundos pelo resultado antes de devolver o estado atual.

## Capacidades e roots

O handshake `hello` contém aplicativos, operações e roots. O Windows é a autoridade: o Worker apenas anuncia essas capacidades para o cliente. Roots começam vazias e são gerenciadas em **Status → Gerenciar pastas**. Cada alteração reconecta o agente para enviar um novo handshake.

## Presença, expiração e transporte

Cada dispositivo possui um Durable Object próprio. Estados concluídos expiram após 24 horas; pendências viram `failed` sem serem apagadas e são removidas somente em uma limpeza posterior. A presença exige WebSocket e heartbeat nos últimos 45 segundos. O limite é de 30 novos comandos por minuto por dispositivo.

As mutações são serializadas por dispositivo. Um índice controla 256 requisições, 32 pendências e 64 MiB de payloads; um alarm remove expirados e `usage` expõe somente os totais. Os processadores Windows usam caches de 1.024 IDs e 16 pendências, e a auditoria mantém 90 dias ou 100.000 entradas.

O corpo MCP e as mensagens WebSocket têm teto interno de 6.356.992 bytes, suficiente para 1 MiB de arquivo mais metadados e escapamento JSON. Valores grandes são armazenados em blocos de 16.000 caracteres UTF-16, preservando pares surrogate, com no máximo 1.024 blocos. O limite por arquivo e todas as proteções de caminho são reaplicados no Windows durante a execução.
