using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using DiscordLyricsStatus;

internal static class SelfTest
{
    private static void Assert(bool cond, string msg)
    {
        if (!cond) throw new Exception("ASSERT FAILED: " + msg);
    }

    private static int Main()
    {
        ServicePointManager.SecurityProtocol = SecurityProtocolType.Tls12;
        string tempDir = Path.Combine(Path.GetTempPath(), "dls-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(tempDir);

        try
        {
            TestMultiAccountVault(tempDir);
            TestLyricsAndScheduler();
            TestConsoleUiFormatting();
            TestThemeAndBackgroundHelpers(tempDir);
            TestPlayHistoryLoggerAndFormatter(tempDir);
            TestIconAndTrayHelpers(tempDir);
            TestMultiAccountCmdMenuAsync(tempDir).GetAwaiter().GetResult();
            TestCmdLyricsMenuAsync(tempDir).GetAwaiter().GetResult();
            TestChatAndCmdChatAsync(tempDir).GetAwaiter().GetResult();
            TestDiscordStatusClientAsync(tempDir).GetAwaiter().GetResult();
            TestTranslatorClientAsync().GetAwaiter().GetResult();
            TestAuthGateAndBoot(tempDir);
            TestGuiBridgeServerAsync(tempDir).GetAwaiter().GetResult();
            TestChatRolesAndModerationAsync(tempDir).GetAwaiter().GetResult();
            TestDiscordClonerAsync(tempDir).GetAwaiter().GetResult();
            TestGameDetectorPackageAndMonitorAsync(tempDir).GetAwaiter().GetResult();
            TestScreenRecorderCmd(tempDir);
            TestAudioAiAndDeepResearchAsync(tempDir).GetAwaiter().GetResult();
            Console.WriteLine("ALL_TESTS_PASSED");
            return 0;
        }
        finally
        {
            try { Directory.Delete(tempDir, true); } catch { }
        }
    }

    private static void TestMultiAccountVault(string baseDir)
    {
        string dir = Path.Combine(baseDir, "vault");
        Directory.CreateDirectory(dir);
        TokenVault.OverrideDirectoryForTests(dir);

        string legacyPath = Path.Combine(dir, "config.json");
        File.WriteAllText(legacyPath, "{\"userToken\":\"OLD_PLAINTEXT_TOKEN_1234567890\"}");

        string tokA = "fake.token.conta.principal.aaaaaaaaaaaa11111";
        string tokB = "fake.token.conta.secundaria.bbbbbbbbbbbb22222";

        TokenVault.SaveAccount("Principal", tokA, "usuario_a");
        TokenVault.SaveAccount("Alt", tokB, "usuario_b");

        Assert(File.Exists(TokenVault.VaultFile), "accounts.dat must exist");
        Assert(File.Exists(TokenVault.VaultKeyFile), "vault.key master secret must exist");
        Assert(!File.Exists(legacyPath), "Legacy plaintext config.json must be securely deleted");

        string diskRaw = File.ReadAllText(TokenVault.VaultFile, Encoding.UTF8);
        Assert(!diskRaw.Contains(tokA) && !diskRaw.Contains(tokB), "Plaintext tokens must NEVER appear on disk");
        Assert(diskRaw.Contains("\"mode\":\"dpapi-aes-hmac\""), "Vault v4 must persist dpapi-aes-hmac mode");

        // Control char injection in token must be rejected
        bool ctlRejected = false;
        try { TokenVault.SaveAccount("BadCtl", "tok\r\ninjected", "bad"); }
        catch (ArgumentException) { ctlRejected = true; }
        Assert(ctlRejected, "Control characters in token/name must be rejected");

        // SecretSanitizer must redact Discord tokens and Bearer headers before logging
        string mfaSample = "Falha HTTP Authorization Bearer mysecret123 e token mfa.AbCdEfGhIjKlMnOpQrStUvWxYz12345";
        string redacted = SecretSanitizer.Redact(mfaSample);
        Assert(!redacted.Contains("mysecret123") && !redacted.Contains("mfa.AbCdEfGhIjKlMnOpQrStUvWxYz12345"),
            "SecretSanitizer must mask Bearer and mfa tokens: " + redacted);
        string discordShapeTok = "MTIzNDU2Nzg5MDEyMzQ1Njc4.GbCdEf.GhIjKlMnOpQrStUvWxYz123456";
        ErrorLogger.LogError("SecTest", "Header Authorization: Bearer tok_test_secret_987", new Exception("leak " + tokB + " " + discordShapeTok));
        string errDisk = File.ReadAllText(ErrorLogger.LogFilePath, Encoding.UTF8);
        Assert(!errDisk.Contains("tok_test_secret_987") && !errDisk.Contains(tokB) && !errDisk.Contains(discordShapeTok),
            "ErrorLogger must never persist raw tokens");

        // Legacy v3 record auto-upgrades transparently to v4 on LoginAccount
        byte[] legV3Bytes = System.Security.Cryptography.ProtectedData.Protect(
            Encoding.UTF8.GetBytes("legacy_v3_tok_999"),
            Encoding.UTF8.GetBytes("EchoStatus::Vault::v3::legacyv3"),
            System.Security.Cryptography.DataProtectionScope.CurrentUser);
        string vaultWithLegacy = diskRaw.TrimEnd('}') + ",\"legacyv3\":{\"name\":\"LegacyV3\",\"username\":\"leg\",\"mode\":\"dpapi\",\"blob\":\"" + Convert.ToBase64String(legV3Bytes) + "\"}}";
        var serV3 = new System.Web.Script.Serialization.JavaScriptSerializer();
        var v3Root = serV3.Deserialize<Dictionary<string, object>>(diskRaw);
        var v3Accs = (Dictionary<string, object>)v3Root["accounts"];
        v3Accs["legacyv3"] = new Dictionary<string, object>
        {
            { "name", "LegacyV3" },
            { "username", "leg" },
            { "mode", "dpapi" },
            { "blob", Convert.ToBase64String(legV3Bytes) },
            { "updatedAt", DateTime.UtcNow.ToString("o") }
        };
        File.WriteAllText(TokenVault.VaultFile, serV3.Serialize(v3Root), Encoding.UTF8);
        TokenVault.ClearMemorySession();
        AccountSummary legOk = TokenVault.LoginAccount("LegacyV3");
        Assert(legOk != null && TokenVault.GetLoadedToken() == "legacy_v3_tok_999", "Legacy v3 must still decrypt cleanly");
        Assert(File.ReadAllText(TokenVault.VaultFile, Encoding.UTF8).Contains("\"v\":4"), "Legacy v3 must auto-upgrade to v4");
        Assert(TokenVault.RemoveAccount("LegacyV3"), "Cleanup LegacyV3");

        // Tampered Vault v4 HMAC must throw CryptographicException
        var tamRoot = serV3.Deserialize<Dictionary<string, object>>(File.ReadAllText(TokenVault.VaultFile, Encoding.UTF8));
        var tamAccs = (Dictionary<string, object>)tamRoot["accounts"];
        var tamRec = (Dictionary<string, object>)tamAccs["alt"];
        byte[] tamRaw = Convert.FromBase64String((string)tamRec["blob"]);
        byte[] origPlainEnv = System.Security.Cryptography.ProtectedData.Unprotect(tamRaw, Encoding.UTF8.GetBytes("EchoStatus::Vault::v3::alt"), System.Security.Cryptography.DataProtectionScope.CurrentUser);
        origPlainEnv[20] ^= 0x55; // corrupt HMAC byte
        tamRec["blob"] = Convert.ToBase64String(System.Security.Cryptography.ProtectedData.Protect(origPlainEnv, Encoding.UTF8.GetBytes("EchoStatus::Vault::v3::alt"), System.Security.Cryptography.DataProtectionScope.CurrentUser));
        File.WriteAllText(TokenVault.VaultFile, serV3.Serialize(tamRoot), Encoding.UTF8);
        TokenVault.ClearMemorySession();
        bool hmacFailed = false;
        try { TokenVault.LoginAccount("Alt"); }
        catch (System.Security.Cryptography.CryptographicException) { hmacFailed = true; }
        Assert(hmacFailed, "Tampered HMAC on Vault v4 MUST reject decryption");
        TokenVault.SaveAccount("Alt", tokB, "usuario_b");

        var list = TokenVault.ListAccounts();
        Assert(list.Count == 2, "Expected 2 saved accounts");

        TokenVault.ClearMemorySession();
        AccountSummary loggedA = TokenVault.LoginAccount("principal"); // case-insensitive lookup
        Assert(loggedA != null && loggedA.Name == "Principal" && loggedA.Username == "usuario_a", "LoginAccount A mismatch");
        Assert(TokenVault.GetLoadedToken() == tokA, "Loaded token A mismatch");

        AccountSummary loggedB = TokenVault.LoginAccount("Alt");
        Assert(loggedB != null && loggedB.Name == "Alt" && loggedB.Username == "usuario_b", "LoginAccount B mismatch");
        Assert(TokenVault.GetLoadedToken() == tokB, "Loaded token B mismatch");

        Assert(TokenVault.RemoveAccount("Principal"), "RemoveAccount A failed");
        Assert(TokenVault.ListAccounts().Count == 1, "Expected 1 account left after removal");
        Assert(TokenVault.LoginAccount("Principal") == null, "Removed account must not exist");
        Assert(TokenVault.LoginAccount("Alt") != null, "Other account must remain intact");

        Console.WriteLine("[PASS] TestMultiAccountVault");
    }

    private static void TestLyricsAndScheduler()
    {
        string lrc = "[00:05.50] Segunda linha\n[00:01.00] Primeira linha\n[00:00.200] Intro";
        var lines = LyricsClient.ParseLrc(lrc);
        Assert(lines.Count == 3, "Expected 3 parsed LRC lines");
        Assert(lines[0].TimeMs == 200 && lines[0].Text == "Intro", "Line 0 mismatch");
        Assert(lines[1].TimeMs == 1000 && lines[1].Text == "Primeira linha", "Line 1 mismatch");
        Assert(lines[2].TimeMs == 5500 && lines[2].Text == "Segunda linha", "Line 2 mismatch");

        var fired = new List<string>();
        var sched = new LyricScheduler(new List<LyricLine>
        {
            new LyricLine { TimeMs = 100, Text = "A" },
            new LyricLine { TimeMs = 250, Text = "B" },
            new LyricLine { TimeMs = 2000, Text = "C" }
        }, delegate(LyricEvent ev)
        {
            lock (fired)
            {
                string prev = ev.Previous != null ? ev.Previous.Text : "-";
                string next = ev.Next != null ? ev.Next.Text : "-";
                fired.Add(prev + "|" + ev.Current.Text + "|" + next);
            }
        });

        sched.Start(120);
        Thread.Sleep(350);
        sched.Stop();

        lock (fired)
        {
            Assert(fired.Count == 2 && fired[0] == "-|A|B" && fired[1] == "A|B|C",
                "Scheduler did not fire expected LyricEvent window");
        }

        // Offset negativo adianta verso B (250 + (-150) = 100 <= 120), disparando B imediatamente
        var firedOffset = new List<string>();
        var schedAdv = new LyricScheduler(new List<LyricLine>
        {
            new LyricLine { TimeMs = 100, Text = "A" },
            new LyricLine { TimeMs = 250, Text = "B" },
            new LyricLine { TimeMs = 3000, Text = "C" }
        }, delegate(LyricEvent ev)
        {
            lock (firedOffset) { firedOffset.Add(ev.Current.Text); }
        }, -150);
        schedAdv.Start(120);
        Thread.Sleep(150);
        schedAdv.Stop();
        lock (firedOffset)
        {
            Assert(firedOffset.Count == 1 && firedOffset[0] == "B",
                "Negative LyricOffsetMs must advance firing to B immediately");
        }

        // Parse multi-tag e single-digit + normalizacao de titulo + texto simples auto-sincronizado
        var multi = LyricsClient.ParseLrc("[0:02.5] Abertura\n[00:10.00][00:45.00] Refrao Principal\n[00:00.00] 作词 : Autor");
        Assert(multi.Count == 3 && multi[0].Text == "Abertura" && multi[1].TimeMs == 10000 && multi[2].TimeMs == 45000,
            "Multi-tag / NetEase credit filter mismatch");

        string ct, ca;
        LyricsClient.NormalizeQuery("MC Hariel - Maca Verde (Lyric Video)", "MC Hariel - Topic", out ct, out ca);
        Assert(ct == "Maca Verde" && ca == "MC Hariel", "NormalizeQuery mismatch: " + ct + " / " + ca);

        // Pausas instrumentais em LRC e diretivas [intro:N] / [instrumental] / [sem-tempo]
        var instrParsed = LyricsClient.ParseLrc("[00:05.00] Primeiro verso\n[00:15.00]\n[00:30.00] [instrumental]\n[00:45.00] Segundo verso");
        Assert(instrParsed.Count == 4 && LyricsClient.IsInstrumentalText(instrParsed[1].Text) && LyricsClient.IsInstrumentalText(instrParsed[2].Text),
            "ParseLrc must preserve instrumental breaks cleanly");

        var introEst = LyricsClient.EstimateTimedLyricsFromPlain("[intro:25]\nVerso A\n[instrumental]\nVerso B", 80000);
        Assert(introEst.Count == 3 && introEst[0].TimeMs == 25000 && introEst[0].Text == "Verso A" && LyricsClient.IsInstrumentalText(introEst[1].Text) && introEst[2].Text == "Verso B",
            "EstimateTimedLyricsFromPlain must honor [intro:25] and [instrumental]");

        var staticEst = LyricsClient.EstimateTimedLyricsFromPlain("[sem-tempo]\nVerso 1\nVerso 2", 60000);
        Assert(staticEst.Count == 1 && staticEst[0].TimeMs == 0 && LyricsClient.IsInstrumentalText(staticEst[0].Text),
            "EstimateTimedLyricsFromPlain [sem-tempo] must stay single static entry");

        var plainEst = LyricsClient.EstimateTimedLyricsFromPlain("[Intro]\nPrimeiro verso\nSegundo verso\nTerceiro verso", 60000);
        Assert(plainEst.Count == 3 && plainEst[0].Text == "Primeiro verso" && plainEst[1].TimeMs > plainEst[0].TimeMs && plainEst[2].TimeMs > plainEst[1].TimeMs,
            "Plain-text auto-timing mismatch");

        TestMultiProviderFallbackAsync().GetAwaiter().GetResult();
        Console.WriteLine("[PASS] TestLyricsAndScheduler");
    }

    private static async Task TestMultiProviderFallbackAsync()
    {
        var mockApi = new TcpListener(IPAddress.Loopback, 0);
        mockApi.Start();
        int port = ((IPEndPoint)mockApi.LocalEndpoint).Port;
        bool stop = false;
        Task loop = Task.Run(async delegate
        {
            while (!stop)
            {
                try
                {
                    using (var client = await mockApi.AcceptTcpClientAsync())
                    using (var stream = client.GetStream())
                    {
                        byte[] buf = new byte[4096];
                        int n = await stream.ReadAsync(buf, 0, buf.Length);
                        string req = Encoding.ASCII.GetString(buf, 0, Math.Max(0, n));
                        string firstLine = req.Split('\r')[0];
                        int statusCode = 404;
                        string jsonBody = "{\"error\":\"not found\"}";

                        if (firstLine.Contains("/kugou/search"))
                        {
                            statusCode = 200;
                            jsonBody = "{\"candidates\":[{\"id\":\"k1\",\"accesskey\":\"acc1\",\"duration\":120000,\"song\":\"Maca Verde\",\"singer\":\"MC Hariel\"}]}";
                        }
                        else if (firstLine.Contains("/kugou/download"))
                        {
                            statusCode = 200;
                            string b64 = Convert.ToBase64String(Encoding.UTF8.GetBytes("[00:05.00] Verso Kugou 1\n[00:10.00] Verso Kugou 2\n[00:15.00] Verso Kugou 3"));
                            jsonBody = "{\"content\":\"" + b64 + "\"}";
                        }
                        else if (firstLine.Contains("/ovh/"))
                        {
                            statusCode = 200;
                            jsonBody = "{\"lyrics\":\"Primeira frase ovh\\nSegunda frase ovh\\nTerceira frase ovh\"}";
                        }
                        else if (firstLine.Contains("/letras/sug/"))
                        {
                            statusCode = 200;
                            if (firstLine.Contains("Bloqueada"))
                            {
                                jsonBody = "LetrasSug({\"response\":{\"docs\":[{\"dns\":\"zeus\",\"url\":\"bloqueada\",\"txt\":\"Faixa Bloqueada\",\"art\":\"Zeus\"}]}})";
                            }
                            else
                            {
                                jsonBody = "LetrasSug({\"response\":{\"docs\":[{\"dns\":\"zeus\",\"url\":\"natal-sozinho\",\"txt\":\"Natal Sozinho\",\"art\":\"Zeus\"}]}})";
                            }
                        }
                        else if (firstLine.Contains("/letras/web/zeus/natal-sozinho/"))
                        {
                            statusCode = 200;
                            jsonBody = "<div class=\"lyric-original\"><p>Natal sozinho esperando amanhecer<br/>No ritmo lento do beat ate o dia nascer</p></div>";
                        }
                        else if (firstLine.Contains("/letras/web/zeus/bloqueada/"))
                        {
                            statusCode = 403;
                            jsonBody = "<html><body>Access Denied</body></html>";
                        }

                        byte[] payload = Encoding.UTF8.GetBytes(jsonBody);
                        byte[] hdr = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 " + statusCode + (statusCode == 200 ? " OK" : statusCode == 403 ? " Forbidden" : " Not Found") +
                            "\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(hdr, 0, hdr.Length);
                        await stream.WriteAsync(payload, 0, payload.Length);
                    }
                }
                catch
                {
                    if (stop) break;
                }
            }
        });

        try
        {
            string baseMock = "http://127.0.0.1:" + port;
            using (var http = new HttpClient())
            {
                // 1. LRCLIB 404 -> KuGou Synced fallback
                var lcKugou = new LyricsClient(http, baseMock + "/lrclib", baseMock + "/kugou", baseMock + "/netease", baseMock + "/ovh");
                LyricFetchResult resKg = await lcKugou.GetLyricsDetailedAsync("kugou-test", "Maca Verde", "MC Hariel", "", 120000);
                Assert(resKg != null && resKg.SourceLabel == "KuGou" && resKg.Lines.Count == 3 && resKg.IsSynced,
                    "Expected KuGou fallback when LRCLIB returns 404");

                // 2. Tudo 404 exceto Lyrics.ovh texto simples -> auto-sync fallback
                var lcOvh = new LyricsClient(http, baseMock + "/lrclib", baseMock + "/none", baseMock + "/netease", baseMock + "/ovh");
                LyricFetchResult resOvh = await lcOvh.GetLyricsDetailedAsync("ovh-test", "Sem LRC", "Artista", "", 90000);
                Assert(resOvh != null && resOvh.IsAutoEstimated && resOvh.Lines.Count == 3 && resOvh.Lines[0].Text == "Primeira frase ovh",
                    "Expected Lyrics.ovh plain-text auto-sync fallback");

                // 3. Letras.mus.br busca Solr + extracao HTML 200 OK
                var lcLetras = new LyricsClient(http, baseMock + "/none", baseMock + "/none", baseMock + "/none", baseMock + "/none", baseMock + "/letras/sug", baseMock + "/letras/web");
                LyricFetchResult resLetras = await lcLetras.GetLyricsDetailedAsync("letras-test", "Natal Sozinho", "Zeus", "", 120000);
                Assert(resLetras != null && resLetras.IsAutoEstimated && resLetras.SourceLabel == "Letras.mus.br (Auto-Sync)" && resLetras.Lines.Exists(delegate(LyricLine l) { return l.Text.Contains("Natal sozinho esperando amanhecer"); }),
                    "Expected Letras.mus.br HTML extraction fallback, got: " + (resLetras != null ? resLetras.SourceLabel : "null"));

                // 4. Letras.mus.br quando site bloqueia (403) ainda devolve ExternalUrl na busca para abrir no navegador
                var candBlocked = await lcLetras.SearchCandidatesAsync("Faixa Bloqueada", "Zeus", 0);
                Assert(candBlocked.Exists(delegate(LyricSearchCandidate c)
                {
                    return c.Source == "Letras.mus.br (Site)" && c.ExternalUrl == baseMock + "/letras/web/zeus/bloqueada/";
                }), "Expected Letras.mus.br 403 fallback candidate with ExternalUrl");
            }
        }
        finally
        {
            stop = true;
            try { mockApi.Stop(); } catch { }
            try { Task.WhenAny(loop, Task.Delay(300)).Wait(400); } catch { }
        }
    }

    private static void TestConsoleUiFormatting()
    {
        Assert(ConsoleUi.FormatTime(0) == "00:00", "FormatTime 0 mismatch");
        Assert(ConsoleUi.FormatTime(125000) == "02:05", "FormatTime 125s mismatch");
        string barHalf = ConsoleUi.BuildProgressBar(5000, 10000, 10);
        Assert(barHalf == "█████░░░░░", "ProgressBar 50% mismatch: " + barHalf);
        string safe = ConsoleUi.Truncate("🎵 Musica Longa Demais Para Caber", 18);
        Assert(safe.Length <= 18 && safe.StartsWith("♪"), "Surrogate-safe Truncate mismatch: " + safe);

        int[] widths = new[] { 60, 74, 90, 110 };
        foreach (int w in widths)
        {
            int inner = w - 2;
            string pfx, bar, sfx;
            int pad;
            ConsoleUi.ComputeProgressParts(inner, Math.Max(8, inner - 36), 58000, 110000, 53, out pfx, out bar, out sfx, out pad);
            Assert(pfx.Length + bar.Length + sfx.Length + pad == inner && pad >= 1,
                "Tempo progress row must fit cleanly inside inner width " + inner);

            ConsoleUi.ComputeProgressParts(inner, Math.Max(8, inner - 36), 6000000, 6500000, 92, out pfx, out bar, out sfx, out pad);
            Assert(pfx.Length + bar.Length + sfx.Length + pad == inner && pad >= 1,
                "Long >=100min Tempo row must fit cleanly inside inner width " + inner);
        }

        Assert(ConsoleUi.ComputeBoxWidthForConsole(45) == 43, "Narrow console width must not exceed window width");
        Assert(ConsoleUi.ComputeBoxWidthForConsole(80) == 78, "Standard 80-col console width mismatch");
        Assert(ConsoleUi.ComputeBoxWidthForConsole(180) == 88, "Maximized console width must clamp to 88");
        Assert(ConsoleUi.ComputeBoxWidthForConsole(0) == 78, "Zero console width fallback mismatch");

        ConsoleUi.Initialize(true);
        ConsoleUi.PrintAccountMenu(new List<AccountSummary>
        {
            new AccountSummary { Name = "principal", Username = "tester" }
        });
        ConsoleUi.Log("Log test in plain mode");
        Console.WriteLine("[PASS] TestConsoleUiFormatting");
    }

    private static void TestThemeAndBackgroundHelpers(string baseDir)
    {
        string dir = Path.Combine(baseDir, "theme");
        Directory.CreateDirectory(dir);
        TokenVault.OverrideDirectoryForTests(dir);

        string norm;
        RgbColor col;
        Assert(ThemeManager.TryParseHex("#5865f2", out norm, out col) && norm == "#5865F2" && col.R == 88 && col.G == 101 && col.B == 242, "Hex parse 6-digit failed");
        Assert(ThemeManager.TryParseHex("0fa", out norm, out col) && norm == "#00FFAA", "Hex parse 3-digit failed");
        Assert(!ThemeManager.TryParseHex("#ZZZZZZ", out norm, out col), "Invalid hex should fail");

        RgbColor red = ThemeManager.FromHsv(0, 1.0, 1.0);
        Assert(red.R == 255 && red.G == 0 && red.B == 0, "HSV red mismatch");

        // Test 1: custom colors & RGB persistence
        var themeInputs = new Queue<string>(new[]
        {
            "2",
            "5", "#FF5500",
            "6", "#112233",
            "7", "#0B0D14",
            "9",
            "0"
        });
        CmdSetup.RunThemeMenu(delegate { return themeInputs.Dequeue(); });
        Assert(themeInputs.Count == 0, "Expected all theme menu inputs consumed");

        ThemeManager.Load();
        var loaded = ThemeManager.Current;
        Assert(loaded.AccentHex == "#FF5500", "AccentHex persistence mismatch: " + loaded.AccentHex);
        Assert(loaded.CaptionHex == "#112233", "CaptionHex persistence mismatch: " + loaded.CaptionHex);
        Assert(loaded.BackgroundHex == "#0B0D14", "BackgroundHex persistence mismatch: " + loaded.BackgroundHex);
        Assert(loaded.RgbMode, "RgbMode persistence mismatch");

        // Test 2: AutoPause (#11=15), Stealth (#12), toggle PlayCounter (#13), AutoTranslateLyrics (#16), EcoMode (#18), LyricOffsetMs (#19=450) and verify preset switch preserves all
        var dcInputs = new Queue<string>(new[] { "11", "15", "12", "13", "16", "18", "19", "450", "1", "0" });
        CmdSetup.RunThemeMenu(delegate { return dcInputs.Dequeue(); });
        Assert(dcInputs.Count == 0, "Expected all config inputs consumed");
        ThemeManager.Load();
        loaded = ThemeManager.Current;
        Assert(loaded.AutoPauseMinutes == 15, "AutoPauseMinutes mismatch: " + loaded.AutoPauseMinutes);
        Assert(loaded.StealthMode, "StealthMode should be enabled");
        Assert(!loaded.PlayCounterInStatus, "PlayCounterInStatus should be toggled off");
        Assert(loaded.AutoTranslateLyrics, "AutoTranslateLyrics should be enabled and preserved across preset switch");
        Assert(loaded.EcoMode, "EcoMode should be enabled and preserved across preset switch");
        Assert(loaded.LyricOffsetMs == 450, "LyricOffsetMs mismatch: " + loaded.LyricOffsetMs);
        Assert(loaded.TimezoneInStatus && loaded.VisualizerInStatus, "Timezone and Visualizer should remain enabled");
        Assert(loaded.PresetName == "Discord Dark", "PresetName mismatch after final preset switch");
        ThemeManager.UpdateAndSave(delegate(ThemeConfig c)
        {
            c.StealthMode = false;
            c.AutoPauseMinutes = 0;
            c.PlayCounterInStatus = true;
            c.AutoTranslateLyrics = false;
            c.EcoMode = false;
            c.LyricOffsetMs = 0;
        });

        // Test Windows Terminal JSON comment stripping + apply/remove background image
        string fakeWt = Path.Combine(dir, "wt-settings.json");
        string fakeImg = Path.Combine(dir, "wallpaper.png");
        File.WriteAllBytes(fakeImg, new byte[] { 137, 80, 78, 71 });
        File.WriteAllText(fakeWt, "// comentario\n{\n  \"profiles\": {\n    \"defaults\": {\n      \"font\": { \"face\": \"Cascadia Mono\" },\n    },\n  },\n}");

        string backup = BackgroundImageHelper.ApplyBackgroundImage(fakeWt, fakeImg, 0.3);
        Assert(File.Exists(backup), "Backup file must be created");
        string wtAfter = File.ReadAllText(fakeWt, Encoding.UTF8);
        Assert(wtAfter.Contains("wallpaper.png") && wtAfter.Contains("backgroundImageOpacity"), "Background image not written to settings.json");
        Assert(BackgroundImageHelper.RemoveBackgroundImage(fakeWt), "RemoveBackgroundImage should return true");
        string wtRemoved = File.ReadAllText(fakeWt, Encoding.UTF8);
        Assert(!wtRemoved.Contains("backgroundImage"), "backgroundImage should be removed");

        // Test Windows Startup toggle [17] using isolated temp store inside sandbox
        string startupTestFile = Path.Combine(dir, "startup-test.txt");
        StartupManager.OverrideStoreFileForTests(startupTestFile);
        try
        {
            Assert(!StartupManager.IsStartupEnabled(), "Test startup key should start disabled");
            Assert(StartupManager.BuildStartupCommand().Contains("--background"), "Startup command must pass --background");

            var startupInputs = new Queue<string>(new[] { "17", "0" });
            CmdSetup.RunThemeMenu(delegate { return startupInputs.Dequeue(); });
            Assert(startupInputs.Count == 0 && StartupManager.IsStartupEnabled(), "Option [17] must enable startup key");

            var startupOffInputs = new Queue<string>(new[] { "17", "0" });
            CmdSetup.RunThemeMenu(delegate { return startupOffInputs.Dequeue(); });
            Assert(startupOffInputs.Count == 0 && !StartupManager.IsStartupEnabled(), "Option [17] toggle must disable startup key");

            // Test Desktop Startup priority and legacy --background -> --startup migration
            string desktopAppDir = Path.Combine(dir, "EchoStatusDesktop");
            Directory.CreateDirectory(desktopAppDir);
            string fakeDesktopExe = Path.Combine(desktopAppDir, "EchoStatus.exe");
            File.WriteAllBytes(fakeDesktopExe, new byte[] { 0x4D, 0x5A });
            StartupManager.OverrideDesktopExecutableForTests(fakeDesktopExe);

            string desktopCmd = StartupManager.BuildStartupCommand();
            Assert(desktopCmd.Contains(fakeDesktopExe) && desktopCmd.Contains("--startup") && !desktopCmd.Contains("--background"),
                "Startup command must prefer EchoStatus Desktop (--startup) instead of CMD/Bg: " + desktopCmd);

            File.WriteAllText(startupTestFile, "\"C:\\legacy\\EchoStatusBg.exe\" --background", Encoding.UTF8);
            Assert(StartupManager.MigrateLegacyBackgroundStartupIfNeeded(),
                "Legacy EchoStatusBg.exe --background entry must migrate automatically to Desktop");
            string migratedCmd = File.ReadAllText(startupTestFile, Encoding.UTF8);
            Assert(migratedCmd.Contains("EchoStatus.exe") && migratedCmd.Contains("--startup") && !migratedCmd.Contains("EchoStatusBg.exe"),
                "Migrated startup entry must point to Desktop exe: " + migratedCmd);
            Assert(StartupManager.IsStartupEnabled(), "Desktop --startup entry must report Startup enabled");
        }
        finally
        {
            StartupManager.OverrideDesktopExecutableForTests(null);
            StartupManager.OverrideStoreFileForTests(null);
        }

        Console.WriteLine("[PASS] TestThemeAndBackgroundHelpers");
    }

    private static void TestPlayHistoryLoggerAndFormatter(string baseDir)
    {
        string dir = Path.Combine(baseDir, "extras");
        Directory.CreateDirectory(dir);
        TokenVault.OverrideDirectoryForTests(dir);
        PlayHistory.ResetCacheForTests();

        Assert(PlayHistory.RecordPlay("track::1") == 1, "First play should be 1");
        Assert(PlayHistory.RecordPlay("track::1") == 2, "Second play should be 2");
        PlayHistory.ResetCacheForTests();
        Assert(PlayHistory.GetCount("track::1") == 2, "Persisted play count mismatch");

        // Filtro SMTC: bloqueia TikTok, YouTube e videos de navegador; permite apps de musica
        Assert(MediaSessionFilter.IsIgnoredNonMusic("chrome.exe", "(1) TikTok - Make Your Day", "", "", false),
            "TikTok tab in Chrome must be ignored");
        Assert(MediaSessionFilter.IsIgnoredNonMusic("msedge.exe", "This account is private. Follow this account...", "", "", false),
            "TikTok private account screen must be ignored");
        Assert(MediaSessionFilter.IsIgnoredNonMusic("opera.exe", "Video Aleatorio - YouTube", "Canal Qualquer", "", false),
            "YouTube video in Opera must be ignored");
        Assert(MediaSessionFilter.IsIgnoredNonMusic("Spotify.exe", "Natal Sozinho", "Zeus", "", true),
            "Video playback type must be ignored");
        Assert(!MediaSessionFilter.IsIgnoredNonMusic("Spotify.exe", "Natal Sozinho", "Zeus", "Single", false),
            "Spotify track must NOT be ignored");
        Assert(!MediaSessionFilter.IsIgnoredNonMusic("chrome.exe", "Blinding Lights", "The Weeknd", "YouTube Music", false),
            "YouTube Music metadata on browser must be allowed");
        Assert(PlayHistory.RecordPlayWithMeta("(1)tiktok---make-your-day::", "(1) TikTok - Make Your Day", "TikTok") == 0,
            "RecordPlayWithMeta must ignore TikTok metadata");

        // Purga automatica de poluicao salva + humanizacao de slugs + remocao individual
        File.WriteAllText(PlayHistory.HistoryFilePath,
            "{\"tiktok---make-your-day::\":111,\"natal-sozinho::zeus\":5,\"track::1\":2}", Encoding.UTF8);
        PlayHistory.ResetCacheForTests();
        var cleanedCounts = PlayHistory.GetAllCounts();
        Assert(!cleanedCounts.ContainsKey("tiktok---make-your-day::") && cleanedCounts.ContainsKey("natal-sozinho::zeus"),
            "EnsureLoaded must purge persisted TikTok junk");
        var cleanedWrapped = PlayHistory.GetWrappedSummary();
        Assert(cleanedWrapped.TopTracks.Exists(delegate(WrappedTrackStat t)
        {
            return t.TrackId == "natal-sozinho::zeus" && t.TrackName == "Natal Sozinho" && t.ArtistName == "Zeus";
        }), "Legacy track slug should humanize cleanly in Wrapped TopTracks");
        Assert(MediaSessionFilter.IsIgnoredNonMusic("308046B0AF4A39CB", "Qualquer Video Sem Sufixo", "Canal YT", "", false, 60000),
            "Firefox desktop AUMID without music metadata must be ignored");
        Assert(MediaSessionFilter.IsIgnoredNonMusic("custom_app", "Stream Longa", "Streamer", "", false, 15 * 60 * 1000),
            "Non-music session longer than 12 minutes must be ignored");
        Assert(MediaSessionFilter.IsIgnoredStoredTrack("um-gringo::nuuhfps", "UM GRINGO OFERECEU 1000 R$ POR UMA ANALISE", "Nuuhfps", 50 * 60 * 1000, 1),
            "Long single-play YouTube video must be flagged as stored junk");
        Assert(MediaSessionFilter.IsIgnoredStoredTrack("eles-querem::kleberiano", "ELES QUEREM A MINHA ESPOSA! - Fears to Fathom", "Kleberiano Games", 14 * 60 * 1000, 1),
            "Gameplay Fears to Fathom YouTube video must be flagged as stored junk");
        Assert(!MediaSessionFilter.IsIgnoredStoredTrack("stress-relief::late-night-drive-home", "Stress Relief", "late night drive home", 10 * 60 * 1000, 36),
            "Real multi-play music must never be flagged as stored junk");
        Assert(PlayHistory.RemoveTrack("natal-sozinho::zeus"), "RemoveTrack should delete requested entry");
        Assert(!PlayHistory.GetAllCounts().ContainsKey("natal-sozinho::zeus"), "Removed track must not remain in counts");

        // Echo Wrapped metrics (listening ms + game ms + metadata + wrapped_stats.json persistence + RemoveArtist)
        PlayHistory.AddListeningTimeMs("wrapped::1", "Blinding Lights", "The Weeknd", 5000);
        PlayHistory.AddListeningTimeMs("wrapped::2", "CanalVideo", "CanalTeste", 9000);
        PlayHistory.AddGameTimeMs("Counter-Strike 2", 4000);
        PlayHistory.RecordPlayWithMeta("wrapped::1", "Blinding Lights", "The Weeknd");
        PlayHistory.ResetCacheForTests();
        int remArt = PlayHistory.RemoveArtist("CanalTeste");
        Assert(remArt == 1, "RemoveArtist should remove all tracks by target channel/artist");
        var wrapped = PlayHistory.GetWrappedSummary();
        Assert(!wrapped.TopArtists.Exists(delegate(WrappedArtistStat a) { return a.ArtistName == "CanalTeste"; }),
            "Removed artist must disappear from Wrapped TopArtists");
        Assert(wrapped.TotalPlays >= 3 && wrapped.TotalListeningMs >= 5000 && wrapped.TotalGameMs >= 4000,
            "Wrapped totals mismatch: plays=" + wrapped.TotalPlays + " listenMs=" + wrapped.TotalListeningMs + " gameMs=" + wrapped.TotalGameMs);
        Assert(wrapped.TopTracks.Exists(delegate(WrappedTrackStat t) { return t.TrackName == "Blinding Lights" && t.ListenedMs >= 5000; }),
            "Wrapped TopTracks must persist metadata & listening ms");
        Assert(wrapped.TopArtists.Exists(delegate(WrappedArtistStat a) { return a.ArtistName == "The Weeknd" && a.ListenedMs >= 5000; }),
            "Wrapped TopArtists must aggregate artist stats");
        Assert(wrapped.TopGames.Exists(delegate(WrappedGameStat g) { return g.GameName == "Counter-Strike 2" && g.PlayedMs >= 4000; }),
            "Wrapped TopGames must persist detected game ms");

        ErrorLogger.LogError("UnitTest", "Simulated network timeout", new Exception("timed out"));
        Assert(File.Exists(ErrorLogger.LogFilePath), "errors.log was not created");
        string errContent = File.ReadAllText(ErrorLogger.LogFilePath, Encoding.UTF8);
        Assert(errContent.Contains("Simulated network timeout"), "errors.log missing message");

        var cfg = ThemeManager.CreatePreset("discord");
        string formatted = StatusFormatter.FormatDiscordStatus("Verso de teste", 7, 0, cfg);
        Assert(formatted.Contains("ılıll ") && formatted.Contains("[7x]") && formatted.Contains("UTC"), "Formatted status missing extras: " + formatted);
        Assert(formatted.Length <= 128, "Formatted status exceeded 128 chars");

        string longLyric = new string('A', 200);
        string clamped = StatusFormatter.FormatDiscordStatus(longLyric, 99, 1, cfg);
        Assert(clamped.Length <= 128, "Long status exceeded 128 chars: " + clamped.Length);
        Assert(ChangelogData.Entries.Length >= 4, "Changelog entries missing");

        Console.WriteLine("[PASS] TestPlayHistoryLoggerAndFormatter");
    }

    private static void TestIconAndTrayHelpers(string baseDir)
    {
        using (var bmp = IconFactory.RenderBadgeBitmap(32))
        {
            Assert(bmp.Width == 32 && bmp.Height == 32, "Badge bitmap size mismatch");
        }
        using (var icon = IconFactory.CreateTrayIcon(32))
        {
            Assert(icon != null && icon.Width == 32 && icon.Height == 32, "Tray icon creation failed");
        }

        string testIco = Path.Combine(baseDir, "test.ico");
        IconFactory.WriteMultiSizeIco(testIco);
        byte[] icoBytes = File.ReadAllBytes(testIco);
        Assert(icoBytes.Length > 1000 && icoBytes[0] == 0 && icoBytes[1] == 0 && icoBytes[2] == 1 && icoBytes[3] == 0,
            "Invalid ICO header");

        Assert(BackgroundLauncher.BuildBackgroundArgs("principal") == "--background --from-handoff --account \"principal\"",
            "BuildBackgroundArgs mismatch");
        Assert(BackgroundLauncher.BuildBackgroundArgs(null) == "--background --from-handoff",
            "BuildBackgroundArgs null mismatch");
        Assert(BackgroundLauncher.BuildForegroundArgs("principal") == "--from-handoff --account \"principal\"",
            "BuildForegroundArgs mismatch");
        Assert(BackgroundLauncher.BuildForegroundArgs(null) == "--from-handoff",
            "BuildForegroundArgs null mismatch");

        ConsoleUi.UpdateState(delegate(DashboardState s)
        {
            s.AccountName = "principal";
            s.TrackName = "Test Track";
            s.ArtistName = "Test Artist";
            s.CurrentLyric = "Test Lyric";
            s.IsPlaying = true;
        });
        var snap = ConsoleUi.GetTraySnapshot();
        Assert(snap.AccountLabel == "principal" && snap.TrackLabel.Contains("Test Track") && snap.LyricLabel.Contains("Test Lyric"),
            "GetTraySnapshot mismatch");

        Console.WriteLine("[PASS] TestIconAndTrayHelpers");
    }

    private static async Task TestMultiAccountCmdMenuAsync(string baseDir)
    {
        string dir = Path.Combine(baseDir, "menu");
        Directory.CreateDirectory(dir);
        TokenVault.OverrideDirectoryForTests(dir);

        var mockDiscord = new TcpListener(IPAddress.Loopback, 0);
        mockDiscord.Start();
        int mockPort = ((IPEndPoint)mockDiscord.LocalEndpoint).Port;
        bool stopServer = false;

        Task mockLoop = Task.Run(async delegate
        {
            while (!stopServer)
            {
                try
                {
                    using (var client = await mockDiscord.AcceptTcpClientAsync())
                    using (var stream = client.GetStream())
                    {
                        byte[] buf = new byte[2048];
                        int n = await stream.ReadAsync(buf, 0, buf.Length);
                        string reqText = Encoding.ASCII.GetString(buf, 0, n);
                        string user = reqText.Contains("token.conta.two") ? "user_two" : "user_one";
                        string jsonBody = "{\"username\":\"" + user + "\"}";
                        byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);
                        string resp = string.Format(
                            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: {0}\r\nConnection: close\r\n\r\n{1}",
                            bodyBytes.Length, jsonBody);
                        byte[] respBytes = Encoding.ASCII.GetBytes(resp);
                        await stream.WriteAsync(respBytes, 0, respBytes.Length);
                    }
                }
                catch
                {
                    break;
                }
            }
        });

        string tok1 = "valid.mock.discord.token.conta.one.11111111";
        string tok2 = "valid.mock.discord.token.conta.two.22222222";
        string meUrl = string.Format("http://127.0.0.1:{0}/api/v9/users/@me", mockPort);

        using (var http = new HttpClient())
        {
            // 1. Register conta1
            var reg1Inputs = new Queue<string>(new[] { "2", "conta1", tok1 });
            SetupResult r1 = await CmdSetup.RunMenuAsync(http, meUrl, delegate { return reg1Inputs.Dequeue(); });
            Assert(r1 != null && r1.AccountName == "conta1" && r1.Username == "user_one", "Register conta1 failed");

            // 2. Register conta2
            var reg2Inputs = new Queue<string>(new[] { "2", "conta2", tok2 });
            SetupResult r2 = await CmdSetup.RunMenuAsync(http, meUrl, delegate { return reg2Inputs.Dequeue(); });
            Assert(r2 != null && r2.AccountName == "conta2" && r2.Username == "user_two", "Register conta2 failed");

            // 2b. Attempt duplicate Register with name "conta1" -> blocked! Then view [5] Changelog, then Login into "conta1"
            TokenVault.ClearMemorySession();
            var dupAndLoginInputs = new Queue<string>(new[] { "2", "conta1", "5", "", "1", "conta1" });
            SetupResult l1 = await CmdSetup.RunMenuAsync(http, meUrl, delegate { return dupAndLoginInputs.Dequeue(); });
            Assert(l1 != null && l1.AccountName == "conta1" && l1.Token == tok1, "Duplicate block + changelog + login failed");
            Assert(TokenVault.ListAccounts().Count == 2, "Duplicate registration must not overwrite or create extra account");

            // 4. Remove conta2 and press 0 -> exits directly without prompt
            var removeAndExitInputs = new Queue<string>(new[] { "3", "conta2", "0" });
            SetupResult exitRes = await CmdSetup.RunMenuAsync(
                http,
                meUrl,
                delegate { return removeAndExitInputs.Dequeue(); });
            Assert(exitRes == null && removeAndExitInputs.Count == 0,
                "Removing conta2 and pressing 0 must exit directly without prompting");
            Assert(TokenVault.ListAccounts().Count == 1, "conta2 should have been removed");
            Assert(TokenVault.GetLastUsedAccountName() == "conta1", "LastUsedAccountName mismatch");

            // 4b. With only 1 saved account, [1] Login must enter directly without prompting account name
            TokenVault.ClearMemorySession();
            var singleLoginInputs = new Queue<string>(new[] { "1" });
            SetupResult lSingle = await CmdSetup.RunMenuAsync(http, meUrl, delegate { return singleLoginInputs.Dequeue(); });
            Assert(lSingle != null && lSingle.AccountName == "conta1" && lSingle.Token == tok1 && singleLoginInputs.Count == 0,
                "Single-account [1] Login must enter directly without prompting account name");
        }

        stopServer = true;
        try { mockDiscord.Stop(); } catch { }
        await mockLoop;
        Console.WriteLine("[PASS] TestMultiAccountCmdMenuAsync");
    }

    private static async Task TestDiscordStatusClientAsync(string baseDir)
    {
        string dir = Path.Combine(baseDir, "discord_client");
        Directory.CreateDirectory(dir);
        TokenVault.OverrideDirectoryForTests(dir);
        string tok = "valid.mock.discord.token.client.test.12345";
        TokenVault.SaveAccount("clienttest", tok, "client_user");

        var mockDiscord = new TcpListener(IPAddress.Loopback, 0);
        mockDiscord.Start();
        int mockPort = ((IPEndPoint)mockDiscord.LocalEndpoint).Port;
        bool stopServer = false;
        int patchCount = 0;
        bool simulate429Next = false;
        string mockCustomStatusText = "Jogando Ranked";
        var seenBodies = new List<string>();
        var seenHeaders = new List<string>();

        Task mockLoop = Task.Run(async delegate
        {
            while (!stopServer)
            {
                try
                {
                    using (var client = await mockDiscord.AcceptTcpClientAsync())
                    using (var stream = client.GetStream())
                    {
                        byte[] buf = new byte[4096];
                        var ms = new MemoryStream();
                        int headerEndByte = -1;
                        while (headerEndByte < 0)
                        {
                            int n = await stream.ReadAsync(buf, 0, buf.Length);
                            if (n <= 0) break;
                            ms.Write(buf, 0, n);
                            byte[] cur = ms.GetBuffer();
                            int len = (int)ms.Length;
                            for (int k = 0; k <= len - 4; k++)
                            {
                                if (cur[k] == 13 && cur[k + 1] == 10 && cur[k + 2] == 13 && cur[k + 3] == 10)
                                {
                                    headerEndByte = k;
                                    break;
                                }
                            }
                        }

                        int contentLen = 0;
                        if (headerEndByte >= 0)
                        {
                            string hdr = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEndByte);
                            foreach (string hline in hdr.Split(new[] { "\r\n" }, StringSplitOptions.None))
                            {
                                if (hline.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                {
                                    int.TryParse(hline.Substring(15).Trim(), out contentLen);
                                }
                            }
                            int bodyStart = headerEndByte + 4;
                            while ((int)ms.Length - bodyStart < contentLen)
                            {
                                int more = await stream.ReadAsync(buf, 0, buf.Length);
                                if (more <= 0) break;
                                ms.Write(buf, 0, more);
                            }
                        }
                        string reqText = Encoding.UTF8.GetString(ms.ToArray());
                        string jsonBody;
                        int statusCode = 200;
                        string reason = "OK";

                        if (reqText.StartsWith("GET ") && reqText.Contains("/users/@me/settings"))
                        {
                            if (mockCustomStatusText == null)
                            {
                                jsonBody = "{\"custom_status\":null}";
                            }
                            else
                            {
                                jsonBody = "{\"custom_status\":{\"text\":\"" + mockCustomStatusText + "\",\"emoji_name\":\"musical_note\",\"expires_at\":null}}";
                            }
                        }
                        else if (reqText.StartsWith("GET "))
                        {
                            jsonBody = "{\"username\":\"client_user\"}";
                        }
                        else
                        {
                            patchCount++;
                            lock (seenBodies) { seenBodies.Add(reqText); }
                            lock (seenHeaders) { seenHeaders.Add(reqText); }
                            if (simulate429Next)
                            {
                                simulate429Next = false;
                                statusCode = 429;
                                reason = "Too Many Requests";
                                jsonBody = "{\"retry_after\":0.20}";
                            }
                            else
                            {
                                if (reqText.Contains("\"custom_status\":null"))
                                {
                                    mockCustomStatusText = null;
                                }
                                else if (reqText.Contains("Linha de teste"))
                                {
                                    mockCustomStatusText = "Linha de teste";
                                }
                                else if (reqText.Contains("Musica A"))
                                {
                                    mockCustomStatusText = "Musica A";
                                }
                                jsonBody = "{}";
                            }
                        }

                        byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);
                        string resp = string.Format(
                            "HTTP/1.1 {0} {1}\r\nContent-Type: application/json\r\nContent-Length: {2}\r\nConnection: close\r\n\r\n{3}",
                            statusCode, reason, bodyBytes.Length, jsonBody);
                        byte[] respBytes = Encoding.UTF8.GetBytes(resp);
                        await stream.WriteAsync(respBytes, 0, respBytes.Length);
                    }
                }
                catch
                {
                    break;
                }
            }
        });

        string baseUrl = string.Format("http://127.0.0.1:{0}", mockPort);
        using (var http = new HttpClient())
        {
            var client = new DiscordStatusClient(http, baseUrl + "/api/v9/users/@me/settings", baseUrl + "/api/v9/users/@me");
            string me = await client.VerifyCurrentUserAsync();
            Assert(me == "client_user", "VerifyCurrentUserAsync mismatch: " + me);

            string existing = await client.CheckExistingCustomStatusAsync();
            Assert(existing == "Jogando Ranked", "CheckExistingCustomStatusAsync mismatch: " + existing);

            // Antes de EchoStatus escrever qualquer status, ClearCustomStatusImmediateAsync NAO deve enviar PATCH
            await client.ClearCustomStatusImmediateAsync();
            Assert(patchCount == 0, "ClearCustomStatusImmediateAsync must not wipe pre-existing user status!");

            // Simulando usuario escolhendo "Sim" no dialogo para apagar o status existente
            bool forced = await client.ForceClearCustomStatusAsync();
            Assert(forced && mockCustomStatusText == null && patchCount == 1,
                "ForceClearCustomStatusAsync must clear pre-existing user status when user chooses Yes");
            string afterForce = await client.CheckExistingCustomStatusAsync();
            Assert(afterForce == null, "Expected null status after ForceClearCustomStatusAsync");

            // Testando 429 retry + persistencia de last_status.txt
            simulate429Next = true;
            int beforeSetCount = patchCount;
            client.SetCustomStatus("Linha de teste", "musical_note");
            for (int w = 0; w < 50 && patchCount < beforeSetCount + 2; w++)
            {
                await Task.Delay(50);
            }
            await Task.Delay(100);
            Assert(patchCount >= beforeSetCount + 2 && mockCustomStatusText == "Linha de teste",
                "Expected 429 retry then 200 OK PATCH");
            Assert(File.Exists(DiscordStatusClient.LastStatusFilePath), "Expected last_status.txt saved after 200 OK");

            // Novo client (simulando reinicio / segundo plano) deve reconhecer o proprio status da musica via last_status.txt
            var client2 = new DiscordStatusClient(http, baseUrl + "/api/v9/users/@me/settings", baseUrl + "/api/v9/users/@me");
            string ownRecognized = await client2.CheckExistingCustomStatusAsync();
            Assert(ownRecognized == null && client2.OwnsActiveStatus(),
                "EchoStatus must recognize its own music status without alerting");

            // Pausa na musica deve limpar imediatamente o status mesmo apos novo client ter herdado ownership
            client2.ClearCustomStatus();
            for (int w = 0; w < 40 && mockCustomStatusText != null; w++)
            {
                await Task.Delay(50);
            }
            Assert(mockCustomStatusText == null && !File.Exists(DiscordStatusClient.LastStatusFilePath),
                "ClearCustomStatus must wipe status immediately on music pause");

            // Testando handoff (--from-handoff -> MarkSessionOwnsStatus) seguido de pausa
            client2.SetCustomStatus("Musica A", "musical_note");
            for (int w = 0; w < 40 && mockCustomStatusText != "Musica A"; w++)
            {
                await Task.Delay(50);
            }
            var handoffClient = new DiscordStatusClient(http, baseUrl + "/api/v9/users/@me/settings", baseUrl + "/api/v9/users/@me");
            handoffClient.MarkSessionOwnsStatus();
            Assert(handoffClient.OwnsActiveStatus(), "MarkSessionOwnsStatus must mark session ownership");
            handoffClient.ClearCustomStatus();
            for (int w = 0; w < 40 && mockCustomStatusText != null; w++)
            {
                await Task.Delay(50);
            }
            Assert(mockCustomStatusText == null, "ClearCustomStatus after handoff pause must clear Discord status");

            await handoffClient.ClearCustomStatusImmediateAsync();

            // 5. Fechar aplicativo imediatamente apos SetCustomStatus com 429 ativo deve serializar e limpar Discord
            var shutClient = new DiscordStatusClient(http, baseUrl + "/api/v9/users/@me/settings", baseUrl + "/api/v9/users/@me");
            shutClient.SetCustomStatus("Linha de teste", "musical_note");
            for (int w = 0; w < 40 && mockCustomStatusText != "Linha de teste"; w++)
            {
                await Task.Delay(30);
            }
            simulate429Next = true;
            shutClient.SetCustomStatus("Musica A", "musical_note");
            shutClient.ClearCustomStatus();
            bool shutCleared = await shutClient.ShutdownAndClearAsync();
            Assert(shutCleared && mockCustomStatusText == null,
                "ShutdownAndClearAsync must retry 429 and clear Discord status synchronously on close");
            int countAtShutdown = patchCount;
            shutClient.SetCustomStatus("Linha de teste", "musical_note");
            await Task.Delay(120);
            Assert(patchCount == countAtShutdown && mockCustomStatusText == null,
                "After ShutdownAndClearAsync, late SetCustomStatus calls must be ignored");
        }

        stopServer = true;
        try { mockDiscord.Stop(); } catch { }
        await mockLoop;

        lock (seenBodies)
        {
            string combined = string.Join("\n", seenBodies.ToArray());
            Assert(combined.Contains("X-Super-Properties:"), "Missing X-Super-Properties header");
            Assert(combined.Contains("Linha de teste"), "Missing custom_status text in PATCH");
            Assert(combined.Contains("\"custom_status\":null"), "Missing clear status PATCH");
        }

        Console.WriteLine("[PASS] TestDiscordStatusClientAsync");
    }

    private static async Task TestTranslatorClientAsync()
    {
        var mockServer = new TcpListener(IPAddress.Loopback, 0);
        mockServer.Start();
        int mockPort = ((IPEndPoint)mockServer.LocalEndpoint).Port;
        bool stopServer = false;
        int httpCalls = 0;

        Task mockLoop = Task.Run(async delegate
        {
            while (!stopServer)
            {
                try
                {
                    using (var client = await mockServer.AcceptTcpClientAsync())
                    using (var stream = client.GetStream())
                    {
                        byte[] buf = new byte[4096];
                        var ms = new MemoryStream();
                        int headerEndByte = -1;
                        while (headerEndByte < 0)
                        {
                            int n = await stream.ReadAsync(buf, 0, buf.Length);
                            if (n <= 0) break;
                            ms.Write(buf, 0, n);
                            byte[] cur = ms.GetBuffer();
                            int len = (int)ms.Length;
                            for (int k = 0; k <= len - 4; k++)
                            {
                                if (cur[k] == 13 && cur[k + 1] == 10 && cur[k + 2] == 13 && cur[k + 3] == 10)
                                {
                                    headerEndByte = k;
                                    break;
                                }
                            }
                        }

                        int contentLen = 0;
                        string bodyText = "";
                        if (headerEndByte >= 0)
                        {
                            string hdr = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEndByte);
                            foreach (string hline in hdr.Split(new[] { "\r\n" }, StringSplitOptions.None))
                            {
                                if (hline.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                {
                                    int.TryParse(hline.Substring(15).Trim(), out contentLen);
                                }
                            }
                            int bodyStart = headerEndByte + 4;
                            while ((int)ms.Length - bodyStart < contentLen)
                            {
                                int more = await stream.ReadAsync(buf, 0, buf.Length);
                                if (more <= 0) break;
                                ms.Write(buf, 0, more);
                            }
                            if (ms.Length > bodyStart)
                            {
                                bodyText = Encoding.UTF8.GetString(ms.ToArray(), bodyStart, (int)ms.Length - bodyStart);
                            }
                        }

                        httpCalls++;
                        string decodedQ = bodyText.StartsWith("q=", StringComparison.OrdinalIgnoreCase)
                            ? Uri.UnescapeDataString(bodyText.Substring(2).Replace('+', ' '))
                            : bodyText;

                        string jsonBody;
                        if (decodedQ.Contains("Привет мир") && decodedQ.Contains("Я люблю музыку"))
                        {
                            jsonBody = "[[[\"Olá mundo\\n\",\"Привет мир\\n\",null,null,10],[\"Eu amo música\",\"Я люблю музыку\",null,null,10]],null,\"ru\"]";
                        }
                        else if (decodedQ.Contains("Первая строка") && decodedQ.Contains("Вторая строка"))
                        {
                            // Simula resposta sem quebra de linha para testar divisao binaria automatica
                            jsonBody = "[[[\"Linha combinada sem quebra\",\"...\",null,null,10]],null,\"ru\"]";
                        }
                        else if (decodedQ == "Первая строка")
                        {
                            jsonBody = "[[[\"Primeira linha\",\"Первая строка\",null,null,10]],null,\"ru\"]";
                        }
                        else if (decodedQ == "Вторая строка")
                        {
                            jsonBody = "[[[\"Segunda linha\",\"Вторая строка\",null,null,10]],null,\"ru\"]";
                        }
                        else if (decodedQ.Contains("Eu gosto de música"))
                        {
                            jsonBody = "[[[\"Portuguese returned text\",\"Eu gosto de música\",null,null,10]],null,\"pt\"]";
                        }
                        else if (decodedQ.Contains("我爱你") && decodedQ.Contains("永远在一起"))
                        {
                            jsonBody = "[[[\"Eu te amo\\n\",\"我爱你\\n\",null,null,10],[\"Para sempre\",\"永远在一起\",null,null,10]],null,\"zh-CN\"]";
                        }
                        else
                        {
                            jsonBody = "[[[\"Desconhecido\",\"unknown\",null,null,10]],null,\"en\"]";
                        }

                        byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonBody);
                        string resp = string.Format(
                            "HTTP/1.1 200 OK\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: {0}\r\nConnection: close\r\n\r\n",
                            bodyBytes.Length);
                        byte[] respHdr = Encoding.ASCII.GetBytes(resp);
                        await stream.WriteAsync(respHdr, 0, respHdr.Length);
                        await stream.WriteAsync(bodyBytes, 0, bodyBytes.Length);
                    }
                }
                catch
                {
                    break;
                }
            }
        });

        string url = string.Format("http://127.0.0.1:{0}/translate_a/single", mockPort);
        using (var http = new HttpClient())
        {
            var translator = new TranslatorClient(http, url);

            // 1. Musica em russo -> Portugues + preserva linha instrumental + cache por faixa
            var ruLines = new List<LyricLine>
            {
                new LyricLine { TimeMs = 1000, Text = "Привет мир" },
                new LyricLine { TimeMs = 3500, Text = "♪" },
                new LyricLine { TimeMs = 6000, Text = "Я люблю музыку" }
            };
            TranslationOutcome res1 = await translator.TranslateLyricsAsync("ru::1", ruLines, "pt");
            Assert(res1 != null && res1.WasTranslated && res1.DetectedSourceLang == "ru" && res1.TranslatedCount == 2,
                "Russian lyric translation failed");
            Assert(res1.Lines[0].Text == "Olá mundo" && res1.Lines[0].TimeMs == 1000, "Line 0 translation/time mismatch");
            Assert(res1.Lines[1].Text == "♪" && res1.Lines[1].TimeMs == 3500, "Symbol line should stay untouched");
            Assert(res1.Lines[2].Text == "Eu amo música" && res1.Lines[2].TimeMs == 6000, "Line 2 translation/time mismatch");

            int callsAfterFirst = httpCalls;
            TranslationOutcome resCached = await translator.TranslateLyricsAsync("ru::1", ruLines, "pt");
            Assert(httpCalls == callsAfterFirst && resCached.Lines[0].Text == "Olá mundo",
                "Expected cached translation on second call");

            // 2. Fallback por divisao binaria quando Google junta linhas
            var splitLines = new List<LyricLine>
            {
                new LyricLine { TimeMs = 1000, Text = "Первая строка" },
                new LyricLine { TimeMs = 4000, Text = "Вторая строка" }
            };
            TranslationOutcome resSplit = await translator.TranslateLyricsAsync("ru::split", splitLines, "pt");
            Assert(resSplit != null && resSplit.Lines[0].Text == "Primeira linha" && resSplit.Lines[1].Text == "Segunda linha",
                "Expected recursive bisect fallback on newline mismatch");

            // 3. Musica ja em portugues nao deve ser sobrescrita
            var ptLines = new List<LyricLine>
            {
                new LyricLine { TimeMs = 500, Text = "Eu gosto de música" }
            };
            TranslationOutcome resPt = await translator.TranslateLyricsAsync("pt::1", ptLines, "pt");
            Assert(resPt != null && resPt.Lines[0].Text == "Eu gosto de música" && !resPt.WasTranslated,
                "Already Portuguese lyrics must remain original");

            // 4. Modo "So Chines": traduz Chines para PT e ignora Ingles, Japones e Coreano
            var zhLines = new List<LyricLine>
            {
                new LyricLine { TimeMs = 1000, Text = "我爱你" },
                new LyricLine { TimeMs = 3000, Text = "Yeah baby" },
                new LyricLine { TimeMs = 5000, Text = "永远在一起" }
            };
            var jaLines = new List<LyricLine> { new LyricLine { TimeMs = 1000, Text = "私のお気に入り" } };
            var koLines = new List<LyricLine> { new LyricLine { TimeMs = 1000, Text = "사랑해요" } };
            var enLines = new List<LyricLine> { new LyricLine { TimeMs = 1000, Text = "Never gonna give you up" } };

            Assert(TranslatorClient.IsChineseLyrics(zhLines), "Chinese Hanzi lyrics must be detected as Chinese");
            Assert(!TranslatorClient.IsChineseLyrics(jaLines), "Japanese Kana+Kanji lyrics must NOT be flagged as Chinese");
            Assert(!TranslatorClient.IsChineseLyrics(koLines), "Korean Hangul lyrics must NOT be flagged as Chinese");
            Assert(!TranslatorClient.IsChineseLyrics(enLines), "English lyrics must NOT be flagged as Chinese");
            Assert(ThemeManager.CreatePreset("discord").AutoTranslateChineseOnly, "AutoTranslateChineseOnly must default to true");

            int callsBeforeSkip = httpCalls;
            TranslationOutcome resSkipEn = await translator.TranslateLyricsAsync("en::zhskip", enLines, "pt", true);
            TranslationOutcome resSkipJa = await translator.TranslateLyricsAsync("ja::zhskip", jaLines, "pt", true);
            Assert(httpCalls == callsBeforeSkip && !resSkipEn.WasTranslated && !resSkipJa.WasTranslated,
                "Chinese-only mode must NOT make HTTP calls or translate EN/JA lyrics");

            TranslationOutcome resZh = await translator.TranslateLyricsAsync("zh::1", zhLines, "pt", true);
            Assert(resZh != null && resZh.WasTranslated && resZh.Lines[0].Text == "Eu te amo"
                && resZh.Lines[1].Text == "Yeah baby" && resZh.Lines[2].Text == "Para sempre",
                "Chinese-only mode must translate Hanzi lines to PT and preserve ASCII adlibs");
        }

        stopServer = true;
        try { mockServer.Stop(); } catch { }
        await mockLoop;
        Console.WriteLine("[PASS] TestTranslatorClientAsync");
    }

    private static void TestAuthGateAndBoot(string baseDir)
    {
        string dir = Path.Combine(baseDir, "authgate");
        Directory.CreateDirectory(dir);
        TokenVault.OverrideDirectoryForTests(dir);
        AuthGate.ResetForTests();

        try
        {
            // 1. Confere se Pbkdf2Sha512 bate bit-a-bit com Rfc2898DeriveBytes(..., SHA512) do .NET Framework
            byte[] samplePass = Encoding.UTF8.GetBytes("teste-brunno-123");
            byte[] sampleSalt = Encoding.UTF8.GetBytes("39b119fd8e4a7e98");
            byte[] customDerived = AuthGate.Pbkdf2Sha512(samplePass, sampleSalt, 1000, 64);
            byte[] netDerived;
            using (var kdf = new Rfc2898DeriveBytes(samplePass, sampleSalt, 1000, HashAlgorithmName.SHA512))
            {
                netDerived = kdf.GetBytes(64);
            }
            Assert(Convert.ToBase64String(customDerived) == Convert.ToBase64String(netDerived),
                "PBKDF2-HMAC-SHA512 mismatch with Rfc2898DeriveBytes");

            // 2. Validacao de formato de invite (48 hex chars sem prefixo echo) e HWID real do sistema
            Assert(AuthGate.IsValidInviteFormat("a271447f1508925e253f08e6717bbce44e23203278269fda"),
                "48-hex lowercase invite example must be accepted");
            Assert(!AuthGate.IsValidInviteFormat("ECHO-a271447f1508925e253f08e6717bbce44e232032"),
                "Invite with ECHO prefix or wrong length must be rejected");
            string realHwid = HardwareId.ComputeFingerprint();
            Assert(!string.IsNullOrEmpty(realHwid) && realHwid.Length == 64,
                "HardwareId fingerprint must be 64-char SHA-256 hex");

            // 3. Fluxo completo contra servidor Auth mock em loopback (UID 0 -> Invite -> Registro + 6 digitos -> Lembre de mim HWID -> Formatacao/Troca placa-mae)
            var authMock = new TcpListener(IPAddress.Loopback, 0);
            authMock.Start();
            int authPort = ((IPEndPoint)authMock.LocalEndpoint).Port;
            bool stopAuthMock = false;
            string issuedInvite = "a271447f1508925e253f08e6717bbce44e23203278269fda";
            string expectedOtp = "482915";
            string trustedHwidOnServer = "";
            string activeToken = "sess-tok-u1";
            bool failAutoLoginOnce = true;

            Task authLoop = Task.Run(async delegate
            {
                while (!stopAuthMock)
                {
                    try
                    {
                        using (TcpClient tc = await authMock.AcceptTcpClientAsync())
                        using (NetworkStream ns = tc.GetStream())
                        {
                            var ms = new MemoryStream();
                            byte[] buf = new byte[4096];
                            int headerEnd = -1;
                            int expectedTotal = -1;
                            while (true)
                            {
                                int n = await ns.ReadAsync(buf, 0, buf.Length);
                                if (n <= 0) break;
                                ms.Write(buf, 0, n);
                                string cur = Encoding.UTF8.GetString(ms.ToArray());
                                if (headerEnd < 0)
                                {
                                    int sepIdx = cur.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                                    if (sepIdx >= 0)
                                    {
                                        headerEnd = sepIdx + 4;
                                        int cl = 0;
                                        foreach (string hdr in cur.Substring(0, sepIdx).Split(new[] { "\r\n" }, StringSplitOptions.None))
                                        {
                                            if (hdr.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                            {
                                                int.TryParse(hdr.Substring(15).Trim(), out cl);
                                            }
                                        }
                                        expectedTotal = Encoding.UTF8.GetByteCount(cur.Substring(0, headerEnd)) + cl;
                                    }
                                }
                                if (headerEnd >= 0 && ms.Length >= expectedTotal) break;
                            }
                            string reqTxt = Encoding.UTF8.GetString(ms.ToArray());
                            string firstLine = reqTxt.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None)[0];
                            int bodySep = reqTxt.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            string reqBody = bodySep >= 0 ? reqTxt.Substring(bodySep + 4) : "";
                            string headerText = bodySep >= 0 ? reqTxt.Substring(0, bodySep) : reqTxt;

                            string statusLine = "200 OK";
                            string jsonResp = "{\"ok\":true}";

                            if (firstLine.Contains("GET /v1/auth/status"))
                            {
                                jsonResp = "{\"ok\":true,\"hasOwner\":true,\"mailConfigured\":true}";
                            }
                            else if (firstLine.Contains("POST /v1/auth/register"))
                            {
                                if (reqBody.Contains(issuedInvite))
                                {
                                    jsonResp = "{\"ok\":true,\"verificationRequired\":true,\"challengeId\":\"chg-1\",\"maskedEmail\":\"jo**@echo.test\",\"expiresInSec\":900,\"devPreviewCode\":\"" + expectedOtp + "\"}";
                                }
                                else
                                {
                                    statusLine = "403 Forbidden";
                                    jsonResp = "{\"ok\":false,\"error\":\"Invite invalido.\"}";
                                }
                            }
                            else if (firstLine.Contains("POST /v1/auth/verify-code"))
                            {
                                if (reqBody.Contains("\"code\":\"" + expectedOtp + "\""))
                                {
                                    int hwIdx = reqBody.IndexOf("\"hwidHash\":\"", StringComparison.Ordinal);
                                    if (hwIdx >= 0)
                                    {
                                        int s = hwIdx + 12;
                                        int e = reqBody.IndexOf("\"", s, StringComparison.Ordinal);
                                        if (e > s) trustedHwidOnServer = reqBody.Substring(s, e - s).ToLowerInvariant();
                                    }
                                    jsonResp = "{\"ok\":true,\"authenticated\":true,\"sessionToken\":\"" + activeToken + "\",\"user\":{\"uid\":1,\"username\":\"joao\",\"email\":\"joao@echo.test\",\"maskedEmail\":\"jo**@echo.test\",\"isVerified\":true,\"isOwner\":false,\"role\":\"member\",\"hasTrustedHwid\":true}}";
                                }
                                else
                                {
                                    statusLine = "401 Unauthorized";
                                    jsonResp = "{\"ok\":false,\"error\":\"Codigo incorreto.\"}";
                                }
                            }
                            else if (firstLine.Contains("POST /v1/auth/auto-login"))
                            {
                                if (failAutoLoginOnce)
                                {
                                    failAutoLoginOnce = false;
                                    statusLine = "503 Service Unavailable";
                                    jsonResp = "{\"ok\":false,\"error\":\"Server waking up\"}";
                                }
                                else if (!string.IsNullOrEmpty(trustedHwidOnServer) && reqBody.Contains(trustedHwidOnServer))
                                {
                                    jsonResp = "{\"ok\":true,\"authenticated\":true,\"user\":{\"uid\":1,\"username\":\"joao\",\"email\":\"joao@echo.test\",\"maskedEmail\":\"jo**@echo.test\",\"isVerified\":true,\"isOwner\":false,\"role\":\"member\",\"hasTrustedHwid\":true}}";
                                }
                                else
                                {
                                    statusLine = "401 Unauthorized";
                                    jsonResp = "{\"ok\":false,\"hwidMismatch\":true,\"error\":\"Hardware alterado.\"}";
                                }
                            }
                            else if (firstLine.Contains("POST /v1/rpc/images"))
                            {
                                if (headerText.IndexOf("Bearer " + activeToken, StringComparison.OrdinalIgnoreCase) >= 0 && reqBody.Contains("\"dataBase64\""))
                                {
                                    statusLine = "201 Created";
                                    jsonResp = "{\"ok\":true,\"id\":\"abcdef0123456789abcdef01\",\"fileName\":\"abcdef0123456789abcdef01.png\",\"mimeType\":\"image/png\",\"bytes\":16,\"url\":\"https://echostatus-auth.onrender.com/v1/rpc/images/abcdef0123456789abcdef01.png\"}";
                                }
                                else
                                {
                                    statusLine = "401 Unauthorized";
                                    jsonResp = "{\"ok\":false,\"error\":\"Sessao invalida.\"}";
                                }
                            }
                            else if (firstLine.Contains("POST /v1/auth/login"))
                            {
                                if (reqBody.Contains("joao") && reqBody.Contains("senha123"))
                                {
                                    if (!string.IsNullOrEmpty(trustedHwidOnServer) && reqBody.Contains(trustedHwidOnServer))
                                    {
                                        jsonResp = "{\"ok\":true,\"authenticated\":true,\"sessionToken\":\"" + activeToken + "\",\"user\":{\"uid\":1,\"username\":\"joao\",\"email\":\"joao@echo.test\",\"maskedEmail\":\"jo**@echo.test\",\"isVerified\":true,\"isOwner\":false,\"role\":\"member\",\"hasTrustedHwid\":true}}";
                                    }
                                    else
                                    {
                                        jsonResp = "{\"ok\":true,\"authenticated\":false,\"requiresEmailVerification\":true,\"hwidChanged\":true,\"challengeId\":\"chg-2\",\"maskedEmail\":\"jo**@echo.test\",\"expiresInSec\":900}";
                                    }
                                }
                                else
                                {
                                    statusLine = "401 Unauthorized";
                                    jsonResp = "{\"ok\":false,\"error\":\"Credenciais incorretas.\"}";
                                }
                            }

                            byte[] bodyBytes = Encoding.UTF8.GetBytes(jsonResp);
                            string head = "HTTP/1.1 " + statusLine + "\r\nContent-Type: application/json\r\nContent-Length: " + bodyBytes.Length + "\r\nConnection: close\r\n\r\n";
                            byte[] headBytes = Encoding.ASCII.GetBytes(head);
                            ns.Write(headBytes, 0, headBytes.Length);
                            ns.Write(bodyBytes, 0, bodyBytes.Length);
                        }
                    }
                    catch
                    {
                        if (stopAuthMock) break;
                    }
                }
            });

            try
            {
                AuthGate.OverrideHttpClientForTests(null, "http://127.0.0.1:" + authPort);
                HardwareId.OverrideFingerprintForTests = "BOARD-A-ORIGINAL";

                AuthResult reg = AuthGate.RegisterAsync("joao", "joao@echo.test", "senha123", issuedInvite, true).GetAwaiter().GetResult();
                Assert(reg.Ok && reg.VerificationRequired && reg.ChallengeId == "chg-1",
                    "Register with valid 48-hex invite must require 6-digit email verification");

                AuthResult wrongOtp = AuthGate.VerifyEmailCodeAsync("chg-1", "000000", true).GetAwaiter().GetResult();
                Assert(!wrongOtp.Ok && !wrongOtp.Authenticated, "Wrong 6-digit code must fail");

                AuthResult okOtp = AuthGate.VerifyEmailCodeAsync("chg-1", expectedOtp, true).GetAwaiter().GetResult();
                Assert(okOtp.Ok && okOtp.Authenticated && okOtp.User != null && okOtp.User.Uid == 1,
                    "Valid 6-digit verification must log user in as UID 1");
                Assert(AuthGate.HasRememberedSession(), "Remember-Me DPAPI session file must be saved");

                // Bloqueio manual nao auto-loga imediatamente; novo boot com Lembre-me aguarda cold-start 503 e entra direto
                AuthGate.LockSession();
                Assert(!AuthGate.IsAuthenticated && AuthGate.WasManuallyLocked, "LockSession must set WasManuallyLocked");
                AuthResult lockedSkip = AuthGate.EnsureAutoLoginAttemptedAsync().GetAwaiter().GetResult();
                Assert(!lockedSkip.Authenticated && !AuthGate.IsAuthenticated,
                    "EnsureAutoLoginAttemptedAsync must respect manual LockSession");

                AuthGate.ResetForTests();
                Assert(!AuthGate.WasManuallyLocked && AuthGate.HasRememberedSession(),
                    "Fresh boot state must keep Remember-Me file unlocked for auto-login");
                AuthResult autoOk = AuthGate.EnsureAutoLoginAttemptedAsync().GetAwaiter().GetResult();
                Assert(autoOk.Ok && autoOk.Authenticated && AuthGate.IsAuthenticated,
                    "Remember-Me EnsureAutoLoginAttemptedAsync must recover from transient 503 cold-start and sign in directly on identical HWID");
                Assert(!AuthGate.IsCurrentUserOwner(), "UID 1 must not be treated as Owner UID 0");

                // Simulando formatacao ou troca de placa-mae -> Lembre de mim eh invalidado imediatamente
                AuthGate.LockSession();
                HardwareId.OverrideFingerprintForTests = "BOARD-B-CHANGED-AFTER-FORMAT";
                AuthResult autoFail = AuthGate.TryAutoLoginAsync().GetAwaiter().GetResult();
                Assert(!autoFail.Ok && autoFail.HwidMismatch && !AuthGate.HasRememberedSession(),
                    "HWID change must invalidate and wipe Remember-Me DPAPI file");
                Assert(!AuthGate.IsBackgroundAuthorized(false), "Background must NOT auto-authorize after HWID change");

                // Login com nome/senha na placa-mae nova exige verificacao por codigo de 6 digitos no e-mail
                AuthResult relogin = AuthGate.LoginAsync("joao", "senha123", true).GetAwaiter().GetResult();
                Assert(relogin.Ok && !relogin.Authenticated && relogin.VerificationRequired && relogin.HwidChanged && relogin.ChallengeId == "chg-2",
                    "Login from changed HWID must require fresh 6-digit email code");

                AuthResult reVerify = AuthGate.VerifyEmailCodeAsync("chg-2", expectedOtp, true).GetAwaiter().GetResult();
                Assert(reVerify.Ok && reVerify.Authenticated && AuthGate.IsAuthenticated,
                    "Re-verifying 6-digit code must unlock and bind new HWID");

                // Upload de imagem do PC para Rich Presence usa a sessao do usuario logado
                AuthApiResponse upImg = AuthGate.UploadRpcImageAsync("iVBORw0KGgoAAAANSUhEUg==", "capa.png").GetAwaiter().GetResult();
                Assert(upImg.Ok && upImg.StatusCode == 201 && Convert.ToString(upImg.Data["url"]).EndsWith(".png"),
                    "Authenticated user must upload local RPC image and receive HTTPS URL");
                AuthApiResponse upEmpty = AuthGate.UploadRpcImageAsync("", null).GetAwaiter().GetResult();
                Assert(!upEmpty.Ok && upEmpty.StatusCode == 400, "Empty RPC image upload must be rejected locally");

                // Usuario comum UID 1 nao pode chamar admin endpoints
                AuthApiResponse nonOwnerAdmin = AuthGate.AdminOverviewAsync().GetAwaiter().GetResult();
                Assert(!nonOwnerAdmin.Ok && nonOwnerAdmin.StatusCode == 403,
                    "Non-owner UID 1 must be blocked from AdminOverviewAsync with 403");

                // Em DEV BUILD, apenas Dono UID 0 consegue logar ou registrar; UID 1 eh bloqueado mesmo se tentar
                AuthGate.LockSession();
                AuthGate.OverrideIsDevBuildForTests = true;
                try
                {
                    AuthResult devRegDenied = AuthGate.RegisterAsync("terceiro", "t@echo.test", "senha123", issuedInvite, false).GetAwaiter().GetResult();
                    Assert(!devRegDenied.Ok && !devRegDenied.Authenticated,
                        "Register must be blocked in DEV Build");

                    AuthResult devLoginDenied = AuthGate.LoginAsync("joao", "senha123", false).GetAwaiter().GetResult();
                    Assert(!devLoginDenied.Ok && !devLoginDenied.Authenticated && !AuthGate.IsAuthenticated,
                        "Non-owner UID 1 login must be rejected in DEV Build even if server returns UID 1");
                }
                finally
                {
                    AuthGate.OverrideIsDevBuildForTests = null;
                }
            }
            finally
            {
                stopAuthMock = true;
                try { authMock.Stop(); } catch { }
                try { Task.WhenAny(authLoop, Task.Delay(300)).Wait(400); } catch { }
                HardwareId.OverrideFingerprintForTests = null;
                AuthGate.OverrideHttpClientForTests(null, null);
                AuthGate.ResetForTests();
                AuthGate.ClearRememberedSession();
            }

            // 3b. Handoff one-time token preserva UID/IsOwner e cargo DEV
            AuthGate.AuthorizeForTests(0, "dono", "owner-tok");
            Assert(AuthGate.IsCurrentUserOwner() && AuthGate.IsCurrentUserDev(), "Authorized UID 0 must be Owner and Dev");
            AuthGate.IssueOneTimeHandoffToken();
            Assert(File.Exists(AuthGate.HandoffKeyFile), "handoff.key must be created");
            AuthGate.ResetForTests();
            Assert(AuthGate.ConsumeValidHandoffToken(), "First handoff token consume must succeed");
            Assert(AuthGate.IsCurrentUserOwner() && AuthGate.IsCurrentUserDev(), "Handoff token must preserve UID 0 owner flag");
            Assert(!File.Exists(AuthGate.HandoffKeyFile), "handoff.key must be deleted after single consume");
            AuthGate.ResetForTests();
            Assert(!AuthGate.ConsumeValidHandoffToken(), "Replayed handoff token must fail");
            AuthGate.AuthorizeForTests(1, "helper", "dev-tok", "dev");
            Assert(!AuthGate.IsCurrentUserOwner() && AuthGate.IsCurrentUserDev(), "User with dev role must have DEV access without Owner");
            AuthGate.IssueOneTimeHandoffToken();
            AuthGate.ResetForTests();
            Assert(AuthGate.ConsumeValidHandoffToken() && AuthGate.IsCurrentUserDev(), "Handoff must preserve dev role");
            AuthGate.AuthorizeForTests(2, "guest", "mem-tok", "member");
            Assert(!AuthGate.IsCurrentUserOwner() && !AuthGate.IsCurrentUserDev(), "Regular member must not have DEV access");
            AuthGate.ResetForTests();

            // 4. Multi-account fallback + BootAccountSelector (1 conta direto, 2+ pergunta, 0 setup)
            TokenVault.SaveAccount("AccA", "fake.tok.a.111111111111111111", "userA");
            Assert(TokenVault.ListAccounts().Count == 1, "Expected 1 account");
            bool pickerCalledSingle = false;
            BootAccountChoice singleChoice = BootAccountSelector.Resolve(
                TokenVault.ListAccounts(), null, false, false, TokenVault.GetLastUsedAccountName(),
                delegate { pickerCalledSingle = true; return "AccA"; });
            Assert(!pickerCalledSingle && singleChoice.Action == BootAccountAction.UseAccount && singleChoice.AccountName == "AccA",
                "Single account must auto-start directly without prompting");

            TokenVault.SaveAccount("AccB", "fake.tok.b.222222222222222222", "userB");
            Assert(TokenVault.GetLastUsedAccountName() == "AccB",
                "Expected GetLastUsedAccountName to pick last saved/used account when 2+ accounts exist");

            bool pickerCalledMulti = false;
            BootAccountChoice multiChoice = BootAccountSelector.Resolve(
                TokenVault.ListAccounts(), null, false, false, TokenVault.GetLastUsedAccountName(),
                delegate { pickerCalledMulti = true; return "AccA"; });
            Assert(pickerCalledMulti && multiChoice.Action == BootAccountAction.UseAccount && multiChoice.AccountName == "AccA",
                "Multiple accounts on boot must prompt picker and use selected account");

            BootAccountChoice cancelledChoice = BootAccountSelector.Resolve(
                TokenVault.ListAccounts(), null, false, false, TokenVault.GetLastUsedAccountName(),
                delegate { return null; });
            Assert(cancelledChoice.Action == BootAccountAction.Cancelled, "Null picker result must cancel boot");

            bool pickerCalledHandoff = false;
            BootAccountChoice handoffChoice = BootAccountSelector.Resolve(
                TokenVault.ListAccounts(), null, true, false, TokenVault.GetLastUsedAccountName(),
                delegate { pickerCalledHandoff = true; return "AccA"; });
            Assert(!pickerCalledHandoff && handoffChoice.AccountName == "AccB",
                "Handoff should keep lastUsedAccount without prompting");

            BootAccountChoice emptyChoice = BootAccountSelector.Resolve(
                new List<AccountSummary>(), null, false, false, null, null);
            Assert(emptyChoice.Action == BootAccountAction.NeedSetup, "Empty account list must request setup");
        }
        finally
        {
            AuthGate.ResetForTests();
        }

        // 5. Discord owner contact constante mantida apenas para exibicao no campo de Invite
        Assert(AuthGate.OwnerDiscordContact == "crashvh.", "OwnerDiscordContact mismatch");
        Console.WriteLine("[PASS] TestAuthGateAndBoot");
    }

    private static async Task TestGuiBridgeServerAsync(string baseDir)
    {
        string dir = Path.Combine(baseDir, "gui_bridge");
        Directory.CreateDirectory(dir);
        TokenVault.OverrideDirectoryForTests(dir);
        StartupManager.OverrideStoreFileForTests(Path.Combine(dir, "startup.txt"));
        AuthGate.ResetForTests();
        ThemeManager.Save(ThemeManager.CreatePreset("obsidian"));

        var mockDiscord = new TcpListener(IPAddress.Loopback, 0);
        mockDiscord.Start();
        int mockPort = ((IPEndPoint)mockDiscord.LocalEndpoint).Port;
        bool stopMock = false;
        Task mockLoop = Task.Run(async delegate
        {
            while (!stopMock)
            {
                try
                {
                    using (var client = await mockDiscord.AcceptTcpClientAsync())
                    using (var stream = client.GetStream())
                    {
                        byte[] buf = new byte[4096];
                        await stream.ReadAsync(buf, 0, buf.Length);
                        string json = "{\"id\":\"999\",\"username\":\"echo_gui_tester\",\"global_name\":\"CrashTester\",\"avatar\":\"abcavatar123\",\"banner\":\"a_banner777\",\"banner_color\":\"#1A2B3C\",\"bio\":\"Bio original Discord\"}";
                        byte[] payload = Encoding.UTF8.GetBytes(json);
                        byte[] hdr = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " +
                            payload.Length + "\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(hdr, 0, hdr.Length);
                        await stream.WriteAsync(payload, 0, payload.Length);
                    }
                }
                catch
                {
                    if (stopMock) break;
                }
            }
        });

        bool configChangedFired = false;
        bool pauseToggled = false;
        var callbacks = new GuiBridgeCallbacks
        {
            DiscordApiMeUrlOverride = "http://127.0.0.1:" + mockPort + "/users/@me",
            GetExtras = delegate
            {
                return new GuiRuntimeExtras
                {
                    LyricsNotFound = true,
                    FormattedStatus = "♪ Linha de teste · Spotify",
                    CurrentLyricIndex = 0,
                    Lyrics = new List<GuiLyricItem>
                    {
                        new GuiLyricItem { timeMs = 1000, text = "Linha de teste" }
                    }
                };
            },
            TogglePauseAsync = delegate
            {
                pauseToggled = !pauseToggled;
                ConsoleUi.UpdateState(delegate(DashboardState s) { s.IsPaused = pauseToggled; });
                return Task.FromResult(pauseToggled);
            },
            SelectAccountAsync = delegate(string name)
            {
                AccountSummary a = TokenVault.LoginAccount(name);
                return Task.FromResult(a != null);
            },
            OnConfigChanged = delegate { configChangedFired = true; },
            OnShutdownRequestedAsync = async delegate
            {
                await Task.Delay(180);
                pauseToggled = false;
            }
        };

        using (var http = new HttpClient())
        using (var bridge = new GuiBridgeServer(http, callbacks, "bridge-secret-test-token"))
        {
            try
            {
                bridge.Start(0);
                string baseUrl = "http://127.0.0.1:" + bridge.Port;

                // 1. /health sem auth + headers de seguranca + bloqueio de Host/Origin spoofed
                HttpResponseMessage h = await http.GetAsync(baseUrl + "/health");
                Assert(h.StatusCode == HttpStatusCode.OK, "GET /health must return 200");
                Assert(h.Headers.Contains("X-Content-Type-Options") && h.Headers.Contains("X-Frame-Options"),
                    "Security headers must be present on bridge responses");

                var badOriginReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/health");
                badOriginReq.Headers.TryAddWithoutValidation("Origin", "https://evil.example.com");
                HttpResponseMessage badOriginRes = await http.SendAsync(badOriginReq);
                Assert(badOriginRes.StatusCode == HttpStatusCode.Forbidden, "External browser Origin MUST return 403 Forbidden");

                var badHostReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/health");
                badHostReq.Headers.Host = "evil.example.com";
                HttpResponseMessage badHostRes = await http.SendAsync(badHostReq);
                Assert(badHostRes.StatusCode == HttpStatusCode.Forbidden, "Spoofed non-loopback Host header MUST return 403 Forbidden");

                // 2. /api/state sem bearer token -> 401
                HttpResponseMessage noBearer = await http.GetAsync(baseUrl + "/api/state");
                Assert(noBearer.StatusCode == HttpStatusCode.Unauthorized, "Missing Bearer token must return 401");

                // 3. /api/state com bearer mas antes de AuthGate login -> 401
                var unauthReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/api/state");
                unauthReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                HttpResponseMessage unauthRes = await http.SendAsync(unauthReq);
                Assert(unauthRes.StatusCode == HttpStatusCode.Unauthorized, "Must require AuthGate before accessing /api/state");

                // 4. Login errado -> 401
                var badLoginReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/auth/login");
                badLoginReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                badLoginReq.Content = new StringContent("{\"username\":\"foo\",\"password\":\"bar\"}", Encoding.UTF8, "application/json");
                HttpResponseMessage badLoginRes = await http.SendAsync(badLoginReq);
                Assert(badLoginRes.StatusCode == HttpStatusCode.Unauthorized, "Invalid AuthGate credentials must return 401");

                // 5. Autoriza sessao -> /api/state retorna 200 e obsidian
                AuthGate.AuthorizeForTests();
                var stateReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/api/state");
                stateReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                HttpResponseMessage stateRes = await http.SendAsync(stateReq);
                string stateJson = await stateRes.Content.ReadAsStringAsync();
                Assert(stateRes.StatusCode == HttpStatusCode.OK && stateJson.Contains("Obsidian Dark"),
                    "Authenticated /api/state must return 200 with theme config");

                var metReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/api/metrics");
                metReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                HttpResponseMessage metRes = await http.SendAsync(metReq);
                string metJson = await metRes.Content.ReadAsStringAsync();
                Assert(metRes.StatusCode == HttpStatusCode.OK &&
                       metJson.Contains("\"backendRamMb\"") &&
                       metJson.Contains("\"backendThreads\"") &&
                       metJson.Contains("\"rateLimitsHit\""),
                    "GET /api/metrics must return backend runtime telemetry: " + metJson);

                // Teste Auto-Mute em Call (VoiceCallDetector + ThemeConfig + /api/state + fast path)
                VoiceCallStatus chatCallFast = VoiceCallDetector.Detect(new ChatRoomSnapshot
                {
                    Peers = new List<ChatPeerInfo> { new ChatPeerInfo { IsSelf = true, InVoiceCall = true } }
                });
                Assert(chatCallFast.InVoiceCall && chatCallFast.Source == "EchoStatus Call",
                    "In-memory ChatRoomSnapshot call detection must bypass cache and return immediately");
                Assert(VoiceCallDetector.IsDiscordMicKeyActive("C:#Users#u#AppData#Local#Discord#app-1.0#Discord.exe", 134400000L, 0),
                    "Discord mic key with Stop==0 must detect active call");
                Assert(!VoiceCallDetector.IsDiscordMicKeyActive("C:#Users#u#Discord.exe", 134400000L, 134400500L),
                    "Discord mic key with Stop>0 must not detect call");
                VoiceCallDetector.OverrideForTests = delegate
                {
                    return new VoiceCallStatus { InVoiceCall = true, Source = "Discord Desktop" };
                };
                try
                {
                    var vcStateReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/api/state");
                    vcStateReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    string vcJson = await (await http.SendAsync(vcStateReq)).Content.ReadAsStringAsync();
                    Assert(vcJson.Contains("\"voiceCallActive\":true") && vcJson.Contains("\"callAutoMuted\":true"),
                        "State must expose active voice call auto-mute status: " + vcJson);
                }
                finally
                {
                    VoiceCallDetector.OverrideForTests = null;
                }

                // 6. Registrar conta + selecionar + configurar offset/eco/startup + remover conta
                var regReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/accounts/register");
                regReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                regReq.Content = new StringContent("{\"name\":\"GuiConta\",\"token\":\"valid.mock.discord.token.gui.test.99999999\"}", Encoding.UTF8, "application/json");
                HttpResponseMessage regRes = await http.SendAsync(regReq);
                string regJson = await regRes.Content.ReadAsStringAsync();
                Assert(regRes.StatusCode == HttpStatusCode.OK &&
                       regJson.Contains("echo_gui_tester") &&
                       regJson.Contains("abcavatar123.png") &&
                       regJson.Contains("a_banner777.gif") &&
                       regJson.Contains("Bio original Discord"),
                    "Account registration via GuiBridge must validate token, profile metadata and store account: " + regJson);
                Assert(TokenVault.AccountExists("GuiConta"), "GuiConta must be saved in vault");

                // 6b. Personalizar perfil (Discord vs Personalizado preservando dados ao alternar)
                var profReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/accounts/profile");
                profReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                profReq.Content = new StringContent(
                    "{\"accountName\":\"GuiConta\",\"customDisplayName\":\"Crash Local\",\"customHandle\":\"crash_pc\",\"customBio\":\"Minha bio customizada\",\"customBannerColor\":\"#22C55E\"}",
                    Encoding.UTF8, "application/json");
                HttpResponseMessage profRes = await http.SendAsync(profReq);
                string profJson = await profRes.Content.ReadAsStringAsync();
                Assert(profRes.StatusCode == HttpStatusCode.OK &&
                       profJson.Contains("\"profileMode\":\"custom\"") &&
                       profJson.Contains("Crash Local") &&
                       profJson.Contains("Minha bio customizada") &&
                       profJson.Contains("#22C55E"),
                    "POST /api/accounts/profile must activate custom mode and store local profile: " + profJson);

                // Alternar de volta para Discord NAO pode apagar o perfil personalizado salvo
                var discordModeReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/accounts/profile");
                discordModeReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                discordModeReq.Content = new StringContent("{\"accountName\":\"GuiConta\",\"profileMode\":\"discord\"}", Encoding.UTF8, "application/json");
                HttpResponseMessage discordModeRes = await http.SendAsync(discordModeReq);
                string discordModeJson = await discordModeRes.Content.ReadAsStringAsync();
                Assert(discordModeRes.StatusCode == HttpStatusCode.OK &&
                       discordModeJson.Contains("\"profileMode\":\"discord\"") &&
                       discordModeJson.Contains("\"bio\":\"Bio original Discord\"") &&
                       discordModeJson.Contains("\"customBio\":\"Minha bio customizada\""),
                    "Switching back to discord mode must display Discord bio while keeping customBio saved: " + discordModeJson);

                // Reativar Personalizado traz de volta na hora
                var customModeReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/accounts/profile");
                customModeReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                customModeReq.Content = new StringContent("{\"accountName\":\"GuiConta\",\"profileMode\":\"custom\"}", Encoding.UTF8, "application/json");
                HttpResponseMessage customModeRes = await http.SendAsync(customModeReq);
                string customModeJson = await customModeRes.Content.ReadAsStringAsync();
                Assert(customModeRes.StatusCode == HttpStatusCode.OK &&
                       customModeJson.Contains("\"profileMode\":\"custom\"") &&
                       customModeJson.Contains("\"globalName\":\"Crash Local\""),
                    "Switching back to custom mode must restore customDisplayName immediately: " + customModeJson);

                var resetProfReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/accounts/profile");
                resetProfReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                resetProfReq.Content = new StringContent("{\"accountName\":\"GuiConta\",\"resetCustom\":true}", Encoding.UTF8, "application/json");
                HttpResponseMessage resetProfRes = await http.SendAsync(resetProfReq);
                string resetProfJson = await resetProfRes.Content.ReadAsStringAsync();
                Assert(resetProfRes.StatusCode == HttpStatusCode.OK && resetProfJson.Contains("\"customDisplayName\":\"\""),
                    "resetCustom must clear saved local customization: " + resetProfJson);

                var cfgReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/config");
                cfgReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                cfgReq.Content = new StringContent("{\"EcoMode\":true,\"LyricOffsetMs\":-450,\"startupEnabled\":true}", Encoding.UTF8, "application/json");
                HttpResponseMessage cfgRes = await http.SendAsync(cfgReq);
                Assert(cfgRes.StatusCode == HttpStatusCode.OK && configChangedFired, "POST /api/config must succeed");
                Assert(ThemeManager.Current.EcoMode && ThemeManager.Current.LyricOffsetMs == -450 && StartupManager.IsStartupEnabled(),
                    "Config changes must persist cleanly");

                var delReq = new HttpRequestMessage(HttpMethod.Delete, baseUrl + "/api/accounts?name=GuiConta");
                delReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                HttpResponseMessage delRes = await http.SendAsync(delReq);
                Assert(delRes.StatusCode == HttpStatusCode.OK && !TokenVault.AccountExists("GuiConta"),
                    "DELETE /api/accounts must remove account");

                // 6c. Letra personalizada local (salvar -> buscar via CustomLyricsStore -> remover)
                var custReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/lyrics/custom");
                custReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                custReq.Content = new StringContent(
                    "{\"trackId\":\"custom-funk::mc\",\"trackName\":\"Custom Track\",\"artistName\":\"MC\",\"plainLyrics\":\"Verso manual 1\\nVerso manual 2\"}",
                    Encoding.UTF8, "application/json");
                HttpResponseMessage custRes = await http.SendAsync(custReq);
                string custJson = await custRes.Content.ReadAsStringAsync();
                Assert(custRes.StatusCode == HttpStatusCode.OK && custJson.Contains("\"lineCount\":2") && CustomLyricsStore.HasCustom("custom-funk::mc"),
                    "POST /api/lyrics/custom must store custom track lyrics: " + custJson);

                string stAfterReqJson = await (await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, baseUrl + "/api/state") { Headers = { { "Authorization", "Bearer " + bridge.AuthToken } } })).Content.ReadAsStringAsync();
                Assert(stAfterReqJson.Contains("\"lyricsNotFound\":true"), "State payload must report lyricsNotFound flag");

                var lcLocal = new LyricsClient(http);
                LyricFetchResult localFetched = await lcLocal.GetLyricsDetailedAsync("custom-funk::mc", "Custom Track", "MC", "", 60000);
                Assert(localFetched != null && localFetched.IsAutoEstimated && localFetched.Lines.Count == 2 && localFetched.Lines[0].Text == "Verso manual 1",
                    "CustomLyricsStore must resolve before network providers");

                var remCustReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/lyrics/custom");
                remCustReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                remCustReq.Content = new StringContent("{\"trackId\":\"custom-funk::mc\",\"remove\":true}", Encoding.UTF8, "application/json");
                HttpResponseMessage remCustRes = await http.SendAsync(remCustReq);
                Assert(remCustRes.StatusCode == HttpStatusCode.OK && !CustomLyricsStore.HasCustom("custom-funk::mc"),
                    "POST /api/lyrics/custom remove=true must clear saved custom lyrics");

                // 6d. Anuncio dispensado fica salvo no disco e continua oculto no /api/state
                var dismReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/chat/dismiss-announcement");
                dismReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                dismReq.Content = new StringContent("{\"key\":\"ann-123|1700000|Aviso geral\"}", Encoding.UTF8, "application/json");
                HttpResponseMessage dismRes = await http.SendAsync(dismReq);
                string dismJson = await dismRes.Content.ReadAsStringAsync();
                Assert(dismRes.StatusCode == HttpStatusCode.OK && dismJson.Contains("ann-123|1700000|Aviso geral"),
                    "POST /api/chat/dismiss-announcement must persist dismissed key: " + dismJson);
                string stDismissJson = await (await http.SendAsync(new HttpRequestMessage(HttpMethod.Get, baseUrl + "/api/state") { Headers = { { "Authorization", "Bearer " + bridge.AuthToken } } })).Content.ReadAsStringAsync();
                Assert(stDismissJson.Contains("ann-123|1700000|Aviso geral"),
                    "GET /api/state must include persisted dismissedAnnouncementKeys across restarts");

                // 7. Lock session volta a bloquear /api/state
                var lockReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/auth/lock");
                lockReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                HttpResponseMessage lockRes = await http.SendAsync(lockReq);
                Assert(lockRes.StatusCode == HttpStatusCode.OK && !AuthGate.IsAuthenticated, "Lock must clear authentication");

                // 7b. Em DEV BUILD, UID 1 NAO pode acessar /api/state nem /api/auth/register (exclusivo UID 0)
                AuthGate.AuthorizeForTests(1, "comum", "tok-u1");
                AuthGate.OverrideIsDevBuildForTests = true;
                try
                {
                    var devBlockedReq = new HttpRequestMessage(HttpMethod.Get, baseUrl + "/api/state");
                    devBlockedReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    HttpResponseMessage devBlockedRes = await http.SendAsync(devBlockedReq);
                    Assert(devBlockedRes.StatusCode == HttpStatusCode.Forbidden,
                        "DEV Build must reject /api/state with 403 Forbidden for non-owner UID 1");

                    var devRegReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/auth/register");
                    devRegReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    devRegReq.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                    HttpResponseMessage devRegRes = await http.SendAsync(devRegReq);
                    Assert(devRegRes.StatusCode == HttpStatusCode.Forbidden,
                        "DEV Build must reject /api/auth/register with 403 Forbidden");
                }
                finally
                {
                    AuthGate.OverrideIsDevBuildForTests = null;
                    AuthGate.ResetForTests();
                }

                // 8. POST /api/app/shutdown deve aguardar OnShutdownRequestedAsync terminar antes de responder 200 OK
                pauseToggled = true;
                var shutReq = new HttpRequestMessage(HttpMethod.Post, baseUrl + "/api/app/shutdown");
                shutReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                HttpResponseMessage shutRes = await http.SendAsync(shutReq);
                string shutJson = await shutRes.Content.ReadAsStringAsync();
                Assert(shutRes.StatusCode == HttpStatusCode.OK && shutJson.Contains("\"statusCleared\":true") && !pauseToggled,
                    "POST /api/app/shutdown must await async shutdown cleanup before returning 200 OK: " + shutJson);
            }
            finally
            {
                stopMock = true;
                try { mockDiscord.Stop(); } catch { }
                try { Task.WhenAny(mockLoop, Task.Delay(300)).Wait(400); } catch { }
                StartupManager.OverrideStoreFileForTests(null);
                AuthGate.ResetForTests();
            }
        }

        Console.WriteLine("[PASS] TestGuiBridgeServerAsync");
    }

    private static async Task TestCmdLyricsMenuAsync(string baseDir)
    {
        string dir = Path.Combine(baseDir, "cmd-lyrics-test");
        Directory.CreateDirectory(dir);
        TokenVault.OverrideDirectoryForTests(dir);
        ConsoleUi.Initialize(true);

        var origOut = Console.Out;
        var alertWriter = new StringWriter();
        Console.SetOut(alertWriter);
        try
        {
            ConsoleUi.PrintNotFoundAlertBox("Teste Sem Letra");
        }
        finally
        {
            Console.SetOut(origOut);
        }
        string alertText = alertWriter.ToString();
        Assert(alertText.Contains("Nao encontrei a letra de \"Teste Sem Letra\""), "CMD alert box must show not-found warning: " + alertText);

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        bool stop = false;
        Task loop = Task.Run(async delegate
        {
            while (!stop)
            {
                try
                {
                    using (var client = await listener.AcceptTcpClientAsync())
                    using (var stream = client.GetStream())
                    {
                        byte[] buf = new byte[4096];
                        int n = await stream.ReadAsync(buf, 0, buf.Length);
                        string req = Encoding.ASCII.GetString(buf, 0, n);
                        string body = req.Contains("/api/search")
                            ? "[]"
                            : (req.Contains("/search")
                                ? "{\"data\":{\"info\":[]}}"
                                : (req.Contains("/song/lyric")
                                    ? "{}"
                                    : "{\"result\":{\"songs\":[]}}"));
                        int statusCode = req.Contains("/v1/") ? 404 : 200;
                        string statusLine = statusCode == 200 ? "HTTP/1.1 200 OK" : "HTTP/1.1 404 Not Found";
                        if (statusCode == 404) body = "{\"error\":\"No lyrics found\"}";
                        byte[] payload = Encoding.UTF8.GetBytes(body);
                        byte[] hdr = Encoding.ASCII.GetBytes(
                            statusLine + "\r\nContent-Type: application/json\r\nContent-Length: " + payload.Length + "\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(hdr, 0, hdr.Length);
                        await stream.WriteAsync(payload, 0, payload.Length);
                    }
                }
                catch
                {
                    if (stop) break;
                }
            }
        });

        try
        {
            using (var http = new HttpClient())
            {
                string baseUrl = "http://127.0.0.1:" + port;
                var lc = new LyricsClient(http, baseUrl + "/api", baseUrl, baseUrl + "/api", baseUrl + "/v1");

                // 1) Busca sem resultado -> aviso; depois [2] colar letra manual -> salva; 0 -> sai
                var scriptInputs = new Queue<string>(new[]
                {
                    "1", "SemLetra", "ArtistaX",
                    "2", "[00:05.00] Verso CMD 1", "Verso CMD 2", "SALVAR",
                    "0"
                });
                bool changed = await CmdSetup.RunLyricsMenuAsync(
                    http,
                    "semletra::artistax",
                    "SemLetra",
                    "ArtistaX",
                    120000,
                    delegate { return scriptInputs.Count > 0 ? scriptInputs.Dequeue() : "0"; },
                    lc);

                Assert(changed && CustomLyricsStore.HasCustom("semletra::artistax"), "CMD lyrics menu must save manual lyrics");
                CustomLyricEntry saved = CustomLyricsStore.Get("semletra::artistax");
                Assert(saved != null && saved.RawText.Contains("Verso CMD 1"), "Saved CMD lyrics content mismatch");

                // 2) Remover letra salva via CMD [3]
                var removeInputs = new Queue<string>(new[] { "3", "0" });
                bool removedChanged = await CmdSetup.RunLyricsMenuAsync(
                    http,
                    "semletra::artistax",
                    "SemLetra",
                    "ArtistaX",
                    120000,
                    delegate { return removeInputs.Count > 0 ? removeInputs.Dequeue() : "0"; },
                    lc);
                Assert(removedChanged && !CustomLyricsStore.HasCustom("semletra::artistax"), "CMD menu option [3] must remove saved lyrics");
            }
        }
        finally
        {
            stop = true;
            try { listener.Stop(); } catch { }
            try { Task.WhenAny(loop, Task.Delay(300)).Wait(400); } catch { }
        }

        Console.WriteLine("[PASS] TestCmdLyricsMenuAsync");
    }

    private static async Task TestChatAndCmdChatAsync(string baseDir)
    {
        // 1. Teste de criptografia AES-256-CBC + HMAC-SHA256 + derivacao de topico
        string tPublic = ChatClient.ComputeTopicId("geral", "");
        string tPriv = ChatClient.ComputeTopicId("geral", "segredo");
        Assert(!string.Equals(tPublic, tPriv, StringComparison.Ordinal), "Private room password must isolate relay topic");

        string cipher = ChatClient.EncryptPacket("{\"text\":\"secreto\"}", "sala-x", "senha123");
        string plainOk;
        Assert(ChatClient.TryDecryptPacket(cipher, "sala-x", "senha123", out plainOk) && plainOk.Contains("secreto"),
            "Encrypt/Decrypt roundtrip must succeed");
        string plainBad;
        Assert(!ChatClient.TryDecryptPacket(cipher, "sala-x", "errada", out plainBad),
            "Decrypt with wrong password must fail");

        // 2. Servidor relay HTTP/NDJSON mock em loopback simulando ntfy.sh em tempo real
        var relay = new MockRelay();
        string relayUrl = relay.BaseUrl;

        string chatDir = Path.Combine(baseDir, "chat-e2e");
        Directory.CreateDirectory(chatDir);
        string cfgA = Path.Combine(chatDir, "chatA.json");
        string cfgB = Path.Combine(chatDir, "chatB.json");
        string cfgWrong = Path.Combine(chatDir, "chatWrong.json");

        // 2b. Mock Google Translate gtx endpoint em loopback para traducao automatica do Chat
        var trListener = new TcpListener(IPAddress.Loopback, 0);
        trListener.Start();
        int trPort = ((IPEndPoint)trListener.LocalEndpoint).Port;
        bool stopTr = false;
        Task trLoop = Task.Run(async delegate
        {
            while (!stopTr)
            {
                try
                {
                    using (TcpClient tc = await trListener.AcceptTcpClientAsync())
                    using (NetworkStream ns = tc.GetStream())
                    {
                        byte[] buf = new byte[4096];
                        var ms = new MemoryStream();
                        int headerEndByte = -1;
                        while (headerEndByte < 0)
                        {
                            int n = await ns.ReadAsync(buf, 0, buf.Length);
                            if (n <= 0) break;
                            ms.Write(buf, 0, n);
                            byte[] cur = ms.GetBuffer();
                            for (int i = 0; i <= (int)ms.Length - 4; i++)
                            {
                                if (cur[i] == '\r' && cur[i + 1] == '\n' && cur[i + 2] == '\r' && cur[i + 3] == '\n')
                                {
                                    headerEndByte = i;
                                    break;
                                }
                            }
                        }
                        string reqBody = "";
                        if (headerEndByte >= 0)
                        {
                            string hdr = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEndByte);
                            int cl = 0;
                            foreach (string hline in hdr.Split(new[] { "\r\n" }, StringSplitOptions.None))
                            {
                                if (hline.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                {
                                    int.TryParse(hline.Substring(15).Trim(), out cl);
                                }
                            }
                            int bs = headerEndByte + 4;
                            while ((int)ms.Length - bs < cl)
                            {
                                int more = await ns.ReadAsync(buf, 0, buf.Length);
                                if (more <= 0) break;
                                ms.Write(buf, 0, more);
                            }
                            if (ms.Length > bs)
                            {
                                reqBody = Uri.UnescapeDataString(Encoding.UTF8.GetString(ms.ToArray(), bs, (int)ms.Length - bs).Replace('+', ' '));
                            }
                        }
                        string bodyJson = reqBody.Contains("Hello")
                            ? "[[[\"Ola do EchoStatus!\",\"Hello from EchoStatus!\",null,null,1]],null,\"en\"]"
                            : "[[[\"Salve do EchoStatus!\",\"Salve do EchoStatus!\",null,null,1]],null,\"pt\"]";
                        byte[] p = Encoding.UTF8.GetBytes(bodyJson);
                        byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + p.Length + "\r\nConnection: close\r\n\r\n");
                        await ns.WriteAsync(h, 0, h.Length);
                        await ns.WriteAsync(p, 0, p.Length);
                    }
                }
                catch
                {
                    if (stopTr) break;
                }
            }
        });

        try
        {
            ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.AutoTranslateChat = true; c.ChatTranslateLang = "pt"; });
            using (var trHttp = new HttpClient())
            using (var clientA = new ChatClient(cfgA))
            using (var clientB = new ChatClient(cfgB))
            using (var clientWrong = new ChatClient(cfgWrong))
            {
                var trClient = new TranslatorClient(trHttp, "http://127.0.0.1:" + trPort + "/translate_a/single");
                clientB.SetTranslator(trClient);

                clientA.UpdatePreferences(true, "amigos-test", true, "chave123", true, relayUrl, true, "UsuarioA", true);
                clientB.UpdatePreferences(true, "amigos-test", true, "chave123", true, relayUrl, true, "UsuarioB", true);
                clientWrong.UpdatePreferences(true, "amigos-test", true, "outrasenha", true, relayUrl, false, "", true);

                clientA.Start();
                clientB.Start();
                clientWrong.Start();

                for (int w = 0; w < 30 && (!clientA.GetSnapshot(false).Connected || !clientB.GetSnapshot(false).Connected); w++)
                {
                    await Task.Delay(100);
                }
                Assert(clientA.GetSnapshot(false).Connected && clientB.GetSnapshot(false).Connected, "Both ChatClients must connect to relay stream");

                // 3. Cliente A envia mensagem em ingles -> Cliente B recebe original + traduzida para PT!
                await clientA.SendMessageAsync("Hello from EchoStatus!", "UsuarioA", "usera", "", "#1DB954", "Teste Track — Banda X");

                for (int w = 0; w < 30 && clientB.GetSnapshot(false).Messages.Count == 0; w++)
                {
                    await Task.Delay(100);
                }

                ChatRoomSnapshot snapA = clientA.GetSnapshot(false);
                ChatRoomSnapshot snapB = clientB.GetSnapshot(false);
                ChatRoomSnapshot snapWrong = clientWrong.GetSnapshot(false);

                Assert(snapA.Messages.Count == 1 && snapA.UnreadCount == 0, "Sender should have 1 deduped message and 0 unread");
                Assert(snapB.Messages.Count == 1 && snapB.UnreadCount == 1, "Receiver B must receive live message and increment unreadCount");
                Assert(snapB.Messages[0].Text == "Hello from EchoStatus!" && snapB.Messages[0].TranslatedText == "Ola do EchoStatus!" && snapB.Messages[0].SourceLang == "en" && !snapB.Messages[0].IsSelf,
                    "Receiver B message & translation mismatch: " + snapB.Messages[0].TranslatedText);
                Assert(snapWrong.Messages.Count == 0, "Client with wrong room password must not read private room");

                // 3b. Desligar AutoTranslateChat em Configuracoes oculta TranslatedText; ligar de novo restaura!
                ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.AutoTranslateChat = false; });
                ChatRoomSnapshot snapBOff = clientB.GetSnapshot(false);
                Assert(string.IsNullOrEmpty(snapBOff.Messages[0].TranslatedText) && snapBOff.Messages[0].Text == "Hello from EchoStatus!",
                    "Disabling AutoTranslateChat must hide translatedText");
                ThemeManager.UpdateAndSave(delegate(ThemeConfig c) { c.AutoTranslateChat = true; });
                ChatRoomSnapshot snapBOn = clientB.GetSnapshot(false);
                Assert(snapBOn.Messages[0].TranslatedText == "Ola do EchoStatus!", "Re-enabling AutoTranslateChat must restore translatedText");

                clientB.MarkRead();
                Assert(clientB.GetSnapshot(false).UnreadCount == 0, "MarkRead must reset unreadCount");

                // 4. CMD interactive Chat screen (/nome, /traduzir, mensagem, /musica, /sair)
                var cmdLines = new Queue<string>(new[]
                {
                    "/nome CrashCMD",
                    "/traduzir",
                    "/traduzir pt",
                    "Oi pelo terminal!",
                    "/musica",
                    "/sair"
                });
                await ChatConsoleUi.RunChatScreenAsync(
                    clientB,
                    delegate(string t) { return clientB.SendMessageAsync(t, "UsuarioB", "userb", "", "#5865F2", "Track CMD"); },
                    delegate { return cmdLines.Count > 0 ? cmdLines.Dequeue() : "/sair"; });

                for (int w = 0; w < 30 && clientA.GetSnapshot(false).Messages.Count < 2; w++)
                {
                    await Task.Delay(100);
                }
                ChatRoomSnapshot snapAfterCmd = clientA.GetSnapshot(false);
                Assert(snapAfterCmd.Messages.Count == 2 && snapAfterCmd.Messages[1].DisplayName == "CrashCMD" && snapAfterCmd.Messages[1].Text == "Oi pelo terminal!",
                    "CMD chat message must arrive encrypted to clientA");

                // 5. GuiBridge endpoints (/api/chat/messages, /api/chat/send, /api/config AutoTranslateChat)
                using (var http = new HttpClient())
                {
                    var cb = new GuiBridgeCallbacks
                    {
                        GetChatSnapshot = delegate(bool mr) { return clientA.GetSnapshot(mr); },
                        SendChatMessageAsync = delegate(string txt) { return clientA.SendMessageAsync(txt, "BridgeUser", "bridge", "", "#1DB954", ""); },
                        UpdateChatConfig = delegate(Dictionary<string, object> body)
                        {
                            if (body.ContainsKey("nickname"))
                            {
                                clientA.UpdatePreferences(false, null, false, null, false, null, true, Convert.ToString(body["nickname"]), null);
                            }
                        },
                        MarkChatRead = delegate { clientA.MarkRead(); }
                    };
                    using (var bridge = new GuiBridgeServer(http, cb))
                    {
                        bridge.Start(0);
                        string bridgeUrl = "http://127.0.0.1:" + bridge.Port;
                        AuthGate.AuthorizeForTests();

                        var sendReq = new HttpRequestMessage(HttpMethod.Post, bridgeUrl + "/api/chat/send");
                        sendReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                        sendReq.Content = new StringContent("{\"text\":\"Mensagem do Desktop!\"}", Encoding.UTF8, "application/json");
                        HttpResponseMessage sendRes = await http.SendAsync(sendReq);
                        Assert(sendRes.StatusCode == HttpStatusCode.OK, "POST /api/chat/send must succeed");

                        var cfgChatReq = new HttpRequestMessage(HttpMethod.Post, bridgeUrl + "/api/config");
                        cfgChatReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                        cfgChatReq.Content = new StringContent("{\"AutoTranslateChat\":false,\"ChatTranslateLang\":\"en\"}", Encoding.UTF8, "application/json");
                        HttpResponseMessage cfgChatRes = await http.SendAsync(cfgChatReq);
                        Assert(cfgChatRes.StatusCode == HttpStatusCode.OK && !ThemeManager.Current.AutoTranslateChat && ThemeManager.Current.ChatTranslateLang == "en",
                            "POST /api/config must persist AutoTranslateChat & ChatTranslateLang");

                        var presetReq = new HttpRequestMessage(HttpMethod.Post, bridgeUrl + "/api/config/preset");
                        presetReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                        presetReq.Content = new StringContent("{\"preset\":\"spotify\"}", Encoding.UTF8, "application/json");
                        HttpResponseMessage presetRes = await http.SendAsync(presetReq);
                        Assert(presetRes.StatusCode == HttpStatusCode.OK && !ThemeManager.Current.AutoTranslateChat && ThemeManager.Current.ChatTranslateLang == "en",
                            "POST /api/config/preset must preserve chat translation preferences");

                        var getMsgsReq = new HttpRequestMessage(HttpMethod.Get, bridgeUrl + "/api/chat/messages?read=1");
                        getMsgsReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                        string msgsJson = await (await http.SendAsync(getMsgsReq)).Content.ReadAsStringAsync();
                        Assert(msgsJson.Contains("Mensagem do Desktop!") && msgsJson.Contains("\"unreadCount\":0"),
                            "GET /api/chat/messages must list sent message and reset unreadCount");
                    }

                    // Garante que reabrir o ChatClient nao reconta mensagens ja lidas do historico
                    for (int w = 0; w < 30 && clientB.GetSnapshot(false).Messages.Count < 3; w++)
                    {
                        await Task.Delay(100);
                    }
                    clientB.MarkRead();
                    using (var clientBReopen = new ChatClient(cfgB))
                    {
                        clientBReopen.Start();
                        for (int w = 0; w < 30 && clientBReopen.GetSnapshot(false).Messages.Count < 3; w++)
                        {
                            await Task.Delay(100);
                        }
                        var reopenSnap = clientBReopen.GetSnapshot(false);
                        Assert(reopenSnap.Messages.Count >= 3 && reopenSnap.UnreadCount == 0,
                            "Reopening ChatClient must keep previously read messages at unreadCount=0");
                    }
                }
            }
        }
        finally
        {
            AuthGate.ResetForTests();
            stopTr = true;
            try { trListener.Stop(); } catch { }
            try { Task.WhenAny(trLoop, Task.Delay(300)).Wait(400); } catch { }
            relay.Dispose();
        }

        Console.WriteLine("[PASS] TestChatAndCmdChatAsync");
    }

    private sealed class MockRelay : IDisposable
    {
        private readonly TcpListener _listener;
        private readonly object _lock = new object();
        private readonly Dictionary<string, List<string>> _topicEvents = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        private readonly Dictionary<string, string> _attachments = new Dictionary<string, string>(StringComparer.Ordinal);
        private readonly List<Tuple<string, Stream>> _subscribers = new List<Tuple<string, Stream>>();
        private readonly Task _acceptTask;
        private volatile bool _stop;

        public string BaseUrl { get; private set; }

        public MockRelay()
        {
            _listener = new TcpListener(IPAddress.Loopback, 0);
            _listener.Start();
            int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
            BaseUrl = "http://127.0.0.1:" + port;
            _acceptTask = Task.Run(new Func<Task>(AcceptLoopAsync));
        }

        private async Task AcceptLoopAsync()
        {
            while (!_stop)
            {
                try
                {
                    TcpClient tcp = await _listener.AcceptTcpClientAsync();
                    Task ignoredConn = Task.Run(async delegate
                    {
                        NetworkStream stream = tcp.GetStream();
                        bool keepOpenForStream = false;
                        try
                        {
                            byte[] buf = new byte[8192];
                            int readTotal = await stream.ReadAsync(buf, 0, buf.Length);
                            if (readTotal <= 0) return;

                            string reqRaw = Encoding.UTF8.GetString(buf, 0, readTotal);
                            int hdrEnd = reqRaw.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            string hdrPart = hdrEnd >= 0 ? reqRaw.Substring(0, hdrEnd) : reqRaw;
                            string bodyPart = hdrEnd >= 0 ? reqRaw.Substring(hdrEnd + 4) : "";
                            string[] lines = hdrPart.Split(new[] { "\r\n" }, StringSplitOptions.None);
                            string[] reqLine = lines[0].Split(' ');
                            string method = reqLine.Length >= 1 ? reqLine[0] : "GET";
                            string target = reqLine.Length >= 2 ? reqLine[1] : "/";

                            int contentLength = 0;
                            foreach (string hl in lines)
                            {
                                if (hl.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                                {
                                    int.TryParse(hl.Substring("Content-Length:".Length).Trim(), out contentLength);
                                }
                            }
                            if (contentLength > 0 && Encoding.UTF8.GetByteCount(bodyPart) < contentLength)
                            {
                                var extraMs = new MemoryStream();
                                byte[] initialBody = Encoding.UTF8.GetBytes(bodyPart);
                                extraMs.Write(initialBody, 0, initialBody.Length);
                                while (extraMs.Length < contentLength)
                                {
                                    int chunk = await stream.ReadAsync(buf, 0, Math.Min(buf.Length, contentLength - (int)extraMs.Length));
                                    if (chunk <= 0) break;
                                    extraMs.Write(buf, 0, chunk);
                                }
                                bodyPart = Encoding.UTF8.GetString(extraMs.ToArray());
                            }

                            if (method == "POST")
                            {
                                string topic = target.TrimStart('/').Split('/')[0];
                                var ser = new System.Web.Script.Serialization.JavaScriptSerializer();
                                Dictionary<string, object> evObj;
                                if (Encoding.UTF8.GetByteCount(bodyPart) > 3800)
                                {
                                    string attId = Guid.NewGuid().ToString("N").Substring(0, 12);
                                    lock (_lock) { _attachments[attId] = bodyPart; }
                                    evObj = new Dictionary<string, object>
                                    {
                                        { "id", Guid.NewGuid().ToString("N").Substring(0, 12) },
                                        { "time", DateTimeOffset.UtcNow.ToUnixTimeSeconds() },
                                        { "event", "message" },
                                        { "topic", topic },
                                        { "message", "You received a file: echo.enc" },
                                        { "attachment", new Dictionary<string, object> { { "url", BaseUrl + "/att/" + attId } } }
                                    };
                                }
                                else
                                {
                                    evObj = new Dictionary<string, object>
                                    {
                                        { "id", Guid.NewGuid().ToString("N").Substring(0, 12) },
                                        { "time", DateTimeOffset.UtcNow.ToUnixTimeSeconds() },
                                        { "event", "message" },
                                        { "topic", topic },
                                        { "message", bodyPart }
                                    };
                                }
                                string evJson = ser.Serialize(evObj) + "\n";

                                List<Tuple<string, Stream>> targetsCopy;
                                lock (_lock)
                                {
                                    if (!_topicEvents.ContainsKey(topic)) _topicEvents[topic] = new List<string>();
                                    _topicEvents[topic].Add(evJson);
                                    targetsCopy = new List<Tuple<string, Stream>>(_subscribers);
                                }

                                byte[] evBytes = Encoding.UTF8.GetBytes(evJson);
                                foreach (var sub in targetsCopy)
                                {
                                    if (string.Equals(sub.Item1, topic, StringComparison.Ordinal))
                                    {
                                        try { await sub.Item2.WriteAsync(evBytes, 0, evBytes.Length); await sub.Item2.FlushAsync(); } catch { }
                                    }
                                }

                                byte[] okBody = Encoding.UTF8.GetBytes("{\"ok\":true}");
                                byte[] okHdr = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + okBody.Length + "\r\nConnection: close\r\n\r\n");
                                await stream.WriteAsync(okHdr, 0, okHdr.Length);
                                await stream.WriteAsync(okBody, 0, okBody.Length);
                                return;
                            }

                            if (method == "GET" && target.StartsWith("/att/", StringComparison.Ordinal))
                            {
                                string attId = target.Substring(5).Split('?')[0];
                                string attBody = "";
                                bool found = false;
                                lock (_lock) { found = _attachments.TryGetValue(attId, out attBody); }
                                byte[] b = Encoding.UTF8.GetBytes(found ? attBody : "");
                                string stLine = found ? "200 OK" : "404 Not Found";
                                byte[] h = Encoding.ASCII.GetBytes("HTTP/1.1 " + stLine + "\r\nContent-Type: text/plain\r\nContent-Length: " + b.Length + "\r\nConnection: close\r\n\r\n");
                                await stream.WriteAsync(h, 0, h.Length);
                                await stream.WriteAsync(b, 0, b.Length);
                                return;
                            }

                            if (method == "GET" && target.Contains("/json"))
                            {
                                string topic = target.TrimStart('/').Split('/')[0];
                                keepOpenForStream = true;
                                byte[] openHdr = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/x-ndjson; charset=utf-8\r\nConnection: keep-alive\r\n\r\n");
                                await stream.WriteAsync(openHdr, 0, openHdr.Length);
                                string openEv = "{\"id\":\"open1\",\"time\":1,\"event\":\"open\",\"topic\":\"" + topic + "\"}\n";
                                byte[] openEvBytes = Encoding.UTF8.GetBytes(openEv);
                                await stream.WriteAsync(openEvBytes, 0, openEvBytes.Length);

                                lock (_lock)
                                {
                                    if (_topicEvents.ContainsKey(topic))
                                    {
                                        foreach (string oldEv in _topicEvents[topic])
                                        {
                                            byte[] oldBytes = Encoding.UTF8.GetBytes(oldEv);
                                            stream.Write(oldBytes, 0, oldBytes.Length);
                                        }
                                    }
                                    _subscribers.Add(Tuple.Create(topic, (Stream)stream));
                                }
                                await stream.FlushAsync();

                                while (!_stop && tcp.Connected)
                                {
                                    await Task.Delay(150);
                                }
                            }
                        }
                        catch { }
                        finally
                        {
                            if (keepOpenForStream)
                            {
                                lock (_lock)
                                {
                                    _subscribers.RemoveAll(delegate(Tuple<string, Stream> s) { return ReferenceEquals(s.Item2, stream); });
                                }
                            }
                            try { tcp.Close(); } catch { }
                        }
                    });
                }
                catch
                {
                    if (_stop) break;
                }
            }
        }

        public void Dispose()
        {
            _stop = true;
            try { _listener.Stop(); } catch { }
            try { Task.WhenAny(_acceptTask, Task.Delay(300)).Wait(400); } catch { }
        }
    }

    private static async Task TestChatRolesAndModerationAsync(string baseDir)
    {
        // 1. Apenas exatamente 3 cargos administrativos: dono, adm, staff (+ membro comum "")
        Assert(ChatAdmin.NormalizeRole("dono") == "dono", "Role dono mismatch");
        Assert(ChatAdmin.NormalizeRole("ADM") == "adm", "Role adm mismatch");
        Assert(ChatAdmin.NormalizeRole("staff") == "staff", "Role staff mismatch");
        Assert(ChatAdmin.NormalizeRole("supermod") == "", "Unknown role must not grant privileges");

        Assert(ChatAdmin.HasPermission("staff", ChatPermission.Mute), "Staff must mute");
        Assert(ChatAdmin.HasPermission("staff", ChatPermission.SetNickname), "Staff must change nickname");
        Assert(ChatAdmin.HasPermission("staff", ChatPermission.DeleteMessage), "Staff must delete message");
        Assert(!ChatAdmin.HasPermission("staff", ChatPermission.Kick), "Staff must NOT kick");
        Assert(!ChatAdmin.HasPermission("staff", ChatPermission.ClearChat), "Staff must NOT clear chat");
        Assert(!ChatAdmin.HasPermission("staff", ChatPermission.Ban), "Staff must NOT ban");
        Assert(!ChatAdmin.HasPermission("staff", ChatPermission.AssignRole), "Staff must NOT assign roles");

        Assert(ChatAdmin.HasPermission("adm", ChatPermission.Kick), "ADM must kick");
        Assert(ChatAdmin.HasPermission("adm", ChatPermission.ClearChat), "ADM must clear chat");
        Assert(ChatAdmin.HasPermission("adm", ChatPermission.LockRoom), "ADM must lock room");
        Assert(!ChatAdmin.HasPermission("adm", ChatPermission.Ban), "ADM must NOT ban");
        Assert(!ChatAdmin.HasPermission("adm", ChatPermission.AssignRole), "ADM must NOT assign roles");

        Assert(ChatAdmin.HasPermission("dono", ChatPermission.Ban), "Dono must ban");
        Assert(ChatAdmin.HasPermission("dono", ChatPermission.AssignRole), "Dono must assign roles");
        Assert(!ChatAdmin.HasPermission("staff", ChatPermission.ManageDev), "Staff must NOT manage DEV role");
        Assert(!ChatAdmin.HasPermission("adm", ChatPermission.ManageDev), "ADM must NOT manage DEV role");
        Assert(!ChatAdmin.HasPermission("dono", ChatPermission.ManageDev), "Promoted Dono must NOT manage DEV role");
        Assert(ChatAdmin.CanActOnTarget("adm", "staff", ChatPermission.Kick), "ADM must act on Staff");
        Assert(!ChatAdmin.CanActOnTarget("staff", "adm", ChatPermission.Mute), "Staff must NOT mute ADM");

        // Teste de compressao GZip inline para pacotes WebRTC >1KB (evita uploads de anexo no ntfy)
        string fakeSdp = "{\"k\":\"rtc\",\"st\":\"offer\",\"p\":\"" + new string('X', 4800) + "\"}";
        string gzWrapped = ChatClient.CompressPacketIfLarge(fakeSdp);
        Assert(gzWrapped.Length < 1000 && gzWrapped.Contains("\"z\""), "GZip envelope must shrink 4.8KB SDP under 1KB: len=" + gzWrapped.Length);
        var unpackedSdp = ChatClient.DeserializePacketPayload(gzWrapped);
        Assert(unpackedSdp != null && Convert.ToString(unpackedSdp["st"]) == "offer" && Convert.ToString(unpackedSdp["p"]).Length == 4800,
            "GZip decompression must restore original SDP cleanly");

        // 2. Fluxo E2E entre Dono, ADM, Staff e Membro + sinalizacao WebRTC + GuiBridge
        string dir = Path.Combine(baseDir, "roles-e2e");
        string donoDir = Path.Combine(dir, "dono");
        string admDir = Path.Combine(dir, "adm");
        string staffDir = Path.Combine(dir, "staff");
        string memDir = Path.Combine(dir, "mem");
        Directory.CreateDirectory(donoDir);
        Directory.CreateDirectory(admDir);
        Directory.CreateDirectory(staffDir);
        Directory.CreateDirectory(memDir);

        using (var relay = new MockRelay())
        using (var dono = new ChatClient(Path.Combine(donoDir, "chat.json")))
        using (var adm = new ChatClient(Path.Combine(admDir, "chat.json")))
        using (var staff = new ChatClient(Path.Combine(staffDir, "chat.json")))
        using (var member = new ChatClient(Path.Combine(memDir, "chat.json")))
        {
            dono.SetOwnerOverrideForTests(true);
            adm.SetOwnerOverrideForTests(false);
            staff.SetOwnerOverrideForTests(false);
            member.SetOwnerOverrideForTests(false);

            string room = "admin-room";
            dono.UpdatePreferences(true, room, false, "", true, relay.BaseUrl, true, "DonoReal", false);
            adm.UpdatePreferences(true, room, false, "", true, relay.BaseUrl, true, "AdminUser", false);
            staff.UpdatePreferences(true, room, false, "", true, relay.BaseUrl, true, "StaffUser", false);
            member.UpdatePreferences(true, room, false, "", true, relay.BaseUrl, true, "MembroComum", false);

            dono.Start();
            adm.Start();
            staff.Start();
            member.Start();

            for (int i = 0; i < 40 && (!dono.GetSnapshot().Connected || !adm.GetSnapshot().Connected || !staff.GetSnapshot().Connected || !member.GetSnapshot().Connected); i++)
            {
                await Task.Delay(80);
            }

            string donoId = dono.GetSnapshot().ClientId;
            string admId = adm.GetSnapshot().ClientId;
            string staffId = staff.GetSnapshot().ClientId;
            string memberId = member.GetSnapshot().ClientId;

            await dono.SendPresenceAsync("DonoReal", "dono", "", "#FFAA00", "", false, "");
            await adm.SendPresenceAsync("AdminUser", "adm1", "", "#E11D48", "", false, "");
            await staff.SendPresenceAsync("StaffUser", "st1", "", "#10B981", "", false, "");
            await member.SendPresenceAsync("MembroComum", "mem1", "", "#3B82F6", "", false, "");

            for (int i = 0; i < 40 && dono.GetSnapshot().Peers.Count < 4; i++)
            {
                await Task.Delay(80);
            }
            Assert(dono.GetSnapshot().MyRole == "dono", "Dono must have dono role");
            Assert(adm.GetSnapshot().MyRole == "", "Non-owner starts without role");

            // Dono promove ADM e Staff
            await dono.SendModerationActionAsync("role", admId, "adm", "", "DonoReal");
            await dono.SendModerationActionAsync("role", staffId, "staff", "", "DonoReal");
            for (int i = 0; i < 40 && (adm.GetSnapshot().MyRole != "adm" || staff.GetSnapshot().MyRole != "staff"); i++)
            {
                await Task.Delay(80);
            }
            Assert(adm.GetSnapshot().MyRole == "adm", "Promoted user must become ADM");
            Assert(staff.GetSnapshot().MyRole == "staff", "Promoted user must become STAFF");

            // Staff tenta dar kick -> bloqueado; tenta banir -> bloqueado; da mute + troca apelido -> funciona
            bool staffKickBlocked = false;
            try { await staff.SendModerationActionAsync("kick", memberId, "", "", "StaffUser"); }
            catch (InvalidOperationException) { staffKickBlocked = true; }
            Assert(staffKickBlocked, "Staff MUST NOT be able to kick");

            await staff.SendModerationActionAsync("mute", memberId, "5", "", "StaffUser");
            await staff.SendModerationActionAsync("nick", memberId, "NovatoMutado", "", "StaffUser");
            for (int i = 0; i < 40 && member.GetSnapshot().MyMutedUntilMs == 0; i++)
            {
                await Task.Delay(80);
            }
            bool mutedBlocked = false;
            try { await member.SendMessageAsync("oi", "MembroComum", "mem1", "", "#1DB954", ""); }
            catch (InvalidOperationException) { mutedBlocked = true; }
            Assert(mutedBlocked, "Muted member must be blocked from sending");

            // ADM tenta banir -> bloqueado; ADM tranca sala -> sala fica locked
            bool admBanBlocked = false;
            try { await adm.SendModerationActionAsync("ban", memberId, "", "", "AdminUser"); }
            catch (InvalidOperationException) { admBanBlocked = true; }
            Assert(admBanBlocked, "ADM MUST NOT be able to ban");

            await adm.SendModerationActionAsync("lock", "", "true", "", "AdminUser");
            for (int i = 0; i < 40 && !member.GetSnapshot().RoomLocked; i++)
            {
                await Task.Delay(80);
            }
            Assert(member.GetSnapshot().RoomLocked, "RoomLocked must propagate to peers");

            // Dono bane, desbane e desmuta
            await dono.SendModerationActionAsync("ban", memberId, "", "regra", "DonoReal");
            for (int i = 0; i < 40 && !member.GetSnapshot().MyBanned; i++)
            {
                await Task.Delay(80);
            }
            Assert(member.GetSnapshot().MyBanned, "Dono ban must propagate to target");

            await dono.SendModerationActionAsync("unban", memberId, "", "", "DonoReal");
            await dono.SendModerationActionAsync("unmute", memberId, "", "", "DonoReal");
            await dono.SendModerationActionAsync("lock", "", "false", "", "DonoReal");

            // Cargo exclusivo DEV: Root Dono da DEV; mesmo usuario promovido a Dono ou ADM NAO pode dar DEV!
            Assert(dono.GetSnapshot().MyIsRootOwner && dono.GetSnapshot().MyIsDev, "Root owner must have DEV access");
            Assert(!adm.GetSnapshot().MyIsDev && !staff.GetSnapshot().MyIsDev && !member.GetSnapshot().MyIsDev,
                "Non-root users start without DEV role");

            await dono.SendModerationActionAsync("role", staffId, "dono", "", "DonoReal");
            for (int i = 0; i < 40 && staff.GetSnapshot().MyRole != "dono"; i++) await Task.Delay(80);
            Assert(staff.GetSnapshot().MyRole == "dono", "Target must receive Dono role");

            bool promotedDonoDevBlocked = false;
            try { await staff.SendModerationActionAsync("set-dev", memberId, "1", "", "StaffUser"); }
            catch (InvalidOperationException) { promotedDonoDevBlocked = true; }
            Assert(promotedDonoDevBlocked, "Promoted Dono MUST NOT be able to grant DEV role");

            bool admDevBlocked = false;
            try { await adm.SendModerationActionAsync("set-dev", memberId, "1", "", "AdminUser"); }
            catch (InvalidOperationException) { admDevBlocked = true; }
            Assert(admDevBlocked, "ADM MUST NOT be able to grant DEV role");

            await dono.SendModerationActionAsync("set-dev", admId, "1", "", "DonoReal");
            for (int i = 0; i < 40 && !adm.GetSnapshot().MyIsDev; i++) await Task.Delay(80);
            Assert(adm.GetSnapshot().MyIsDev, "Root Owner MUST successfully grant DEV role to friend");

            await dono.SendModerationActionAsync("set-dev", admId, "0", "", "DonoReal");
            for (int i = 0; i < 40 && adm.GetSnapshot().MyIsDev; i++) await Task.Delay(80);
            Assert(!adm.GetSnapshot().MyIsDev, "Root Owner MUST successfully revoke DEV role");

            // Compartilhamento de tela presence + Radar de jogo + Slash commands (/anuncio, /clear, /kick, /ajuda) + WebRTC signaling + GuiBridge endpoints
            await dono.SendPresenceAsync("DonoReal", "dono", "", "#FFAA00", "", true, "Monitor 1 (1080p)", null, null, "Counter-Strike 2");
            for (int i = 0; i < 40; i++)
            {
                ChatPeerInfo found = adm.FindPeer(donoId);
                if (found != null && found.IsSharingScreen && found.PlayingGame == "Counter-Strike 2") break;
                await Task.Delay(80);
            }
            ChatPeerInfo donoSeenByAdm = adm.FindPeer(donoId);
            Assert(donoSeenByAdm != null && donoSeenByAdm.IsSharingScreen && donoSeenByAdm.ShareTitle.Contains("Monitor") && donoSeenByAdm.PlayingGame == "Counter-Strike 2",
                "Screen share & game radar presence must propagate");

            var helpCmdRes = await dono.ExecuteSlashCommandAsync("/ajuda", "DonoReal");
            Assert(helpCmdRes.Handled && helpCmdRes.Notice.Contains("/anuncio") && helpCmdRes.Notice.Contains("/clear"),
                "/ajuda must describe slash commands");

            var memClearRes = await member.ExecuteSlashCommandAsync("/clear", "MembroComum");
            Assert(memClearRes.Handled && memClearRes.ClearLocalOnly,
                "Regular member /clear must only clear local feed");

            var staffAnuncioRes = await staff.ExecuteSlashCommandAsync("/anuncio Manutencao 20h", "StaffUser");
            Assert(staffAnuncioRes.Handled, "Staff must be allowed to publish /anuncio");
            for (int i = 0; i < 40 && (member.GetSnapshot().Announcement == null || member.GetSnapshot().Announcement.Text != "Manutencao 20h"); i++)
            {
                await Task.Delay(80);
            }
            Assert(member.GetSnapshot().Announcement != null && member.GetSnapshot().Announcement.Text == "Manutencao 20h",
                "Room announcement from /anuncio must propagate to peers");

            var staffAnuncioOff = await staff.ExecuteSlashCommandAsync("/anuncio off", "StaffUser");
            Assert(staffAnuncioOff.Handled, "/anuncio off must remove banner");
            for (int i = 0; i < 40; i++)
            {
                var annAfter = member.GetSnapshot().Announcement;
                if (annAfter == null || !annAfter.Active) break;
                await Task.Delay(80);
            }
            var finalAnn = member.GetSnapshot().Announcement;
            Assert(finalAnn == null || !finalAnn.Active, "/anuncio off must clear active announcement banner");

            var admKickSlash = await adm.ExecuteSlashCommandAsync("/kick " + memberId + " regra", "AdminUser");
            Assert(admKickSlash.Handled, "ADM /kick slash command must succeed");
            for (int i = 0; i < 40 && !member.GetSnapshot().MyBanned; i++)
            {
                await Task.Delay(80);
            }
            await dono.SendModerationActionAsync("unban", memberId, "", "", "DonoReal");
            for (int i = 0; i < 40 && member.GetSnapshot().MyBanned; i++)
            {
                await Task.Delay(80);
            }

            var donoClearRes = await dono.ExecuteSlashCommandAsync("/clear", "DonoReal");
            Assert(donoClearRes.Handled && !donoClearRes.ClearLocalOnly, "Dono /clear must clear global chat");

            await adm.SendRtcSignalAsync(donoId, "offer", "{\"type\":\"offer\",\"sdp\":\"v=0\"}");
            List<ChatRtcSignal> sigs = null;
            for (int i = 0; i < 40; i++)
            {
                sigs = dono.DrainRtcSignals();
                if (sigs != null && sigs.Count > 0) break;
                await Task.Delay(80);
            }
            Assert(sigs != null && sigs.Count == 1 && sigs[0].SignalType == "offer" && sigs[0].FromSenderId == admId,
                "WebRTC offer signal must arrive cleanly in DrainRtcSignals");

            using (var http = new HttpClient())
            {
                var cb = new GuiBridgeCallbacks
                {
                    GetChatSnapshot = delegate(bool mr) { return dono.GetSnapshot(mr); },
                    ModerationActionAsync = delegate(string a, string tg, string v, string r) { return dono.SendModerationActionAsync(a, tg, v, r, "DonoReal"); },
                    SendChatPresenceAsync = delegate(bool sh, string ti) { return dono.SendPresenceAsync("DonoReal", "dono", "", "#FFAA00", "", sh, ti); },
                    UpdateVoicePresenceAsync = delegate(bool iv, bool vm) { return dono.SendPresenceAsync("DonoReal", "dono", "", "#FFAA00", "", false, "", iv, vm); },
                    SendChatVoiceAsync = delegate(string md, int dMs) { return dono.SendVoiceMessageAsync(md, dMs, "DonoReal", "dono", "", "#FFAA00", ""); },
                    SendChatSfxAsync = delegate(string sId, string lbl, string cust) { return dono.SendSoundboardAsync(sId, lbl, cust, "DonoReal", "dono", "", "#FFAA00", ""); },
                    SendRtcSignalAsync = delegate(string to, string st, string p) { return dono.SendRtcSignalAsync(to, st, p); },
                    DrainRtcSignals = delegate { return dono.DrainRtcSignals(); }
                };
                using (var bridge = new GuiBridgeServer(http, cb))
                {
                    bridge.Start(0);
                    string bUrl = "http://127.0.0.1:" + bridge.Port;
                    AuthGate.AuthorizeForTests();

                    var modReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/chat/mod");
                    modReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    modReq.Content = new StringContent("{\"action\":\"slowmode\",\"value\":\"15\"}", Encoding.UTF8, "application/json");
                    HttpResponseMessage modRes = await http.SendAsync(modReq);
                    Assert(modRes.StatusCode == HttpStatusCode.OK && dono.GetSnapshot().SlowModeSec == 15,
                        "POST /api/chat/mod slowmode must succeed");

                    // Auditoria deve ter registrado eventos e auto-apagar registros > 30 dias
                    Assert(dono.GetSnapshot().AuditLog.Count >= 1 && dono.GetSnapshot().AuditRetentionDays == 30,
                        "AuditLog must track moderation actions with 30-day retention");
                    var auditTestRoom = ChatAdmin.NewEmptyRoom("audit-prune");
                    long nowUnix = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
                    ChatAdmin.RecordAuditEntry(auditTestRoom, new ChatAuditEntry
                    {
                        Id = "old1",
                        TimestampMs = nowUnix - (32L * 24L * 60L * 60L * 1000L),
                        ActorName = "Antigo",
                        Action = "mute"
                    });
                    ChatAdmin.RecordAuditEntry(auditTestRoom, new ChatAuditEntry
                    {
                        Id = "fresh1",
                        TimestampMs = nowUnix - (2L * 24L * 60L * 60L * 1000L),
                        ActorName = "Novo",
                        Action = "kick"
                    });
                    Assert(auditTestRoom.AuditLog.Count == 1 && auditTestRoom.AuditLog[0].Id == "fresh1",
                        "PruneExpiredAuditEntries must auto-delete entries older than 30 days");

                    var presReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/chat/presence");
                    presReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    presReq.Content = new StringContent("{\"isSharingScreen\":false,\"shareTitle\":\"\",\"inVoiceCall\":true,\"voiceMuted\":false}", Encoding.UTF8, "application/json");
                    HttpResponseMessage presRes = await http.SendAsync(presReq);
                    Assert(presRes.StatusCode == HttpStatusCode.OK, "POST /api/chat/presence must succeed");

                    // Mensagem de Voz > 4KB (simula ntfy auto-attachment -> GET /att/...) + Soundboard SFX
                    string bigAudioData = "data:audio/webm;base64," + new string('A', 6000);
                    var voiceReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/chat/voice");
                    voiceReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    voiceReq.Content = new StringContent("{\"mediaData\":\"" + bigAudioData + "\",\"durationMs\":3500}", Encoding.UTF8, "application/json");
                    HttpResponseMessage voiceRes = await http.SendAsync(voiceReq);
                    Assert(voiceRes.StatusCode == HttpStatusCode.OK, "POST /api/chat/voice must succeed");

                    var sfxReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/chat/sfx");
                    sfxReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    sfxReq.Content = new StringContent("{\"soundId\":\"airhorn\",\"label\":\"Buzina\"}", Encoding.UTF8, "application/json");
                    HttpResponseMessage sfxRes = await http.SendAsync(sfxReq);
                    Assert(sfxRes.StatusCode == HttpStatusCode.OK, "POST /api/chat/sfx must succeed");

                    for (int i = 0; i < 40; i++)
                    {
                        var admMsgs = adm.GetSnapshot().Messages;
                        bool hasVoice = admMsgs.Exists(delegate(ChatMessage m) { return m.MsgKind == "voice" && m.MediaData.Length > 5000; });
                        bool hasSfx = admMsgs.Exists(delegate(ChatMessage m) { return m.MsgKind == "sfx" && m.MediaLabel == "Buzina"; });
                        if (hasVoice && hasSfx) break;
                        await Task.Delay(80);
                    }
                    Assert(adm.GetSnapshot().Messages.Exists(delegate(ChatMessage m) { return m.MsgKind == "voice" && m.MediaData.Length > 5000; }),
                        "Voice message >4KB must decrypt seamlessly over attachment relay");
                    Assert(adm.GetSnapshot().Messages.Exists(delegate(ChatMessage m) { return m.MsgKind == "sfx" && m.MediaLabel == "Buzina"; }),
                        "Soundboard SFX must arrive encrypted to room peers");

                    var sigReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/chat/rtc/signal");
                    sigReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    sigReq.Content = new StringContent("{\"toSenderId\":\"" + admId + "\",\"signalType\":\"answer\",\"payloadJson\":\"{}\"}", Encoding.UTF8, "application/json");
                    HttpResponseMessage sigRes = await http.SendAsync(sigReq);
                    Assert(sigRes.StatusCode == HttpStatusCode.OK, "POST /api/chat/rtc/signal must succeed");

                    var drainReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/chat/rtc/signals");
                    drainReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    HttpResponseMessage drainRes = await http.SendAsync(drainReq);
                    Assert(drainRes.StatusCode == HttpStatusCode.OK, "GET /api/chat/rtc/signals must succeed");
                }
            }
        }
        AuthGate.ResetForTests();
        Console.WriteLine("[PASS] TestChatRolesAndModerationAsync");
    }

    private static void TestScreenRecorderCmd(string baseDir)
    {
        string recDir = Path.Combine(baseDir, "screen-rec");
        Directory.CreateDirectory(recDir);

        try
        {
            string png = ScreenRecorderCmd.CaptureScreenshotPng(recDir);
            Assert(File.Exists(png) && new FileInfo(png).Length > 100, "PNG screenshot must exist and be non-empty");
            byte[] pngHead = File.ReadAllBytes(png);
            Assert(pngHead.Length > 8 && pngHead[0] == 0x89 && pngHead[1] == 0x50, "Screenshot must have valid PNG header");

            int frames = 0;
            using (var cts = new CancellationTokenSource(260))
            {
                string avi = ScreenRecorderCmd.RecordScreenToAvi(6, cts.Token, out frames, recDir);
                Assert(File.Exists(avi) && frames >= 1 && new FileInfo(avi).Length > 512, "AVI recording must exist with >= 1 frame");
                using (var fs = File.OpenRead(avi))
                {
                    byte[] hdr = new byte[12];
                    int read = fs.Read(hdr, 0, 12);
                    Assert(read == 12 && Encoding.ASCII.GetString(hdr, 0, 4) == "RIFF" && Encoding.ASCII.GetString(hdr, 8, 4) == "AVI ",
                        "Recording must have valid RIFF AVI header");
                }
            }
        }
        catch (System.ComponentModel.Win32Exception)
        {
            // Headless / session-0 CI without desktop display handle: verify directory resolver still valid
            Assert(!string.IsNullOrEmpty(ScreenRecorderCmd.OutputDirectory), "OutputDirectory must resolve");
        }

        // Teste rapido de gravacao WASAPI Loopback do sistema em WAV (ou graceful skip em ambiente sem audio)
        try
        {
            int wavDur = 0;
            using (var ctsAud = new CancellationTokenSource(220))
            {
                string wav = AudioRecorderCmd.RecordSystemAudioToWav(ctsAud.Token, out wavDur, recDir);
                Assert(File.Exists(wav) && new FileInfo(wav).Length >= 44, "WAV file must exist with RIFF header");
                using (var fs = File.OpenRead(wav))
                {
                    byte[] hdr = new byte[12];
                    int read = fs.Read(hdr, 0, 12);
                    Assert(read == 12 && Encoding.ASCII.GetString(hdr, 0, 4) == "RIFF" && Encoding.ASCII.GetString(hdr, 8, 4) == "WAVE",
                        "System audio recording must have valid RIFF WAVE header");
                }
            }
        }
        catch (InvalidOperationException)
        {
        }
        catch (System.Runtime.InteropServices.COMException)
        {
        }
        Console.WriteLine("[PASS] TestScreenRecorderCmd");
    }

    private static async Task TestDiscordClonerAsync(string baseDir)
    {
        string clonerDir = Path.Combine(baseDir, "cloner-test");
        string picDir = Path.Combine(clonerDir, "pictures");
        string bakDir = Path.Combine(clonerDir, "backups");
        Directory.CreateDirectory(clonerDir);
        Directory.CreateDirectory(picDir);
        Directory.CreateDirectory(bakDir);

        TokenVault.OverrideDirectoryForTests(clonerDir);
        AuthGate.AuthorizeForTests();
        TokenVault.SaveAccount("ClonerAcc", "tok.cloner.1234567890", "meu_user_proprio");
        Assert(TokenVault.LoginAccount("ClonerAcc") != null, "Cloner test account must log in");

        var recordedRequests = new List<string>();
        var deletedDmMsgIds = new List<string>();
        var leftGuildIds = new List<string>();
        string capturedMePatchBody = "";
        string capturedBioPatchBody = "";
        string capturedTextChanPostBody = "";
        object reqLock = new object();
        int nextCreatedRole = 99000000000000001L > int.MaxValue ? 1 : 1;
        long createdRoleSeq = 99000000000000000L;
        long createdChanSeq = 88000000000000000L;
        byte[] tinyPng = new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0x00, 0x00, 0x00, 0x0D };

        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int mockPort = ((IPEndPoint)listener.LocalEndpoint).Port;
        string mockBase = "http://127.0.0.1:" + mockPort;
        bool stopMock = false;

        Task mockLoop = Task.Run(async delegate
        {
            while (!stopMock)
            {
                try
                {
                    using (TcpClient tc = await listener.AcceptTcpClientAsync())
                    using (NetworkStream ns = tc.GetStream())
                    {
                        var ms = new MemoryStream();
                        byte[] buf = new byte[4096];
                        int headerEnd = -1;
                        while (headerEnd < 0)
                        {
                            int n = await ns.ReadAsync(buf, 0, buf.Length);
                            if (n <= 0) break;
                            ms.Write(buf, 0, n);
                            byte[] raw = ms.GetBuffer();
                            for (int i = 0; i <= (int)ms.Length - 4; i++)
                            {
                                if (raw[i] == '\r' && raw[i + 1] == '\n' && raw[i + 2] == '\r' && raw[i + 3] == '\n')
                                {
                                    headerEnd = i + 4;
                                    break;
                                }
                            }
                        }
                        if (headerEnd < 0) continue;

                        string hdrStr = Encoding.ASCII.GetString(ms.GetBuffer(), 0, headerEnd);
                        string[] hdrLines = hdrStr.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries);
                        string[] reqParts = hdrLines[0].Split(' ');
                        string method = reqParts[0].ToUpperInvariant();
                        string reqPath = reqParts.Length > 1 ? reqParts[1] : "/";
                        int contentLen = 0;
                        foreach (string h in hdrLines)
                        {
                            if (h.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                            {
                                int.TryParse(h.Substring("Content-Length:".Length).Trim(), out contentLen);
                            }
                        }
                        while ((int)ms.Length - headerEnd < contentLen)
                        {
                            int n = await ns.ReadAsync(buf, 0, buf.Length);
                            if (n <= 0) break;
                            ms.Write(buf, 0, n);
                        }
                        string reqBody = contentLen > 0
                            ? Encoding.UTF8.GetString(ms.GetBuffer(), headerEnd, Math.Min(contentLen, (int)ms.Length - headerEnd))
                            : "";

                        lock (reqLock)
                        {
                            recordedRequests.Add(method + " " + reqPath);
                        }

                        int code = 200;
                        string ctype = "application/json; charset=utf-8";
                        byte[] respBytes = Encoding.UTF8.GetBytes("{}");

                        string pathNoQuery = reqPath;
                        int qIdx = pathNoQuery.IndexOf('?');
                        if (qIdx >= 0) pathNoQuery = pathNoQuery.Substring(0, qIdx);

                        if (pathNoQuery.StartsWith("/icons/") || pathNoQuery.StartsWith("/avatars/") || pathNoQuery.StartsWith("/banners/") || pathNoQuery.StartsWith("/emojis/") || pathNoQuery.StartsWith("/stickers/"))
                        {
                            ctype = "image/png";
                            respBytes = tinyPng;
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/users/@me/guilds")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"11111111111111111\",\"name\":\"Origem Top\",\"icon\":\"iconorig\",\"owner\":false,\"permissions\":\"0\"},{\"id\":\"22222222222222222\",\"name\":\"Destino Vazio\",\"icon\":null,\"owner\":true,\"permissions\":\"8\"}]");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/11111111111111111")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"11111111111111111\",\"name\":\"Origem Top\",\"icon\":\"iconorig\",\"banner\":\"bannerorig\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/22222222222222222")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"22222222222222222\",\"name\":\"Destino Vazio\",\"icon\":null}");
                        }
                        else if (method == "PATCH" && pathNoQuery == "/api/v9/guilds/22222222222222222")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"22222222222222222\",\"name\":\"Origem Top\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/11111111111111111/roles")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"11111111111111111\",\"name\":\"@everyone\",\"permissions\":\"1024\",\"position\":0},{\"id\":\"55555555555555555\",\"name\":\"VIP\",\"permissions\":\"8\",\"color\":16733440,\"hoist\":true,\"mentionable\":false,\"position\":2,\"managed\":false}]");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/22222222222222222/roles")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"22222222222222222\",\"name\":\"@everyone\",\"permissions\":\"0\",\"position\":0},{\"id\":\"66666666666666666\",\"name\":\"AntigoCargo\",\"permissions\":\"0\",\"position\":1,\"managed\":false}]");
                        }
                        else if (method == "DELETE" && pathNoQuery.StartsWith("/api/v9/guilds/22222222222222222/roles/"))
                        {
                            code = 204;
                            respBytes = new byte[0];
                        }
                        else if (method == "PATCH" && pathNoQuery.StartsWith("/api/v9/guilds/22222222222222222/roles/"))
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"ok\":true}");
                        }
                        else if (method == "POST" && pathNoQuery == "/api/v9/guilds/22222222222222222/roles")
                        {
                            long rid = System.Threading.Interlocked.Increment(ref createdRoleSeq);
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"" + rid + "\",\"name\":\"VIP\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/11111111111111111/channels")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"44444444444444441\",\"name\":\"Comunidade\",\"type\":4,\"position\":0,\"permission_overwrites\":[]},{\"id\":\"44444444444444442\",\"name\":\"chat-geral\",\"type\":0,\"position\":1,\"parent_id\":\"44444444444444441\",\"topic\":\"Regras\",\"permission_overwrites\":[{\"id\":\"55555555555555555\",\"type\":0,\"allow\":\"2048\",\"deny\":\"0\"}]},{\"id\":\"44444444444444443\",\"name\":\"Call 1\",\"type\":2,\"position\":2,\"parent_id\":\"44444444444444441\",\"bitrate\":64000,\"user_limit\":5,\"permission_overwrites\":[]}]");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/22222222222222222/channels")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"77777777777777771\",\"name\":\"old-general\",\"type\":0,\"position\":0}]");
                        }
                        else if (method == "DELETE" && pathNoQuery.StartsWith("/api/v9/channels/66666666666666669/messages/"))
                        {
                            string delId = pathNoQuery.Substring("/api/v9/channels/66666666666666669/messages/".Length);
                            lock (reqLock) { deletedDmMsgIds.Add(delId); }
                            code = 204;
                            respBytes = new byte[0];
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/channels/55555555555555559")
                        {
                            code = 404;
                            respBytes = Encoding.UTF8.GetBytes("{\"message\":\"Unknown Channel\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/users/55555555555555559")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"55555555555555559\",\"username\":\"amigo_dm\",\"global_name\":\"Amigo DM\",\"avatar\":\"dmav1\"}");
                        }
                        else if (method == "POST" && pathNoQuery == "/api/v9/users/@me/channels")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"66666666666666669\",\"type\":1}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/channels/66666666666666669/messages")
                        {
                            DateTimeOffset nowUtc = DateTimeOffset.UtcNow;
                            string t1 = nowUtc.AddHours(-1).ToString("o");
                            string t2 = nowUtc.AddHours(-2).ToString("o");
                            string t3 = nowUtc.AddHours(-3).ToString("o");
                            string t4 = nowUtc.AddHours(-48).ToString("o");
                            string dmMsgsJson = "[" +
                                "{\"id\":\"7001\",\"type\":0,\"timestamp\":\"" + t1 + "\",\"author\":{\"id\":\"10000000000000001\",\"username\":\"meu_user_proprio\"},\"content\":\"Minha msg recente\"}," +
                                "{\"id\":\"7002\",\"type\":0,\"timestamp\":\"" + t2 + "\",\"author\":{\"id\":\"55555555555555559\",\"username\":\"amigo_dm\"},\"content\":\"Msg do amigo\"}," +
                                "{\"id\":\"7003\",\"type\":3,\"timestamp\":\"" + t3 + "\",\"author\":{\"id\":\"10000000000000001\",\"username\":\"meu_user_proprio\"},\"content\":\"System call notice\"}," +
                                "{\"id\":\"7004\",\"type\":0,\"timestamp\":\"" + t4 + "\",\"author\":{\"id\":\"10000000000000001\",\"username\":\"meu_user_proprio\"},\"content\":\"Minha msg antiga 48h\"}" +
                                "]";
                            respBytes = Encoding.UTF8.GetBytes(dmMsgsJson);
                        }
                        else if (method == "DELETE" && pathNoQuery.StartsWith("/api/v9/channels/"))
                        {
                            code = 204;
                            respBytes = new byte[0];
                        }
                        else if (method == "POST" && pathNoQuery == "/api/v9/guilds/22222222222222222/channels")
                        {
                            long cid = System.Threading.Interlocked.Increment(ref createdChanSeq);
                            if (reqBody.Contains("\"type\":0")) capturedTextChanPostBody = reqBody;
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"" + cid + "\",\"name\":\"cloned\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/11111111111111111/emojis")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"81111111111111111\",\"name\":\"echo_fire\",\"animated\":false}]");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/22222222222222222/emojis")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"82222222222222222\",\"name\":\"old_emoji\",\"animated\":false}]");
                        }
                        else if (method == "DELETE" && pathNoQuery.StartsWith("/api/v9/guilds/22222222222222222/emojis/"))
                        {
                            code = 204;
                            respBytes = new byte[0];
                        }
                        else if (method == "POST" && pathNoQuery == "/api/v9/guilds/22222222222222222/emojis")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"83333333333333333\",\"name\":\"echo_fire\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/11111111111111111/stickers")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"91111111111111111\",\"name\":\"echo_sticker\",\"tags\":\"fire\",\"description\":\"top\",\"format_type\":1}]");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/guilds/22222222222222222/stickers")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[]");
                        }
                        else if (method == "POST" && pathNoQuery == "/api/v9/guilds/22222222222222222/stickers")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"93333333333333333\",\"name\":\"echo_sticker\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/users/33333333333333333/profile")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"user\":{\"id\":\"33333333333333333\",\"username\":\"alvo_original\",\"global_name\":\"Alvo Top\",\"avatar\":\"av123\",\"banner\":\"bn456\",\"accent_color\":16733440,\"public_flags\":64},\"user_profile\":{\"bio\":\"Bio do alvo\",\"pronouns\":\"ele/dele\"}}");
                        }
                        else if (method == "PATCH" && pathNoQuery == "/api/v9/users/@me")
                        {
                            capturedMePatchBody = reqBody;
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"10000000000000001\",\"username\":\"meu_user_proprio\",\"global_name\":\"Alvo Top\",\"avatar\":\"av_new\"}");
                        }
                        else if (method == "PATCH" && pathNoQuery == "/api/v9/users/@me/profile")
                        {
                            capturedBioPatchBody = reqBody;
                            respBytes = Encoding.UTF8.GetBytes("{\"bio\":\"Bio do alvo\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/users/@me")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"10000000000000001\",\"username\":\"meu_user_proprio\",\"global_name\":\"Alvo Top\",\"avatar\":\"av_new\",\"accent_color\":16733440}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/channels/44444444444444442")
                        {
                            respBytes = Encoding.UTF8.GetBytes("{\"id\":\"44444444444444442\",\"name\":\"chat-geral\"}");
                        }
                        else if (method == "GET" && pathNoQuery == "/api/v9/channels/44444444444444442/messages")
                        {
                            respBytes = Encoding.UTF8.GetBytes("[{\"id\":\"9002\",\"timestamp\":\"2026-12-05T03:01:00Z\",\"author\":{\"username\":\"ana\"},\"content\":\"Segunda mensagem\",\"attachments\":[]},{\"id\":\"9001\",\"timestamp\":\"2026-12-05T03:00:00Z\",\"author\":{\"username\":\"bruno\"},\"content\":\"Primeira mensagem\",\"attachments\":[]}]");
                        }
                        else if (method == "DELETE" && pathNoQuery.StartsWith("/api/v9/users/@me/guilds/"))
                        {
                            string gidLeft = pathNoQuery.Substring("/api/v9/users/@me/guilds/".Length);
                            lock (reqLock) { leftGuildIds.Add(gidLeft); }
                            code = 204;
                            respBytes = new byte[0];
                        }

                        string statusText = code == 204 ? "204 No Content" : (code == 404 ? "404 Not Found" : "200 OK");
                        byte[] hdrBytes = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 " + statusText + "\r\nContent-Type: " + ctype + "\r\nContent-Length: " + respBytes.Length + "\r\nConnection: close\r\n\r\n");
                        await ns.WriteAsync(hdrBytes, 0, hdrBytes.Length);
                        if (respBytes.Length > 0) await ns.WriteAsync(respBytes, 0, respBytes.Length);
                    }
                }
                catch { if (stopMock) break; }
            }
        });

        try
        {
            using (var http = new HttpClient())
            using (var cloner = new DiscordCloner(http, mockBase + "/api/v9", mockBase))
            using (var bridge = new GuiBridgeServer(http, new GuiBridgeCallbacks { ClonerOverride = cloner }, "cloner-bridge-tok"))
            {
                bridge.Start();
                string bUrl = "http://127.0.0.1:" + bridge.Port;

                // 1. Listar servidores
                var gReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/discord/guilds");
                gReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                HttpResponseMessage gRes = await http.SendAsync(gReq);
                string gRaw = await gRes.Content.ReadAsStringAsync();
                Assert(gRes.IsSuccessStatusCode && gRaw.Contains("Origem Top") && gRaw.Contains("Destino Vazio"),
                    "GET /api/discord/guilds must list source and target guilds: " + gRaw);

                // 2. Clonar servidor completo e acompanhar progresso
                var cReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/discord/clone-server");
                cReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                cReq.Content = new StringContent(
                    "{\"sourceGuildId\":\"11111111111111111\",\"targetGuildId\":\"22222222222222222\",\"cloneBasics\":true,\"cloneRoles\":true,\"cloneChannels\":true,\"cloneEmojis\":true,\"cloneStickers\":true}",
                    Encoding.UTF8, "application/json");
                HttpResponseMessage cRes = await http.SendAsync(cReq);
                Assert(cRes.IsSuccessStatusCode, "POST /api/discord/clone-server must start");

                string lastStatus = "";
                bool done = false;
                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(200);
                    var sReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/discord/clone-server/status");
                    sReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    lastStatus = await (await http.SendAsync(sReq)).Content.ReadAsStringAsync();
                    if (lastStatus.Contains("\"finished\":true")) { done = true; break; }
                }
                Assert(done && lastStatus.Contains("\"phase\":\"completed\""), "Clone server must finish cleanly: " + lastStatus);
                Assert(lastStatus.Contains("\"errors\":0"), "Clone server must finish with 0 errors: " + lastStatus);
                Assert(lastStatus.Contains("\"rolesCreated\":1") && lastStatus.Contains("\"categoriesCreated\":1") &&
                       lastStatus.Contains("\"channelsCreated\":2") && lastStatus.Contains("\"emojisCreated\":1") &&
                       lastStatus.Contains("\"stickersCreated\":1"),
                    "Clone counters mismatch: " + lastStatus);
                Assert(capturedTextChanPostBody.Contains("99000000000000001") && !capturedTextChanPostBody.Contains("55555555555555555"),
                    "Channel permission overwrites must remap source role ID to newly created role ID: " + capturedTextChanPostBody);

                // 3. Inspecionar perfil do usuario
                var iReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/discord/profile/inspect");
                iReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                iReq.Content = new StringContent("{\"userId\":\"33333333333333333\"}", Encoding.UTF8, "application/json");
                string iRaw = await (await http.SendAsync(iReq)).Content.ReadAsStringAsync();
                Assert(iRaw.Contains("Alvo Top") && iRaw.Contains("alvo_original") && iRaw.Contains("#FF5500"),
                    "Inspect profile mismatch: " + iRaw);

                // 4. Clonar perfil localmente SEM alterar @username
                var plReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/discord/profile/clone");
                plReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                plReq.Content = new StringContent(
                    "{\"userId\":\"33333333333333333\",\"target\":\"local\",\"cloneDisplayName\":true,\"cloneAvatar\":true,\"cloneBanner\":true,\"cloneBannerColor\":true,\"cloneBio\":true}",
                    Encoding.UTF8, "application/json");
                string plRaw = await (await http.SendAsync(plReq)).Content.ReadAsStringAsync();
                AccountProfile storedProf = ProfileStore.Get("ClonerAcc");
                Assert(plRaw.Contains("\"ok\":true") && storedProf != null && storedProf.CustomDisplayName == "Alvo Top",
                    "Local profile clone must update CustomDisplayName");
                Assert(string.IsNullOrEmpty(storedProf.CustomHandle) && TokenVault.LoginAccount("ClonerAcc").Username == "meu_user_proprio",
                    "Local profile clone must NEVER overwrite CustomHandle/@username");
                Assert(storedProf.CustomAvatarDataUrl != null && storedProf.CustomAvatarDataUrl.StartsWith("data:image/png;base64,"),
                    "Local profile clone must embed avatar image");

                // 5. Clonar perfil para a conta Discord mantendo @username intacto
                var pdReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/discord/profile/clone");
                pdReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                pdReq.Content = new StringContent(
                    "{\"userId\":\"33333333333333333\",\"target\":\"discord\",\"cloneDisplayName\":true,\"cloneAvatar\":true,\"cloneBanner\":true,\"cloneBannerColor\":true,\"cloneBio\":true}",
                    Encoding.UTF8, "application/json");
                string pdRaw = await (await http.SendAsync(pdReq)).Content.ReadAsStringAsync();
                Assert(pdRaw.Contains("\"ok\":true"), "Discord profile clone must succeed: " + pdRaw);
                Assert(capturedMePatchBody.Contains("\"global_name\":\"Alvo Top\"") && capturedMePatchBody.Contains("\"avatar\"") && capturedBioPatchBody.Contains("Bio do alvo"),
                    "PATCH /users/@me and /profile must update display name, avatar, and bio");
                Assert(!capturedMePatchBody.Contains("\"username\""),
                    "CRITICAL: PATCH /users/@me must NEVER contain 'username' field! Body: " + capturedMePatchBody);

                // 6. Extrair midias, exportar JSON e fazer backup de mensagens em pasta temporaria isolada
                var scraped = await cloner.ScrapeServerMediaAsync("tok.cloner.1234567890", "11111111111111111", picDir);
                Assert(Convert.ToInt32(scraped["count"]) == 4 && Directory.Exists(Convert.ToString(scraped["folderPath"])),
                    "Scraper must download icon, banner, emoji and sticker (4 files)");

                var exported = await cloner.ExportServerJsonAsync("tok.cloner.1234567890", "11111111111111111", bakDir);
                string exportFile = Convert.ToString(exported["filePath"]);
                Assert(File.Exists(exportFile) && File.ReadAllText(exportFile).Contains("Origem Top"),
                    "Exported JSON file must exist and contain guild structure");

                var backup = await cloner.BackupChannelMessagesAsync("tok.cloner.1234567890", "44444444444444442", 100, bakDir);
                string txtBak = Convert.ToString(backup["txtPath"]);
                string jsonBak = Convert.ToString(backup["jsonPath"]);
                Assert(File.Exists(txtBak) && File.Exists(jsonBak) && Convert.ToInt32(backup["count"]) == 2,
                    "Channel backup must generate TXT and JSON with 2 messages");
                Assert(File.ReadAllText(txtBak).Contains("Primeira mensagem") && File.ReadAllText(txtBak).Contains("Segunda mensagem"),
                    "Channel backup TXT must preserve chronological message text");
                Assert(nextCreatedRole == 1 && recordedRequests.Count > 10, "Sanity check on mock requests");

                // 7. Limpar DM por ID de usuario com filtro por tempo (BrunnoClear)
                long cutoff24hMs = DateTimeOffset.UtcNow.AddHours(-24).ToUnixTimeMilliseconds();
                bool olderHit = false;
                var sysMsg = new Dictionary<string, object>
                {
                    { "type", 3 },
                    { "timestamp", DateTimeOffset.UtcNow.AddMinutes(-5).ToString("o") },
                    { "author", new Dictionary<string, object> { { "id", "10000000000000001" } } }
                };
                Assert(!DiscordCloner.ShouldIncludeMessageForDmClear(sysMsg, "10000000000000001", cutoff24hMs, 0, out olderHit) && !olderHit,
                    "System message type=3 must never be marked for DM deletion");

                var dmReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/discord/clear-dm");
                dmReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                dmReq.Content = new StringContent(
                    "{\"targetId\":\"55555555555555559\",\"afterUtcMs\":" + cutoff24hMs + ",\"beforeUtcMs\":0,\"timeFilterLabel\":\"Ultimas 24 horas\",\"delayMs\":300,\"backupBeforeDelete\":false}",
                    Encoding.UTF8, "application/json");
                HttpResponseMessage dmRes = await http.SendAsync(dmReq);
                string dmRaw = await dmRes.Content.ReadAsStringAsync();
                Assert(dmRes.IsSuccessStatusCode && dmRaw.Contains("\"ok\":true"), "POST /api/discord/clear-dm must start: " + dmRaw);

                string dmStatusRaw = "";
                bool dmDone = false;
                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(150);
                    var dsReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/discord/clear-dm/status");
                    dsReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    dmStatusRaw = await (await http.SendAsync(dsReq)).Content.ReadAsStringAsync();
                    if (dmStatusRaw.Contains("\"finished\":true")) { dmDone = true; break; }
                }
                Assert(dmDone && dmStatusRaw.Contains("\"phase\":\"completed\""), "Clear DM must complete cleanly: " + dmStatusRaw);
                Assert(dmStatusRaw.Contains("\"deletedCount\":1") && dmStatusRaw.Contains("\"targetUsername\":\"Amigo DM\""),
                    "Clear DM must delete only the 1 own message inside 24h window: " + dmStatusRaw);
                lock (reqLock)
                {
                    Assert(deletedDmMsgIds.Count == 1 && deletedDmMsgIds[0] == "7001",
                        "Expected ONLY message 7001 deleted; got: " + string.Join(",", deletedDmMsgIds));
                }

                // 8. Sair de servidores em massa (protegendo servidor onde e Dono)
                var lgReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/discord/leave-guilds");
                lgReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                lgReq.Content = new StringContent(
                    "{\"guildIds\":[\"11111111111111111\",\"22222222222222222\"],\"delayMs\":400}",
                    Encoding.UTF8, "application/json");
                HttpResponseMessage lgRes = await http.SendAsync(lgReq);
                string lgRaw = await lgRes.Content.ReadAsStringAsync();
                Assert(lgRes.IsSuccessStatusCode && lgRaw.Contains("\"ok\":true"), "POST /api/discord/leave-guilds must start: " + lgRaw);

                string lgStatusRaw = "";
                bool lgDone = false;
                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(150);
                    var lgsReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/discord/leave-guilds/status");
                    lgsReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    lgStatusRaw = await (await http.SendAsync(lgsReq)).Content.ReadAsStringAsync();
                    if (lgStatusRaw.Contains("\"finished\":true")) { lgDone = true; break; }
                }
                Assert(lgDone && lgStatusRaw.Contains("\"phase\":\"completed\"") &&
                       lgStatusRaw.Contains("\"leftCount\":1") && lgStatusRaw.Contains("\"skippedCount\":1"),
                    "Leave guilds must leave 1 non-owned guild and protect 1 owned guild: " + lgStatusRaw);
                lock (reqLock)
                {
                    Assert(leftGuildIds.Count == 1 && leftGuildIds[0] == "11111111111111111",
                        "Expected ONLY non-owned guild 111... left; got: " + string.Join(",", leftGuildIds));
                }
            }
        }
        finally
        {
            AuthGate.ResetForTests();
            stopMock = true;
            try { listener.Stop(); } catch { }
            try { Task.WhenAny(mockLoop, Task.Delay(300)).Wait(400); } catch { }
        }

        Console.WriteLine("[PASS] TestDiscordClonerAsync");
    }

    private static byte[] BuildWsTextFrame(string json)
    {
        byte[] payload = Encoding.UTF8.GetBytes(json);
        var ms = new MemoryStream();
        ms.WriteByte(0x81); // FIN + text frame
        if (payload.Length < 126)
        {
            ms.WriteByte((byte)payload.Length);
        }
        else if (payload.Length <= 65535)
        {
            ms.WriteByte(126);
            ms.WriteByte((byte)((payload.Length >> 8) & 0xFF));
            ms.WriteByte((byte)(payload.Length & 0xFF));
        }
        else
        {
            ms.WriteByte(127);
            byte[] len8 = BitConverter.GetBytes((ulong)payload.Length);
            if (BitConverter.IsLittleEndian) Array.Reverse(len8);
            ms.Write(len8, 0, 8);
        }
        ms.Write(payload, 0, payload.Length);
        return ms.ToArray();
    }

    private static async Task<string> ReadWsClientTextFrameAsync(NetworkStream ns)
    {
        byte[] hdr = new byte[2];
        int n = 0;
        while (n < 2)
        {
            int r = await ns.ReadAsync(hdr, n, 2 - n);
            if (r <= 0) return null;
            n += r;
        }
        bool masked = (hdr[1] & 0x80) != 0;
        int len = hdr[1] & 0x7F;
        if (len == 126)
        {
            byte[] ext = new byte[2];
            int rn = 0;
            while (rn < 2)
            {
                int r = await ns.ReadAsync(ext, rn, 2 - rn);
                if (r <= 0) return null;
                rn += r;
            }
            len = (ext[0] << 8) | ext[1];
        }
        byte[] mask = new byte[4];
        if (masked)
        {
            int mn = 0;
            while (mn < 4)
            {
                int r = await ns.ReadAsync(mask, mn, 4 - mn);
                if (r <= 0) return null;
                mn += r;
            }
        }
        byte[] payload = new byte[len];
        int pn = 0;
        while (pn < len)
        {
            int r = await ns.ReadAsync(payload, pn, len - pn);
            if (r <= 0) return null;
            pn += r;
        }
        if (masked)
        {
            for (int i = 0; i < len; i++) payload[i] ^= mask[i % 4];
        }
        return Encoding.UTF8.GetString(payload);
    }

    private static async Task TestGameDetectorPackageAndMonitorAsync(string baseDir)
    {
        string testDir = Path.Combine(baseDir, "gpm-test");
        Directory.CreateDirectory(testDir);
        TokenVault.OverrideDirectoryForTests(testDir);
        AuthGate.AuthorizeForTests();
        TokenVault.SaveAccount("MonitorAcc", "tok.monitor.1234567890", "monitor_user");
        Assert(TokenVault.LoginAccount("MonitorAcc") != null, "Monitor account login failed");

        // 1. GameDetector matching (builtins + custom rules + override)
        DetectedGameInfo builtinHit = GameDetector.MatchRunningExecutables(new[] { "explorer.exe", "cs2.exe" }, null);
        Assert(builtinHit.Detected && builtinHit.DisplayName == "Counter-Strike 2", "CS2 builtin game rule must match");

        DetectedGameInfo customHit = GameDetector.MatchRunningExecutables(
            new[] { "notepad.exe", "MeuJogoIndie.exe" },
            new[] { new GameRule { ProcessName = "meujogoindie", DisplayName = "Indie Top", RpcDetails = "Jugando Indie" } });
        Assert(customHit.Detected && customHit.DisplayName == "Indie Top" && customHit.RpcDetails == "Jugando Indie",
            "Custom game rule must match");

        // 2. Criar Pacote ZIP mock do Discord (misturando caminhos EN e PT)
        string zipPath = Path.Combine(testDir, "package-discord.zip");
        using (var fs = new FileStream(zipPath, FileMode.Create, FileAccess.Write))
        using (var za = new ZipArchive(fs, ZipArchiveMode.Create))
        {
            Action<string, string> addText = (entryName, content) =>
            {
                ZipArchiveEntry e = za.CreateEntry(entryName);
                using (var sw = new StreamWriter(e.Open(), Encoding.UTF8))
                    sw.Write(content);
            };
            addText("account/user.json",
                "{\"id\":\"555000111222333444\",\"username\":\"bruno_dev\",\"global_name\":\"Bruno Dev\",\"email\":\"b@test.local\",\"verified\":true,\"flags\":64}");
            addText("servers/index.json", "{\"100\":\"Servidor Echo\"}");
            addText("messages/index.json", "{\"1001\":\"Direct Message with AmigoTop\",\"1002\":\"bate-papo\"}");
            addText("messages/c1001/channel.json", "{\"id\":\"1001\",\"type\":1,\"name\":\"\"}");
            addText("messages/c1001/messages.json",
                "[{\"ID\":1,\"Timestamp\":\"2026-12-05 14:20:00\",\"Contents\":\"salve galera https://echo.local <:fogo:12345678901234567>\",\"Attachments\":\"pic.png\"}," +
                "{\"ID\":2,\"Timestamp\":\"2026-12-05 14:25:00\",\"Contents\":\"galera bora call hoje <:fogo:12345678901234567>\",\"Attachments\":\"\"}]");
            addText("mensagens/c1002/channel.json", "{\"id\":\"1002\",\"type\":0,\"name\":\"geral\",\"guild\":{\"name\":\"Servidor Echo\"}}");
            addText("mensagens/c1002/messages.json",
                "[{\"ID\":3,\"Timestamp\":\"2026-12-05 22:10:00\",\"Contents\":\"galera testando echo\",\"Attachments\":\"\"}]");
            addText("activity/analytics/events-2026.json",
                "{\"os\":\"Windows\",\"country_code\":\"BR\",\"game_id\":\"998877665544332211\"}\n" +
                "{\"os\":\"Windows\",\"country_code\":\"BR\",\"game_id\":\"998877665544332211\"}\n");
            addText("discord_billing/payments.json",
                "{\"records\":[{\"status\":0,\"currency\":\"usd\",\"amount\":1999,\"amount_refunded\":0}]}");
            addText("support_tickets/tickets.json", "[{\"id\":\"t1\"}]");
        }

        // 3. HTTP Mock (Discord app RPC) + WebSocket Mock (Discord Gateway)
        var httpListener = new TcpListener(IPAddress.Loopback, 0);
        httpListener.Start();
        int httpPort = ((IPEndPoint)httpListener.LocalEndpoint).Port;
        bool stopHttp = false;
        Task httpLoop = Task.Run(async delegate
        {
            while (!stopHttp)
            {
                try
                {
                    using (TcpClient tc = await httpListener.AcceptTcpClientAsync())
                    using (NetworkStream ns = tc.GetStream())
                    {
                        byte[] buf = new byte[2048];
                        await ns.ReadAsync(buf, 0, buf.Length);
                        byte[] body = Encoding.UTF8.GetBytes("{\"id\":\"998877665544332211\",\"name\":\"RocketTest\"}");
                        byte[] hdr = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nContent-Length: " + body.Length + "\r\nConnection: close\r\n\r\n");
                        await ns.WriteAsync(hdr, 0, hdr.Length);
                        await ns.WriteAsync(body, 0, body.Length);
                    }
                }
                catch { if (stopHttp) break; }
            }
        });

        var wsListener = new TcpListener(IPAddress.Loopback, 0);
        wsListener.Start();
        int wsPort = ((IPEndPoint)wsListener.LocalEndpoint).Port;
        bool stopWs = false;
        string capturedIdentify = "";
        Task wsLoop = Task.Run(async delegate
        {
            while (!stopWs)
            {
                try
                {
                    using (TcpClient tc = await wsListener.AcceptTcpClientAsync())
                    using (NetworkStream ns = tc.GetStream())
                    {
                        var ms = new MemoryStream();
                        byte[] buf = new byte[4096];
                        string headersText = "";
                        while (!stopWs)
                        {
                            int n = await ns.ReadAsync(buf, 0, buf.Length);
                            if (n <= 0) break;
                            ms.Write(buf, 0, n);
                            headersText = Encoding.ASCII.GetString(ms.ToArray());
                            if (headersText.Contains("\r\n\r\n")) break;
                        }
                        string secKey = "";
                        foreach (string line in headersText.Split(new[] { "\r\n" }, StringSplitOptions.RemoveEmptyEntries))
                        {
                            if (line.StartsWith("Sec-WebSocket-Key:", StringComparison.OrdinalIgnoreCase))
                            {
                                secKey = line.Substring("Sec-WebSocket-Key:".Length).Trim();
                                break;
                            }
                        }
                        if (string.IsNullOrEmpty(secKey)) continue;
                        string accept = Convert.ToBase64String(
                            SHA1.Create().ComputeHash(Encoding.ASCII.GetBytes(secKey + "258EAFA5-E914-47DA-95CA-C5AB0DC85B11")));
                        byte[] hsResp = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 101 Switching Protocols\r\nUpgrade: websocket\r\nConnection: Upgrade\r\nSec-WebSocket-Accept: " + accept + "\r\n\r\n");
                        await ns.WriteAsync(hsResp, 0, hsResp.Length);

                        byte[] hello = BuildWsTextFrame("{\"op\":10,\"d\":{\"heartbeat_interval\":45000}}");
                        await ns.WriteAsync(hello, 0, hello.Length);

                        string identify = await ReadWsClientTextFrameAsync(ns);
                        capturedIdentify = identify ?? "";

                        byte[] ready = BuildWsTextFrame(
                            "{\"op\":0,\"s\":1,\"t\":\"READY\",\"d\":{\"guilds\":[{\"id\":\"7001\",\"name\":\"GuildMock\",\"channels\":[{\"id\":\"8001\",\"name\":\"Call Geral\",\"type\":2}],\"members\":[{\"user\":{\"id\":\"900111222333444555\",\"username\":\"amigo_voz\",\"global_name\":\"Amigo Voz\"}}],\"voice_states\":[]}]}}");
                        await ns.WriteAsync(ready, 0, ready.Length);

                        byte[] vsJoin = BuildWsTextFrame(
                            "{\"op\":0,\"s\":2,\"t\":\"VOICE_STATE_UPDATE\",\"d\":{\"guild_id\":\"7001\",\"channel_id\":\"8001\",\"user_id\":\"900111222333444555\",\"self_mute\":false,\"self_deaf\":false,\"self_video\":false,\"self_stream\":false,\"member\":{\"user\":{\"id\":\"900111222333444555\",\"username\":\"amigo_voz\",\"global_name\":\"Amigo Voz\"}}}}");
                        await ns.WriteAsync(vsJoin, 0, vsJoin.Length);
                        await Task.Delay(50);

                        byte[] vsMute = BuildWsTextFrame(
                            "{\"op\":0,\"s\":3,\"t\":\"VOICE_STATE_UPDATE\",\"d\":{\"guild_id\":\"7001\",\"channel_id\":\"8001\",\"user_id\":\"900111222333444555\",\"self_mute\":true,\"self_deaf\":false,\"self_video\":false,\"self_stream\":false}}");
                        await ns.WriteAsync(vsMute, 0, vsMute.Length);
                        await Task.Delay(50);

                        byte[] vsLeave = BuildWsTextFrame(
                            "{\"op\":0,\"s\":4,\"t\":\"VOICE_STATE_UPDATE\",\"d\":{\"guild_id\":\"7001\",\"channel_id\":null,\"user_id\":\"900111222333444555\",\"self_mute\":true,\"self_deaf\":false,\"self_video\":false,\"self_stream\":false}}");
                        await ns.WriteAsync(vsLeave, 0, vsLeave.Length);

                        while (!stopWs && tc.Connected) await Task.Delay(100);
                    }
                }
                catch { if (stopWs) break; }
            }
        });

        try
        {
            GameDetector.OverrideForTests = () => new DetectedGameInfo
            {
                Detected = true,
                ProcessName = "valorant-win64-shipping",
                DisplayName = "VALORANT",
                RpcDetails = "Jogando VALORANT",
                RpcState = "Na partida · Modo Jogo"
            };

            using (var http = new HttpClient())
            using (var pkgAnalyzer = new DiscordPackageAnalyzer(http, "http://127.0.0.1:" + httpPort + "/api/v9"))
            using (var monitor = new CallMonitor("ws://127.0.0.1:" + wsPort + "/"))
            using (var bridge = new GuiBridgeServer(
                http,
                new GuiBridgeCallbacks
                {
                    PackageAnalyzerOverride = pkgAnalyzer,
                    CallMonitorOverride = monitor,
                    MediaControlOverride = cmd => Task.FromResult(cmd == "next" || cmd == "playpause" || cmd == "prev")
                },
                "gpm-bridge-tok"))
            {
                bridge.Start();
                string bUrl = "http://127.0.0.1:" + bridge.Port;

                // Testar AudioPulseMonitor DSP + /api/media/pulse + /api/media/control + stateTimestampMs
                float[] wave = new float[1024];
                for (int w = 0; w < wave.Length; w++) wave[w] = (float)(0.45 * Math.Sin(w * 0.15) + 0.15 * Math.Sin(w * 0.9));
                double pRms = 0, sB = 0, sM = 0, sV = 0, sF = 0, sBt = 0;
                AudioPulseMonitor.ComputeBandsFromMono(wave, wave.Length, ref pRms, ref sB, ref sM, ref sV, ref sF, ref sBt);
                Assert(pRms > 0.1 && sB > 0.05 && sBt > 0.05, "ComputeBandsFromMono must produce non-zero bands for sine wave");

                AudioPulseMonitor.OverrideForTests = new AudioPulseSample
                {
                    Active = true,
                    Silent = false,
                    Rms = 0.32,
                    Beat = 0.74,
                    Bass = 0.68,
                    Mid = 0.51,
                    Vocal = 0.44,
                    Flux = 0.39
                };
                var pulseReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/media/pulse");
                pulseReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                string pulseRaw = await (await http.SendAsync(pulseReq)).Content.ReadAsStringAsync();
                Assert(pulseRaw.Contains("\"beat\":0.74") && pulseRaw.Contains("\"bass\":0.68"),
                    "GET /api/media/pulse mismatch: " + pulseRaw);

                var ctrlOk = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/media/control");
                ctrlOk.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                ctrlOk.Content = new StringContent("{\"command\":\"next\"}", Encoding.UTF8, "application/json");
                string ctrlOkRaw = await (await http.SendAsync(ctrlOk)).Content.ReadAsStringAsync();
                Assert(ctrlOkRaw.Contains("\"ok\":true") && ctrlOkRaw.Contains("\"next\""),
                    "POST /api/media/control next mismatch: " + ctrlOkRaw);

                var ctrlBad = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/media/control");
                ctrlBad.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                ctrlBad.Content = new StringContent("{\"command\":\"invalid\"}", Encoding.UTF8, "application/json");
                HttpResponseMessage ctrlBadRes = await http.SendAsync(ctrlBad);
                Assert((int)ctrlBadRes.StatusCode == 400, "Invalid media command must return 400 BadRequest");

                var stReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/state");
                stReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                string stRaw = await (await http.SendAsync(stReq)).Content.ReadAsStringAsync();
                Assert(stRaw.Contains("\"stateTimestampMs\":"), "GET /api/state must include stateTimestampMs: " + stRaw);

                // Testar /api/games POST/GET + /api/input/key-state
                var gPost = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/games");
                gPost.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                gPost.Content = new StringContent(
                    "{\"enabled\":true,\"autoGameMode\":true,\"autoRpcSwitch\":true,\"addProcessName\":\"meuapp.exe\",\"addDisplayName\":\"Meu App Gamer\"}",
                    Encoding.UTF8, "application/json");
                string gPostRaw = await (await http.SendAsync(gPost)).Content.ReadAsStringAsync();
                Assert(gPostRaw.Contains("\"enabled\":true") && gPostRaw.Contains("VALORANT"), "POST /api/games failed: " + gPostRaw);

                var gGet = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/games");
                gGet.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                string gGetRaw = await (await http.SendAsync(gGet)).Content.ReadAsStringAsync();
                Assert(gGetRaw.Contains("Meu App Gamer") && gGetRaw.Contains("VALORANT"), "GET /api/games must include custom rule and activeGame: " + gGetRaw);

                var kGet = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/input/key-state?vk=86");
                kGet.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                HttpResponseMessage kRes = await http.SendAsync(kGet);
                string kRaw = await kRes.Content.ReadAsStringAsync();
                Assert(kRes.IsSuccessStatusCode && kRaw.Contains("\"vk\":86") && kRaw.Contains("\"pressed\":"),
                    "GET /api/input/key-state must respond cleanly: " + kRaw);

                // Testar /api/package/analyze + status + saved view/delete
                var pPost = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/package/analyze");
                pPost.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                pPost.Content = new StringContent(
                    "{\"zipPath\":\"" + zipPath.Replace("\\", "\\\\") + "\",\"saveSnapshot\":true}",
                    Encoding.UTF8, "application/json");
                HttpResponseMessage pRes = await http.SendAsync(pPost);
                Assert(pRes.IsSuccessStatusCode, "POST /api/package/analyze must start");

                string pkgStatusRaw = "";
                bool pkgDone = false;
                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(100);
                    var psReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/package/status");
                    psReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    pkgStatusRaw = await (await http.SendAsync(psReq)).Content.ReadAsStringAsync();
                    if (pkgStatusRaw.Contains("\"finished\":true")) { pkgDone = true; break; }
                }
                Assert(pkgDone && pkgStatusRaw.Contains("Bruno Dev") && pkgStatusRaw.Contains("RocketTest") &&
                       pkgStatusRaw.Contains("\"totalMessages\":3") && pkgStatusRaw.Contains("\"paymentCount\":1") &&
                       pkgStatusRaw.Contains("19.99") && pkgStatusRaw.Contains("fogo") && pkgStatusRaw.Contains("galera"),
                    "Package analysis mismatch: " + pkgStatusRaw);

                var savedReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/package/saved");
                savedReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                string savedRaw = await (await http.SendAsync(savedReq)).Content.ReadAsStringAsync();
                var savedItems = DiscordPackageAnalyzer.ListSavedSnapshots();
                Assert(savedItems.Count == 1 && savedRaw.Contains(Convert.ToString(savedItems[0]["id"])),
                    "Saved snapshots list must contain 1 item: " + savedRaw);

                string savedId = Convert.ToString(savedItems[0]["id"]);
                var viewReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/package/saved/view?id=" + savedId);
                viewReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                string viewRaw = await (await http.SendAsync(viewReq)).Content.ReadAsStringAsync();
                Assert(viewRaw.Contains("RocketTest") && viewRaw.Contains("Bruno Dev"), "View snapshot mismatch: " + viewRaw);

                var delReq = new HttpRequestMessage(HttpMethod.Delete, bUrl + "/api/package/saved?id=" + savedId);
                delReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                string delRaw = await (await http.SendAsync(delReq)).Content.ReadAsStringAsync();
                Assert(delRaw.Contains("\"ok\":true") && DiscordPackageAnalyzer.ListSavedSnapshots().Count == 0, "Delete snapshot failed");

                // Testar CallMonitor (EchoStatus snapshot + Discord Gateway WebSocket + targets)
                monitor.IngestEchoStatusRoomSnapshot(new ChatRoomSnapshot
                {
                    RoomCode = "echo-test99",
                    Peers = new List<ChatPeerInfo>
                    {
                        new ChatPeerInfo { SenderId = "p1", DisplayName = "Colega Room", IsOnline = true, InVoiceCall = true, VoiceMuted = false, IsSharingScreen = true }
                    }
                });

                var mtPost = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/monitor/targets");
                mtPost.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                mtPost.Content = new StringContent("{\"userId\":\"900111222333444555\",\"label\":\"Amigo Alvo\",\"watchAll\":true}", Encoding.UTF8, "application/json");
                string mtRaw = await (await http.SendAsync(mtPost)).Content.ReadAsStringAsync();
                Assert(mtRaw.Contains("Amigo Alvo") && mtRaw.Contains("Colega Room"), "Monitor target or room snapshot missing: " + mtRaw);

                var monTog = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/monitor/toggle");
                monTog.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                monTog.Content = new StringContent("{\"enable\":true,\"watchAll\":true}", Encoding.UTF8, "application/json");
                await http.SendAsync(monTog);

                string monStatusRaw = "";
                bool sawAllEvents = false;
                for (int i = 0; i < 60; i++)
                {
                    await Task.Delay(100);
                    var msReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/monitor/status");
                    msReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    monStatusRaw = await (await http.SendAsync(msReq)).Content.ReadAsStringAsync();
                    if (monStatusRaw.Contains("\"eventType\":\"leave\"") && monStatusRaw.Contains("\"eventType\":\"mute\"") &&
                        monStatusRaw.Contains("Call Geral") && monStatusRaw.Contains("GuildMock"))
                    {
                        sawAllEvents = true;
                        break;
                    }
                }
                Assert(sawAllEvents, "CallMonitor must capture WebSocket join/mute/leave events: " + monStatusRaw);
                Assert(capturedIdentify.Contains("\"intents\":129"), "CallMonitor IDENTIFY must request intents 129: " + capturedIdentify);

                var mtDel = new HttpRequestMessage(HttpMethod.Delete, bUrl + "/api/monitor/targets?userId=900111222333444555");
                mtDel.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                string mtDelRaw = await (await http.SendAsync(mtDel)).Content.ReadAsStringAsync();
                Assert(mtDelRaw.Contains("\"targets\":[]"), "DELETE /api/monitor/targets must remove target: " + mtDelRaw);

                var monOff = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/monitor/toggle");
                monOff.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                monOff.Content = new StringContent("{\"enable\":false}", Encoding.UTF8, "application/json");
                await http.SendAsync(monOff);

                var monClr = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/monitor/clear");
                monClr.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                string clrRaw = await (await http.SendAsync(monClr)).Content.ReadAsStringAsync();
                Assert(clrRaw.Contains("\"events\":[]"), "Monitor clear must empty events");
            }
        }
        finally
        {
            AudioPulseMonitor.OverrideForTests = null;
            GameDetector.OverrideForTests = null;
            AuthGate.ResetForTests();
            stopHttp = true;
            stopWs = true;
            try { httpListener.Stop(); } catch { }
            try { wsListener.Stop(); } catch { }
            try { Task.WhenAny(Task.WhenAll(httpLoop, wsLoop), Task.Delay(300)).Wait(400); } catch { }
        }

        Console.WriteLine("[PASS] TestGameDetectorPackageAndMonitorAsync");
    }

    private static async Task TestAudioAiAndDeepResearchAsync(string baseDir)
    {
        string dir = Path.Combine(baseDir, "audio_ai");
        string aiBinDir = Path.Combine(baseDir, "audio_ai_bin");
        Directory.CreateDirectory(dir);
        Directory.CreateDirectory(aiBinDir);
        TokenVault.OverrideDirectoryForTests(dir);
        AudioAiEngine.OverrideAiDirForTests(aiBinDir);

        // 1. Reamostragem PCM 48kHz estereo float32 -> 16kHz mono 16-bit
        int frames48k = 9600; // 0.2s
        byte[] src48k = new byte[frames48k * 8];
        for (int f = 0; f < frames48k; f++)
        {
            float sample = (float)(0.4 * Math.Sin(2.0 * Math.PI * 440.0 * f / 48000.0));
            byte[] fb = BitConverter.GetBytes(sample);
            Buffer.BlockCopy(fb, 0, src48k, f * 8, 4);
            Buffer.BlockCopy(fb, 0, src48k, f * 8 + 4, 4);
        }
        double phase = 0;
        byte[] dst16k = AudioAiEngine.ResamplePcmTo16kMonoBytes(src48k, src48k.Length, 48000, 2, 8, 32, true, ref phase);
        Assert(dst16k.Length >= 6300 && dst16k.Length <= 6500, "16kHz resampled length mismatch: " + dst16k.Length);

        // 2. Filtro de alucinacoes + alinhamento forcado com letra simples
        var dirtyWhisper = new List<LyricLine>
        {
            new LyricLine { TimeMs = 1000, Text = "[Música]" },
            new LyricLine { TimeMs = 15000, Text = "Natal sozinho ouvindo a chuva cair" },
            new LyricLine { TimeMs = 19000, Text = "Eu" },
            new LyricLine { TimeMs = 20000, Text = "Eu" },
            new LyricLine { TimeMs = 21000, Text = "Eu" },
            new LyricLine { TimeMs = 36000, Text = "No ritmo lento ate o amanhecer" }
        };
        var cleanWhisper = AudioAiEngine.FilterWhisperLines(dirtyWhisper);
        Assert(cleanWhisper.Count == 4 && cleanWhisper[0].Text.Contains("Natal sozinho"),
            "FilterWhisperLines must drop [Música] and collapse triple repeats: count=" + cleanWhisper.Count);

        var aligned = AudioAiEngine.AlignPlainLyricsToWhisperSegments(
            "Natal sozinho ouvindo a chuva cair\n[instrumental]\nNo ritmo lento até o amanhecer",
            cleanWhisper);
        Assert(aligned.Count == 3 && aligned[0].TimeMs == 15000 && aligned[2].TimeMs == 36000 && LyricsClient.IsInstrumentalText(aligned[1].Text),
            "AlignPlainLyricsToWhisperSegments must lock exact timestamps onto plain verses");

        // 3. Pesquisa Profunda (Deezer + LRCLIB canonico) + Escuta IA end-to-end com Bridge
        var mockApi = new TcpListener(IPAddress.Loopback, 0);
        mockApi.Start();
        int mockPort = ((IPEndPoint)mockApi.LocalEndpoint).Port;
        bool stopMock = false;
        Task mockLoop = Task.Run(async delegate
        {
            while (!stopMock)
            {
                try
                {
                    using (var client = await mockApi.AcceptTcpClientAsync())
                    using (var stream = client.GetStream())
                    {
                        byte[] buf = new byte[4096];
                        int n = await stream.ReadAsync(buf, 0, buf.Length);
                        string req = Encoding.UTF8.GetString(buf, 0, Math.Max(0, n));
                        string firstLine = req.Split('\r')[0];
                        int code = 404;
                        string json = "{\"error\":\"not found\"}";

                        if (firstLine.Contains("/deezer/search") && !firstLine.Contains("Unfindable"))
                        {
                            code = 200;
                            json = "{\"data\":[{\"id\":123,\"title\":\"Natal Sozinho\",\"title_short\":\"Natal Sozinho\",\"duration\":105,\"isrc\":\"QTAFF2602491\",\"artist\":{\"name\":\"Zeus\"},\"album\":{\"title\":\"Single\"}}]}";
                        }
                        else if (firstLine.Contains("/lrclib/get") && firstLine.Contains("Natal") && firstLine.Contains("Zeus") && firstLine.Contains("Natal%20Sozinho"))
                        {
                            code = 200;
                            json = "{\"syncedLyrics\":\"[00:12.00] Verso canonico via Deezer\\n[00:25.00] Segundo verso canonico\"}";
                        }

                        byte[] pl = Encoding.UTF8.GetBytes(json);
                        byte[] hd = Encoding.ASCII.GetBytes(
                            "HTTP/1.1 " + code + (code == 200 ? " OK" : " Not Found") +
                            "\r\nContent-Type: application/json; charset=utf-8\r\nContent-Length: " + pl.Length + "\r\nConnection: close\r\n\r\n");
                        await stream.WriteAsync(hd, 0, hd.Length);
                        await stream.WriteAsync(pl, 0, pl.Length);
                    }
                }
                catch
                {
                    if (stopMock) break;
                }
            }
        });

        try
        {
            string mBase = "http://127.0.0.1:" + mockPort;
            using (var http = new HttpClient())
            {
                var lc = new LyricsClient(http, mBase + "/lrclib", mBase + "/none", mBase + "/none", mBase + "/none", mBase + "/none", mBase + "/none");
                lc.DeezerBaseUrlOverride = mBase + "/deezer";
                lc.ItunesBaseUrlOverride = mBase + "/itunes";

                DeepResearchResult deep = await lc.DeepMusicResearchAsync("deep::1", "Natal_Visualizer_Raw", "Desconhecido", 105000, CancellationToken.None);
                Assert(deep != null && deep.FoundSynced && deep.SyncedLines.Count == 2 && deep.Summary.Contains("QTAFF2602491"),
                    "DeepMusicResearchAsync must resolve Deezer canonical title + ISRC -> LRCLIB: " + (deep != null ? deep.Summary : "null"));

                // Configura AudioAiEngine em modo teste para gravar faixa completa & disparar FoundNotice
                var ai = new AudioAiEngine(http, lc);
                string callbackTrackId = null;
                ai.OnLyricsReady = delegate(string tid, string src, List<LyricLine> ls) { callbackTrackId = tid; };

                AudioAiEngine.OverrideLoopbackRecorderForTests(delegate(string wavPath, CancellationToken ct)
                {
                    byte[] pcm = new byte[16000 * 2 * 2]; // 2s PCM valido (> 32000 bytes)
                    AudioAiEngine.WriteWavFile(wavPath, pcm, 16000, 1, 16);
                    return Task.FromResult(true);
                });
                AudioAiEngine.OverrideTranscribeRunnerForTests(delegate(string wavPath, string tName, string aName, CancellationToken ct)
                {
                    return Task.FromResult(new List<LyricLine>
                    {
                        new LyricLine { TimeMs = 8000, Text = "Verso ouvido pela IA na musica" },
                        new LyricLine { TimeMs = 19000, Text = "Segundo verso ouvido ate o fim" }
                    });
                });

                AuthGate.ResetForTests();
                AuthGate.AuthorizeForTests();
                Assert(AuthGate.IsAuthenticated, "Test AuthGate sign-in must authenticate");
                StartupManager.OverrideStoreFileForTests(Path.Combine(dir, "startup_ai.txt"));
                var callbacks = new GuiBridgeCallbacks
                {
                    AudioAi = ai,
                    GetExtras = delegate { return new GuiRuntimeExtras(); },
                    DiscordApiMeUrlOverride = mBase + "/me"
                };

                using (var bridge = new GuiBridgeServer(http, callbacks, "ai-bridge-tok"))
                {
                    bridge.Start(0);
                    string bUrl = "http://127.0.0.1:" + bridge.Port;

                    // Salvar API key cloud deve usar DPAPI (nunca plaintext em audio_ai.json)
                    var cfgReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/ai/config");
                    cfgReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    cfgReq.Content = new StringContent("{\"engineMode\":\"cloud\",\"cloudProvider\":\"groq\",\"cloudApiKey\":\"gsk_secret_test_key_999\"}", Encoding.UTF8, "application/json");
                    HttpResponseMessage cfgRes = await http.SendAsync(cfgReq);
                    Assert(cfgRes.StatusCode == HttpStatusCode.OK, "POST /api/ai/config failed");
                    string diskCfg = File.ReadAllText(AudioAiEngine.ConfigFilePath, Encoding.UTF8);
                    Assert(!diskCfg.Contains("gsk_secret_test_key_999"), "Cloud AI key MUST be DPAPI encrypted on disk!");

                    // Inicia escuta IA em faixa sem letra online ("Unfindable Track") -> salva CustomLyricsStore + gera foundNotice
                    var startReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/ai/listen/start");
                    startReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    startReq.Content = new StringContent("{\"trackId\":\"unfindable::artist\",\"trackName\":\"Unfindable Track\",\"artistName\":\"Indie\",\"durationMs\":90000}", Encoding.UTF8, "application/json");
                    HttpResponseMessage startRes = await http.SendAsync(startReq);
                    Assert(startRes.StatusCode == HttpStatusCode.OK, "POST /api/ai/listen/start failed");

                    string statusJson = "";
                    bool gotFoundNotice = false;
                    for (int w = 0; w < 60; w++)
                    {
                        await Task.Delay(50);
                        var stReq = new HttpRequestMessage(HttpMethod.Get, bUrl + "/api/ai/status");
                        stReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                        statusJson = await (await http.SendAsync(stReq)).Content.ReadAsStringAsync();
                        if (statusJson.Contains("\"foundNotice\":{\"id\":") && statusJson.Contains("\"Unfindable Track\""))
                        {
                            gotFoundNotice = true;
                            break;
                        }
                    }
                    Assert(gotFoundNotice, "Expected foundNotice Chat Box payload after AI transcription: " + statusJson);
                    Assert(CustomLyricsStore.HasCustom("unfindable::artist") && callbackTrackId == "unfindable::artist",
                        "AI discovered lyrics must persist in CustomLyricsStore and trigger OnLyricsReady callback");

                    // Dismiss limpa o foundNotice do Chat Box
                    var disReq = new HttpRequestMessage(HttpMethod.Post, bUrl + "/api/ai/found-notice/dismiss");
                    disReq.Headers.TryAddWithoutValidation("Authorization", "Bearer " + bridge.AuthToken);
                    disReq.Content = new StringContent("{}", Encoding.UTF8, "application/json");
                    await http.SendAsync(disReq);
                    Assert(ai.GetStatus().FoundNotice == null, "POST /api/ai/found-notice/dismiss must clear FoundNotice");
                }
                ai.Dispose();
            }
        }
        finally
        {
            AudioAiEngine.OverrideAiDirForTests(null);
            AudioAiEngine.OverrideLoopbackRecorderForTests(null);
            AudioAiEngine.OverrideTranscribeRunnerForTests(null);
            StartupManager.OverrideStoreFileForTests(null);
            AuthGate.ResetForTests();
            stopMock = true;
            try { mockApi.Stop(); } catch { }
            try { Task.WhenAny(mockLoop, Task.Delay(300)).Wait(400); } catch { }
        }

        Console.WriteLine("[PASS] TestAudioAiAndDeepResearchAsync");
    }
}
