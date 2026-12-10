using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class SetupResult
    {
        public string AccountName { get; set; }
        public string Token { get; set; }
        public string Mode { get; set; }
        public string Username { get; set; }
    }

    /// <summary>
    /// Sistema de Login, Register e Configuracao Visual (#HEX / RGB / Barra / Foto) direto no CMD.
    /// </summary>
    public static class CmdSetup
    {
        private const string DefaultDiscordMeUrl = "https://discord.com/api/v9/users/@me";
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static string ReadPlainInput(string prompt)
        {
            return ReadInputWithResizeSupport(prompt, false);
        }

        public static string ReadMaskedInput(string prompt)
        {
            return ReadInputWithResizeSupport(prompt, true);
        }

        private static string ReadInputWithResizeSupport(string prompt, bool masked)
        {
            if (!Console.IsOutputRedirected)
            {
                Console.ForegroundColor = ConsoleColor.Cyan;
                Console.Write(" > ");
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write(prompt);
                Console.ResetColor();
            }

            if (Console.IsInputRedirected)
            {
                return Console.ReadLine() ?? "";
            }

            try { Console.CursorVisible = true; } catch { }

            var sb = new StringBuilder();
            while (true)
            {
                if (!Console.KeyAvailable)
                {
                    string visible = masked ? new string('*', sb.Length) : sb.ToString();
                    ConsoleUi.RedrawPromptIfResized(prompt, visible);
                    System.Threading.Thread.Sleep(40);
                    continue;
                }

                while (Console.KeyAvailable)
                {
                    ConsoleKeyInfo key = Console.ReadKey(true);
                    if (key.Key == ConsoleKey.Enter)
                    {
                        Console.WriteLine();
                        return sb.ToString();
                    }
                    if (key.Key == ConsoleKey.Backspace)
                    {
                        if (sb.Length > 0)
                        {
                            sb.Remove(sb.Length - 1, 1);
                            Console.Write("\b \b");
                        }
                        continue;
                    }
                    if ((key.Modifiers & ConsoleModifiers.Control) != 0 && key.Key == ConsoleKey.V)
                    {
                        string clip = ReadClipboardSafe();
                        if (!string.IsNullOrEmpty(clip))
                        {
                            for (int i = 0; i < clip.Length; i++)
                            {
                                char ch = clip[i];
                                if (!char.IsControl(ch))
                                {
                                    sb.Append(ch);
                                    Console.Write(masked ? '*' : ch);
                                }
                            }
                        }
                        continue;
                    }
                    if (!char.IsControl(key.KeyChar))
                    {
                        sb.Append(key.KeyChar);
                        Console.Write(masked ? '*' : key.KeyChar);
                    }
                }
            }
        }

        private static string ReadClipboardSafe()
        {
            try
            {
                if (System.Windows.Forms.Clipboard.ContainsText())
                {
                    return System.Windows.Forms.Clipboard.GetText();
                }
            }
            catch
            {
            }
            return null;
        }

        public static Task<SetupResult> RunMenuAsync(HttpClient http)
        {
            return RunMenuAsync(http, DefaultDiscordMeUrl, null);
        }

        public static async Task<SetupResult> RunMenuAsync(
            HttpClient http,
            string discordMeUrl,
            Func<string, bool, string> customInputReader)
        {
            Func<string, string> readPlain = delegate(string p)
            {
                return customInputReader != null ? customInputReader(p, false) : ReadPlainInput(p);
            };
            Func<string, string> readMasked = delegate(string p)
            {
                return customInputReader != null ? customInputReader(p, true) : ReadMaskedInput(p);
            };

            while (true)
            {
                var accounts = TokenVault.ListAccounts();
                ConsoleUi.PrintAccountMenu(accounts);

                string choice = (readPlain("Escolha uma opção: ") ?? "").Trim().ToLowerInvariant();

                if (choice == "0" || choice == "sair" || choice == "exit")
                {
                    return null;
                }

                if (choice == "1" || choice == "login")
                {
                    if (accounts.Count == 0)
                    {
                        PrintError("Nenhuma conta registrada ainda. Escolha [2] Register para cadastrar.");
                        continue;
                    }

                    string accName = accounts.Count == 1
                        ? accounts[0].Name
                        : (readPlain("Nome da conta para login: ") ?? "").Trim();
                    if (string.IsNullOrEmpty(accName))
                    {
                        PrintError("Informe o nome da conta.");
                        continue;
                    }

                    try
                    {
                        AccountSummary logged = TokenVault.LoginAccount(accName);
                        if (logged == null)
                        {
                            PrintError(string.Format("Conta \"{0}\" nao encontrada.", accName));
                            continue;
                        }

                        PrintSuccess(string.Format("Login realizado na conta \"{0}\" ({1}).",
                            logged.Name,
                            string.IsNullOrEmpty(logged.Username) ? "token carregado" : "@" + logged.Username));

                        return new SetupResult
                        {
                            AccountName = logged.Name,
                            Token = TokenVault.GetLoadedToken(),
                            Mode = "dpapi",
                            Username = logged.Username
                        };
                    }
                    catch (Exception ex)
                    {
                        PrintError("Nao foi possivel decifrar a conta: " + ex.Message);
                        continue;
                    }
                }

                if (choice == "2" || choice == "register")
                {
                    SetupResult reg = await HandleRegisterAsync(http, discordMeUrl, readPlain, readMasked);
                    if (reg != null) return reg;
                    continue;
                }

                if (choice == "3" || choice == "remover" || choice == "delete")
                {
                    if (accounts.Count == 0)
                    {
                        PrintError("Nao ha contas salvas para remover.");
                        continue;
                    }
                    string accName = (readPlain("Nome da conta para remover: ") ?? "").Trim();
                    if (string.IsNullOrEmpty(accName)) continue;

                    if (TokenVault.RemoveAccount(accName))
                    {
                        PrintSuccess(string.Format("Conta \"{0}\" removida do cofre.", accName));
                    }
                    else
                    {
                        PrintError(string.Format("Conta \"{0}\" nao encontrada.", accName));
                    }
                    continue;
                }

                if (choice == "4" || choice == "visual" || choice == "cores" || choice == "config")
                {
                    RunThemeMenu(customInputReader);
                    ConsoleUi.PrintBanner();
                    continue;
                }

                if (choice == "5" || choice == "changelog")
                {
                    ConsoleUi.PrintChangelog(ChangelogData.Entries);
                    readPlain("Pressione ENTER para voltar ao menu...");
                    ConsoleUi.PrintBanner();
                    continue;
                }

                PrintError("Opcao invalida. Escolha um numero do menu.");
            }
        }

        public static void RunThemeMenu(Func<string, bool, string> customInputReader)
        {
            Func<string, string> readPlain = delegate(string p)
            {
                return customInputReader != null ? customInputReader(p, false) : ReadPlainInput(p);
            };

            while (true)
            {
                var cfg = ThemeManager.Current;
                string wtPath = BackgroundImageHelper.FindWindowsTerminalSettingsPath();
                ConsoleUi.PrintThemeMenu(cfg, wtPath);

                string choice = (readPlain("Escolha uma opção: ") ?? "").Trim().ToLowerInvariant();
                if (choice == "0" || choice == "voltar")
                {
                    return;
                }

                if (choice == "1")
                {
                    ApplyPresetPreservingPrefs("discord");
                    PrintSuccess("Tema Discord Dark aplicado!");
                    continue;
                }
                if (choice == "2")
                {
                    ApplyPresetPreservingPrefs("spotify");
                    PrintSuccess("Tema Spotify Neon aplicado!");
                    continue;
                }
                if (choice == "3")
                {
                    ApplyPresetPreservingPrefs("cyberpunk");
                    PrintSuccess("Tema Cyberpunk aplicado!");
                    continue;
                }
                if (choice == "4")
                {
                    ApplyPresetPreservingPrefs("rgb");
                    PrintSuccess("Tema Gamer RGB ativado!");
                    continue;
                }
                if (choice == "5")
                {
                    PromptAndApplyHex(readPlain, "Cor principal / bordas (#RRGGBB, ex: #00FFAA): ", delegate(ThemeConfig c, string hex)
                    {
                        c.PresetName = "Custom";
                        c.RgbMode = false;
                        c.AccentHex = hex;
                    });
                    continue;
                }
                if (choice == "6")
                {
                    PromptAndApplyHex(readPlain, "Cor da barra superior da janela (#RRGGBB, ex: #5865F2): ", delegate(ThemeConfig c, string hex)
                    {
                        c.PresetName = "Custom";
                        c.RgbMode = false;
                        c.CaptionHex = hex;
                    });
                    continue;
                }
                if (choice == "7")
                {
                    PromptAndApplyHex(readPlain, "Cor de fundo do CMD (#RRGGBB, ex: #0F111A): ", delegate(ThemeConfig c, string hex)
                    {
                        c.PresetName = "Custom";
                        c.BackgroundHex = hex;
                    });
                    continue;
                }
                if (choice == "8")
                {
                    PromptAndApplyHex(readPlain, "Cor do texto (#RRGGBB, ex: #F5F7FA): ", delegate(ThemeConfig c, string hex)
                    {
                        c.PresetName = "Custom";
                        c.TextHex = hex;
                    });
                    continue;
                }
                if (choice == "9")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c)
                    {
                        c.RgbMode = !c.RgbMode;
                        c.PresetName = c.RgbMode ? "Gamer RGB (Arco-iris)" : "Custom";
                    });
                    ConsoleUi.ApplyThemeNow();
                    PrintSuccess(ThemeManager.Current.RgbMode ? "Modo RGB ligado!" : "Modo RGB desligado.");
                    continue;
                }
                if (choice == "10")
                {
                    HandleBackgroundImageMenu(readPlain, wtPath);
                    continue;
                }
                if (choice == "11")
                {
                    string minsStr = (readPlain("Minutos para pausa automatica (0 para desativar): ") ?? "").Trim();
                    int mins;
                    if (!int.TryParse(minsStr, NumberStyles.Integer, CultureInfo.InvariantCulture, out mins) || mins < 0 || mins > 1440)
                    {
                        PrintError("Informe um numero inteiro entre 0 e 1440.");
                        continue;
                    }
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.AutoPauseMinutes = mins; });
                    PrintSuccess(mins > 0
                        ? string.Format("Temporizador configurado para {0} minuto(s).", mins)
                        : "Temporizador de pausa automatica desativado.");
                    continue;
                }
                if (choice == "12")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.StealthMode = !c.StealthMode; });
                    PrintSuccess(ThemeManager.Current.StealthMode
                        ? "Modo Stealth ATIVADO (em segundo plano fica totalmente oculto — feche pelo Gerenciador de Tarefas)."
                        : "Modo Stealth DESATIVADO (icone normal na bandeja).");
                    continue;
                }
                if (choice == "13")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.PlayCounterInStatus = !c.PlayCounterInStatus; });
                    PrintSuccess("Contador de reproducoes: " + (ThemeManager.Current.PlayCounterInStatus ? "ATIVADO" : "Desativado"));
                    continue;
                }
                if (choice == "14")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.TimezoneInStatus = !c.TimezoneInStatus; });
                    PrintSuccess("Fuso horario / hora no status: " + (ThemeManager.Current.TimezoneInStatus ? "ATIVADO" : "Desativado"));
                    continue;
                }
                if (choice == "15")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.VisualizerInStatus = !c.VisualizerInStatus; });
                    PrintSuccess("Visualizador de audio no status: " + (ThemeManager.Current.VisualizerInStatus ? "ATIVADO" : "Desativado"));
                    continue;
                }
                if (choice == "16")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.AutoTranslateLyrics = !c.AutoTranslateLyrics; });
                    PrintSuccess("Tradutor automatico de letras (PT): " + (ThemeManager.Current.AutoTranslateLyrics
                        ? "ATIVADO (musicas em outros idiomas serao traduzidas para portugues)"
                        : "Desativado"));
                    continue;
                }
                if (choice == "17")
                {
                    bool nextState = !StartupManager.IsStartupEnabled();
                    string err;
                    if (StartupManager.SetStartupEnabled(nextState, out err))
                    {
                        PrintSuccess(nextState
                            ? "Inicializacao com o Windows ATIVADA (entrara direto em segundo plano ao ligar o PC)."
                            : "Inicializacao com o Windows desativada.");
                    }
                    else
                    {
                        PrintError("Falha ao configurar inicializacao com o Windows: " + (err ?? "erro desconhecido"));
                    }
                    continue;
                }
                if (choice == "18")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.EcoMode = !c.EcoMode; });
                    PrintSuccess("Modo Economia de CPU: " + (ThemeManager.Current.EcoMode
                        ? "ATIVADO (menos consultas e ciclos de tela em 2o plano)"
                        : "Desativado (taxa padrao)"));
                    continue;
                }
                if (choice == "19")
                {
                    string offRaw = (readPlain("Atraso da letra em ms (-10000 a +10000; 0 padrao, ex: 500 atrasa, -500 adianta): ") ?? "").Trim();
                    int offVal;
                    if (!int.TryParse(offRaw, NumberStyles.Integer, CultureInfo.InvariantCulture, out offVal) || offVal < -10000 || offVal > 10000)
                    {
                        PrintError("Informe um inteiro entre -10000 e 10000.");
                        continue;
                    }
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.LyricOffsetMs = offVal; });
                    PrintSuccess(offVal == 0
                        ? "Sincronia das letras restaurada para 0 ms."
                        : string.Format("Sincronia das letras ajustada para {0}{1} ms.", offVal > 0 ? "+" : "", offVal));
                    continue;
                }
                if (choice == "20")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.AutoTranslateChat = !c.AutoTranslateChat; });
                    PrintSuccess("Traducao automatica no Chat: " + (ThemeManager.Current.AutoTranslateChat
                        ? "ATIVADA (mensagens em outros idiomas serao traduzidas)"
                        : "Desativada (mostrando texto original)"));
                    continue;
                }
                if (choice == "21")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c)
                    {
                        c.ChatTranslateLang = string.Equals(c.ChatTranslateLang, "en", StringComparison.OrdinalIgnoreCase) ? "pt" : "en";
                    });
                    string l = string.Equals(ThemeManager.Current.ChatTranslateLang, "en", StringComparison.OrdinalIgnoreCase) ? "EN (Ingles)" : "PT (Portugues)";
                    PrintSuccess("Idioma alvo da traducao do Chat alterado para: " + l);
                    continue;
                }
                if (choice == "22")
                {
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.AutoTranslateChineseOnly = !c.AutoTranslateChineseOnly; });
                    PrintSuccess("Tradutor automatico SO para letras em chines: " + (ThemeManager.Current.AutoTranslateChineseOnly
                        ? "ATIVADO (traduz apenas musicas em chines automaticamente)"
                        : "Desativado"));
                    continue;
                }

                PrintError("Opcao invalida.");
            }
        }

        private static void ApplyPresetPreservingPrefs(string presetKey)
        {
            ThemeConfig cur = ThemeManager.Current;
            ThemeConfig preset = ThemeManager.CreatePreset(presetKey);
            ThemeManager.CopyNonColorPreferences(cur, preset);
            ThemeManager.Save(preset);
            ConsoleUi.ApplyThemeNow();
        }

        private static void PromptAndApplyHex(Func<string, string> readPlain, string prompt, Action<ThemeConfig, string> apply)
        {
            string raw = readPlain(prompt);
            string norm;
            RgbColor col;
            if (!ThemeManager.TryParseHex(raw, out norm, out col))
            {
                PrintError("Codigo HEX invalido. Use o formato #RRGGBB (exemplo: #5865F2 ou #00FFAA).");
                return;
            }
            ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { apply(c, norm); });
            ConsoleUi.ApplyThemeNow();
            PrintSuccess("Cor " + norm + " aplicada!");
        }

        private static void HandleBackgroundImageMenu(Func<string, string> readPlain, string wtPath)
        {
            if (string.IsNullOrEmpty(wtPath))
            {
                PrintError("Windows Terminal nao encontrado. No CMD classico (conhost.exe), o Windows nao suporta foto de fundo — use a opcao [7] para trocar a cor de fundo por #HEX.");
                return;
            }

            Console.WriteLine();
            Console.WriteLine("  [1] Escolher foto do PC para fundo do Windows Terminal");
            Console.WriteLine("  [2] Remover foto de fundo do Windows Terminal");
            Console.WriteLine("  [0] Cancelar");
            string sub = (readPlain("Escolha uma opção: ") ?? "").Trim();

            if (sub == "2")
            {
                if (BackgroundImageHelper.RemoveBackgroundImage(wtPath))
                {
                    PrintSuccess("Foto de fundo removida do Windows Terminal.");
                }
                else
                {
                    PrintInfo("Nenhuma foto configurada para remover.");
                }
                return;
            }
            if (sub != "1") return;

            string picked = BackgroundImageHelper.PickImageFileWithDialog();
            if (string.IsNullOrWhiteSpace(picked))
            {
                picked = (readPlain("Caminho da imagem (.png/.jpg) ou arraste aqui: ") ?? "").Trim().Trim('"');
            }
            if (string.IsNullOrWhiteSpace(picked) || !File.Exists(picked))
            {
                PrintError("Arquivo de imagem nao encontrado.");
                return;
            }

            string opStr = (readPlain("Opacidade da imagem (0.10 a 1.00, padrao 0.25): ") ?? "").Trim().Replace(',', '.');
            double opacity = 0.25;
            double parsed;
            if (!string.IsNullOrEmpty(opStr) && double.TryParse(opStr, NumberStyles.Float, CultureInfo.InvariantCulture, out parsed))
            {
                opacity = parsed;
            }

            try
            {
                string backup = BackgroundImageHelper.ApplyBackgroundImage(wtPath, picked, opacity);
                PrintSuccess("Foto aplicada no Windows Terminal! Backup salvo em: " + backup);
            }
            catch (Exception ex)
            {
                PrintError("Erro ao aplicar foto: " + ex.Message);
            }
        }

        private static async Task<SetupResult> HandleRegisterAsync(
            HttpClient http,
            string discordMeUrl,
            Func<string, string> readPlain,
            Func<string, string> readMasked)
        {
            ConsoleUi.PrintRegisterBox();

            string accName = (readPlain("Nome da conta (ex: principal, alt): ") ?? "").Trim();
            if (string.IsNullOrEmpty(accName))
            {
                PrintError("Nome da conta nao pode ficar vazio.");
                return null;
            }

            if (TokenVault.AccountExists(accName))
            {
                PrintError(string.Format("Ja existe uma conta com o nome \"{0}\". Escolha outro nome ou remova em [3] Remover.", accName));
                return null;
            }

            ConsoleUi.SetPromptPrefixLine(" > Nome da conta: " + accName);
            string rawToken = readMasked("Cole o Discord User Token (Ctrl+V) e aperte ENTER: ");
            ConsoleUi.SetPromptPrefixLine(null);
            string token = (rawToken ?? "").Trim().Trim('"');

            if (token.Length < 20)
            {
                PrintError("Token muito curto ou invalido.");
                return null;
            }

            PrintInfo("Validando token na API oficial do Discord...");

            DiscordTokenValidationResult validation = await DiscordStatusClient.ValidateTokenAsync(http, token, discordMeUrl);
            if (!validation.Ok)
            {
                PrintError(validation.Error ?? "Falha ao validar token no Discord.");
                return null;
            }
            string verifiedUser = validation.Username ?? "";

            TokenVault.SaveAccount(accName, token, verifiedUser);
            PrintSuccess(string.Format(
                "Conta \"{0}\" (@{1}) registrada com sucesso!",
                accName, string.IsNullOrEmpty(verifiedUser) ? "usuario" : verifiedUser));

            return new SetupResult
            {
                AccountName = accName,
                Token = token,
                Mode = "dpapi",
                Username = verifiedUser
            };
        }

        /// <summary>
        /// Menu interativo [L] no CMD para buscar letras online em multiplas fontes,
        /// exibir aviso se nao encontrar nada ou colar letra manualmente pro perfil.
        /// Retorna true se alguma letra salva foi alterada e precisa ressincronizar.
        /// </summary>
        public static async Task<bool> RunLyricsMenuAsync(
            HttpClient http,
            string activeTrackId,
            string activeTrackName,
            string activeArtistName,
            long durationMs,
            Func<string, bool, string> customInputReader = null,
            LyricsClient lyricsClientOverride = null)
        {
            Func<string, string> readPlain = delegate(string p)
            {
                return customInputReader != null ? customInputReader(p, false) : ReadPlainInput(p);
            };

            LyricsClient client = lyricsClientOverride ?? new LyricsClient(http ?? new HttpClient());
            string trackId = activeTrackId ?? "";
            string trackName = activeTrackName ?? "";
            string artistName = activeArtistName ?? "";
            bool changed = false;

            while (true)
            {
                bool hasCustom = !string.IsNullOrEmpty(trackId) && CustomLyricsStore.HasCustom(trackId);
                bool notFoundNow = !string.IsNullOrEmpty(trackName) && !hasCustom && ConsoleUi.GetDashboardSnapshot().LyricsNotFound;
                ConsoleUi.PrintLyricsMenu(trackName, artistName, hasCustom, notFoundNow);

                string choice = (readPlain("Escolha uma opcao: ") ?? "").Trim().ToLowerInvariant();
                if (choice == "0" || choice == "voltar" || string.IsNullOrEmpty(choice))
                {
                    return changed;
                }

                if (choice == "1" || choice == "buscar")
                {
                    string queryTitle = ReadOrKeepDefault(readPlain, "Nome da musica", trackName);
                    if (string.IsNullOrWhiteSpace(queryTitle))
                    {
                        PrintError("Informe o nome da musica para pesquisar.");
                        continue;
                    }
                    string queryArtist = ReadOrKeepDefault(readPlain, "Artista (opcional)", artistName);

                    PrintInfo("Buscando em LRCLIB, KuGou, NetEase e Lyrics.ovh...");
                    List<LyricSearchCandidate> found = await client.SearchCandidatesAsync(queryTitle, queryArtist, durationMs);
                    if (found == null || found.Count == 0)
                    {
                        ConsoleUi.PrintNotFoundAlertBox(string.IsNullOrEmpty(queryArtist) ? queryTitle : (queryTitle + " — " + queryArtist));
                        PrintInfo("Dica: use a opcao [2] Colar letra manual ou pesquise com outro nome.");
                        if (customInputReader == null) readPlain("Pressione ENTER para continuar...");
                        continue;
                    }

                    Console.WriteLine();
                    for (int i = 0; i < found.Count; i++)
                    {
                        LyricSearchCandidate c = found[i];
                        string syncLabel = c.IsSynced ? "Sincronizada .lrc" : "Auto-Sync";
                        Console.WriteLine("  [{0}] {1} ({2}) — {3}{4}",
                            i + 1,
                            c.Source,
                            syncLabel,
                            c.Title,
                            string.IsNullOrEmpty(c.Artist) ? "" : (" - " + c.Artist));
                        if (!string.IsNullOrWhiteSpace(c.Preview))
                        {
                            string firstLine = c.Preview.Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)[0];
                            Console.WriteLine("       \"{0}\"", firstLine.Length > 72 ? firstLine.Substring(0, 69) + "..." : firstLine);
                        }
                    }
                    Console.WriteLine();

                    string pickStr = (readPlain("Escolha o numero para colocar no perfil (0 = cancelar): ") ?? "").Trim();
                    int pickIdx;
                    if (!int.TryParse(pickStr, out pickIdx) || pickIdx <= 0 || pickIdx > found.Count)
                    {
                        continue;
                    }

                    EnsureTrackTarget(ref trackId, ref trackName, ref artistName, queryTitle, queryArtist);
                    if (string.IsNullOrEmpty(trackId))
                    {
                        PrintError("Nenhuma faixa alvo definida para vincular a letra.");
                        continue;
                    }

                    LyricSearchCandidate picked = found[pickIdx - 1];
                    string raw = !string.IsNullOrWhiteSpace(picked.SyncedLyrics) ? picked.SyncedLyrics : picked.PlainLyrics;
                    bool dummySynced;
                    int savedLines;
                    if (CustomLyricsStore.SaveFromRawText(trackId, trackName, artistName, durationMs, picked.Source, raw, out dummySynced, out savedLines))
                    {
                        changed = true;
                        ConsoleUi.UpdateState(delegate(DashboardState s) { s.LyricsNotFound = false; });
                        PrintSuccess(string.Format("Letra via {0} salva ({1} versos) e aplicada no perfil!", picked.Source, savedLines));
                    }
                    else
                    {
                        PrintError("Nao foi possivel extrair versos validos desse resultado.");
                    }
                    if (customInputReader == null) readPlain("Pressione ENTER para continuar...");
                    continue;
                }

                if (choice == "2" || choice == "colar" || choice == "manual")
                {
                    if (string.IsNullOrEmpty(trackId) || string.IsNullOrWhiteSpace(trackName))
                    {
                        string tTitle = ReadOrKeepDefault(readPlain, "Musica para vincular", trackName);
                        if (string.IsNullOrWhiteSpace(tTitle))
                        {
                            PrintError("Informe o nome da musica para salvar a letra manual.");
                            continue;
                        }
                        string tArtist = ReadOrKeepDefault(readPlain, "Artista (opcional)", artistName);
                        EnsureTrackTarget(ref trackId, ref trackName, ref artistName, tTitle, tArtist);
                    }

                    Console.WriteLine();
                    PrintInfo(string.Format("Salvando letra para: {0}{1}",
                        trackName, string.IsNullOrEmpty(artistName) ? "" : (" — " + artistName)));
                    Console.WriteLine("   Cole versos em .lrc ([mm:ss.xx] texto) ou texto comum (um verso por linha).");
                    Console.WriteLine("   Ao terminar, digite SALVAR em uma linha e aperte ENTER (ou CANCELAR para sair):");
                    Console.WriteLine();

                    var linesBuf = new List<string>();
                    bool cancelled = false;
                    while (true)
                    {
                        string ln = customInputReader != null ? customInputReader(" > ", false) : Console.ReadLine();
                        if (ln == null) break; // EOF / Ctrl+Z
                        string trimmedCmd = ln.Trim();
                        if (string.Equals(trimmedCmd, "SALVAR", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(trimmedCmd, "FIM", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(trimmedCmd, "/save", StringComparison.OrdinalIgnoreCase))
                        {
                            break;
                        }
                        if (string.Equals(trimmedCmd, "CANCELAR", StringComparison.OrdinalIgnoreCase)
                            || string.Equals(trimmedCmd, "/cancel", StringComparison.OrdinalIgnoreCase))
                        {
                            cancelled = true;
                            break;
                        }
                        linesBuf.Add(ln);
                    }

                    if (cancelled) continue;
                    string pastedRaw = string.Join("\n", linesBuf).Trim();
                    if (string.IsNullOrWhiteSpace(pastedRaw))
                    {
                        PrintError("Nenhum texto colado.");
                        continue;
                    }

                    bool dummySynced;
                    int savedLines;
                    if (CustomLyricsStore.SaveFromRawText(trackId, trackName, artistName, durationMs, "Manual", pastedRaw, out dummySynced, out savedLines))
                    {
                        changed = true;
                        ConsoleUi.UpdateState(delegate(DashboardState s) { s.LyricsNotFound = false; });
                        PrintSuccess(string.Format("Letra manual salva ({0} versos) e exibindo no perfil!", savedLines));
                    }
                    else
                    {
                        PrintError("Nao foi possivel extrair versos validos do texto colado.");
                    }
                    if (customInputReader == null) readPlain("Pressione ENTER para continuar...");
                    continue;
                }

                if (choice == "3" || choice == "remover")
                {
                    if (string.IsNullOrEmpty(trackId) || !CustomLyricsStore.HasCustom(trackId))
                    {
                        PrintError("Nao ha letra personalizada salva para a musica atual.");
                    }
                    else if (CustomLyricsStore.Remove(trackId))
                    {
                        changed = true;
                        PrintSuccess("Letra personalizada removida; voltando para a busca automatica.");
                    }
                    if (customInputReader == null) readPlain("Pressione ENTER para continuar...");
                    continue;
                }

                PrintError("Opcao invalida.");
            }
        }

        private static string ReadOrKeepDefault(Func<string, string> readPlain, string label, string currentDefault)
        {
            string prompt = string.IsNullOrWhiteSpace(currentDefault)
                ? (label + ": ")
                : string.Format("{0} [ENTER = {1}]: ", label, currentDefault);
            string entered = (readPlain(prompt) ?? "").Trim();
            return string.IsNullOrEmpty(entered) ? (currentDefault ?? "").Trim() : entered;
        }

        private static void EnsureTrackTarget(
            ref string trackId,
            ref string trackName,
            ref string artistName,
            string fallbackTitle,
            string fallbackArtist)
        {
            if (string.IsNullOrWhiteSpace(trackName)) trackName = fallbackTitle ?? "";
            if (string.IsNullOrWhiteSpace(artistName)) artistName = fallbackArtist ?? "";
            if (string.IsNullOrEmpty(trackId) && !string.IsNullOrWhiteSpace(trackName))
            {
                trackId = SmtcReader.MakeTrackId(trackName, artistName);
            }
        }

        private static void PrintError(string msg)
        {
            if (!Console.IsOutputRedirected) Console.ForegroundColor = ConsoleColor.Red;
            Console.WriteLine("   [!] " + msg);
            if (!Console.IsOutputRedirected) Console.ResetColor();
            Console.WriteLine();
        }

        private static void PrintInfo(string msg)
        {
            if (!Console.IsOutputRedirected) Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("   [...] " + msg);
            if (!Console.IsOutputRedirected) Console.ResetColor();
        }

        private static void PrintSuccess(string msg)
        {
            if (!Console.IsOutputRedirected) Console.ForegroundColor = ConsoleColor.Green;
            Console.WriteLine("   [OK] " + msg);
            if (!Console.IsOutputRedirected) Console.ResetColor();
        }
    }
}
