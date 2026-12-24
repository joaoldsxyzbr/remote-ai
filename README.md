# Remote AI

Controle remoto allowlistado do Windows por meio do Model Context Protocol (MCP), com aprovação local, pastas de arquivos explicitamente liberadas e auditoria no PC.

## Como funciona

O Vibe Work chama um Worker TypeScript na Cloudflare. O Worker encaminha a solicitação por um Durable Object para um aplicativo C#/.NET no Windows, que mantém uma conexão WebSocket de saída. O PC valida a allowlist e os caminhos, pede aprovação quando necessária, executa como o usuário logado e registra a ação em SQLite.

```text
Vibe Work → Worker /mcp → Durable Object → aplicativo Windows
```

A versão 0.2.0 permite:

- Abrir somente aplicativos explicitamente allowlistados, começando pelo Bloco de Notas.
- Consultar informações do sistema e listar processos sem expor linhas de comando.
- Encerrar processos não protegidos da sessão atual, sempre com aprovação local.
- Listar diretórios e ler, gravar ou excluir arquivos somente dentro de pastas liberadas na interface do Windows.

As pastas de arquivos começam vazias. Não há shell arbitrário, acesso fora das pastas liberadas, captura de tela, clipboard, controle de mouse/teclado ou execução elevada.

## Segurança

- Nenhuma porta de entrada no Windows; somente conexão `wss://` de saída.
- Tokens separados para o cliente MCP e para cada dispositivo, com somente hashes SHA-256 no Worker.
- Assistente na primeira execução e no menu da bandeja para validar o Worker, gerar credenciais e testar a conexão sem digitar ID ou token do PC.
- Allowlist, roots e caminhos validados no PC, não apenas no Worker.
- Proteção contra traversal, UNC, alternate data streams, reparse points e arquivos sensíveis.
- Abertura de aplicativos, leitura/escrita/exclusão de arquivos e encerramento de processos exigem aprovação local.
- Negação por padrão em timeout, erro ou desconexão; requisições idempotentes.
- Identidade vinculada ao socket, capacidades validadas nos dois lados e cotas de memória, armazenamento e retenção.
- Arquivos UTF-8 de até 1 MiB por operação e auditoria sem conteúdo de arquivos.
- Credencial do PC protegida por DPAPI e auditoria local em SQLite.

O Worker visualiza comandos, metadados e conteúdo dos arquivos liberados; não há criptografia de ponta a ponta.

Consulte [Arquitetura](docs/architecture.md), [Segurança](docs/security.md), [Contrato de qualidade](docs/quality.md), [Configuração](docs/setup.md), [Roteiro de aceite](docs/acceptance.md) e [Notas da versão 0.2.0](docs/releases/v0.2.0.md).

## Desenvolvimento

- Aplicativo e núcleo: .NET 8.
- Worker: TypeScript, Node.js 22, Wrangler e Durable Objects.
- CI: testes do núcleo, integração real no Windows, testes do Worker e cenários E2E.
- Artefato `remote-ai-win-x64`: pacote Windows autocontido para teste, sem exigir .NET SDK, acompanhado de SHA-256, build info e notas de release.
- Nenhum job de CI publica o Worker ou altera infraestrutura.

## Estado

Versão 0.2.0 em **L1 — candidato endurecido**, com Q01–Q11 implementados e validados automaticamente. A promoção a L2 depende do aceite Q12 em um PC real e no Vibe Work. O deploy na Cloudflare, o merge e a proteção da `main` exigem autorização explícita.

## Licença

MIT. Consulte o arquivo `LICENSE`.
