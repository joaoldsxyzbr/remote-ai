# Segurança

## Modelo de ameaça

O endpoint do Worker é público e precisa ser tratado como hostil. O repositório também é público: nenhum token, hash de token, caminho pessoal, identificador de dispositivo ou log de uso deve ser commitado.

O Worker é uma ponte confiável para o protocolo e visualiza comandos, metadados e o conteúdo de arquivos liberados para leitura ou escrita. Ele não recebe permissão para executar processos diretamente. Não há criptografia de ponta a ponta; uma futura implementação exigiria revisão de arquitetura e compatibilidade com o cliente MCP.

## Controles de conexão e autenticação

- O PC não abre portas de entrada; somente conecta em `wss://`.
- O token do Vibe Work e o token de cada PC são diferentes.
- O Worker armazena somente hashes SHA-256 dos tokens em segredos da Cloudflare.
- O token do PC é cifrado com DPAPI `CurrentUser` no perfil do usuário Windows.
- O assistente gera ID e tokens distintos localmente com `RandomNumberGenerator`; o token MCP é apresentado uma única vez e não é persistido no PC.
- Os JSONs criados pelo assistente contêm somente hashes SHA-256. Copiar valores exige ação explícita do usuário, que deve limpar a área de transferência após colar.
- O teste do assistente valida `/health` com resposta limitada a 4 KiB e abre/fecha o WebSocket sem enviar `hello`, comandos ou alterar capacidades.
- Tokens são enviados em headers, nunca na URL.
- A presença exige WebSocket e heartbeat nos últimos 45 segundos.
- O header autenticado, o socket e `hello.deviceId` são vinculados; comandos fora das capacidades anunciadas são rejeitados no Worker e no Windows.
- IDs de requisição impedem execução duplicada; estados expiram após 24 horas.
- O limite é de 30 novos comandos por minuto por dispositivo.

## Controles de execução

- A allowlist de aplicativos é validada no Windows e não aceita um executável fornecido pela IA.
- Argumentos de aplicativos precisam corresponder exatamente a um conjunto allowlistado.
- `ProcessStartInfo.ArgumentList` é usado, sem montar uma linha de comando para o shell.
- Nenhum processo é iniciado com elevação de administrador.
- `open_app`, `stop_process`, `read_file`, `write_file` e `delete_file` sempre exigem aprovação local.
- A aprovação expira em 60 segundos; timeout, erro ou desconexão negam a ação. O processamento aguarda até 65 segundos.
- `get_system_info`, `list_processes` e `list_directory` são somente leitura e não expõem credenciais nem linhas de comando.

## Pastas e arquivos

- As roots começam vazias e somente são alteradas pela interface local; o máximo é 20.
- Não são aceitas roots de unidade, UNC, Windows, `Program Files`, `ProgramData`, pasta de dados do Remote AI ou reparse points.
- Todo caminho é normalizado e precisa permanecer dentro de uma root permitida. Traversal, alternate data streams, reparse points e segmentos com espaço/ponto final ambíguo são bloqueados.
- A validação ocorre antes da aprovação e novamente durante a execução.
- São bloqueados segmentos `.git` e `.ssh`; nomes `.env`, `.env.*`, `id_rsa`, `id_dsa`, `id_ed25519`, `agent-credential.json`, `audit.db`, `apps.json`, `files.json`, `ntuser.dat` e `sam`; e extensões `.pem`, `.key`, `.pfx`, `.p12`, `.kdbx` e `.keystore`.
- A listagem omite entradas sensíveis e reparse points, valida cada entrada por handle antes de ler seus metadados, retorna no máximo 200 itens e informa truncamento.
- Leitura e escrita aceitam somente UTF-8 válido e até 1 MiB por arquivo. A leitura efetiva também impõe o limite para evitar crescimento entre validação e execução.
- A exclusão atinge somente um arquivo; não existe exclusão recursiva de diretórios.
- A auditoria contém operação, caminho, decisão e mensagem, nunca o conteúdo dos arquivos.

## Limites de transporte e armazenamento

- Cada arquivo é limitado a 1 MiB; o corpo MCP e cada mensagem WebSocket são limitados a 6.356.992 bytes (6 MiB + 64 KiB), incluindo metadados e o pior escapamento JSON previsto.
- O teto interno fica abaixo do [limite de 32 MiB documentado pela Cloudflare](https://developers.cloudflare.com/durable-objects/platform/limits/) para mensagens WebSocket recebidas.
- Valores grandes no Durable Object são divididos em blocos de 16.000 caracteres UTF-16, sem separar pares surrogate, com no máximo 1.024 blocos.
- O limite por arquivo é aplicado no Windows; aceitar uma requisição no Worker não contorna as roots nem as validações locais.
- O Durable Object limita 256 requisições, 32 pendências e 64 MiB de payloads por dispositivo. Excedente é rejeitado sem remover pendências; resultados que estourariam a cota marcam a operação como `failed`.
- Um índice e um alarm removem registros concluídos expirados. Pendências expiram como `failed`, preservando o registro e liberando somente a cota de pendência; uma limpeza posterior remove o resultado expirado. `list_allowed_apps` expõe somente contadores agregados em `usage`, sem argumentos ou conteúdo.
- Os processadores Windows limitam 1.024 IDs e 16 pendências cada; tarefas concluídas expiram após 24 horas e pendências não são apagadas pela limpeza.
- A auditoria local mantém no máximo 100.000 entradas e 90 dias de retenção.

## Supply chain e entrega

- npm e NuGet usam lockfiles; build e testes exigem locked mode, e o publish win-x64 possui lockfiles próprios para RID e ferramentas implícitas do SDK.
- `npm audit` e NuGet Audit bloqueiam vulnerabilidades high/critical; Gitleaks, Dependency Review, Dependabot e CodeQL complementam a verificação.
- O publish remove símbolos e o CI só aceita um pacote com exatamente `RemoteAi.Windows.exe` no diretório e no ZIP.
- Toda entrega contém versão, commit/run, notas e SHA-256; divergência de hash ou procedência impede a instalação.

## Operação segura

- Comece com o Bloco de Notas, roots vazias e aprovação obrigatória.
- Libere somente uma pasta específica de teste, nunca sua pasta pessoal inteira ou uma pasta corporativa sem autorização.
- Não marque aplicativos como automáticos sem entender seus efeitos colaterais.
- Revogue tokens ao rotacionar os segredos da Cloudflare e o arquivo local de credencial.
- Não use o PC corporativo sem autorização expressa da organização.
- Mantenha Worker, agente e dependências atualizados.
- Investigue comandos inesperados no log local e desative o agente ao sair.

## Limites da versão 0.2.0

Não há shell arbitrário, acesso a arquivos fora das roots liberadas, captura de tela, clipboard, mouse/teclado ou execução elevada. O encerramento de processos é restrito à sessão atual, exclui o próprio Remote AI e nomes críticos do Windows e nunca encerra a árvore de processos. O Worker precisa ser monitorado como parte da superfície de ataque e vê o conteúdo dos arquivos envolvidos nas operações liberadas.
