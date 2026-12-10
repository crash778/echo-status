using System;
using System.Collections.Generic;
using System.Text;
using System.Threading.Tasks;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Interface interativa [M] Chat no console CMD com recebimento ao vivo sem quebrar
    /// a linha que o usuario esta digitando e comandos (/sala, /nome, /musica, /sair).
    /// </summary>
    public static class ChatConsoleUi
    {
        private static readonly object _consoleLock = new object();

        public static async Task RunChatScreenAsync(
            ChatClient chat,
            Func<string, Task<ChatMessage>> sendMessageAsync,
            Func<string, bool, string> customInputReader = null,
            Func<string, string, string, string, Task> moderateAsync = null,
            Func<string, int, Task<ChatMessage>> sendVoiceAsync = null,
            Func<string, string, string, Task<ChatMessage>> sendSfxAsync = null)
        {
            if (chat == null) return;
            if (moderateAsync == null)
            {
                moderateAsync = delegate(string act, string tgt, string val, string reason)
                {
                    return chat.SendModerationActionAsync(act, tgt, val, reason, chat.GetSettingsSnapshot().Nickname ?? "Admin");
                };
            }
            if (sendVoiceAsync == null)
            {
                sendVoiceAsync = delegate(string mediaData, int durMs)
                {
                    return chat.SendVoiceMessageAsync(mediaData, durMs, chat.GetSettingsSnapshot().Nickname ?? "EchoUser", "", "", "#1DB954", "");
                };
            }
            if (sendSfxAsync == null)
            {
                sendSfxAsync = delegate(string sfxId, string label, string custom)
                {
                    return chat.SendSoundboardAsync(sfxId, label, custom, chat.GetSettingsSnapshot().Nickname ?? "EchoUser", "", "", "#1DB954", "");
                };
            }

            bool plainMode = Console.IsOutputRedirected || customInputReader != null;
            var inputBuf = new StringBuilder();
            chat.MarkRead();

            Action<ChatMessage> onIncoming = delegate(ChatMessage msg)
            {
                if (msg == null || msg.IsSelf) return;
                chat.MarkRead();
                lock (_consoleLock)
                {
                    if (!plainMode) ClearInputPromptLocked(inputBuf.Length);
                    WriteFormattedMessageLocked(msg);
                    if (!plainMode) RenderInputPromptLocked(inputBuf.ToString());
                }
            };

            chat.MessageReceived += onIncoming;
            try
            {
                PrintChatHeader(chat.GetSnapshot(true), plainMode);

                while (true)
                {
                    string line;
                    if (plainMode || Console.IsInputRedirected)
                    {
                        line = customInputReader != null
                            ? customInputReader("Voce > ", false)
                            : Console.ReadLine();
                        if (line == null) break;
                    }
                    else
                    {
                        line = ReadInteractiveLine(inputBuf);
                        if (line == null) break; // Esc pressionado
                    }

                    bool keepRunning = await HandleChatInputAsync(line, chat, sendMessageAsync, moderateAsync, sendVoiceAsync, sendSfxAsync, plainMode);
                    if (!keepRunning) break;
                }
            }
            finally
            {
                chat.MessageReceived -= onIncoming;
                chat.MarkRead();
            }
        }

        private static string ReadInteractiveLine(StringBuilder inputBuf)
        {
            lock (_consoleLock)
            {
                inputBuf.Clear();
                RenderInputPromptLocked("");
            }

            while (true)
            {
                ConsoleKeyInfo key = Console.ReadKey(true);
                if (key.Key == ConsoleKey.Escape)
                {
                    lock (_consoleLock) { Console.WriteLine(); }
                    return null;
                }
                if (key.Key == ConsoleKey.Enter)
                {
                    string result;
                    lock (_consoleLock)
                    {
                        result = inputBuf.ToString();
                        inputBuf.Clear();
                        ClearInputPromptLocked(result.Length);
                    }
                    return result;
                }
                if (key.Key == ConsoleKey.Backspace)
                {
                    lock (_consoleLock)
                    {
                        if (inputBuf.Length > 0)
                        {
                            inputBuf.Remove(inputBuf.Length - 1, 1);
                            Console.Write("\b \b");
                        }
                    }
                    continue;
                }
                if (!char.IsControl(key.KeyChar))
                {
                    lock (_consoleLock)
                    {
                        if (inputBuf.Length < 800)
                        {
                            inputBuf.Append(key.KeyChar);
                            Console.Write(key.KeyChar);
                        }
                    }
                }
            }
        }

        private static readonly string[][] BuiltInCmdSounds = new[]
        {
            new[] { "airhorn", "buzina", "Buzina" },
            new[] { "boom", "boom", "Vine Boom" },
            new[] { "rimshot", "badumtss", "Ba-Dum-Tss" },
            new[] { "levelup", "gg", "GG / Vitoria" },
            new[] { "fail", "fail", "Fail" },
            new[] { "alert", "alerta", "Alerta" },
            new[] { "laser", "laser", "Laser" },
            new[] { "clap", "palmas", "Palmas" }
        };

        private static async Task<bool> HandleChatInputAsync(
            string rawLine,
            ChatClient chat,
            Func<string, Task<ChatMessage>> sendMessageAsync,
            Func<string, string, string, string, Task> moderateAsync,
            Func<string, int, Task<ChatMessage>> sendVoiceAsync,
            Func<string, string, string, Task<ChatMessage>> sendSfxAsync,
            bool plainMode)
        {
            string line = (rawLine ?? "").Trim();
            if (string.IsNullOrEmpty(line)) return true;

            if (line.StartsWith("/"))
            {
                string[] parts = line.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
                string cmd = parts[0].ToLowerInvariant();

                if (cmd == "/sair" || cmd == "/voltar" || cmd == "/exit" || cmd == "/quit")
                {
                    return false;
                }
                if (cmd == "/ajuda" || cmd == "/help")
                {
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked("Basico: /sala <codigo> [senha] | /nome <nick> | /membros | /auditoria | /traduzir | /sair");
                        WriteSystemNoticeLocked("Audio:  /audio (gravar voz mic) | /tocar (ouvir ultimo audio) | /sons | /som <efeito>");
                        WriteSystemNoticeLocked("Staff+: /mute <user> [min] | /unmute <user> | /apelido <user> [nick] | /avisar <user> <motivo>");
                        WriteSystemNoticeLocked("ADM+:   /kick <user> [motivo] | /limparchat | /trancar | /destrancar | /slowmode <seg>");
                        WriteSystemNoticeLocked("Dono:   /ban <user> [motivo] | /unban <user> | /cargo <user> <dono|adm|staff|remover>");
                    }
                    return true;
                }
                if (cmd == "/auditoria" || cmd == "/audit")
                {
                    ChatRoomSnapshot snap = chat.GetSnapshot(false);
                    var logs = snap.AuditLog ?? new List<ChatAuditEntry>();
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked(string.Format("Auditoria de Funcoes (auto-apagada a cada {0} dias) — {1} registro(s):",
                            snap.AuditRetentionDays > 0 ? snap.AuditRetentionDays : 30, logs.Count));
                        int showCount = Math.Min(15, logs.Count);
                        for (int i = 0; i < showCount; i++)
                        {
                            ChatAuditEntry e = logs[i];
                            string t = DateTimeOffset.FromUnixTimeMilliseconds(e.TimestampMs).ToLocalTime().ToString("dd/MM HH:mm");
                            WriteSystemNoticeLocked(string.Format(" [{0}] {1} ({2}) -> {3} {4} {5}",
                                t, e.ActorName, string.IsNullOrEmpty(e.ActorRole) ? "Membro" : e.ActorRole.ToUpperInvariant(),
                                e.Action, e.TargetName, string.IsNullOrEmpty(e.Value) ? "" : ("[" + e.Value + "]")));
                        }
                    }
                    return true;
                }
                if (cmd == "/sons" || cmd == "/soundboard")
                {
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked("Painel de Som Rapido — digite /som <nome>:");
                        WriteSystemNoticeLocked(" buzina | boom | badumtss | gg | fail | alerta | laser | palmas");
                    }
                    return true;
                }
                if (cmd == "/som" || cmd == "/sfx")
                {
                    if (parts.Length < 2)
                    {
                        lock (_consoleLock) { WriteSystemNoticeLocked("Uso: /som <buzina|boom|badumtss|gg|fail|alerta|laser|palmas>"); }
                        return true;
                    }
                    string query = parts[1].Trim().ToLowerInvariant();
                    string sfxId = query;
                    string sfxLabel = parts[1];
                    foreach (string[] row in BuiltInCmdSounds)
                    {
                        if (row[0] == query || row[1] == query)
                        {
                            sfxId = row[0];
                            sfxLabel = row[2];
                            break;
                        }
                    }
                    try
                    {
                        ChatMessage sent = await sendSfxAsync(sfxId, sfxLabel, "");
                        lock (_consoleLock) { WriteFormattedMessageLocked(sent); }
                    }
                    catch (Exception ex)
                    {
                        lock (_consoleLock) { WriteSystemNoticeLocked("Erro ao tocar som: " + ex.Message); }
                    }
                    return true;
                }
                if (cmd == "/tocar" || cmd == "/play")
                {
                    ChatRoomSnapshot snap = chat.GetSnapshot(false);
                    var msgs = snap.Messages ?? new List<ChatMessage>();
                    ChatMessage latestAudio = null;
                    for (int i = msgs.Count - 1; i >= 0; i--)
                    {
                        if (!string.IsNullOrEmpty(msgs[i].MediaData) && msgs[i].MediaData.StartsWith("data:audio/wav", StringComparison.OrdinalIgnoreCase))
                        {
                            latestAudio = msgs[i];
                            break;
                        }
                    }
                    lock (_consoleLock)
                    {
                        if (latestAudio == null || !AudioRecorderCmd.TryPlayDataUrlAudio(latestAudio.MediaData))
                        {
                            WriteSystemNoticeLocked("Nenhum audio .wav reproduzivel no historico recente (audios WebM do Desktop sao reproduzidos no app Desktop).");
                        }
                        else
                        {
                            WriteSystemNoticeLocked("Reproduzindo audio de " + latestAudio.DisplayName + "...");
                        }
                    }
                    return true;
                }
                if (cmd == "/audio" || cmd == "/voz")
                {
                    if (!AudioRecorderCmd.HasMicrophone())
                    {
                        lock (_consoleLock) { WriteSystemNoticeLocked("Nenhum microfone conectado para gravar mensagem de voz."); }
                        return true;
                    }
                    string tmpWav = System.IO.Path.Combine(System.IO.Path.GetTempPath(), "echo_voice_" + Guid.NewGuid().ToString("N").Substring(0, 8) + ".wav");
                    try
                    {
                        lock (_consoleLock)
                        {
                            WriteSystemNoticeLocked("Gravando microfone (ate 20s)... Aperte ENTER para enviar ou C/ESC para cancelar.");
                        }
                        bool canceled = false;
                        int durMs = 0;
                        using (var cts = new System.Threading.CancellationTokenSource())
                        {
                            Task recTask = Task.Run(delegate
                            {
                                AudioRecorderCmd.RecordMicToWav(11025, 1, 20, cts.Token, out durMs, null, tmpWav);
                            });
                            while (!recTask.IsCompleted)
                            {
                                if (!Console.IsInputRedirected && Console.KeyAvailable)
                                {
                                    ConsoleKeyInfo k = Console.ReadKey(true);
                                    if (k.Key == ConsoleKey.Escape || k.KeyChar == 'c' || k.KeyChar == 'C')
                                    {
                                        canceled = true;
                                        cts.Cancel();
                                        break;
                                    }
                                    if (k.Key == ConsoleKey.Enter)
                                    {
                                        cts.Cancel();
                                        break;
                                    }
                                }
                                await Task.Delay(80);
                            }
                            await recTask;
                        }
                        if (canceled || !System.IO.File.Exists(tmpWav))
                        {
                            lock (_consoleLock) { WriteSystemNoticeLocked("Gravacao de voz cancelada."); }
                            return true;
                        }
                        byte[] wavBytes = System.IO.File.ReadAllBytes(tmpWav);
                        string dataUrl = "data:audio/wav;base64," + Convert.ToBase64String(wavBytes);
                        ChatMessage sent = await sendVoiceAsync(dataUrl, durMs);
                        lock (_consoleLock) { WriteFormattedMessageLocked(sent); }
                    }
                    catch (Exception ex)
                    {
                        lock (_consoleLock) { WriteSystemNoticeLocked("Erro ao enviar audio: " + ex.Message); }
                    }
                    finally
                    {
                        try { if (System.IO.File.Exists(tmpWav)) System.IO.File.Delete(tmpWav); } catch { }
                    }
                    return true;
                }
                if (cmd == "/membros" || cmd == "/users")
                {
                    ChatRoomSnapshot snap = chat.GetSnapshot(false);
                    List<ChatPeerInfo> peers = snap.Peers ?? new List<ChatPeerInfo>();
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked(string.Format("Membros na sala #{0} ({1}):", snap.RoomCode, peers.Count));
                        foreach (ChatPeerInfo p in peers)
                        {
                            string disp = !string.IsNullOrEmpty(p.ForcedNickname) ? p.ForcedNickname : p.DisplayName;
                            string roleTag = string.IsNullOrEmpty(p.Role) ? "" : ("[" + p.Role.ToUpperInvariant() + "] ");
                            string liveTag = p.IsSharingScreen ? " [AO VIVO: Tela]" : "";
                            string voiceTag = p.InVoiceCall ? (p.VoiceMuted ? " [Voz: Mudo]" : " [Na Call de Voz]") : "";
                            string mutTag = p.IsMuted ? " [MUTADO]" : "";
                            string banTag = p.IsBanned ? " [BANIDO]" : "";
                            string onTag = p.IsOnline ? "online" : "visto recentemente";
                            WriteSystemNoticeLocked(string.Format(" - {0}{1} ({2}){3}{4}{5}{6} | id:{7}",
                                roleTag, disp, onTag, liveTag, voiceTag, mutTag, banTag, p.SenderId));
                        }
                    }
                    return true;
                }
                if (cmd == "/traduzir" || cmd == "/translate")
                {
                    string argLang = parts.Length >= 2 ? parts[1].Trim().ToLowerInvariant() : "";
                    ThemeManager.UpdateAndSave(delegate(ThemeConfig c)
                    {
                        if (argLang == "pt" || argLang == "en")
                        {
                            c.AutoTranslateChat = true;
                            c.ChatTranslateLang = argLang;
                        }
                        else
                        {
                            c.AutoTranslateChat = !c.AutoTranslateChat;
                        }
                    });
                    ThemeConfig tc = ThemeManager.Current;
                    if (tc.AutoTranslateChat)
                    {
                        await chat.RetranslateExistingAsync();
                    }
                    string targetLabel = string.Equals(tc.ChatTranslateLang, "en", StringComparison.OrdinalIgnoreCase) ? "EN" : "PT";
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked(tc.AutoTranslateChat
                            ? string.Format("Traducao automatica do Chat ATIVADA ({0}).", targetLabel)
                            : "Traducao automatica do Chat DESATIVADA (texto original).");
                    }
                    return true;
                }
                if (cmd == "/limpar" || cmd == "/cls")
                {
                    PrintChatHeader(chat.GetSnapshot(true), plainMode);
                    return true;
                }
                if (cmd == "/musica")
                {
                    ChatRoomSnapshot snap = chat.GetSnapshot(false);
                    bool nextShare = !snap.ShareNowPlaying;
                    chat.UpdatePreferences(false, null, false, null, false, null, false, null, nextShare);
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked(nextShare
                            ? "Compartilhar musica tocando: ATIVADO."
                            : "Compartilhar musica tocando: DESATIVADO.");
                    }
                    return true;
                }
                if (cmd == "/nome")
                {
                    string nick = line.Length > 5 ? line.Substring(5).Trim() : "";
                    chat.UpdatePreferences(false, null, false, null, false, null, true, nick, null);
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked(string.IsNullOrEmpty(nick)
                            ? "Apelido resetado para o nome do seu perfil."
                            : string.Format("Apelido atualizado para \"{0}\".", nick));
                    }
                    return true;
                }
                if (cmd == "/sala")
                {
                    if (parts.Length < 2)
                    {
                        lock (_consoleLock) { WriteSystemNoticeLocked("Uso: /sala <nome-da-sala> [senha-opcional]"); }
                        return true;
                    }
                    string room = parts[1];
                    string pass = parts.Length >= 3 ? line.Substring(line.IndexOf(room, StringComparison.Ordinal) + room.Length).Trim() : "";
                    chat.UpdatePreferences(true, room, true, pass, false, null, false, null, null);
                    PrintChatHeader(chat.GetSnapshot(true), plainMode);
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked(string.Format("Conectado na sala #{0}{1}.",
                            ChatClient.NormalizeRoomCode(room),
                            string.IsNullOrEmpty(pass) ? "" : " (Protegida por senha AES-256)"));
                    }
                    return true;
                }
                if (cmd == "/status")
                {
                    ChatRoomSnapshot snap = chat.GetSnapshot(false);
                    string roleName = string.IsNullOrEmpty(snap.MyRole) ? "Membro" : snap.MyRole.ToUpperInvariant();
                    lock (_consoleLock)
                    {
                        WriteSystemNoticeLocked(string.Format(
                            "Sala: #{0} | Cargo: {1} | Status: {2} | Cripto: AES-256{3} | Trancada: {4} | Slow: {5}s",
                            snap.RoomCode, roleName, snap.Status, snap.HasPassword ? "+Senha" : "",
                            snap.RoomLocked ? "Sim" : "Nao", snap.SlowModeSec));
                    }
                    return true;
                }

                // Comandos de Moderacao (Staff / ADM / Dono)
                string modAction = null;
                string modTarget = "";
                string modValue = "";
                string modReason = "";

                if (cmd == "/mute" && parts.Length >= 2)
                {
                    modAction = "mute";
                    modTarget = parts[1];
                    modValue = parts.Length >= 3 ? parts[2] : "10";
                }
                else if (cmd == "/unmute" && parts.Length >= 2)
                {
                    modAction = "unmute";
                    modTarget = parts[1];
                }
                else if (cmd == "/apelido" && parts.Length >= 2)
                {
                    modAction = "nick";
                    modTarget = parts[1];
                    modValue = parts.Length >= 3 ? string.Join(" ", parts, 2, parts.Length - 2) : "";
                }
                else if ((cmd == "/avisar" || cmd == "/warn") && parts.Length >= 2)
                {
                    modAction = "warn";
                    modTarget = parts[1];
                    modReason = parts.Length >= 3 ? string.Join(" ", parts, 2, parts.Length - 2) : "";
                }
                else if (cmd == "/kick" && parts.Length >= 2)
                {
                    modAction = "kick";
                    modTarget = parts[1];
                    modReason = parts.Length >= 3 ? string.Join(" ", parts, 2, parts.Length - 2) : "";
                }
                else if (cmd == "/limparchat")
                {
                    modAction = "clear";
                }
                else if (cmd == "/trancar")
                {
                    modAction = "lock";
                    modValue = "true";
                }
                else if (cmd == "/destrancar")
                {
                    modAction = "unlock";
                    modValue = "false";
                }
                else if ((cmd == "/slowmode" || cmd == "/slow") && parts.Length >= 2)
                {
                    modAction = "slowmode";
                    modValue = parts[1];
                }
                else if (cmd == "/ban" && parts.Length >= 2)
                {
                    modAction = "ban";
                    modTarget = parts[1];
                    modReason = parts.Length >= 3 ? string.Join(" ", parts, 2, parts.Length - 2) : "";
                }
                else if (cmd == "/unban" && parts.Length >= 2)
                {
                    modAction = "unban";
                    modTarget = parts[1];
                }
                else if (cmd == "/cargo" && parts.Length >= 3)
                {
                    modAction = "role";
                    modTarget = parts[1];
                    modValue = parts[2];
                }

                if (modAction != null)
                {
                    try
                    {
                        await moderateAsync(modAction, modTarget, modValue, modReason);
                    }
                    catch (Exception ex)
                    {
                        lock (_consoleLock)
                        {
                            if (!Console.IsOutputRedirected) Console.ForegroundColor = ConsoleColor.Red;
                            Console.WriteLine("   [!] Permissao / Moderacao: " + ex.Message);
                            if (!Console.IsOutputRedirected) Console.ResetColor();
                        }
                    }
                    return true;
                }

                lock (_consoleLock)
                {
                    WriteSystemNoticeLocked("Comando desconhecido. Digite /ajuda para ver os comandos.");
                }
                return true;
            }

            try
            {
                ChatMessage sent = await sendMessageAsync(line);
                lock (_consoleLock)
                {
                    WriteFormattedMessageLocked(sent);
                }
            }
            catch (Exception ex)
            {
                lock (_consoleLock)
                {
                    if (!Console.IsOutputRedirected) Console.ForegroundColor = ConsoleColor.Red;
                    Console.WriteLine("   [!] Erro ao enviar: " + ex.Message);
                    if (!Console.IsOutputRedirected) Console.ResetColor();
                }
            }
            return true;
        }

        private static void PrintChatHeader(ChatRoomSnapshot snap, bool plainMode)
        {
            lock (_consoleLock)
            {
                if (!plainMode)
                {
                    try { Console.Clear(); } catch { }
                    Console.ForegroundColor = ConsoleColor.Green;
                }
                string myRoleBanner = string.IsNullOrEmpty(snap.MyRole) ? "Membro" : snap.MyRole.ToUpperInvariant();
                Console.WriteLine("======================================================================");
                Console.WriteLine("  ECHOSTATUS COMUNIDADE  |  Sala: #{0}  |  Cargo: {1}  |  {2}",
                    snap.RoomCode,
                    myRoleBanner,
                    snap.Status ?? "Conectando...");
                if (snap.RoomLocked || snap.SlowModeSec > 0)
                {
                    Console.WriteLine("  Politica da sala: {0}{1}",
                        snap.RoomLocked ? "[TRANCADA] " : "",
                        snap.SlowModeSec > 0 ? string.Format("[Modo lento {0}s]", snap.SlowModeSec) : "");
                }
                if (snap.Peers != null)
                {
                    foreach (ChatPeerInfo p in snap.Peers)
                    {
                        if (p.IsSharingScreen && p.IsOnline)
                        {
                            Console.WriteLine("  [AO VIVO] {0} esta transmitindo tela (assista/grave no EchoStatus Desktop)", p.DisplayName);
                        }
                    }
                }
                Console.WriteLine("  Comandos: /audio | /sons | /som | /membros | /auditoria | /cargo | /ajuda | /sair");
                Console.WriteLine("======================================================================");
                if (!plainMode) Console.ResetColor();

                List<ChatMessage> msgs = snap.Messages ?? new List<ChatMessage>();
                if (msgs.Count == 0)
                {
                    WriteSystemNoticeLocked("Nenhuma mensagem recente nesta sala. Mande um oi ou convide amigos!");
                }
                else
                {
                    int start = Math.Max(0, msgs.Count - 20);
                    for (int i = start; i < msgs.Count; i++)
                    {
                        WriteFormattedMessageLocked(msgs[i]);
                    }
                }
                Console.WriteLine();
            }
        }

        private static void WriteFormattedMessageLocked(ChatMessage msg)
        {
            if (msg == null) return;
            string hhmm = DateTimeOffset.FromUnixTimeMilliseconds(msg.SentAtMs > 0 ? msg.SentAtMs : DateTimeOffset.UtcNow.ToUnixTimeMilliseconds())
                .ToLocalTime().ToString("HH:mm");

            if (string.Equals(msg.MsgKind, "mod", StringComparison.OrdinalIgnoreCase))
            {
                if (!Console.IsOutputRedirected) Console.ForegroundColor = ConsoleColor.Yellow;
                Console.WriteLine("[{0}] [MOD] {1}", hhmm, msg.Text);
                if (!Console.IsOutputRedirected) Console.ResetColor();
                return;
            }

            string roleTag = string.IsNullOrEmpty(msg.SenderRole) ? "" : ("[" + msg.SenderRole.ToUpperInvariant() + "] ");
            string handlePart = string.IsNullOrEmpty(msg.Handle) ? "" : (" @" + msg.Handle);
            string trackPart = string.IsNullOrEmpty(msg.PlayingTrack) ? "" : (" [♪ " + msg.PlayingTrack + "]");
            bool showTranslated = ThemeManager.Current.AutoTranslateChat && !string.IsNullOrEmpty(msg.TranslatedText);
            string mainBody = showTranslated ? msg.TranslatedText : msg.Text;

            if (!Console.IsOutputRedirected)
            {
                Console.ForegroundColor = ConsoleColor.DarkGray;
                Console.Write("[" + hhmm + "] ");
                if (!string.IsNullOrEmpty(roleTag))
                {
                    string rLow = msg.SenderRole.ToLowerInvariant();
                    Console.ForegroundColor = rLow == "dono" ? ConsoleColor.Magenta : (rLow == "adm" ? ConsoleColor.Red : ConsoleColor.DarkCyan);
                    Console.Write(roleTag);
                }
                Console.ForegroundColor = msg.IsSelf ? ConsoleColor.Cyan : ConsoleColor.Green;
                Console.Write((msg.IsSelf ? "Voce (" + msg.DisplayName + ")" : msg.DisplayName) + handlePart);
                if (!string.IsNullOrEmpty(trackPart))
                {
                    Console.ForegroundColor = ConsoleColor.DarkGreen;
                    Console.Write(trackPart);
                }
                Console.ForegroundColor = ConsoleColor.White;
                Console.WriteLine(": " + mainBody);
                if (showTranslated)
                {
                    Console.ForegroundColor = ConsoleColor.DarkGray;
                    string srcTag = string.IsNullOrEmpty(msg.SourceLang) ? "auto" : msg.SourceLang.ToUpperInvariant();
                    Console.WriteLine("       (original {0}): {1}", srcTag, msg.Text);
                }
                Console.ResetColor();
            }
            else
            {
                Console.WriteLine("[{0}] {1}{2}{3}{4}: {5}",
                    hhmm, roleTag, msg.DisplayName, handlePart, trackPart, mainBody);
                if (showTranslated)
                {
                    string srcTag = string.IsNullOrEmpty(msg.SourceLang) ? "auto" : msg.SourceLang.ToUpperInvariant();
                    Console.WriteLine("       (original {0}): {1}", srcTag, msg.Text);
                }
            }
        }

        private static void WriteSystemNoticeLocked(string text)
        {
            if (!Console.IsOutputRedirected) Console.ForegroundColor = ConsoleColor.Yellow;
            Console.WriteLine("   [*] " + text);
            if (!Console.IsOutputRedirected) Console.ResetColor();
        }

        private static void ClearInputPromptLocked(int bufLen)
        {
            try
            {
                int total = "Voce > ".Length + bufLen;
                Console.Write("\r" + new string(' ', Math.Max(total + 2, 16)) + "\r");
            }
            catch
            {
            }
        }

        private static void RenderInputPromptLocked(string current)
        {
            try
            {
                Console.ForegroundColor = ConsoleColor.White;
                Console.Write("Voce > " + current);
                Console.ResetColor();
            }
            catch
            {
            }
        }
    }
}
