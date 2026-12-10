# Changelog — EchoStatus

Todas as mudancas adicionadas, alteradas e removidas ao longo das versoes do projeto.

## [v2.8.0] - 2026-12-08
### Adicionado
- **Sistema de Login, Registro por Invite, UID & E-mail (6 dígitos)**: cadastro com nome, senha, e-mail e invite de 48 caracteres hexadecimais (sem prefixo), numeração sequencial por UID (`#0` Dono, `#1`, `#2`...), confirmação por código de 6 dígitos no e-mail e opção **Lembre de mim** vinculada ao HWID (formatação ou troca de placa-mãe invalida a sessão e exige nova verificação no e-mail).
- **Painel DEV Exclusivo (UID 0)** e servidor `auth-server/` (Node.js SMTP/Resend + Cloudflare Worker): criação/revogação de invites, edição de nome e troca/swap de UID de todos os usuários, reset de HWID e personalização da mensagem do e-mail de verificação.
- Seguranca reforcada ponta a ponta: **Cofre de Tokens v4** (`AES-256-CBC + HMAC-SHA256` autenticado com chave unica por instalacao `vault.key` protegida via Windows DPAPI `CurrentUser` e ACLs NTFS restritas), migracao automatica do cofre `v3`, **SecretSanitizer** impedindo vazamento de tokens/Bearer em logs, protecao contra DNS rebinding (`Host`/`Origin`) na bridge local, blindagem do Electron (`sandbox: true`, bloqueio de navegacao externa/permissoes) e `.gitignore` completo para publicar no GitHub sem vazar dados locais.
- Privacidade na tela: **Modo Streamer** (borra tokens, `@usuarios`, IDs e contas), **Tecla de Panico Global** (padrao `Alt+Shift+P`, configuravel com opcao de minimizar janela) e **Auto-Trava por inatividade**.
- **Sair de Servidores em Massa** em `Clonador & Ferramentas` (`/clonagem?tab=leave-guilds`), com selecao multipla, trava de protecao para servidores onde voce e Dono e delay configuravel anti rate-limit.
- **Echo Wrapped** (`/wrapped` e card na Visao Geral): horas reais ouvindo musica, tempo em jogos detectados e ranking de faixas e artistas.
- **Radar da Comunidade** no Chat (`/chat`) mostrando em tempo real `@user` do Discord, jogo em execucao e musica tocando.
- **Comandos Slash no Chat** com autocomplete ao digitar `/`: `/clear`, `/anuncio <texto|off>` (exibido como banner persistente no topo do aplicativo), `/kick`, `/ban`, `/mute`, `/warn`, `/nick`, `/lock`, `/slowmode`, `/cargo`, `/dev` e `/ajuda`.
- **Letras.mus.br + Tap-Sync ao Vivo**: busca integrada ao catalogo do Letras.mus.br (com atalho direto para abrir no navegador) e ferramentas em *Letra Manual* para marcar versos ao vivo, `[intro:N]`, pausas instrumentais `[instrumental]` ("Só Fundo") e modo estatico `[sem-tempo]`.
- **Tradutor Automático Só para Chinês**: traduz automaticamente letras em Chinês para Português sem alterar músicas em outros idiomas (com botão rápido `Só Chinês: AUTO` em *Letras & Tradutor* e `[22]` no CMD).
- **IA Auditiva & Pesquisa Profunda** em *Letras & Tradutor* (`/letras`): pesquisa metadados oficiais e ISRC no Deezer e iTunes antes de consultar todas as bases, ouve a música inteira via WASAPI Loopback com Whisper local (1 clique) ou API Cloud opcional para transcrever/sincronizar versos e dispara um **Chat Box** assim que encontrar a letra.

### Alterado
- Tags de cargo agora ficam sempre no **lado esquerdo** do nome com as novas cores: `DONO` em **Azul**, `STAFF` em **Amarelo** e `ADM` em **Vermelho** (`DEV` em Roxo).
- **Filtro SMTC e Limpeza de Historico (`MediaSessionFilter`)**: bloqueia videos de TikTok, YouTube, Instagram e abas comuns de navegador para nao sujarem **Mais Tocadas** e **Echo Wrapped**, limpa registros antigos automaticamente e permite remover entradas individuais com 1 clique.

## [v2.7.0] - 2026-12-08
### Adicionado
- Cargo exclusivo `DEV` no Chat da Comunidade: apenas o Criador Original (Root Owner) concede ou remove `DEV` — nem ADM nem usuario promovido a Dono altera.
- Executavel separado `EchoStatus-Dev.exe` com secao `DEV BUILD` no topo da barra lateral, destaque na Visao Geral e aba `Dev Lab`.
- Categoria `Staff & Logs` na barra lateral centralizando `Logs da Staff` (`/staff-logs`) e restringindo o `Monitor de Calls` (`/monitor`) exclusivamente a Staff+.
- Ferramenta **Limpar DM (BrunnoClear)** em `Clonador & Ferramentas` (`/clonagem?tab=clear-dm`), apagando suas mensagens por ID de usuario ou DM com selecao por tempo, delay configuravel e backup TXT/JSON opcional.

### Alterado
- Media Player In-Game inicia destravado (`clickThrough` e `autoOpenOnGame` opcionais nas Configuracoes) com alca `Mover` e botao `[X]` para fechar.
- Chat da Comunidade simplificado para sala unica (`#geral`) sem criacao/troca de salas.

### Removido
- Modulo Tela & Gravacao, Call de Voz em salas, troca/criacao de salas e botao de efeitos sonoros (Soundboard) ao lado do microfone removidos do Chat da Comunidade.

## [v1.6.4] - 2026-12-04
### Alterado
- Fechar pelo `X`, `0`, `Ctrl+C` ou `Finalizar tarefa` agora encerra por completo imediatamente e limpa o status no Discord (atalho `[B]` no painel continua disponivel para enviar manualmente ao segundo plano).
- Aplica o icone nativo do `EchoStatus.exe` na janela e console via Win32 `WM_SETICON` (`ICON_BIG` / `ICON_SMALL`).
- Corrigido o deslocamento do cursor no login e menus ao mover/maximizar a janela do CMD ou Windows Terminal: limpeza completa de buffer e scrollback (`\x1b[2J\x1b[3J\x1b[H`), desativacao do modo QuickEdit que travava cliques, suporte a colagem (`Ctrl+V`) e redesenho automatico da linha ativa sem sobrepor textos.
- Painel principal também limpa sobra inferior (`\x1b[J`) quando a janela muda de altura ou largura.

### Removido
- Caixa de dialogo *"Você quer deixar em segundo plano?"* ao fechar/finalizar o CMD e opcao redundante de fechamento direto em Config (opcoes finais renumeradas de `[11]` a `[19]`).

## [v1.6.3] - 2026-12-04
### Adicionado
- Modo Economia de CPU (`[19]` em Config): reduz frequencia de polling SMTC, timer da bandeja e taxa de redesenho em segundo plano e no CMD, com agendador sequencial leve de 1 tarefa ativa por musica.
- Ajuste de sincronia das letras (`[20]` em Config): atraso ou adiantamento configuravel em milissegundos (`-10000` a `+10000` ms).

## [v1.6.2] - 2026-12-04
### Adicionado
- Lancador silencioso `EchoStatusBg.exe` (`/target:winexe`) + flag `--detached` para iniciar direto com o Windows em segundo plano sem abrir janela preta do CMD, exibindo a notificacao perto do relogio.
- Selecao inteligente de contas no boot (`BootAccountSelector` + `AccountPickerForm`): inicia direto quando ha apenas 1 conta salva e pergunta qual conta usar quando ha 2 ou mais contas.
- Opcao `[1] Login` no menu do CMD agora entra direto quando existe apenas 1 conta salva (sem perguntar o nome da conta).

## [v1.6.1] - 2026-12-03
### Adicionado
- Gate de autenticacao obrigatoria ao abrir o aplicativo (`AuthGate`: usuario e senha com PBKDF2-HMAC-SHA512 100.000 iteracoes, bloqueio de 30s apos 5 erros e mesmas credenciais do BrunnoClear).
- Inicializacao automatica com o Windows direto em segundo plano (`[18]` em Config, via Registro do usuario `HKCU\...\Run` com `--background`).

### Alterado
- Modo `--background` no boot usa automaticamente a ultima conta conectada mesmo quando ha varias contas salvas e aguarda brevemente a rede ficar pronta ao ligar o PC.

## [v1.6.0] - 2026-12-02
### Adicionado
- Tradutor automatico de letras nas Configuracoes (`[17]` em `[4] Config` ou `[C]` no painel): traduz automaticamente musicas de qualquer idioma (ex: russo, japones, ingles) para portugues antes de exibir no status do Discord e no painel.

## [v1.5.1] - 2026-12-02
### Adicionado
- Caixa de dialogo `Sim` / `Nao` ao detectar status ja ativo no Discord: permite escolher se deseja apagar o status existente agora e iniciar as letras (`Sim`) ou mante-lo intacto e ficar pausado (`Nao`).

### Alterado
- Transicao para segundo plano (`[B]`, `X -> Sim` ou `0 -> Sim`) agora reconhece o proprio status da musica (`--from-handoff` + `last_status.txt`), evitando falsos avisos e pausas indevidas.
- Pausa ou encerramento da musica limpa imediatamente a fila de envio e remove o status de musica no Discord.
- Alinhamento da barra `Tempo` no painel ajustado para nao ultrapassar a borda direita.

## [v1.5.0 — EchoStatus] - 2026-12-02
### Adicionado
- Novo nome oficial **EchoStatus** (`dist\EchoStatus.exe`) com migracao automatica de contas e tema da pasta anterior.
- Controle de pausa e retomada direto no painel do CMD pela tecla **`[P]`**.
- Verificacao de status personalizado ja ativo no Discord (`GET /users/@me/settings`): exibe `MessageBox` de aviso e nao apaga nem sobrescreve o status existente.
- Temporizador de pausa automatica configuravel em minutos (`[12]` em `[4] Config`) com contagem regressiva no painel.
- Modo Stealth (`[13]` em `[4] Config`): oculta o icone da bandeja (com aviso explicito para fechar pelo Gerenciador de Tarefas).
- Contador de reproducoes (`playcounts.json`) exibido no painel (`Ouvida: Xx`) e opcionalmente no status do Discord.
- Fuso horario / hora local e simulador de visualizador de audio (`ılıll`) no status do Discord.
- Log de erros separado em `%APPDATA%\EchoStatus\errors.log`.
- Sistema de Changelog integrado (`[5] Changelog` no menu, `CHANGELOG.md` e `changelog.ps1`).

### Alterado
- Cor da opcao `[3] Remover` alterada para branco igual `[1] Login` e `[2] Register`.
- Registro de contas bloqueia criacao de conta com nome duplicado.
- Modo RGB otimizado com loop de midia desacoplado, renderizacao em buffer unico e atualizacao controlada da barra DWM.
- Correcao do erro `TypeInitializationException` no `DiscordStatusClient` (ordem dos campos estaticos `Json` e `SuperProperties`).

### Removido
- Textos extras e mencoes sobre criptografia, DPAPI e ocultacao de token na interface do CMD.

## [v1.4.0] - 2026-12-02
### Adicionado
- Caixa de dialogo ao clicar `X` ou `0`: *"Você quer deixar em segundo plano?"* (`Sim` / `Não`).
- Opcao `[11]` de fechamento direto nas configuracoes para sair sem perguntar.

### Alterado
- Opcao `[4]` renomeada para `Config` agrupando personalizacao visual e comportamento ao fechar.

## [v1.3.0] - 2026-12-02
### Adicionado
- Modo em segundo plano com icone personalizado Discord + Spotify na bandeja do sistema.
- Atalho `[B]` no painel e preservacao do status ao fechar pelo `X`.

### Alterado
- Executavel compilado com icone proprio embutido (`assets\app.ico`).

## [v1.2.0] - 2026-12-02
### Adicionado
- Barra superior da janela colorida via DWM, cores `#HEX`, fundo customizado, Modo RGB e suporte a foto de fundo no Windows Terminal.

### Alterado
- Prompt principal simplificado para `Escolha uma opção: `.

## [v1.1.0] - 2026-12-02
### Adicionado
- Sistema multi-contas direto no CMD com `[1] Login` e `[2] Register` (apenas nome e token).
- Painel colorido ao vivo no CMD com barra de progresso e letras sincronizadas.

### Alterado
- Reescrita nativa em C# (.NET Framework 4.8 + WinRT SMTC) com armazenamento protegido via DPAPI.

### Removido
- Servidor web local em `127.0.0.1` e abertura automatica de navegador na configuracao inicial.
