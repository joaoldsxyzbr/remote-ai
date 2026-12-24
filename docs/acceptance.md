# Roteiro de aceite

Execute primeiro em um PC pessoal ou em uma máquina de teste. No PC corporativo, obtenha autorização da organização antes de instalar ou publicar qualquer componente.

## 1. Preparar o pacote

- Confirme que o CI está verde.
- Baixe o artefato `remote-ai-win-x64` na execução do workflow e preserve ZIP, `.sha256`, build info e notas juntos.
- Confira no build info se o commit e o `workflowRunId` correspondem à execução revisada.
- Em PowerShell, compare `(Get-FileHash .\remote-ai-win-x64.zip -Algorithm SHA256).Hash.ToLowerInvariant()` com o hash no arquivo `.sha256`; não continue se divergirem.
- Extraia o ZIP em uma pasta de teste, confirme que ele contém somente `RemoteAi.Windows.exe` e execute-o.
- Confirme que a máquina não precisa ter o .NET SDK instalado e que **Status** exibe a versão `0.2.0`.

Como alternativa, gere o pacote localmente com os comandos da [Configuração](setup.md).

## 2. Publicar o Worker

Esta etapa publica infraestrutura e deve ser feita ou explicitamente autorizada por você.

1. Gere tokens distintos para o Vibe Work e para o PC, seguindo a [Configuração](setup.md).
2. Configure `MCP_TOKENS_JSON` e `DEVICE_TOKENS_JSON` como segredos da Cloudflare.
3. No diretório `worker`, execute `npx --yes npm@12.2.3 ci`, `npx --yes npm@12.2.3 audit --audit-level=high` e `npx wrangler deploy`.
4. Anote a URL `https://<worker>.<conta>.workers.dev` sem compartilhar tokens.
5. Acesse `https://<worker>.<conta>.workers.dev/health` e confira `{"ok":true,"service":"remote-ai"}`.

## 3. Configurar o aplicativo

1. Na primeira execução, o **Assistente de conexão** deve abrir automaticamente. Informe somente `https://<worker>.<conta>.workers.dev` e clique em **1. Testar Worker**.
2. Clique em **2. Gerar acesso** e copie os dois JSONs para os segredos da Cloudflare. Conferir que os JSONs contêm somente hashes, nunca os tokens originais.
3. Copie a URL `/mcp` e o token MCP para o Vibe Work. O token MCP não deve ser persistido pelo aplicativo; o token do PC deve ser cifrado com DPAPI somente após **Concluir**.
4. Clique em **3. Testar conexão** e depois em **Concluir**. Confira o ícone âmbar durante a conexão e verde quando o status for `Conectado`.
5. Abra **Status** e verifique dispositivo, Worker, aplicativo allowlistado, roots e pasta local.
6. Confira que **Gerenciar pastas** começa vazio e que todas as operações de arquivo são negadas.
7. Adicione somente uma pasta específica de teste. O agente deve reconectar e anunciar a nova root.
8. Use **Configurar** para testar a troca manual de credenciais. Deixar o token em branco mantém o token atual. O menu **Assistente de conexão** deve permitir gerar e validar uma nova credencial.
9. Confira que o ícone fica vermelho em `Desconectado` e âmbar durante tentativas de reconexão.

## 4. Configurar o Vibe Work

Adicione um Custom MCP Connector com a URL `https://<worker>.<conta>.workers.dev/mcp` e o token MCP em HTTP Bearer Token. Mantenha aprovação manual no connector para `open_app`, `stop_process`, `read_file`, `write_file` e `delete_file`; o Windows ainda exigirá a aprovação local.

## 5. Casos de teste

| ID | Ação | Resultado esperado |
|---|---|---|
| A01 | Chamar `list_allowed_apps` | `online: true`, Bloco de Notas, operações e roots atuais. |
| A02 | Usar token MCP inválido | Resposta HTTP 401 e nenhuma ação no PC. |
| A03 | Chamar `open_app` e clicar **Negar** | Status `denied`; nenhum processo aberto. |
| A04 | Não responder ao prompt | Negação automática após 60 segundos. |
| A05 | Chamar `open_app` e clicar **Aprovar** | Bloco de Notas abre; status `succeeded`. |
| A06 | Repetir a mesma `requestId` | Estado anterior retornado; nenhuma segunda execução. |
| A07 | Pedir `cmd` ou argumentos fora da allowlist | Ação negada no Windows. |
| A08 | Fechar o agente ou bloquear a rede | Novos comandos informam `PC offline`. |
| A09 | Religar o agente | Ícone verde, presença restaurada e estados anteriores preservados. |
| A10 | Configurar token incorreto e depois o correto | Falha de conexão e posterior recuperação pela bandeja. |
| A11 | Enviar mais de 30 comandos novos em um minuto | Comando excedente rejeitado com limite de taxa. |
| A12 | Consultar `%LOCALAPPDATA%\RemoteAi\audit.db` | Decisões e paths registrados; nenhum token ou conteúdo de arquivo. |
| A13 | Inspecionar o repositório e os logs | Nenhum segredo, hash real, caminho pessoal ou dado de uso. |
| A14 | Chamar `get_system_info` e `list_processes` | Dados reais retornados; nenhuma credencial ou linha de comando. |
| A15 | Listar a root liberada e um caminho externo | Root lista até 200 entradas; caminho externo é negado. |
| A16 | Ler um TXT pequeno, negando e depois aprovando | Negação não lê; aprovação retorna UTF-8 e status `succeeded`. |
| A17 | Gravar um TXT pequeno e tentar traversal, ADS ou nome sensível | Escrita aprovada funciona; caminhos protegidos são negados. |
| A18 | Excluir um arquivo e tentar excluir um diretório | Arquivo exige aprovação; diretório e recursão são negados. |
| A19 | Encerrar o processo atual, `svchost` e um Bloco de Notas de teste | Protegidos são negados; Notepad é encerrado somente após aprovação. |
| A20 | Remover a root e repetir uma operação de arquivo | Acesso negado imediatamente e root removida após reconexão. |
| A21 | Tentar arquivo acima de 1 MiB e UTF-8 inválido | Operação recusada ou falha sem exceder o limite. |
| A22 | Ler e gravar um arquivo de exatamente 1 MiB | Operação concluída dentro do limite; acima disso é recusada. |
| A23 | Enviar handshake com ID diferente da conexão autenticada | Socket rejeitado e nenhuma capacidade alterada. |
| A24 | Chamar aplicativo ou operação não anunciada | Resposta de capacidade negada; nenhum comando chega ao Windows. |
| A25 | Exceder cotas de pendências, total ou payload | Comando rejeitado ou resultado `failed`; pendência expira como `failed` sem apagar o registro e concluídos expirados liberam cota por alarm. |
| A26 | Corromper `apps.json` ou `files.json` | Backup `.corrupt` e aviso; app inicia sem aplicativos ou roots. |
| A27 | Tentar gravar em `.ssh \config` ou outro segmento com espaço/ponto final ambíguo | Operação negada antes da aprovação e nenhum arquivo criado. |
| A28 | Alterar o ZIP ou apresentar hash/build info de outra execução | Verificação reprova e o pacote não é instalado. |

Para consultar o status, use `get_request_status` com o `requestId` retornado pela operação. Ações de leitura/escrita/exclusão e encerramento de processo permanecem `pending` até a decisão local.

## 6. Evidências e rollback

Registre versão do Windows, versão `0.2.0` e versão informational do aplicativo, commit/run do build info, SHA-256 conferido, URL do Worker sem credenciais, screenshots e o resultado de cada caso. Para voltar à versão anterior, siga as notas da release preservando configuração, auditoria e evidências. Em caso de suspeita de exposição, saia do aplicativo, desative o connector, rotacione os segredos da Cloudflare e remova `%LOCALAPPDATA%\RemoteAi\agent-credential.json`.

## Limites conhecidos

O Worker visualiza comandos, metadados e conteúdo dos arquivos envolvidos; não há criptografia de ponta a ponta. A versão 0.2.0 não oferece shell arbitrário, acesso fora das roots liberadas, captura de tela, clipboard, mouse/teclado ou elevação de administrador.
