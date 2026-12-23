# Segurança

## Modelo de ameaça

O endpoint do Worker é público e precisa ser tratado como hostil. O repositório também é público: nenhum token, hash de token, caminho pessoal, identificador de dispositivo ou log de uso deve ser commitado.

O Worker é uma ponte confiável para o protocolo e visualiza comandos e parâmetros. Ele não recebe permissão para executar processos. Uma futura criptografia de ponta a ponta exigiria uma revisão de arquitetura e compatibilidade com o cliente MCP.

## Controles

- O PC não abre portas de entrada; somente conecta em `wss://`.
- O token do Vibe Work e o token de cada PC são diferentes.
- O Worker armazena somente hashes SHA-256 dos tokens em segredos da Cloudflare.
- O token do PC é cifrado com DPAPI no perfil do usuário Windows.
- Tokens são enviados em headers, nunca na URL.
- A allowlist é validada no Windows e não aceita um executável fornecido pela IA.
- Argumentos precisam corresponder exatamente a um conjunto allowlistado.
- `ProcessStartInfo.ArgumentList` é usado, sem montar uma linha de comando para o shell.
- Nenhum processo é iniciado com elevação de administrador.
- A aprovação expira em 60 segundos; timeout, erro ou desconexão negam a ação.
- IDs de requisição impedem execução duplicada.
- O corpo MCP é limitado a 32 KiB e comandos a 30 por minuto por dispositivo.
- A auditoria fica somente no PC, em `%LOCALAPPDATA%\RemoteAi\audit.db`.

## Operação segura

- Comece com o Bloco de Notas e aprovação obrigatória.
- Não marque aplicativos como automáticos sem entender seus efeitos colaterais.
- Revogue tokens ao rotacionar os segredos da Cloudflare e o arquivo local de credencial.
- Não use o PC corporativo sem autorização expressa da organização.
- Mantenha Worker, agente e dependências atualizados.
- Investigue comandos inesperados no log local e desative o agente ao sair.

## Limites da v1

Não há shell arbitrário, leitura geral de arquivos, captura de tela, mouse/teclado, encerramento de processos ou execução elevada. O Worker não é um cofre de ponta a ponta e precisa ser monitorado como parte da superfície de ataque.
