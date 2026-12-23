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
Aplicativo Windows → allowlist → aprovação → execução → auditoria
```

O Worker expõe o endpoint exigido pelo Vibe Work. O Durable Object mantém a conexão com o PC, os estados pendentes, a presença e o limite de comandos. O Windows valida novamente cada comando antes de qualquer execução.

## Componentes

- `src/RemoteAi.Core`: allowlist, validação, aprovação, idempotência e auditoria.
- `src/RemoteAi.Windows`: bandeja, diálogo de aprovação, DPAPI, WebSocket e abertura de processos.
- `worker/src/index.ts`: autenticação do cliente MCP e ferramentas MCP.
- `worker/src/device.ts`: conexão do agente, comandos pendentes e consulta de status.
- `worker/src/auth.ts`: hash SHA-256 e comparação de tokens.
- `tests/RemoteAi.Core.Tests`: testes das regras do Windows independentes de interface.
- `tests/RemoteAi.Windows.Tests`: integração real de DPAPI e abertura do Bloco de Notas no Windows.
- `worker/test`: testes unitários e suíte E2E com cliente MCP oficial e agente simulado.

## Ferramentas MCP

- `list_allowed_apps`: retorna os aplicativos allowlistados e a presença do PC.
- `open_app`: cria uma solicitação pendente e a envia ao Windows.
- `get_request_status`: consulta `pending`, `succeeded`, `denied` ou `failed`.

A chamada é assíncrona para que a aprovação local não mantenha uma requisição HTTP aberta. Um `requestId` pode ser fornecido pelo cliente; repetições com o mesmo ID retornam o estado existente sem executar novamente.

## Presença e expiração

Cada dispositivo possui um Durable Object próprio. Estados de comando expiram após 24 horas. A presença exige WebSocket e heartbeat nos últimos 45 segundos. O limite é de 30 novos comandos por minuto por dispositivo.
