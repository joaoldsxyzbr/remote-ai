# Remote AI

Controle remoto de aplicativos no Windows por meio do Model Context Protocol (MCP), com aprovação local e execução somente dentro de uma lista de permissões.

## Como funciona

O Vibe Work chama um Worker TypeScript na Cloudflare. O Worker encaminha a solicitação por um Durable Object para um aplicativo C#/.NET no Windows, que mantém uma conexão WebSocket de saída. O PC valida a allowlist, pede aprovação quando necessária, executa como o usuário logado e registra a ação em SQLite.

```text
Vibe Work → Worker /mcp → Durable Object → aplicativo Windows
```

A primeira versão permite somente abrir aplicativos explicitamente allowlistados, começando pelo Bloco de Notas. Não há shell arbitrário, acesso geral a arquivos, controle de mouse/teclado ou captura de tela.

## Segurança

- Nenhuma porta de entrada no Windows.
- Tokens separados para o cliente MCP e para cada dispositivo.
- Allowlist validada no PC, não apenas no Worker.
- Confirmação local por padrão, com negação em timeout ou desconexão.
- Requisições idempotentes e estados pendentes com expiração.
- Auditoria local e tokens fora do repositório e dos logs.

Consulte [Arquitetura](docs/architecture.md), [Segurança](docs/security.md), [Configuração](docs/setup.md) e [Roteiro de aceite](docs/acceptance.md).

## Desenvolvimento

- Aplicativo e núcleo: .NET 8.
- Worker: TypeScript, Node.js 22, Wrangler e Durable Objects.
- CI: 26 testes do núcleo, testes de integração Windows, 17 testes do Worker e 12 cenários E2E.
- Artefato `remote-ai-win-x64`: pacote Windows auto contido para teste, sem exigir .NET SDK.
- Nenhum job de CI publica o Worker ou altera infraestrutura.

## Estado

Versão 0.1.0 em revisão, com bandeja colorida por status, painel ao vivo, reconfiguração e aprovação com timeout. O deploy na Cloudflare e o aceite em um PC real exigem autorização explícita.

## Licença

MIT. Consulte o arquivo `LICENSE`.
