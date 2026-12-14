using System;

namespace DiscordLyricsStatus
{
    public sealed class ChangelogEntry
    {
        public string Version { get; set; }
        public string Date { get; set; }
        public bool BigUpdate { get; set; }
        public string[] Added { get; set; }
        public string[] Changed { get; set; }
        public string[] Removed { get; set; }
    }

    /// <summary>
    /// Historico estruturado de mudancas do EchoStatus exibido no menu [5] Changelog.
    /// </summary>
    public static class ChangelogData
    {
        public static readonly ChangelogEntry[] Entries = new[]
        {
            new ChangelogEntry
            {
                Version = "v2.8.3",
                Date = "2026-12-13",
                BigUpdate = true,
                Added = new[]
                {
                    "Suporte universal a sites de imagem no Rich Presence (Pinterest, Imgur, Google Images, GitHub, Reddit, Tenor, Giphy e links genericos) + upload direto de imagens locais do PC",
                    "Multiplos cargos simultaneos por usuario e atribuicao em massa pelo Painel DEV",
                    "Card direto de Musica Automatica na tela Visao Geral"
                },
                Changed = new[]
                {
                    "Auto-login (Lembre de mim) agora aguarda o despertar do servidor com retry automatico e nao perde a sessao ao abrir o app",
                    "Registro sem necessidade de codigo de 6 digitos por padrao (mensagem de boas-vindas direta, mantendo SMTP/Resend opcional)",
                    "Interface mais limpa sem popups de ajuda flutuantes e sem excesso de banners/textos; anuncios dispensados nao reaparecem apos reiniciar"
                },
                Removed = new[]
                {
                    "Tooltips flutuantes globais e blocos redundantes na tela principal"
                }
            },
            new ChangelogEntry
            {
                Version = "v2.8.2",
                Date = "2026-12-10",
                BigUpdate = false,
                Added = new[]
                {
                    "Registro imediato com aviso de boas-vindas (Boas-vindas ao EchoStatus! Pergunte para o dono no Discord: crashvh.) quando o servidor ainda nao tem remetente SMTP/Resend configurado, alem de opcao de boas-vindas direto no Painel DEV",
                    "Resolvedor automatico de imagens no Rich Presence para links do Pinterest (pinterest.com / pin.it), Imgur, Tenor e Giphy via extracao de midia/OpenGraph",
                    "Botao Limpar Videos e remocao individual por artista/canal na tela Echo Wrapped"
                },
                Changed = new[]
                {
                    "MediaSessionFilter e PlayHistory agora bloqueiam sessoes longas (>12 min) nao musicais, Firefox AUMID e limpam videos de gameplay/YouTube ja salvos no Wrapped"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v2.8.1",
                Date = "2026-12-10",
                BigUpdate = false,
                Added = new[]
                {
                    "Seletor e controle de cargos (Membro, VIP, Staff, ADM e DEV) no Painel DEV com liberacao da categoria DEV em ambas as builds exclusivamente para Dono (UID #0) e cargo DEV"
                },
                Changed = new[]
                {
                    "Categoria DEV movida para o topo da barra lateral acima de Principal",
                    "Conexao com servidor online preservada nos testes e builds sem exibir banner na tela de login/registro"
                },
                Removed = new[]
                {
                    "Banner 'Servidor Online', preview de HWID e caixa de URL na tela de autenticacao"
                }
            },
            new ChangelogEntry
            {
                Version = "v2.8.0",
                Date = "2026-12-08",
                BigUpdate = true,
                Added = new[]
                {
                    "Sistema de Login e Registro Online por Invite (48 hex aleatorios), UID sequencial (UID 0 Dono, 1, 2...), codigo de verificacao de 6 digitos enviado por e-mail e Lembre de mim vinculado ao HWID (invalida automaticamente se formatar ou trocar placa-mae)",
                    "Painel exclusivo DEV para o Dono (UID 0): gerar/copiar/revogar invites, editar nome e trocar UID de qualquer usuario (com swap automatico), resetar HWID e configurar servidor SMTP/Resend + mensagem do e-mail",
                    "Privacidade e Seguranca: Cofre v4 de tokens com dupla camada (AES-256-CBC + HMAC-SHA256 + chave unica vault.key envelopada via DPAPI CurrentUser + ACLs restritas), sanitizacao automatica de tokens/Bearer em logs (SecretSanitizer), travas de Host/Origin e cabecalhos HTTP na bridge local, blindagem Electron (sandbox, navegacao restrita e permissoes) e .gitignore completo para GitHub",
                    "Modo Streamer (borra tokens, @usuarios, IDs e nomes sensiveis na interface), Tecla de Panico global (padrao Alt+Shift+P, opcional ocultar para bandeja) e Auto-Trava por inatividade",
                    "Sair de Servidores em Massa em Clonador & Ferramentas (/clonagem?tab=leave-guilds): selecao multipla com protecao automatica para servidores onde voce e Dono e delay anti rate-limit",
                    "Resumo Echo Wrapped (/wrapped e card na Visao Geral): tempo real ouvindo musica, tempo em jogos detectados, ranking de faixas e artistas",
                    "Radar da Comunidade em tempo real no Chat (/chat) exibindo jogos abertos, musica atual e @user do Discord",
                    "Comandos no Chat da Comunidade com autocomplete ao digitar /: /clear (limpa chat inteiro para ADM/Dono ou feed local), /anuncio <texto|off> (banner persistente no topo do EchoStatus), /kick, /ban, /mute, /warn, /cargo, /dev e /ajuda",
                    "Integracao com catalogo do Letras.mus.br na busca de letras + atalhos diretos para pesquisar e abrir musicas no site",
                    "Tap-Sync ao Vivo e pausas instrumentais (Solo/Fundo musical) em Letra Manual com [intro:N], [instrumental] e modo fixo [sem-tempo]",
                    "Tradutor automatico inteligente SÓ para musicas em Chines (detecta Hanzi sem afetar faixas em portugues, ingles, japones ou coreano)",
                    "IA Auditiva & Pesquisa Profunda (/letras): enriquece titulo/artista/ISRC via Deezer e iTunes, ouve musicas sem letra pelo audio do PC (Whisper local 100% offline ou chave Groq/OpenAI/Gemini), alinha versos ao vocal real e exibe Chat Box avisando quando a letra for encontrada"
                },
                Changed = new[]
                {
                    "Tags de cargo agora aparecem ao lado ESQUERDO do nome com as cores oficiais: DONO em Azul, STAFF em Amarelo e ADM em Vermelho (DEV em Roxo)",
                    "Filtro SMTC e historico (MediaSessionFilter): bloqueia videos de TikTok, YouTube, Instagram e navegadores nao-musicais das Mais Tocadas e Echo Wrapped, limpa registros antigos automaticamente e permite remover faixas individuais",
                    "Encerramento limpo do Desktop/CMD: aguarda a confirmacao da limpeza do status no Discord (com serializacao e retry em 429) antes de encerrar o processo"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v2.7.0",
                Date = "2026-12-08",
                BigUpdate = true,
                Added = new[]
                {
                    "Cargo exclusivo DEV no Chat da Comunidade: apenas o Criador Original (Root Owner) consegue conceder ou remover DEV nas Funcoes — nem ADM nem usuario promovido a Dono altera",
                    "Executavel separado EchoStatus-Dev.exe com secao DEV BUILD no topo da barra lateral, destaque na Visao Geral e aba Dev Lab (Simulador Ao Vivo de Media Player & Letras sem Spotify + Inspetor WASAPI/SMTC)",
                    "Nova categoria Staff & Logs na barra lateral centralizando a Central de Logs & Auditoria da Staff (/staff-logs) e restringindo o Monitor de Calls (/monitor) exclusivamente a Staff+",
                    "Ferramenta Limpar DM (BrunnoClear) em Clonador & Ferramentas (/clonagem?tab=clear-dm): apaga suas mensagens na DM por ID do usuario/canal com filtro por tempo, delay configuravel e backup TXT/JSON opcional"
                },
                Changed = new[]
                {
                    "Media Player In-Game corrigido para iniciar destravado (clickThrough e autoOpenOnGame opcionais nas Configuracoes) com alca Mover e botao [X] para fechar",
                    "Chat da Comunidade simplificado para sala unica (#geral) sem criacao/troca de salas"
                },
                Removed = new[]
                {
                    "Modulo Tela & Gravacao, Call de Voz em salas, troca/criacao de salas e botao de efeitos sonoros (Soundboard) ao lado do microfone removidos do Chat da Comunidade, mantendo mensagens de texto e audio e o Media Player In-Game"
                }
            },
            new ChangelogEntry
            {
                Version = "v2.6.0",
                Date = "2026-12-06",
                BigUpdate = true,
                Added = new[]
                {
                    "Music Player In-Game Legitimo (CS2 e jogos em Tela Cheia em Janela): HUD Card com capa, barra de tempo, equalizador WASAPI de 4 bandas, controles SMTC (Prev/Play/Next) e Floating Lyrics caligraficas no topo da tela sem Lua nem leitura de memoria",
                    "Auto-Deteccao de Jogos no Windows: detecta executaveis de jogos sem gastar CPU, ativa automaticamente o Modo Jogo (Anti-Lag), abre o Music Player In-Game e alterna o Rich Presence do jogo",
                    "Push-to-Talk (PTT) com suporte em jogos em tela cheia, controle de ganho do microfone (0%-200%) e cronometro da chamada na Voz",
                    "Monitor de Calls em tempo real (salas do EchoStatus + Discord Gateway somente leitura com historico e filtro por usuarios)",
                    "Analisador Offline do Pacote de Dados ZIP do Discord: estatisticas completas de mensagens, horarios de pico, canais/DMs, jogos e compras sem enviar seus dados para a nuvem"
                },
                Changed = new[]
                {
                    "Auto-Update agora suporta pacotes EchoStatusDesktop.zip preservando a inicializacao instantanea pela pasta descompactada, e o atalho/launcher ganhou 5 fallbacks contra erro de pasta"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v2.5.0",
                Date = "2026-12-05",
                BigUpdate = true,
                Added = new[]
                {
                    "Salas de Chamada & Transmissao por Codigo: crie uma sala com 1 clique para copiar o codigo e enviar ao amigo, com trava avisando que e preciso ter alguem na sala para compartilhar a tela",
                    "Modo Jogo (Anti-Lag) + WebRTC otimizado: limita bitrate/FPS, prioriza codificador H.264/VP8 por hardware, pausa previa local e efeitos de blur da GPU para manter jogos fluidos"
                },
                Changed = new[]
                {
                    "Otimizacao geral Desktop + C#: cache no detector de chamadas em segundo plano, deduplicacao de re-renders do Chat/Tema, miniaturas leves e cleanup completo de AudioContext",
                    "Inicializacao com o Windows agora abre o EchoStatus Desktop (--startup) em vez do CMD e carrega direto da pasta descompactada (sem demora de descompactacao a cada abertura)"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v2.4.0",
                Date = "2026-12-05",
                BigUpdate = true,
                Added = new[]
                {
                    "Clonador de Servidor completo (baseado no BrunnoClear-V2): clona nome, icone, cargos+permissoes, categorias, canais, emojis e stickers em tempo real",
                    "Clonador de Perfil Discord: copia Nome de Exibicao, Foto/Avatar, Banner, Cor e Bio para Perfil Personalizado ou Discord real — nunca altera seu @username",
                    "Extrator de Icones/Emojis/Stickers de servidores, Backup de mensagens (JSON+TXT) e Alertas de Palavras-Chave no Chat"
                },
                Changed = new string[0],
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v2.3.0",
                Date = "2026-12-05",
                BigUpdate = true,
                Added = new[]
                {
                    "Auto-Mute em Call (Discord Desktop via microfone + Chat de Voz) silenciando/reduzindo o Soundboard automaticamente com opção de pausar letras durante chamadas",
                    "Busca automatica de Capas de Audio (iTunes/Deezer) atualizando a imagem grande e o tooltip do album ao vivo no Discord Rich Presence",
                    "Painel de Status em tempo real (/status) com matriz de saude dos servicos, graficos ao vivo de CPU/RAM (C# + Electron), envios/429s do Discord, top musicas e exportacao JSON",
                    "Discord Rich Presence nativo integrado (baseado no fluxo do BrunnoClear-V2) com Application ID, Preview ao vivo, 2 botoes, avatar, modo Musica+Letras, Personalizado e Paginas",
                    "Auto-Update via GitHub Releases no EchoStatus Desktop com verificacao obrigatoria de integridade SHA-256, cabecalho MZ e troca automatica ao reiniciar/fechar (backup .bak)",
                    "Sincronizacao na Nuvem criptografada (AES-256-GCM + scrypt) via pasta local (OneDrive / Google Drive / Dropbox) gerando EchoStatusSync.enc sem jamais incluir tokens do Discord",
                    "Destaque amarelo animado (BIG UPDATE!) com letras pulando nas grandes atualizacoes do Changelog"
                },
                Changed = new[]
                {
                    "Corrigido bug do contador do Chat que voltava a marcar mensagens antigas como nao lidas ao reabrir o EchoStatus (historico de leitura persistido)",
                    "Aviso discreto no topo do painel quando uma nova versao estiver baixada e verificada pronta para aplicacao"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v2.2.0",
                Date = "2026-12-05",
                BigUpdate = true,
                Added = new[]
                {
                    "Sistema de cargos e administracao no Chat da Comunidade com 3 niveis (Dono, ADM e Staff) sincronizados e persistentes no Desktop e no CMD",
                    "Compartilhamento de tela ao vivo P2P (WebRTC) com seletor rapido no Chat e botao Gravar Tela do Amigo direto para o disco",
                    "Gravacao de Audio do Sistema / Microfone, Replay Instantaneo (30s/60s), Sobreposicao em Jogos (HUD flutuante) e Atalhos Globais sem Alt+Tab",
                    "Painel de Som Rapido (Soundboard compartilhado no Chat/HUD), Call de Voz WebRTC com volume por pessoa e Mensagens de Voz pelo microfone (Desktop e /audio no CMD)",
                    "Registro de Auditoria das Funcoes com auto-limpeza automatica a cada 30 dias (e limpeza automatica >30d opcional em gravacoes)"
                },
                Changed = new[]
                {
                    "Presenca em tempo real exibindo badges de cargo, transmissao de tela, call de voz e botao Funcao na lista de membros"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v2.1.0",
                Date = "2026-12-05",
                BigUpdate = true,
                Added = new[]
                {
                    "Chat da Comunidade em tempo real criptografado (AES-256-CBC + HMAC-SHA256) no Desktop e no CMD ([M] Chat) com salas publicas e privadas por senha",
                    "Traducao automatica de mensagens no Chat com seletor ON/OFF e idioma PT/EN nas Configuracoes, no Chat Desktop e via /traduzir no CMD",
                    "Busca automatica de letras em multiplas fontes (LRCLIB, KuGou, NetEase e Lyrics.ovh) + Auto-Sync para letras sem LRC",
                    "Chat Box de aviso quando nao encontra letra e sistema de letras manuais/salvas ([L] Letra no CMD e aba Letras no Desktop)",
                    "Sistema de perfil completo (Discord oficial vs Personalizado local com foto, banner e bio), idioma PT-BR/EN, dicas hover de 2s e entrada direta na maquina do dono"
                },
                Changed = new[]
                {
                    "Otimizacao pesada de desempenho e abertura: boot paralelo no Electron, remocao de shaders blur pesados na GPU, lazy-loading de paginas, cache em RAM para perfis/cofre e keep-alive HTTP"
                },
                Removed = new[]
                {
                    "Arquivos .pak de idiomas nao utilizados no empacotamento portatil (~40 MB removidos)"
                }
            },
            new ChangelogEntry
            {
                Version = "v2.0.0",
                Date = "2026-12-04",
                BigUpdate = true,
                Added = new[]
                {
                    "Interface Desktop tematizada em modo escuro (#000000), barra lateral retratil, animacoes suaves e paleta Ctrl+K",
                    "Visualizador completo de letras sincronizadas ao vivo, controle de atraso (ms), tradutor PT e galeria de temas",
                    "Bridge IPC local com token por sessao mantendo a versao CMD original intacta com atalho dedicado"
                },
                Changed = new[]
                {
                    "Adicionado preset Obsidian Dark (#000000) no ThemeManager compartilhado entre GUI Desktop e CMD"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.6.4",
                Date = "2026-12-04",
                Added = new string[0],
                Changed = new[]
                {
                    "Fechar pelo X, 0 ou Finalizar tarefa encerra por completo de imediato e limpa o status ([B] envia para 2o plano)",
                    "Aplica icone do EchoStatus via WM_SETICON no console e corrige cursor ao mover/maximizar a janela"
                },
                Removed = new[]
                {
                    "Pergunta de 2o plano ao fechar o aplicativo"
                }
            },
            new ChangelogEntry
            {
                Version = "v1.6.3",
                Date = "2026-12-04",
                Added = new[]
                {
                    "Modo Economia de CPU ([19] em Config) + agendador sequencial leve reduzindo uso em 2o plano",
                    "Ajuste de atraso/adiantamento na sincronia das letras em ms ([20] em Config)"
                },
                Changed = new string[0],
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.6.2",
                Date = "2026-12-04",
                Added = new[]
                {
                    "Boot silencioso sem abrir janela do CMD (EchoStatusBg.exe) com notificacao perto do relogio",
                    "Seletor inteligente de contas no boot e no [1] Login (1 conta entra direto; 2+ contas pergunta qual iniciar)"
                },
                Changed = new string[0],
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.6.1",
                Date = "2026-12-03",
                Added = new[]
                {
                    "Login obrigatorio com mesmo usuario e senha do BrunnoClear (PBKDF2-SHA512 + bloqueio 30s)",
                    "Iniciar com o Windows direto em segundo plano ([18] em Config, sem abrir CMD)"
                },
                Changed = new[]
                {
                    "Auto-login em --background no boot usa a ultima conta salva mesmo com multi-contas e tolera rede iniciando no boot"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.6.0",
                Date = "2026-12-02",
                Added = new[]
                {
                    "Tradutor automatico de letras ([17] em Config): converte letras de qualquer idioma (ex: russo) para portugues no status"
                },
                Changed = new string[0],
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.5.1",
                Date = "2026-12-02",
                Added = new[]
                {
                    "Dialogo Sim/Nao ao detectar status ja ativo no Discord (apagar e iniciar ou manter pausado)"
                },
                Changed = new[]
                {
                    "Transicao para segundo plano ([B], X -> Sim, 0 -> Sim) reconhece o proprio status de musica sem avisos falsos",
                    "Pausa ou encerramento da musica limpa imediatamente a fila e o status no Discord",
                    "Alinhamento da barra Tempo no painel corrigido para caber dentro da borda direita"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.5.0 — EchoStatus",
                Date = "2026-12-02",
                Added = new[]
                {
                    "Novo nome oficial: EchoStatus (executavel dist\\EchoStatus.exe)",
                    "Pausa e retomada direta no painel do CMD com a tecla [P]",
                    "Verificacao de status ja ativo no Discord antes de sobrescrever (aviso em MessageBox)",
                    "Temporizador de pausa automatica configuravel em minutos ([12] em Config)",
                    "Modo Stealth nas Configuracoes (totalmente oculto, fechar pelo Gerenciador de Tarefas)",
                    "Sistema de Changelog integrado ([5] Changelog + CHANGELOG.md + changelog.ps1)",
                    "Migracao automatica de contas e tema salvos na pasta anterior"
                },
                Changed = new[]
                {
                    "Cor da opcao [3] Remover alterada para branco igual [1] Login e [2] Register",
                    "Bloqueio de registro de conta com nome duplicado em [2] Register",
                    "Correcao de erro TypeInitializationException na inicializacao do DiscordStatusClient"
                },
                Removed = new[]
                {
                    "Textos extras e mencoes sobre criptografia/DPAPI/token oculto na interface do CMD"
                }
            },
            new ChangelogEntry
            {
                Version = "v1.4.0",
                Date = "2026-12-02",
                Added = new[]
                {
                    "Caixa de dialogo ao fechar no X ou 0: 'Voce quer deixar em segundo plano?' (Sim/Nao)",
                    "Opcao de fechamento direto nas Configuracoes para sair sem perguntar"
                },
                Changed = new[]
                {
                    "Opcao [4] renomeada para Config agrupando visual e comportamento ao fechar"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.3.0",
                Date = "2026-12-02",
                Added = new[]
                {
                    "Modo em segundo plano com icone Discord + Spotify na bandeja do sistema",
                    "Atalho [B] no painel e fechamento no X mantendo envio em segundo plano"
                },
                Changed = new[]
                {
                    "Executavel passou a usar icone personalizado embutido"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.2.0",
                Date = "2026-12-02",
                Added = new[]
                {
                    "Barra superior da janela colorida via DWM, cores #HEX, fundo customizado e Modo RGB",
                    "Suporte opcional a foto de fundo no Windows Terminal"
                },
                Changed = new[]
                {
                    "Prompt simplificado para 'Escolha uma opção: '"
                },
                Removed = new string[0]
            },
            new ChangelogEntry
            {
                Version = "v1.1.0",
                Date = "2026-12-02",
                Added = new[]
                {
                    "Sistema multi-contas no CMD com [1] Login e [2] Register (apenas nome e token)",
                    "Painel colorido ao vivo no CMD com barra de progresso e letras estilo karaoke"
                },
                Changed = new[]
                {
                    "Reescrita nativa em C# (.NET Framework 4.8 + WinRT SMTC) com armazenamento DPAPI"
                },
                Removed = new[]
                {
                    "Servidor web local em 127.0.0.1 e abertura automatica de navegador na configuracao"
                }
            }
        };
    }
}
