# Remote AI

Controle remoto de aplicativos no Windows por meio do Model Context Protocol (MCP), com aprovação local e execução somente dentro de uma lista de permissões.

## Proposta

O projeto combina um aplicativo Windows em C#/.NET com um Worker TypeScript na Cloudflare. O Vibe Work chama o endpoint MCP do Worker, que se comunica com o PC por uma conexão WebSocket iniciada pelo próprio Windows.

A primeira versão permitirá somente abrir aplicativos explicitamente allowlistados, começando pelo Bloco de Notas. Não haverá shell arbitrário, acesso geral a arquivos, controle de mouse/teclado ou captura de tela.

## Segurança

- Nenhuma porta de entrada no Windows.
- Tokens separados para o cliente MCP e para cada dispositivo.
- Allowlist validada no PC, não apenas no Worker.
- Confirmação local por padrão, com negação em caso de timeout ou desconexão.
- Auditoria local em SQLite.
- Segredos fora do repositório e dos logs.

## Estado

Projeto em implementação. A arquitetura e os requisitos estão sendo transformados em código com testes e revisão por pull request.

## Licença

MIT. Consulte o arquivo `LICENSE`.
