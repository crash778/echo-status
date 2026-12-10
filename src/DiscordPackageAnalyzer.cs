using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class PackageAnalyzeStatus
    {
        public bool Running { get; set; }
        public bool Finished { get; set; }
        public int Progress { get; set; }
        public string Message { get; set; }
        public string ErrorMessage { get; set; }
        public Dictionary<string, object> Result { get; set; }
    }

    /// <summary>
    /// Analisador offline do Pacote ZIP de Dados do Discord (EN/PT), baseado no BrunnoClear-V2.
    /// Faz streaming direto dentro do ZipArchive sem extrair gigabytes no disco.
    /// </summary>
    public sealed class DiscordPackageAnalyzer : IDisposable
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 67108864 };
        private static readonly Regex WordRegex = new Regex(@"[a-zA-ZÀ-ÿ0-9']{3,}", RegexOptions.Compiled);
        private static readonly Regex UrlRegex = new Regex(@"https?://\S+", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex EmojiRegex = new Regex(@"<(a?):([a-zA-Z0-9_]+):(\d{15,22})>", RegexOptions.Compiled);
        private static readonly Regex MentionRegex = new Regex(@"<@[!&]?\d{15,22}>", RegexOptions.Compiled);
        private static readonly Regex SafeIdRegex = new Regex(@"^pa_[a-zA-Z0-9_]+$", RegexOptions.Compiled);

        private static readonly HashSet<string> Stopwords = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            "que", "nao", "não", "para", "com", "uma", "por", "mais", "como", "mas", "foi", "tem", "seu", "sua",
            "dos", "das", "nos", "nas", "ela", "ele", "eles", "elas", "isso", "isto", "esse", "essa", "aqui",
            "ali", "meu", "minha", "voce", "você", "vcs", "pra", "tudo", "nada", "muito", "pouco", "agora",
            "the", "and", "for", "that", "this", "with", "you", "not", "are", "from", "have", "was", "but",
            "just", "like", "what", "when", "your", "they", "been", "all", "can", "will", "one", "out", "about",
            "http", "https", "www", "com", "org", "net", "tenor", "giphy", "discordapp", "cdn"
        };

        private readonly HttpClient _http;
        private readonly string _rpcApiBase;
        private readonly object _lock = new object();
        private CancellationTokenSource _cts;
        private PackageAnalyzeStatus _status = new PackageAnalyzeStatus
        {
            Message = "Pronto para analisar.",
            Progress = 0
        };

        public DiscordPackageAnalyzer(HttpClient http = null, string rpcApiBaseOverride = null)
        {
            _http = http ?? new HttpClient();
            _rpcApiBase = string.IsNullOrWhiteSpace(rpcApiBaseOverride)
                ? "https://discord.com/api/v9"
                : rpcApiBaseOverride.Trim().TrimEnd('/');
        }

        public void Dispose()
        {
            lock (_lock)
            {
                if (_cts != null)
                {
                    try { _cts.Cancel(); } catch { }
                    try { _cts.Dispose(); } catch { }
                    _cts = null;
                }
            }
        }

        private static string SavedDir
        {
            get { return Path.Combine(TokenVault.ConfigDir, "package_analyses"); }
        }

        public PackageAnalyzeStatus GetStatus()
        {
            lock (_lock)
            {
                return new PackageAnalyzeStatus
                {
                    Running = _status.Running,
                    Finished = _status.Finished,
                    Progress = _status.Progress,
                    Message = _status.Message ?? "",
                    ErrorMessage = _status.ErrorMessage ?? "",
                    Result = _status.Result
                };
            }
        }

        public bool StartAnalyze(string zipPath, bool saveSnapshot = true)
        {
            string path = (zipPath ?? "").Trim().Trim('"');
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
            {
                throw new InvalidOperationException("Arquivo ZIP do pacote Discord nao encontrado.");
            }
            if (!path.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("Selecione um arquivo .zip valido.");
            }

            CancellationToken ct;
            lock (_lock)
            {
                if (_status.Running) throw new InvalidOperationException("Ja existe uma analise em andamento.");
                if (_cts != null) { try { _cts.Dispose(); } catch { } }
                _cts = new CancellationTokenSource();
                ct = _cts.Token;
                _status = new PackageAnalyzeStatus
                {
                    Running = true,
                    Finished = false,
                    Progress = 4,
                    Message = "Abrindo pacote ZIP..."
                };
            }

            Task.Run(async delegate
            {
                try
                {
                    var result = await AnalyzeZipInternalAsync(path, saveSnapshot, ct);
                    lock (_lock)
                    {
                        _status.Running = false;
                        _status.Finished = true;
                        _status.Progress = 100;
                        _status.Message = "Analise concluida!";
                        _status.ErrorMessage = "";
                        _status.Result = result;
                    }
                }
                catch (OperationCanceledException)
                {
                    lock (_lock)
                    {
                        _status.Running = false;
                        _status.Finished = true;
                        _status.ErrorMessage = "Analise cancelada.";
                        _status.Message = "Analise cancelada.";
                    }
                }
                catch (Exception ex)
                {
                    ErrorLogger.LogError("PackageAnalyzer", "Erro analisando ZIP", ex);
                    lock (_lock)
                    {
                        _status.Running = false;
                        _status.Finished = true;
                        _status.ErrorMessage = ex.Message;
                        _status.Message = "Erro: " + ex.Message;
                    }
                }
            });
            return true;
        }

        private void SetProgress(int pct, string msg)
        {
            lock (_lock)
            {
                _status.Progress = Math.Max(0, Math.Min(99, pct));
                _status.Message = msg;
            }
        }

        private async Task<Dictionary<string, object>> AnalyzeZipInternalAsync(string zipPath, bool saveSnapshot, CancellationToken ct)
        {
            string fileName = Path.GetFileName(zipPath);
            string userId = "";
            string username = "Desconhecido";
            string globalName = "";
            string email = "";
            string avatarDataUrl = "";
            bool isVerified = false;
            int friendCount = 0;
            List<string> badges = new List<string>();

            var serversMap = new Dictionary<string, string>(StringComparer.Ordinal);
            var indexNamesMap = new Dictionary<string, string>(StringComparer.Ordinal);
            var channelMeta = new Dictionary<string, Dictionary<string, string>>(StringComparer.Ordinal);

            long totalMsgs = 0;
            long totalChars = 0;
            long totalWords = 0;
            long totalLinks = 0;
            long totalAttachments = 0;
            long totalMentions = 0;
            long totalEmojis = 0;
            long[] byHour = new long[24];
            long[] byWeekday = new long[7];
            var byMonth = new Dictionary<string, long>(StringComparer.Ordinal);
            var wordCounts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var customEmojis = new Dictionary<string, long>(StringComparer.Ordinal);
            var emojiMeta = new Dictionary<string, Dictionary<string, object>>(StringComparer.Ordinal);
            var channelCounts = new Dictionary<string, long>(StringComparer.Ordinal);
            var channelChars = new Dictionary<string, long>(StringComparer.Ordinal);

            DateTime? firstMsgAt = null;
            DateTime? lastMsgAt = null;
            long longestLen = 0;
            string longestText = "";
            string longestChanId = "";

            long totalActivityEvents = 0;
            var osCounts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var countryCounts = new Dictionary<string, long>(StringComparer.OrdinalIgnoreCase);
            var gameCounts = new Dictionary<string, long>(StringComparer.Ordinal);
            int ticketCount = 0;
            int paymentCount = 0;
            double spentTotal = 0;
            string spentCurrency = "USD";

            using (ZipArchive archive = ZipFile.OpenRead(zipPath))
            {
                int totalEntries = archive.Entries.Count;
                int processed = 0;

                foreach (ZipArchiveEntry entry in archive.Entries)
                {
                    ct.ThrowIfCancellationRequested();
                    processed++;
                    if (processed % 25 == 0 && totalEntries > 0)
                    {
                        SetProgress(5 + (processed * 80 / totalEntries), "Processando arquivos (" + processed + "/" + totalEntries + ")...");
                    }

                    string norm = (entry.FullName ?? "").Replace('\\', '/');
                    if (entry.Length <= 0 || norm.EndsWith("/")) continue;

                    if (Regex.IsMatch(norm, @"(?:^|/)(?:account|conta)/user\.json$", RegexOptions.IgnoreCase))
                    {
                        var obj = ReadJsonDict(entry);
                        if (obj != null)
                        {
                            userId = GetStr(obj, "id");
                            username = GetStr(obj, "username", username);
                            globalName = GetStr(obj, "global_name", username);
                            email = GetStr(obj, "email");
                            isVerified = GetBool(obj, "verified");
                            long flags = GetLong(obj, "flags");
                            badges = DiscordCloner.DecodeBadges(flags);
                            if (obj.ContainsKey("relationships") && obj["relationships"] is System.Collections.IList)
                            {
                                friendCount = ((System.Collections.IList)obj["relationships"]).Count;
                            }
                        }
                    }
                    else if (Regex.IsMatch(norm, @"(?:^|/)(?:account|conta)/avatar\.(png|jpe?g|gif|webp)$", RegexOptions.IgnoreCase) && entry.Length <= 1572864)
                    {
                        byte[] raw = ReadBytes(entry);
                        if (raw != null && raw.Length > 0)
                        {
                            string ext = Path.GetExtension(norm).TrimStart('.').ToLowerInvariant();
                            string mime = ext == "jpg" ? "jpeg" : ext;
                            avatarDataUrl = "data:image/" + mime + ";base64," + Convert.ToBase64String(raw);
                        }
                    }
                    else if (Regex.IsMatch(norm, @"(?:^|/)(?:servers|servidores)/index\.json$", RegexOptions.IgnoreCase))
                    {
                        var d = ReadJsonDict(entry);
                        if (d != null)
                        {
                            foreach (var kv in d)
                            {
                                string v = Convert.ToString(kv.Value) ?? "";
                                if (!string.IsNullOrWhiteSpace(v)) serversMap[kv.Key] = v;
                            }
                        }
                    }
                    else if (Regex.IsMatch(norm, @"(?:^|/)(?:messages|mensagens)/index\.json$", RegexOptions.IgnoreCase))
                    {
                        var d = ReadJsonDict(entry);
                        if (d != null)
                        {
                            foreach (var kv in d)
                            {
                                string v = Convert.ToString(kv.Value) ?? "";
                                if (!string.IsNullOrWhiteSpace(v)
                                    && !v.Equals("Unknown channel", StringComparison.OrdinalIgnoreCase)
                                    && !v.Equals("Canal desconhecido", StringComparison.OrdinalIgnoreCase))
                                {
                                    indexNamesMap[kv.Key] = v;
                                }
                            }
                        }
                    }
                    else if (Regex.IsMatch(norm, @"(?:^|/)(?:messages|mensagens)/c?(\d+)/(?:channel|canal)\.json$", RegexOptions.IgnoreCase))
                    {
                        Match cm = Regex.Match(norm, @"(?:messages|mensagens)/c?(\d+)/", RegexOptions.IgnoreCase);
                        if (cm.Success)
                        {
                            string cid = cm.Groups[1].Value;
                            var d = ReadJsonDict(entry);
                            if (d != null)
                            {
                                string cname = GetStr(d, "name");
                                string gname = "";
                                if (d.ContainsKey("guild") && d["guild"] is Dictionary<string, object>)
                                {
                                    gname = GetStr((Dictionary<string, object>)d["guild"], "name");
                                }
                                string ctype = GetStr(d, "type");
                                channelMeta[cid] = new Dictionary<string, string>
                                {
                                    { "name", cname },
                                    { "guildName", gname },
                                    { "type", ctype }
                                };
                            }
                        }
                    }
                    else if (Regex.IsMatch(norm, @"(?:^|/)(?:messages|mensagens)/c?(\d+)/messages\.json$", RegexOptions.IgnoreCase))
                    {
                        Match mm = Regex.Match(norm, @"(?:messages|mensagens)/c?(\d+)/", RegexOptions.IgnoreCase);
                        string cid = mm.Success ? mm.Groups[1].Value : "0";
                        ProcessMessagesEntry(
                            entry,
                            cid,
                            ref totalMsgs,
                            ref totalChars,
                            ref totalWords,
                            ref totalLinks,
                            ref totalAttachments,
                            ref totalMentions,
                            ref totalEmojis,
                            byHour,
                            byWeekday,
                            byMonth,
                            wordCounts,
                            customEmojis,
                            emojiMeta,
                            channelCounts,
                            channelChars,
                            ref firstMsgAt,
                            ref lastMsgAt,
                            ref longestLen,
                            ref longestText,
                            ref longestChanId);
                    }
                    else if (Regex.IsMatch(norm, @"(?:^|/)(?:activity|atividade)/[^/]+/events[^/]*\.json$", RegexOptions.IgnoreCase))
                    {
                        ProcessActivityEntry(entry, ref totalActivityEvents, osCounts, countryCounts, gameCounts);
                    }
                    else if (Regex.IsMatch(norm, @"discord_billing/payments\.json$", RegexOptions.IgnoreCase))
                    {
                        ParsePaymentsEntry(entry, out paymentCount, out spentTotal, out spentCurrency);
                    }
                    else if (Regex.IsMatch(norm, @"(?:support_tickets|t[ií]quete[_ ]?suporte)/tickets\.json$", RegexOptions.IgnoreCase))
                    {
                        var arr = ReadJsonArray(entry);
                        if (arr != null) ticketCount += arr.Length;
                    }
                }
            }

            SetProgress(90, "Resolvendo nomes dos jogos mais jogados...");
            var topGameIds = TopEntries(gameCounts, 10);
            var topGames = new List<Dictionary<string, object>>();
            foreach (var g in topGameIds)
            {
                string gid = Convert.ToString(g["key"]);
                string gName = "App " + gid;
                string gIcon = "";
                try
                {
                    if (Regex.IsMatch(gid, @"^\d{15,22}$"))
                    {
                        using (var ctsApp = new CancellationTokenSource(2500))
                        {
                            HttpResponseMessage r = await _http.GetAsync(_rpcApiBase + "/applications/" + gid + "/rpc", ctsApp.Token);
                            if (r.IsSuccessStatusCode)
                            {
                                var appObj = Json.Deserialize<Dictionary<string, object>>(await r.Content.ReadAsStringAsync());
                                if (appObj != null)
                                {
                                    gName = GetStr(appObj, "name", gName);
                                    string ic = GetStr(appObj, "icon");
                                    if (!string.IsNullOrEmpty(ic)) gIcon = "https://cdn.discordapp.com/app-icons/" + gid + "/" + ic + ".png?size=64";
                                }
                            }
                        }
                    }
                }
                catch
                {
                }
                topGames.Add(new Dictionary<string, object>
                {
                    { "id", gid },
                    { "name", gName },
                    { "iconUrl", gIcon },
                    { "events", g["count"] }
                });
            }

            // Resolver Top Canais e DMs
            var topChans = new List<Dictionary<string, object>>();
            foreach (var ch in TopEntries(channelCounts, 15))
            {
                string cid = Convert.ToString(ch["key"]);
                bool isDm;
                string label = ResolveChannelLabel(cid, indexNamesMap, channelMeta, out isDm);
                topChans.Add(new Dictionary<string, object>
                {
                    { "id", cid },
                    { "name", label },
                    { "isDm", isDm },
                    { "messages", ch["count"] },
                    { "characters", channelChars.ContainsKey(cid) ? channelChars[cid] : 0L }
                });
            }

            var topEmojis = new List<Dictionary<string, object>>();
            foreach (var em in TopEntries(customEmojis, 15))
            {
                string eid = Convert.ToString(em["key"]);
                var meta = emojiMeta.ContainsKey(eid) ? emojiMeta[eid] : null;
                topEmojis.Add(new Dictionary<string, object>
                {
                    { "id", eid },
                    { "name", meta != null ? Convert.ToString(meta["name"]) : eid },
                    { "animated", meta != null && Convert.ToBoolean(meta["animated"]) },
                    { "url", meta != null ? Convert.ToString(meta["url"]) : "" },
                    { "count", em["count"] }
                });
            }

            var topWords = TopEntries(wordCounts, 20);
            var serverList = new List<Dictionary<string, object>>();
            foreach (var kv in serversMap)
            {
                serverList.Add(new Dictionary<string, object> { { "id", kv.Key }, { "name", kv.Value } });
                if (serverList.Count >= 100) break;
            }

            bool dummyDm;
            string longestChanName = string.IsNullOrEmpty(longestChanId)
                ? ""
                : ResolveChannelLabel(longestChanId, indexNamesMap, channelMeta, out dummyDm);

            var summary = new Dictionary<string, object>
            {
                { "analyzedAt", DateTime.UtcNow.ToString("o") },
                { "fileName", fileName },
                { "account", new Dictionary<string, object>
                    {
                        { "id", userId },
                        { "username", username },
                        { "displayName", string.IsNullOrEmpty(globalName) ? username : globalName },
                        { "email", email },
                        { "verified", isVerified },
                        { "friendCount", friendCount },
                        { "badges", badges },
                        { "avatarDataUrl", avatarDataUrl }
                    }
                },
                { "servers", new Dictionary<string, object>
                    {
                        { "count", serversMap.Count },
                        { "items", serverList }
                    }
                },
                { "messages", new Dictionary<string, object>
                    {
                        { "totalMessages", totalMsgs },
                        { "totalCharacters", totalChars },
                        { "totalWords", totalWords },
                        { "averageWords", totalMsgs > 0 ? Math.Round((double)totalWords / totalMsgs, 1) : 0.0 },
                        { "totalLinks", totalLinks },
                        { "totalAttachments", totalAttachments },
                        { "totalMentions", totalMentions },
                        { "totalEmojisUsed", totalEmojis },
                        { "channelsVisited", channelCounts.Count },
                        { "byHour", byHour },
                        { "byWeekday", byWeekday },
                        { "firstMessageAt", firstMsgAt.HasValue ? firstMsgAt.Value.ToString("o") : "" },
                        { "lastMessageAt", lastMsgAt.HasValue ? lastMsgAt.Value.ToString("o") : "" },
                        { "longestMessage", new Dictionary<string, object>
                            {
                                { "length", longestLen },
                                { "preview", longestText.Length > 240 ? longestText.Substring(0, 240) + "..." : longestText },
                                { "channelName", longestChanName }
                            }
                        },
                        { "topChannels", topChans },
                        { "topWords", topWords },
                        { "topEmojis", topEmojis }
                    }
                },
                { "activity", new Dictionary<string, object>
                    {
                        { "totalEvents", totalActivityEvents },
                        { "topGames", topGames },
                        { "topOs", TopEntries(osCounts, 6) },
                        { "topCountries", TopEntries(countryCounts, 6) }
                    }
                },
                { "billing", new Dictionary<string, object>
                    {
                        { "paymentCount", paymentCount },
                        { "totalSpent", Math.Round(spentTotal, 2) },
                        { "currency", spentCurrency },
                        { "supportTickets", ticketCount }
                    }
                }
            };

            if (saveSnapshot)
            {
                string id = SaveAnalysisSnapshot(summary);
                summary["savedId"] = id;
            }
            return summary;
        }

        private static string SaveAnalysisSnapshot(Dictionary<string, object> summary)
        {
            try
            {
                Directory.CreateDirectory(SavedDir);
                string id = "pa_" + DateTime.UtcNow.ToString("yyyyMMddHHmmss") + "_" + Guid.NewGuid().ToString("N").Substring(0, 6);
                var acc = summary["account"] as Dictionary<string, object>;
                var msgs = summary["messages"] as Dictionary<string, object>;
                var payload = new Dictionary<string, object>
                {
                    { "id", id },
                    { "savedAt", DateTime.UtcNow.ToString("o") },
                    { "fileName", summary["fileName"] },
                    { "displayName", acc != null ? acc["displayName"] : "" },
                    { "username", acc != null ? acc["username"] : "" },
                    { "totalMessages", msgs != null ? msgs["totalMessages"] : 0 },
                    { "stats", summary }
                };
                File.WriteAllText(Path.Combine(SavedDir, id + ".json"), Json.Serialize(payload), Encoding.UTF8);
                return id;
            }
            catch
            {
                return "";
            }
        }

        public static List<Dictionary<string, object>> ListSavedSnapshots()
        {
            var outList = new List<Dictionary<string, object>>();
            try
            {
                if (!Directory.Exists(SavedDir)) return outList;
                foreach (string file in Directory.GetFiles(SavedDir, "pa_*.json"))
                {
                    try
                    {
                        var d = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(file, Encoding.UTF8));
                        if (d == null) continue;
                        outList.Add(new Dictionary<string, object>
                        {
                            { "id", GetStr(d, "id") },
                            { "savedAt", GetStr(d, "savedAt") },
                            { "fileName", GetStr(d, "fileName") },
                            { "displayName", GetStr(d, "displayName") },
                            { "username", GetStr(d, "username") },
                            { "totalMessages", GetLong(d, "totalMessages") }
                        });
                    }
                    catch
                    {
                    }
                }
                outList.Sort(delegate(Dictionary<string, object> a, Dictionary<string, object> b)
                {
                    return string.Compare(GetStr(b, "savedAt"), GetStr(a, "savedAt"), StringComparison.Ordinal);
                });
            }
            catch
            {
            }
            return outList;
        }

        public static Dictionary<string, object> LoadSavedSnapshot(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !SafeIdRegex.IsMatch(id)) return null;
            string p = Path.Combine(SavedDir, id + ".json");
            if (!File.Exists(p)) return null;
            try
            {
                var d = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(p, Encoding.UTF8));
                return d != null && d.ContainsKey("stats") ? d["stats"] as Dictionary<string, object> : null;
            }
            catch
            {
                return null;
            }
        }

        public static bool DeleteSavedSnapshot(string id)
        {
            if (string.IsNullOrWhiteSpace(id) || !SafeIdRegex.IsMatch(id)) return false;
            string p = Path.Combine(SavedDir, id + ".json");
            if (!File.Exists(p)) return false;
            try { File.Delete(p); return true; } catch { return false; }
        }

        private static string ResolveChannelLabel(
            string cid,
            Dictionary<string, string> indexNames,
            Dictionary<string, Dictionary<string, string>> metaMap,
            out bool isDm)
        {
            isDm = false;
            string rawIndex = indexNames.ContainsKey(cid) ? indexNames[cid] : "";
            if (!string.IsNullOrEmpty(rawIndex))
            {
                Match dm = Regex.Match(rawIndex, @"^(?:Direct Message with|Mensagem direta com)\s+(.+)$", RegexOptions.IgnoreCase);
                if (dm.Success)
                {
                    isDm = true;
                    string who = dm.Groups[1].Value.Trim();
                    return who.Equals("unknown participant", StringComparison.OrdinalIgnoreCase) ? "DM Desconhecida" : "DM · " + who;
                }
            }
            if (metaMap.ContainsKey(cid))
            {
                var m = metaMap[cid];
                string n = m.ContainsKey("name") ? m["name"] : "";
                string g = m.ContainsKey("guildName") ? m["guildName"] : "";
                string t = m.ContainsKey("type") ? m["type"] : "";
                if (t == "1" || t == "3" || t.IndexOf("DM", StringComparison.OrdinalIgnoreCase) >= 0) isDm = true;
                if (!string.IsNullOrEmpty(n))
                {
                    return !string.IsNullOrEmpty(g) ? "#" + n + " (" + g + ")" : (isDm ? "DM · " + n : "#" + n);
                }
            }
            return !string.IsNullOrEmpty(rawIndex) ? rawIndex : "Canal #" + cid;
        }

        private static void ProcessMessagesEntry(
            ZipArchiveEntry entry,
            string cid,
            ref long totalMsgs,
            ref long totalChars,
            ref long totalWords,
            ref long totalLinks,
            ref long totalAttachments,
            ref long totalMentions,
            ref long totalEmojis,
            long[] byHour,
            long[] byWeekday,
            Dictionary<string, long> byMonth,
            Dictionary<string, long> wordCounts,
            Dictionary<string, long> customEmojis,
            Dictionary<string, Dictionary<string, object>> emojiMeta,
            Dictionary<string, long> channelCounts,
            Dictionary<string, long> channelChars,
            ref DateTime? firstMsgAt,
            ref DateTime? lastMsgAt,
            ref long longestLen,
            ref string longestText,
            ref string longestChanId)
        {
            if (entry.Length > 32 * 1024 * 1024) return;
            var arr = ReadJsonArray(entry);
            if (arr == null || arr.Length == 0) return;

            foreach (object obj in arr)
            {
                var m = obj as Dictionary<string, object>;
                if (m == null) continue;

                totalMsgs++;
                if (!channelCounts.ContainsKey(cid)) channelCounts[cid] = 0;
                channelCounts[cid]++;

                string ts = GetStr(m, "Timestamp", GetStr(m, "timestamp"));
                DateTime parsedDt;
                if (!string.IsNullOrEmpty(ts) && DateTime.TryParse(ts, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal, out parsedDt))
                {
                    byHour[parsedDt.Hour]++;
                    byWeekday[(int)parsedDt.DayOfWeek]++;
                    string ym = parsedDt.ToString("yyyy-MM");
                    if (!byMonth.ContainsKey(ym)) byMonth[ym] = 0;
                    byMonth[ym]++;
                    if (!firstMsgAt.HasValue || parsedDt < firstMsgAt.Value) firstMsgAt = parsedDt;
                    if (!lastMsgAt.HasValue || parsedDt > lastMsgAt.Value) lastMsgAt = parsedDt;
                }

                string content = GetStr(m, "Contents", GetStr(m, "content"));
                string attach = GetStr(m, "Attachments", GetStr(m, "attachments"));
                if (!string.IsNullOrWhiteSpace(attach) && attach != "[]") totalAttachments++;

                if (!string.IsNullOrEmpty(content))
                {
                    totalChars += content.Length;
                    if (!channelChars.ContainsKey(cid)) channelChars[cid] = 0;
                    channelChars[cid] += content.Length;

                    if (content.Length > longestLen)
                    {
                        longestLen = content.Length;
                        longestText = content;
                        longestChanId = cid;
                    }

                    totalLinks += UrlRegex.Matches(content).Count;
                    totalMentions += MentionRegex.Matches(content).Count;

                    foreach (Match em in EmojiRegex.Matches(content))
                    {
                        totalEmojis++;
                        bool anim = em.Groups[1].Value == "a";
                        string ename = em.Groups[2].Value;
                        string eid = em.Groups[3].Value;
                        if (!customEmojis.ContainsKey(eid)) customEmojis[eid] = 0;
                        customEmojis[eid]++;
                        if (!emojiMeta.ContainsKey(eid))
                        {
                            emojiMeta[eid] = new Dictionary<string, object>
                            {
                                { "name", ename },
                                { "animated", anim },
                                { "url", "https://cdn.discordapp.com/emojis/" + eid + "." + (anim ? "gif" : "png") + "?size=64" }
                            };
                        }
                    }

                    string cleanWords = MentionRegex.Replace(EmojiRegex.Replace(UrlRegex.Replace(content, " "), " "), " ");
                    foreach (Match wm in WordRegex.Matches(cleanWords))
                    {
                        totalWords++;
                        string w = wm.Value.ToLowerInvariant();
                        if (Stopwords.Contains(w) || w.Length > 28) continue;
                        if (!wordCounts.ContainsKey(w)) wordCounts[w] = 0;
                        wordCounts[w]++;
                    }
                }
            }
        }

        private static void ProcessActivityEntry(
            ZipArchiveEntry entry,
            ref long totalEvents,
            Dictionary<string, long> osCounts,
            Dictionary<string, long> countryCounts,
            Dictionary<string, long> gameCounts)
        {
            const int MaxLinesPerAnalyticsFile = 25000;
            int linesRead = 0;
            try
            {
                using (Stream st = entry.Open())
                using (var sr = new StreamReader(st, Encoding.UTF8))
                {
                    string line;
                    while ((line = sr.ReadLine()) != null && linesRead < MaxLinesPerAnalyticsFile)
                    {
                        linesRead++;
                        string t = line.Trim();
                        if (t.Length < 4 || t[0] != '{') continue;
                        if (t.EndsWith(",")) t = t.Substring(0, t.Length - 1);
                        Dictionary<string, object> d;
                        try { d = Json.Deserialize<Dictionary<string, object>>(t); }
                        catch { continue; }
                        if (d == null) continue;

                        totalEvents++;
                        string os = GetStr(d, "os");
                        if (!string.IsNullOrEmpty(os))
                        {
                            if (!osCounts.ContainsKey(os)) osCounts[os] = 0;
                            osCounts[os]++;
                        }
                        string country = GetStr(d, "country_code");
                        if (!string.IsNullOrEmpty(country))
                        {
                            if (!countryCounts.ContainsKey(country)) countryCounts[country] = 0;
                            countryCounts[country]++;
                        }
                        string gid = GetStr(d, "game_id", GetStr(d, "application_id"));
                        if (!string.IsNullOrEmpty(gid) && Regex.IsMatch(gid, @"^\d{15,22}$"))
                        {
                            if (!gameCounts.ContainsKey(gid)) gameCounts[gid] = 0;
                            gameCounts[gid]++;
                        }
                    }
                }
            }
            catch
            {
            }
        }

        private static void ParsePaymentsEntry(ZipArchiveEntry entry, out int count, out double spent, out string currency)
        {
            count = 0;
            spent = 0;
            currency = "USD";
            try
            {
                var root = ReadJsonDict(entry);
                System.Collections.IList records = null;
                if (root != null)
                {
                    if (root.ContainsKey("records")) records = root["records"] as System.Collections.IList;
                    else if (root.ContainsKey("payments")) records = root["payments"] as System.Collections.IList;
                }
                if (records == null) records = ReadJsonArray(entry);
                if (records == null) return;

                var byCur = new Dictionary<string, Tuple<int, long>>(StringComparer.OrdinalIgnoreCase);
                foreach (object item in records)
                {
                    var p = item as Dictionary<string, object>;
                    if (p == null) continue;
                    int st = (int)GetLong(p, "status");
                    if (st != 0 && st != 2 && st != 5) continue;
                    string cur = GetStr(p, "currency", "usd").ToUpperInvariant();
                    if (cur == "DISCORD_ORB" || GetLong(p, "payment_gateway") == 8) continue;
                    long amount = GetLong(p, "amount");
                    long refunded = GetLong(p, "amount_refunded");
                    long net = Math.Max(0, amount - refunded);
                    if (net <= 0) continue;
                    if (!byCur.ContainsKey(cur)) byCur[cur] = Tuple.Create(0, 0L);
                    byCur[cur] = Tuple.Create(byCur[cur].Item1 + 1, byCur[cur].Item2 + net);
                }
                long bestNet = 0;
                foreach (var kv in byCur)
                {
                    if (kv.Value.Item2 > bestNet)
                    {
                        bestNet = kv.Value.Item2;
                        count = kv.Value.Item1;
                        spent = bestNet / 100.0;
                        currency = kv.Key;
                    }
                }
            }
            catch
            {
            }
        }

        private static List<Dictionary<string, object>> TopEntries(Dictionary<string, long> map, int limit)
        {
            var list = new List<KeyValuePair<string, long>>(map);
            list.Sort(delegate(KeyValuePair<string, long> a, KeyValuePair<string, long> b)
            {
                return b.Value.CompareTo(a.Value);
            });
            var outList = new List<Dictionary<string, object>>();
            for (int i = 0; i < Math.Min(limit, list.Count); i++)
            {
                outList.Add(new Dictionary<string, object>
                {
                    { "key", list[i].Key },
                    { "count", list[i].Value }
                });
            }
            return outList;
        }

        private static Dictionary<string, object> ReadJsonDict(ZipArchiveEntry entry)
        {
            try
            {
                using (Stream s = entry.Open())
                using (var sr = new StreamReader(s, Encoding.UTF8))
                {
                    return Json.Deserialize<Dictionary<string, object>>(sr.ReadToEnd());
                }
            }
            catch { return null; }
        }

        private static object[] ReadJsonArray(ZipArchiveEntry entry)
        {
            try
            {
                using (Stream s = entry.Open())
                using (var sr = new StreamReader(s, Encoding.UTF8))
                {
                    return Json.Deserialize<object[]>(sr.ReadToEnd());
                }
            }
            catch { return null; }
        }

        private static byte[] ReadBytes(ZipArchiveEntry entry)
        {
            try
            {
                using (Stream s = entry.Open())
                using (var ms = new MemoryStream())
                {
                    s.CopyTo(ms);
                    return ms.ToArray();
                }
            }
            catch { return null; }
        }

        private static string GetStr(Dictionary<string, object> d, string key, string fallback = "")
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return fallback;
            string s = Convert.ToString(d[key]);
            return string.IsNullOrEmpty(s) ? fallback : s;
        }

        private static long GetLong(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return 0;
            try { return Convert.ToInt64(d[key], CultureInfo.InvariantCulture); } catch { return 0; }
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            if (d == null || !d.ContainsKey(key) || d[key] == null) return false;
            try { return Convert.ToBoolean(d[key]); } catch { return false; }
        }
    }
}
