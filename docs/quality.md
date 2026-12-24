# Contrato de qualidade e threat model

## Objetivo

Transformar o Remote AI 0.2 em um candidato confiável para uso pessoal, com controles verificáveis, comportamento seguro em falhas e riscos residuais documentados. Nenhum software é 100% seguro; “pronto” neste documento significa que os controles abaixo foram implementados, testados e aceitos pelo usuário.

## Níveis de maturidade

- **L0 — protótipo:** código e CI existem, mas há lacunas conhecidas e nenhum aceite real.
- **L1 — candidato endurecido:** todos os controles Q01–Q11 estão implementados e validados automaticamente.
- **L2 — pronto para uso pessoal:** L1 completo e Q12 aceito pelo usuário em seu Windows e Vibe Work.

A versão atual está em **L1 — candidato endurecido**. A promoção foi validada no commit de código `a33e7da8b055bdf7c11e4a3cd58ee557fdc307ff` pelo [CI do PR 51401685662](https://github.com/joaoldsxyzbr/remote-ai/actions/runs/51401685662), incluindo `dependency-review`, e pelo [CodeQL 51401685629](https://github.com/joaoldsxyzbr/remote-ai/actions/runs/51401685629). **L2 permanece bloqueado até Q12**; CI verde, isoladamente, não substitui o aceite do usuário.

## Critérios de pronto

| ID | Critério mensurável | Validação exigida |
|---|---|---|
| Q01 | A identidade autenticada do dispositivo é a mesma do handshake e do Durable Object; comandos fora das capacidades anunciadas são rejeitados no Worker e no Windows. | Testes de identidade divergente, capacidade ausente e falsificação de handshake. |
| Q02 | Timeout, erro, desconexão e aprovação ambígua resultam em negação; nenhuma ação sensível executa sem decisão local explícita. | Fault injection em aprovação, Socket e processadores. |
| Q03 | Leitura, escrita, listagem e exclusão resistem a traversal, ADS, reparse points e troca de caminho entre validação e execução. | Testes de raça e fuzzing de paths; operação é abortada quando a identidade do arquivo não pode ser comprovada. |
| Q04 | `stop_process` valida sessão, nome protegido e identidade de início do processo novamente após a aprovação, evitando PID reutilizado. | Teste com processos reais e simulação de identidade divergente. |
| Q05 | Cache do agente, requisições no Durable Object, payloads e auditoria têm limites e limpeza; excessos são rejeitados sem apagar pendências. | Testes de cota, TTL, limpeza e recuperação após excedente. |
| Q06 | JSON corrompido ou inválido não libera permissões; o produto preserva o arquivo para diagnóstico e inicia em estado restritivo. | Testes com JSON inválido, roots inválidas e allowlist inválida. |
| Q07 | Desconexão, timeout, mensagens inválidas, duplicidade concorrente e reconexão são exercitados automaticamente. | Fault injection e testes de concorrência no CI. |
| Q08 | Existe E2E com Worker real em loopback e agente Windows real, além do E2E simulado. | Job Windows executa agente e Worker na mesma suíte de testes, somente em `127.0.0.1`. |
| Q09 | Dependências, segredos e alterações são verificados; não há vulnerabilidades críticas conhecidas nem segredos no repositório ou artefato. | Dependabot, varredura de dependências, segredos e revisão do pacote. |
| Q10 | A aprovação mostra operação, alvo e consequência; o foco inicial é Negar; status e erros permitem diagnosticar sem expor tokens ou conteúdo. | Testes de UI quando automatizáveis e roteiro manual de acessibilidade/DPI. |
| Q11 | Toda entrega possui versão, SHA-256, notas e rollback; o pacote é inspecionado antes da publicação. | CI gera checksum e o roteiro de aceite confere versão e hash. |
| Q12 | O usuário conclui o aceite no Windows e no Vibe Work, incluindo negação, reconexão, arquivos, processos e rollback. | Evidências dos casos A01–A28 e dos novos testes de ruptura registradas pelo usuário. |

## Ativos e limites de confiança

### Ativos

- Tokens MCP e de dispositivo, seus hashes e a credencial DPAPI.
- Conteúdo e metadados de arquivos dentro das roots.
- Capacidade de abrir aplicativos e encerrar processos.
- Integridade e disponibilidade da allowlist, das roots e da auditoria.
- Disponibilidade do PC, do Worker e do Durable Object.

### Fronteiras

1. Cliente MCP → Worker público por HTTPS.
2. Worker → Durable Object por dispositivo.
3. Durable Object → agente Windows por WebSocket iniciado pelo PC.
4. Agente → arquivos, processos e configuração local.
5. Usuário local → aprovação, allowlist, roots e auditoria.

O Worker é necessário para o roteamento, mas não é um cofre de ponta a ponta: ele vê comandos, metadados e conteúdo de arquivos envolvidos. Um Worker comprometido pode solicitar ações; a allowlist e a aprovação local são as barreiras finais. Criptografia de ponta a ponta permanece fora do escopo atual.

## Ameaças e controles

| ID | Ameaça | Controle exigido | Risco residual |
|---|---|---|---|
| T01 | Token roubado ou reutilizado | Tokens distintos, hashes, comparação de tempo constante, rotação documentada | Quem roubou um token válido pode agir dentro das permissões até a revogação |
| T02 | Handshake de um dispositivo apresentado em conexão de outro | Vincular header autenticado, Durable Object e `hello.deviceId` | Comprometimento do Worker |
| T03 | Comando fora da allowlist ou das capacidades | Validar capacidades no Worker e repetir toda validação no Windows | Bug em ambas as camadas |
| T04 | Path trocado ou reparse point introduzido após aprovação | Revalidar e operar por handle quando possível; abortar se identidade divergir | Corrida de sistema de arquivos não eliminável por simples checagem de string |
| T05 | PID reutilizado após aprovação | Guardar identidade de início e compará-la na execução | Comprometimento administrativo local |
| T06 | Flood de comandos, payloads ou requisições pendentes | Rate limit, cotas de quantidade/bytes, TTL e limpeza | Custo dentro das cotas e indisponibilidade temporária por rejeição |
| T07 | Replay ou execução duplicada | `requestId` idempotente, cache limitado e TTL | Replay após expiração deliberada do estado |
| T08 | Worker malicioso ou comprometido | Minimizar dados, aprovação local e auditoria | Leitura de conteúdo trafegado e solicitação de ações dentro das permissões |
| T09 | Configuração corrompida ou editada indevidamente | Fail-closed, backup e recuperação restritiva | Usuário local com acesso ao perfil pode alterar a configuração |
| T10 | Dependência vulnerável ou artefato adulterado | Lockfiles, Dependabot, varreduras, versão e SHA-256 | Comprometimento de supply chain não detectado |
| T11 | Vazamento por logs, erros ou auditoria | Não registrar tokens/conteúdo, sanitizar erros e documentar retenção | Caminhos e metadados ficam na auditoria local |
| T12 | Usuário aprova uma ação enganosa | Mostrar operação, alvo e consequência; foco em Negar; timeout | Engenharia social contra o usuário local |
| T13 | Token MCP gerado pelo assistente seja recuperado no PC | Geração local, exibição única, ausência de persistência e limpeza dos campos ao fechar; orientar limpeza da área de transferência | Comprometimento do perfil local ou cópia retida pelo usuário/clipboard |

## Limites de recursos alvo

- Até 30 novos comandos por minuto por dispositivo, como já existe.
- No Durable Object: no máximo 256 requisições armazenadas, 32 pendentes e 64 MiB de payloads por dispositivo; excedente é rejeitado após limpeza de expirados, sem remover pendências.
- Nos processadores Windows: no máximo 1.024 IDs por processador e 16 execuções pendentes; IDs expiram após 24 horas e excessos são rejeitados sem afetar duplicidades existentes.
- Auditoria local: retenção padrão de 90 dias e no máximo 100.000 entradas, com a política documentada no roteiro de operação.
- Nenhuma cota deve apagar uma requisição pendente para liberar espaço.

## Fora do escopo de endurecimento

Shell arbitrário, captura de tela, clipboard, mouse/teclado, acesso fora das roots, execução elevada e criptografia de ponta a ponta não serão adicionados neste ciclo. Cada futura capacidade exige threat model, aprovação e testes próprios.

## Regras de entrega

1. Toda correção de segurança começa com um teste que reproduz a falha.
2. Nenhuma etapa é marcada como concluída com CI vermelho ou aviso novo não justificado.
3. Deploy, proteção da `main` e merge continuam separados e exigem autorização explícita.
4. L2 somente é declarado após Q12; enquanto isso, o PR permanece em draft.
