# Roteiro de aceite

Execute primeiro em um PC pessoal ou em uma máquina de teste. No PC corporativo, obtenha autorização da organização antes de instalar ou publicar qualquer componente.

## 1. Preparar o pacote

- Confirme que o CI está verde.
- Baixe o artefato `remote-ai-win-x64` na execução do workflow.
- Extraia o ZIP em uma pasta de teste e execute `RemoteAi.Windows.exe`.
- Confirme que a máquina não precisa ter o .NET SDK instalado.

Como alternativa, gere o pacote localmente com os comandos da [Configuração](setup.md).

## 2. Publicar o Worker

Esta etapa publica infraestrutura e deve ser feita ou explicitamente autorizada por você.

1. Gere tokens distintos para o Vibe Work e para o PC, seguindo a [Configuração](setup.md).
2. Configure `MCP_TOKENS_JSON` e `DEVICE_TOKENS_JSON` como segredos da Cloudflare.
3. No diretório `worker`, execute `npm ci` e `npx wrangler deploy`.
4. Anote a URL `https://<worker>.<conta>.workers.dev` sem compartilhar tokens.
5. Acesse `https://<worker>.<conta>.workers.dev/health` e confira `{"ok":true,"service":"remote-ai"}`.

## 3. Configurar o aplicativo

1. Na primeira execução, informe a URL `wss://<worker>.<conta>.workers.dev/agent`, o ID do dispositivo e o token do PC.
2. Confira o ícone âmbar durante a conexão e verde quando o status for `Conectado`.
3. Abra **Status** na bandeja e verifique dispositivo, Worker, aplicativo allowlistado e pasta local.
4. Use **Configurar** para testar a troca de credenciais. Deixar o token em branco mantém o token atual.
5. Confira que o ícone fica vermelho em `Desconectado` e âmbar durante tentativas de reconexão.

## 4. Configurar o Vibe Work

Adicione um Custom MCP Connector com a URL `https://<worker>.<conta>.workers.dev/mcp` e o token MCP em HTTP Bearer Token. Mantenha `open_app` com aprovação manual.

## 5. Casos de teste

| ID | Ação | Resultado esperado |
|---|---|---|
| A01 | Chamar `list_allowed_apps` | `online: true` e Bloco de Notas na lista. |
| A02 | Usar token MCP inválido | Resposta HTTP 401 e nenhuma ação no PC. |
| A03 | Chamar `open_app` e clicar **Negar** | Status `denied`; nenhum processo aberto. |
| A04 | Não responder ao prompt | Negação automática após 60 segundos. |
| A05 | Chamar `open_app` e clicar **Aprovar** | Bloco de Notas abre; status `succeeded`. |
| A06 | Repetir a mesma `requestId` | Estado anterior retornado; nenhum segundo processo. |
| A07 | Pedir `cmd` ou argumentos fora da allowlist | Ação negada no Windows. |
| A08 | Fechar o agente ou bloquear a rede | Novos comandos informam `PC offline`. |
| A09 | Religar o agente | Ícone verde, presença restaurada e estados anteriores preservados. |
| A10 | Configurar token incorreto e depois o correto | Falha de conexão e posterior recuperação pela bandeja. |
| A11 | Enviar mais de 30 comandos novos em um minuto | Comando excedente rejeitado com limite de taxa. |
| A12 | Consultar `%LOCALAPPDATA%\RemoteAi\audit.db` | Decisões registradas; nenhum token em texto plano. |
| A13 | Inspecionar o repositório e os logs | Nenhum segredo, hash real, caminho pessoal ou dado de uso. |

Para consultar o status, use `get_request_status` com o `requestId` retornado por `open_app`.

## 6. Evidências e rollback

Registre versão do Windows, versão `0.1.0` do aplicativo, URL do Worker sem credenciais, screenshots e o resultado de cada caso. Em caso de suspeita de exposição, saia do aplicativo, desative o connector, rotacione os segredos da Cloudflare e remova `%LOCALAPPDATA%\RemoteAi\agent-credential.json`.

## Limites conhecidos

O Worker visualiza comandos e parâmetros; não há criptografia de ponta a ponta. A v1 não oferece shell arbitrário, acesso geral a arquivos, captura de tela, mouse/teclado ou elevação de administrador.
