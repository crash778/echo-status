using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class LyricLine
    {
        public long TimeMs { get; set; }
        public string Text { get; set; }
    }

    public sealed class LyricFetchResult
    {
        public List<LyricLine> Lines { get; set; }
        public string SourceLabel { get; set; }
        public bool IsSynced { get; set; }
        public bool IsAutoEstimated { get; set; }
    }

    public sealed class LyricSearchCandidate
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Artist { get; set; }
        public string Album { get; set; }
        public long DurationMs { get; set; }
        public string Source { get; set; }
        public bool IsSynced { get; set; }
        public string SyncedLyrics { get; set; }
        public string PlainLyrics { get; set; }
        public string Preview { get; set; }
        public string ExternalUrl { get; set; }
    }

    public sealed class DeepResearchResult
    {
        public string CanonicalTitle { get; set; }
        public string CanonicalArtist { get; set; }
        public string Album { get; set; }
        public string Isrc { get; set; }
        public string PreviewUrl { get; set; }
        public long OfficialDurationMs { get; set; }
        public string Summary { get; set; }
        public List<LyricLine> SyncedLines { get; set; }
        public string SyncedSource { get; set; }
        public string PlainLyrics { get; set; }
        public string PlainSource { get; set; }
        public bool FoundSynced { get { return SyncedLines != null && SyncedLines.Count > 0; } }
        public bool FoundPlain { get { return !string.IsNullOrWhiteSpace(PlainLyrics); } }
    }

    /// <summary>
    /// Busca e faz cache de letras em multiplas fontes publicas (Personalizada Local, LRCLIB exact + search,
    /// KuGou LRC, NetEase LRC, Letras.mus.br e Lyrics.ovh), com sincronia estimada automatica e pausas instrumentais.
    /// </summary>
    public sealed class LyricsClient
    {
        private const string DefaultLrcLibBaseUrl = "https://lrclib.net/api";
        private const string DefaultKugouBaseUrl = "http://lyrics.kugou.com";
        private const string DefaultNeteaseBaseUrl = "https://music.163.com/api";
        private const string DefaultLyricsOvhBaseUrl = "https://api.lyrics.ovh/v1";
        private const string DefaultLetrasSugBaseUrl = "https://solr.sscdn.co/letras/m1";
        private const string DefaultLetrasWebBaseUrl = "https://www.letras.mus.br";
        private const string DefaultDeezerBaseUrl = "https://api.deezer.com";
        private const string DefaultItunesBaseUrl = "https://itunes.apple.com";

        public string DeezerBaseUrlOverride { get; set; }
        public string ItunesBaseUrlOverride { get; set; }

        private static readonly Regex TagTimestampRegex = new Regex(@"\[(\d{1,2}):(\d{2})(?:[\.:](\d{1,3}))?\]", RegexOptions.Compiled);
        private static readonly Regex IntroDirectiveRegex = new Regex(@"^\[\s*intro\s*:\s*(\d{1,3})\s*(?:s|sec)?\s*\]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex StaticOnlyDirectiveRegex = new Regex(@"^\[\s*(?:sem-?tempo|static|instrumental-only|so-?musica)\s*\]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex InstrumentalLineRegex = new Regex(@"^(?:\.{2,}|-{3,}|♪+|[\(\[]\s*(?:instrumental|solo|pausa|beat|fundo|s[oó]\s*fundo|music|musiquinha)\s*[\)\]])$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex LetrasLyricOrigRegex = new Regex(@"<div[^>]*class=[""'][^""']*\blyric-original\b[^""']*[""'][^>]*>(.*?)</div>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex LetrasCntRegex = new Regex(@"<div[^>]*class=[""'][^""']*\bcnt-letra\b[^""']*[""'][^>]*>(.*?)</div>", RegexOptions.Compiled | RegexOptions.IgnoreCase | RegexOptions.Singleline);
        private static readonly Regex HtmlTagRegex = new Regex(@"<[^>]+>", RegexOptions.Compiled);
        private static readonly Regex StripBracketsRegex = new Regex(@"\s*[\(\[]\s*(?:feat\.?|ft\.?|with|official(?:\s+(?:music|lyric|audio))?\s*(?:video|audio)?|lyric\s*v[ií]deo|v[ií]deo\s*oficial|ao\s*vivo|live|remaster(?:ed)?(?:\s*\d+)?|explicit|clean|version|edit|sped\s*up|speed\s*up|slowed(?:\s*\+\s*reverb)?|reverb|bass\s*boosted)[^\)\]]*[\)\]]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SectionHeaderRegex = new Regex(@"^[\(\[]\s*(?:intro|outro|verse|verso|chorus|refr[aã]o|pre-?chorus|bridge|ponte|hook|solo|instrumental|interlude|post-?chorus)[^\)\]]*[\)\]]$", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex NeteaseCreditRegex = new Regex(@"^(?:作词|作曲|编曲|制作人|混音|母带|监制|出品|词|曲|Arranger|Composer|Lyricist)\s*[:：]", RegexOptions.Compiled | RegexOptions.IgnoreCase);
        private static readonly Regex SpaceRegex = new Regex(@"\s+", RegexOptions.Compiled);
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };

        private readonly HttpClient _http;
        private readonly string _lrcLibBaseUrl;
        private readonly string _kugouBaseUrl;
        private readonly string _neteaseBaseUrl;
        private readonly string _lyricsOvhBaseUrl;
        private readonly string _letrasSugBaseUrl;
        private readonly string _letrasWebBaseUrl;
        private readonly Dictionary<string, LyricFetchResult> _cache = new Dictionary<string, LyricFetchResult>();
        private readonly object _cacheLock = new object();

        public LyricsClient(HttpClient http)
            : this(http, DefaultLrcLibBaseUrl, DefaultKugouBaseUrl, DefaultNeteaseBaseUrl, DefaultLyricsOvhBaseUrl, DefaultLetrasSugBaseUrl, DefaultLetrasWebBaseUrl)
        {
        }

        public LyricsClient(
            HttpClient http,
            string lrcLibBaseUrl,
            string kugouBaseUrl,
            string neteaseBaseUrl,
            string lyricsOvhBaseUrl,
            string letrasSugBaseUrl = null,
            string letrasWebBaseUrl = null)
        {
            _http = http;
            _lrcLibBaseUrl = string.IsNullOrEmpty(lrcLibBaseUrl) ? DefaultLrcLibBaseUrl : lrcLibBaseUrl.TrimEnd('/');
            _kugouBaseUrl = string.IsNullOrEmpty(kugouBaseUrl) ? DefaultKugouBaseUrl : kugouBaseUrl.TrimEnd('/');
            _neteaseBaseUrl = string.IsNullOrEmpty(neteaseBaseUrl) ? DefaultNeteaseBaseUrl : neteaseBaseUrl.TrimEnd('/');
            _lyricsOvhBaseUrl = string.IsNullOrEmpty(lyricsOvhBaseUrl) ? DefaultLyricsOvhBaseUrl : lyricsOvhBaseUrl.TrimEnd('/');
            _letrasSugBaseUrl = string.IsNullOrEmpty(letrasSugBaseUrl) ? DefaultLetrasSugBaseUrl : letrasSugBaseUrl.TrimEnd('/');
            _letrasWebBaseUrl = string.IsNullOrEmpty(letrasWebBaseUrl) ? DefaultLetrasWebBaseUrl : letrasWebBaseUrl.TrimEnd('/');
        }

        public void InvalidateCache(string trackId)
        {
            if (string.IsNullOrWhiteSpace(trackId)) return;
            lock (_cacheLock)
            {
                _cache.Remove(trackId);
            }
        }

        public static bool IsInstrumentalText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return true;
            string t = text.Trim();
            if (t == "♪" || t == "♪♪" || t == "—" || t == "-") return true;
            return InstrumentalLineRegex.IsMatch(t);
        }

        public static List<LyricLine> ParseLrc(string lrc)
        {
            var lines = new List<LyricLine>();
            if (string.IsNullOrEmpty(lrc)) return lines;

            bool hasAnyVocal = false;
            string[] rawLines = lrc.Split('\n');
            foreach (string raw in rawLines)
            {
                string trimmed = raw.Trim();
                if (string.IsNullOrEmpty(trimmed)) continue;

                MatchCollection matches = TagTimestampRegex.Matches(trimmed);
                if (matches.Count == 0) continue;

                string textOnly = TagTimestampRegex.Replace(trimmed, "").Trim();
                if (!string.IsNullOrEmpty(textOnly))
                {
                    if (NeteaseCreditRegex.IsMatch(textOnly)) continue;
                    if (textOnly.StartsWith("Lyrics by", StringComparison.OrdinalIgnoreCase) ||
                        textOnly.StartsWith("Composed by", StringComparison.OrdinalIgnoreCase))
                    {
                        continue;
                    }
                }

                bool isInstr = IsInstrumentalText(textOnly);
                string finalText = isInstr ? "" : textOnly;
                if (!isInstr) hasAnyVocal = true;

                foreach (Match match in matches)
                {
                    long mm = long.Parse(match.Groups[1].Value, CultureInfo.InvariantCulture);
                    long ss = long.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                    long msFrac = 0;
                    if (match.Groups[3].Success && !string.IsNullOrEmpty(match.Groups[3].Value))
                    {
                        string frac = match.Groups[3].Value;
                        long fracVal = long.Parse(frac, CultureInfo.InvariantCulture);
                        if (frac.Length == 1) msFrac = fracVal * 100;
                        else if (frac.Length == 2) msFrac = fracVal * 10;
                        else msFrac = fracVal;
                    }

                    long ms = mm * 60000 + ss * 1000 + msFrac;
                    lines.Add(new LyricLine
                    {
                        TimeMs = ms,
                        Text = finalText
                    });
                }
            }

            if (!hasAnyVocal) return new List<LyricLine>();

            lines.Sort(delegate(LyricLine a, LyricLine b)
            {
                return a.TimeMs.CompareTo(b.TimeMs);
            });
            return lines;
        }

        public static List<LyricLine> EstimateTimedLyricsFromPlain(string plainText, long durationMs)
        {
            var result = new List<LyricLine>();
            if (string.IsNullOrWhiteSpace(plainText)) return result;

            int introSecOverride = -1;
            bool staticOnly = false;
            var entries = new List<string>();
            var extraBeforeWeight = new List<double>();
            double pendingBreakWeight = 0;

            string[] split = plainText.Split(new[] { "\r\n", "\n" }, StringSplitOptions.None);
            foreach (string s in split)
            {
                string t = (s ?? "").Trim();
                if (string.IsNullOrEmpty(t))
                {
                    if (entries.Count > 0) pendingBreakWeight += 24.0;
                    continue;
                }
                Match introM = IntroDirectiveRegex.Match(t);
                if (introM.Success)
                {
                    int sec;
                    if (int.TryParse(introM.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out sec))
                    {
                        introSecOverride = Math.Max(0, Math.Min(300, sec));
                    }
                    continue;
                }
                if (StaticOnlyDirectiveRegex.IsMatch(t))
                {
                    staticOnly = true;
                    continue;
                }
                if (IsInstrumentalText(t))
                {
                    entries.Add("");
                    extraBeforeWeight.Add(pendingBreakWeight);
                    pendingBreakWeight = 0;
                    continue;
                }
                if (SectionHeaderRegex.IsMatch(t))
                {
                    if (entries.Count > 0) pendingBreakWeight += 24.0;
                    continue;
                }
                if (NeteaseCreditRegex.IsMatch(t)) continue;

                entries.Add(t);
                extraBeforeWeight.Add(pendingBreakWeight);
                pendingBreakWeight = 0;
            }
            if (entries.Count == 0) return result;
            if (staticOnly)
            {
                return new List<LyricLine> { new LyricLine { TimeMs = 0, Text = "" } };
            }

            long effectiveDur = durationMs > 15000 ? durationMs : Math.Max(30000L, entries.Count * 3200L);
            long startMs = introSecOverride >= 0
                ? introSecOverride * 1000L
                : (effectiveDur > 20000 ? 3200L : 800L);
            long endMs = (long)(effectiveDur * 0.91);
            if (endMs <= startMs + 5000) endMs = startMs + entries.Count * 2800L;

            long span = Math.Max(4000L, endMs - startMs);
            double totalWeight = 0;
            var weights = new double[entries.Count];
            for (int i = 0; i < entries.Count; i++)
            {
                string lineVal = entries[i];
                double baseW = string.IsNullOrEmpty(lineVal)
                    ? 55.0
                    : Math.Max(14.0, Math.Min(90.0, lineVal.Length));
                weights[i] = baseW;
                totalWeight += extraBeforeWeight[i] + weights[i];
            }
            if (totalWeight <= 0) totalWeight = 1;

            double acc = 0;
            for (int i = 0; i < entries.Count; i++)
            {
                acc += extraBeforeWeight[i];
                long ts = startMs + (long)Math.Round((acc / totalWeight) * span);
                if (result.Count > 0 && ts <= result[result.Count - 1].TimeMs)
                {
                    ts = result[result.Count - 1].TimeMs + 900;
                }
                result.Add(new LyricLine
                {
                    TimeMs = ts,
                    Text = entries[i]
                });
                acc += weights[i];
            }
            return result;
        }

        public static void NormalizeQuery(string rawTitle, string rawArtist, out string cleanTitle, out string cleanArtist)
        {
            string t = (rawTitle ?? "").Trim();
            string a = (rawArtist ?? "").Trim();

            if (a.EndsWith(" - Topic", StringComparison.OrdinalIgnoreCase))
            {
                a = a.Substring(0, a.Length - " - Topic".Length).Trim();
            }

            int dashIdx = t.IndexOf(" - ", StringComparison.Ordinal);
            if (dashIdx > 1 && dashIdx + 3 < t.Length)
            {
                string left = t.Substring(0, dashIdx).Trim();
                string right = t.Substring(dashIdx + 3).Trim();
                if (string.IsNullOrEmpty(a) ||
                    left.IndexOf(a, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    a.IndexOf(left, StringComparison.OrdinalIgnoreCase) >= 0 ||
                    a.IndexOf("VEVO", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    a.IndexOf("Oficial", StringComparison.OrdinalIgnoreCase) >= 0 ||
                    a.IndexOf("Official", StringComparison.OrdinalIgnoreCase) >= 0)
                {
                    a = left;
                    t = right;
                }
            }

            t = StripBracketsRegex.Replace(t, "").Trim();
            t = Regex.Replace(t, @"\s+(?:feat\.?|ft\.?)\s+.+$", "", RegexOptions.IgnoreCase).Trim();
            t = SpaceRegex.Replace(t, " ");

            string[] sep = new[] { ",", ";", " feat.", " ft.", " & ", " x " };
            foreach (string s in sep)
            {
                int idx = a.IndexOf(s, StringComparison.OrdinalIgnoreCase);
                if (idx > 1)
                {
                    a = a.Substring(0, idx).Trim();
                    break;
                }
            }
            a = SpaceRegex.Replace(a, " ");

            cleanTitle = string.IsNullOrEmpty(t) ? (rawTitle ?? "").Trim() : t;
            cleanArtist = string.IsNullOrEmpty(a) ? (rawArtist ?? "").Trim() : a;
        }

        public async Task<List<LyricLine>> GetLyricsAsync(string trackId, string trackName, string artistName, string albumName, long durationMs)
        {
            LyricFetchResult res = await GetLyricsDetailedAsync(trackId, trackName, artistName, albumName, durationMs);
            return res != null ? res.Lines : null;
        }

        public async Task<LyricFetchResult> GetLyricsDetailedAsync(string trackId, string trackName, string artistName, string albumName, long durationMs)
        {
            CustomLyricEntry custom = CustomLyricsStore.Get(trackId);
            if (custom != null && !string.IsNullOrWhiteSpace(custom.RawText))
            {
                List<LyricLine> parsed = ParseLrc(custom.RawText);
                bool estimated = false;
                if (parsed.Count == 0)
                {
                    parsed = EstimateTimedLyricsFromPlain(custom.RawText, durationMs);
                    estimated = parsed.Count > 0;
                }
                if (parsed.Count > 0)
                {
                    string lbl = string.IsNullOrEmpty(custom.Source) ? "Personalizada" : custom.Source;
                    var res = new LyricFetchResult
                    {
                        Lines = parsed,
                        SourceLabel = lbl,
                        IsSynced = !estimated,
                        IsAutoEstimated = estimated
                    };
                    CacheResult(trackId, res);
                    return res;
                }
            }

            lock (_cacheLock)
            {
                LyricFetchResult cached;
                if (_cache.TryGetValue(trackId, out cached))
                {
                    return cached;
                }
            }

            string cleanTitle, cleanArtist;
            NormalizeQuery(trackName, artistName, out cleanTitle, out cleanArtist);

            string bestPlainText = null;
            string bestPlainSource = null;

            try
            {
                // 1. LRCLIB Exato (bruto -> limpo)
                var exactRaw = await TryLrcLibExactAsync(trackName, artistName, albumName, durationMs);
                if (exactRaw != null && !string.IsNullOrWhiteSpace(exactRaw.SyncedLyrics))
                {
                    var lines = ParseLrc(exactRaw.SyncedLyrics);
                    if (lines.Count > 0)
                    {
                        return FinishSuccess(trackId, lines, "LRCLIB", false);
                    }
                }
                if (exactRaw != null && !string.IsNullOrWhiteSpace(exactRaw.PlainLyrics))
                {
                    bestPlainText = exactRaw.PlainLyrics;
                    bestPlainSource = "LRCLIB Texto";
                }

                if (!string.Equals(cleanTitle, trackName, StringComparison.OrdinalIgnoreCase) ||
                    !string.Equals(cleanArtist, artistName, StringComparison.OrdinalIgnoreCase))
                {
                    var exactClean = await TryLrcLibExactAsync(cleanTitle, cleanArtist, null, durationMs);
                    if (exactClean != null && !string.IsNullOrWhiteSpace(exactClean.SyncedLyrics))
                    {
                        var lines = ParseLrc(exactClean.SyncedLyrics);
                        if (lines.Count > 0)
                        {
                            return FinishSuccess(trackId, lines, "LRCLIB", false);
                        }
                    }
                    if (bestPlainText == null && exactClean != null && !string.IsNullOrWhiteSpace(exactClean.PlainLyrics))
                    {
                        bestPlainText = exactClean.PlainLyrics;
                        bestPlainSource = "LRCLIB Texto";
                    }
                }

                // 2. LRCLIB Busca Fuzzy (/api/search)
                var lrcCandidates = await SearchLrcLibAsync(cleanTitle, cleanArtist, durationMs);
                foreach (var c in lrcCandidates)
                {
                    if (c.IsSynced && !string.IsNullOrWhiteSpace(c.SyncedLyrics))
                    {
                        var lines = ParseLrc(c.SyncedLyrics);
                        if (lines.Count > 0)
                        {
                            return FinishSuccess(trackId, lines, "LRCLIB Search", false);
                        }
                    }
                    if (bestPlainText == null && !string.IsNullOrWhiteSpace(c.PlainLyrics))
                    {
                        bestPlainText = c.PlainLyrics;
                        bestPlainSource = "LRCLIB Search Texto";
                    }
                }

                // 3. KuGou Synced LRC
                var kugouRes = await SearchKugouAsync(cleanTitle, cleanArtist, durationMs, 1);
                foreach (var c in kugouRes)
                {
                    if (!string.IsNullOrWhiteSpace(c.SyncedLyrics))
                    {
                        var lines = ParseLrc(c.SyncedLyrics);
                        if (lines.Count > 0)
                        {
                            return FinishSuccess(trackId, lines, "KuGou", false);
                        }
                    }
                }

                // 4. NetEase Cloud Music Synced LRC
                var neteaseRes = await SearchNeteaseAsync(cleanTitle, cleanArtist, durationMs, 1);
                foreach (var c in neteaseRes)
                {
                    if (c.IsSynced && !string.IsNullOrWhiteSpace(c.SyncedLyrics))
                    {
                        var lines = ParseLrc(c.SyncedLyrics);
                        if (lines.Count >= 3)
                        {
                            return FinishSuccess(trackId, lines, "NetEase", false);
                        }
                    }
                    if (bestPlainText == null && !string.IsNullOrWhiteSpace(c.PlainLyrics))
                    {
                        bestPlainText = c.PlainLyrics;
                        bestPlainSource = "NetEase Texto";
                    }
                }

                // 5. Letras.mus.br (busca no catalogo BR + pagina HTML ou normalizacao canonica)
                var letrasRes = await SearchLetrasMusBrAsync(cleanTitle, cleanArtist, 2);
                foreach (var lc in letrasRes)
                {
                    if (!string.IsNullOrWhiteSpace(lc.PlainLyrics))
                    {
                        bestPlainText = lc.PlainLyrics;
                        bestPlainSource = "Letras.mus.br";
                        break;
                    }
                }
                if (bestPlainText == null && letrasRes.Count > 0)
                {
                    string canonTitle = letrasRes[0].Title ?? "";
                    string canonArtist = letrasRes[0].Artist ?? "";
                    if (!string.IsNullOrWhiteSpace(canonTitle) &&
                        (!string.Equals(canonTitle, cleanTitle, StringComparison.OrdinalIgnoreCase) ||
                         !string.Equals(canonArtist, cleanArtist, StringComparison.OrdinalIgnoreCase)))
                    {
                        var exactCanon = await TryLrcLibExactAsync(canonTitle, canonArtist, null, durationMs);
                        if (exactCanon != null && !string.IsNullOrWhiteSpace(exactCanon.SyncedLyrics))
                        {
                            var lines = ParseLrc(exactCanon.SyncedLyrics);
                            if (lines.Count > 0) return FinishSuccess(trackId, lines, "LRCLIB (LetrasMatch)", false);
                        }
                        if (exactCanon != null && !string.IsNullOrWhiteSpace(exactCanon.PlainLyrics))
                        {
                            bestPlainText = exactCanon.PlainLyrics;
                            bestPlainSource = "LRCLIB (LetrasMatch)";
                        }
                        if (bestPlainText == null)
                        {
                            var ovhCanon = await TryLyricsOvhAsync(canonTitle, canonArtist);
                            if (ovhCanon != null && !string.IsNullOrWhiteSpace(ovhCanon.PlainLyrics))
                            {
                                bestPlainText = ovhCanon.PlainLyrics;
                                bestPlainSource = "Lyrics.ovh (LetrasMatch)";
                            }
                        }
                    }
                }

                // 6. Lyrics.ovh (texto simples)
                if (bestPlainText == null)
                {
                    var ovhRes = await TryLyricsOvhAsync(cleanTitle, cleanArtist);
                    if (ovhRes != null && !string.IsNullOrWhiteSpace(ovhRes.PlainLyrics))
                    {
                        bestPlainText = ovhRes.PlainLyrics;
                        bestPlainSource = "Lyrics.ovh";
                    }
                }

                // 6. Auto-Sincronizacao de texto simples caso nenhuma fonte tenha LRC com timestamps
                if (!string.IsNullOrWhiteSpace(bestPlainText))
                {
                    var estimatedLines = EstimateTimedLyricsFromPlain(bestPlainText, durationMs);
                    if (estimatedLines.Count > 0)
                    {
                        return FinishSuccess(trackId, estimatedLines, bestPlainSource + " (Auto-Sync)", true);
                    }
                }

                ConsoleUi.Log(string.Format("Letra nao encontrada para \"{0}\".", trackName));
                CacheResult(trackId, null);
                return null;
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("LyricsClient", "Erro ao buscar letra", ex);
                ConsoleUi.Log("Erro ao buscar letra: " + ex.Message);
                CacheResult(trackId, null);
                return null;
            }
        }

        public async Task<List<LyricSearchCandidate>> SearchCandidatesAsync(string title, string artist, long durationMs)
        {
            string cleanTitle, cleanArtist;
            NormalizeQuery(title, artist, out cleanTitle, out cleanArtist);

            Task<List<LyricSearchCandidate>> tLrc = SafeRunAsync(() => SearchLrcLibAsync(cleanTitle, cleanArtist, durationMs));
            Task<List<LyricSearchCandidate>> tKugou = SafeRunAsync(() => SearchKugouAsync(cleanTitle, cleanArtist, durationMs, 3));
            Task<List<LyricSearchCandidate>> tNetease = SafeRunAsync(() => SearchNeteaseAsync(cleanTitle, cleanArtist, durationMs, 3));
            Task<List<LyricSearchCandidate>> tLetras = SafeRunAsync(() => SearchLetrasMusBrAsync(cleanTitle, cleanArtist, 3));
            Task<LyricSearchCandidate> tOvh = SafeRunSingleAsync(() => TryLyricsOvhAsync(cleanTitle, cleanArtist));

            await Task.WhenAll(tLrc, tKugou, tNetease, tLetras, tOvh);

            var combined = new List<LyricSearchCandidate>();
            if (tLrc.Result != null) combined.AddRange(tLrc.Result);
            if (tLetras.Result != null) combined.AddRange(tLetras.Result);
            if (tKugou.Result != null) combined.AddRange(tKugou.Result);
            if (tNetease.Result != null) combined.AddRange(tNetease.Result);
            if (tOvh.Result != null) combined.Add(tOvh.Result);

            combined.Sort(delegate(LyricSearchCandidate a, LyricSearchCandidate b)
            {
                bool aHasBody = !string.IsNullOrWhiteSpace(a.SyncedLyrics) || !string.IsNullOrWhiteSpace(a.PlainLyrics);
                bool bHasBody = !string.IsNullOrWhiteSpace(b.SyncedLyrics) || !string.IsNullOrWhiteSpace(b.PlainLyrics);
                int bodyCmp = bHasBody.CompareTo(aHasBody);
                if (bodyCmp != 0) return bodyCmp;
                int syncCmp = b.IsSynced.CompareTo(a.IsSynced);
                if (syncCmp != 0) return syncCmp;
                if (durationMs > 0 && a.DurationMs > 0 && b.DurationMs > 0)
                {
                    return Math.Abs(a.DurationMs - durationMs).CompareTo(Math.Abs(b.DurationMs - durationMs));
                }
                return 0;
            });

            if (combined.Count > 15) combined.RemoveRange(15, combined.Count - 15);
            return combined;
        }

        private LyricFetchResult FinishSuccess(string trackId, List<LyricLine> lines, string sourceLabel, bool estimated)
        {
            ConsoleUi.Log(string.Format("Letra carregada ({0} versos via {1})", lines.Count, sourceLabel));
            var res = new LyricFetchResult
            {
                Lines = lines,
                SourceLabel = sourceLabel,
                IsSynced = !estimated,
                IsAutoEstimated = estimated
            };
            CacheResult(trackId, res);
            return res;
        }

        private async Task<LyricSearchCandidate> TryLrcLibExactAsync(string trackName, string artistName, string albumName, long durationMs)
        {
            if (string.IsNullOrWhiteSpace(trackName)) return null;
            try
            {
                var qs = new StringBuilder();
                qs.Append("track_name=").Append(Uri.EscapeDataString(trackName));
                qs.Append("&artist_name=").Append(Uri.EscapeDataString(artistName ?? ""));
                if (!string.IsNullOrWhiteSpace(albumName))
                {
                    qs.Append("&album_name=").Append(Uri.EscapeDataString(albumName));
                }
                if (durationMs > 0)
                {
                    long secs = (long)Math.Round(durationMs / 1000.0);
                    qs.Append("&duration=").Append(secs.ToString(CultureInfo.InvariantCulture));
                }

                string url = string.Format("{0}/get?{1}", _lrcLibBaseUrl, qs.ToString());
                using (var res = await SendWithTimeoutAsync(url, 6000))
                {
                    if (res == null || !res.IsSuccessStatusCode) return null;
                    string body = await res.Content.ReadAsStringAsync();
                    var data = Json.Deserialize<Dictionary<string, object>>(body);
                    return ParseLrcLibItem(data, "LRCLIB");
                }
            }
            catch
            {
                return null;
            }
        }

        private async Task<List<LyricSearchCandidate>> SearchLrcLibAsync(string cleanTitle, string cleanArtist, long durationMs)
        {
            var list = new List<LyricSearchCandidate>();
            if (string.IsNullOrWhiteSpace(cleanTitle)) return list;

            var urls = new List<string>();
            if (!string.IsNullOrWhiteSpace(cleanArtist))
            {
                urls.Add(string.Format("{0}/search?track_name={1}&artist_name={2}",
                    _lrcLibBaseUrl,
                    Uri.EscapeDataString(cleanTitle),
                    Uri.EscapeDataString(cleanArtist)));
                urls.Add(string.Format("{0}/search?q={1}",
                    _lrcLibBaseUrl,
                    Uri.EscapeDataString(cleanTitle + " " + cleanArtist)));
            }
            urls.Add(string.Format("{0}/search?q={1}", _lrcLibBaseUrl, Uri.EscapeDataString(cleanTitle)));

            var seenIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string url in urls)
            {
                try
                {
                    using (var res = await SendWithTimeoutAsync(url, 6000))
                    {
                        if (res == null || !res.IsSuccessStatusCode) continue;
                        string body = await res.Content.ReadAsStringAsync();
                        var arr = Json.Deserialize<List<object>>(body);
                        if (arr == null) continue;

                        foreach (object item in arr)
                        {
                            var d = item as Dictionary<string, object>;
                            LyricSearchCandidate cand = ParseLrcLibItem(d, "LRCLIB Search");
                            if (cand == null) continue;
                            if (!string.IsNullOrEmpty(cand.Id) && !seenIds.Add(cand.Id)) continue;
                            list.Add(cand);
                        }
                        if (list.Count > 0) break;
                    }
                }
                catch
                {
                }
            }

            list.Sort(delegate(LyricSearchCandidate a, LyricSearchCandidate b)
            {
                int syncCmp = b.IsSynced.CompareTo(a.IsSynced);
                if (syncCmp != 0) return syncCmp;
                if (durationMs > 0 && a.DurationMs > 0 && b.DurationMs > 0)
                {
                    return Math.Abs(a.DurationMs - durationMs).CompareTo(Math.Abs(b.DurationMs - durationMs));
                }
                return 0;
            });
            return list;
        }

        private static LyricSearchCandidate ParseLrcLibItem(Dictionary<string, object> data, string source)
        {
            if (data == null) return null;
            string synced = GetDictStr(data, "syncedLyrics");
            string plain = GetDictStr(data, "plainLyrics");
            if (string.IsNullOrWhiteSpace(synced) && string.IsNullOrWhiteSpace(plain)) return null;

            double durSec = 0;
            object durObj;
            if (data.TryGetValue("duration", out durObj) && durObj != null)
            {
                double.TryParse(durObj.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out durSec);
            }

            string id = GetDictStr(data, "id");
            string title = GetDictStr(data, "trackName");
            if (string.IsNullOrEmpty(title)) title = GetDictStr(data, "name");
            string artist = GetDictStr(data, "artistName");
            string album = GetDictStr(data, "albumName");
            bool isSynced = !string.IsNullOrWhiteSpace(synced) && ParseLrc(synced).Count > 0;

            return new LyricSearchCandidate
            {
                Id = "lrclib:" + id,
                Title = title,
                Artist = artist,
                Album = album,
                DurationMs = (long)Math.Round(durSec * 1000.0),
                Source = source,
                IsSynced = isSynced,
                SyncedLyrics = isSynced ? synced : "",
                PlainLyrics = plain ?? "",
                Preview = BuildPreview(isSynced ? synced : plain)
            };
        }

        private async Task<List<LyricSearchCandidate>> SearchKugouAsync(string cleanTitle, string cleanArtist, long durationMs, int maxCandidates)
        {
            var list = new List<LyricSearchCandidate>();
            if (string.IsNullOrWhiteSpace(cleanTitle)) return list;

            string keyword = string.IsNullOrWhiteSpace(cleanArtist) ? cleanTitle : (cleanTitle + " " + cleanArtist);
            string url = string.Format(
                CultureInfo.InvariantCulture,
                "{0}/search?ver=1&man=yes&client=pc&keyword={1}&duration={2}",
                _kugouBaseUrl,
                Uri.EscapeDataString(keyword),
                durationMs > 0 ? durationMs : 0);

            try
            {
                using (var res = await SendWithTimeoutAsync(url, 5500))
                {
                    if (res == null || !res.IsSuccessStatusCode) return list;
                    string body = await res.Content.ReadAsStringAsync();
                    var root = Json.Deserialize<Dictionary<string, object>>(body);
                    object candObj;
                    if (root == null || !root.TryGetValue("candidates", out candObj) || candObj == null) return list;
                    var arr = candObj as System.Collections.ArrayList;
                    if (arr == null || arr.Count == 0) return list;

                    int taken = 0;
                    foreach (object obj in arr)
                    {
                        if (taken >= maxCandidates) break;
                        var d = obj as Dictionary<string, object>;
                        if (d == null) continue;
                        string cid = GetDictStr(d, "id");
                        string key = GetDictStr(d, "accesskey");
                        if (string.IsNullOrEmpty(cid) || string.IsNullOrEmpty(key)) continue;

                        long cDur = 0;
                        long.TryParse(GetDictStr(d, "duration"), NumberStyles.Integer, CultureInfo.InvariantCulture, out cDur);
                        if (durationMs > 0 && cDur > 0 && Math.Abs(cDur - durationMs) > 25000) continue;

                        string dlUrl = string.Format("{0}/download?ver=1&client=pc&id={1}&accesskey={2}&fmt=lrc&charset=utf8",
                            _kugouBaseUrl, Uri.EscapeDataString(cid), Uri.EscapeDataString(key));
                        using (var dlRes = await SendWithTimeoutAsync(dlUrl, 5500))
                        {
                            if (dlRes == null || !dlRes.IsSuccessStatusCode) continue;
                            string dlRaw = await dlRes.Content.ReadAsStringAsync();
                            var dlDict = Json.Deserialize<Dictionary<string, object>>(dlRaw);
                            string b64 = GetDictStr(dlDict, "content");
                            if (string.IsNullOrWhiteSpace(b64)) continue;

                            string lrc = Encoding.UTF8.GetString(Convert.FromBase64String(b64));
                            var parsed = ParseLrc(lrc);
                            if (parsed.Count < 3) continue;

                            taken++;
                            list.Add(new LyricSearchCandidate
                            {
                                Id = "kugou:" + cid,
                                Title = GetDictStr(d, "song"),
                                Artist = GetDictStr(d, "singer"),
                                Album = "",
                                DurationMs = cDur,
                                Source = "KuGou",
                                IsSynced = true,
                                SyncedLyrics = lrc,
                                PlainLyrics = "",
                                Preview = BuildPreview(lrc)
                            });
                        }
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        private async Task<List<LyricSearchCandidate>> SearchNeteaseAsync(string cleanTitle, string cleanArtist, long durationMs, int maxCandidates)
        {
            var list = new List<LyricSearchCandidate>();
            if (string.IsNullOrWhiteSpace(cleanTitle)) return list;

            string query = string.IsNullOrWhiteSpace(cleanArtist) ? cleanTitle : (cleanTitle + " " + cleanArtist);
            string searchUrl = string.Format("{0}/search/get/?s={1}&type=1&limit=5&offset=0",
                _neteaseBaseUrl, Uri.EscapeDataString(query));

            try
            {
                using (var res = await SendWithTimeoutAsync(searchUrl, 5500))
                {
                    if (res == null || !res.IsSuccessStatusCode) return list;
                    string body = await res.Content.ReadAsStringAsync();
                    var root = Json.Deserialize<Dictionary<string, object>>(body);
                    object resultObj;
                    if (root == null || !root.TryGetValue("result", out resultObj)) return list;
                    var resultDict = resultObj as Dictionary<string, object>;
                    object songsObj;
                    if (resultDict == null || !resultDict.TryGetValue("songs", out songsObj)) return list;
                    var songs = songsObj as System.Collections.ArrayList;
                    if (songs == null) return list;

                    int taken = 0;
                    foreach (object sObj in songs)
                    {
                        if (taken >= maxCandidates) break;
                        var song = sObj as Dictionary<string, object>;
                        if (song == null) continue;
                        string sid = GetDictStr(song, "id");
                        string sName = GetDictStr(song, "name");
                        if (string.IsNullOrEmpty(sid)) continue;

                        long sDur = 0;
                        long.TryParse(GetDictStr(song, "duration"), NumberStyles.Integer, CultureInfo.InvariantCulture, out sDur);
                        if (durationMs > 0 && sDur > 0 && Math.Abs(sDur - durationMs) > 25000) continue;

                        string sArtist = "";
                        object artistsObj;
                        if (song.TryGetValue("artists", out artistsObj))
                        {
                            var aList = artistsObj as System.Collections.ArrayList;
                            if (aList != null && aList.Count > 0)
                            {
                                sArtist = GetDictStr(aList[0] as Dictionary<string, object>, "name");
                            }
                        }

                        string lyricUrl = string.Format("{0}/song/lyric?id={1}&lv=-1&kv=-1&tv=-1", _neteaseBaseUrl, Uri.EscapeDataString(sid));
                        using (var lRes = await SendWithTimeoutAsync(lyricUrl, 5500))
                        {
                            if (lRes == null || !lRes.IsSuccessStatusCode) continue;
                            string lBody = await lRes.Content.ReadAsStringAsync();
                            var lDict = Json.Deserialize<Dictionary<string, object>>(lBody);
                            object lrcObj;
                            if (lDict == null || !lDict.TryGetValue("lrc", out lrcObj)) continue;
                            string lrcStr = GetDictStr(lrcObj as Dictionary<string, object>, "lyric");
                            if (string.IsNullOrWhiteSpace(lrcStr)) continue;

                            var parsed = ParseLrc(lrcStr);
                            bool isSynced = parsed.Count >= 3;
                            string plainFallback = isSynced ? "" : lrcStr;
                            if (!isSynced && EstimateTimedLyricsFromPlain(lrcStr, durationMs).Count < 3) continue;

                            taken++;
                            list.Add(new LyricSearchCandidate
                            {
                                Id = "netease:" + sid,
                                Title = sName,
                                Artist = sArtist,
                                Album = "",
                                DurationMs = sDur,
                                Source = "NetEase",
                                IsSynced = isSynced,
                                SyncedLyrics = isSynced ? lrcStr : "",
                                PlainLyrics = plainFallback,
                                Preview = BuildPreview(lrcStr)
                            });
                        }
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        internal static string ExtractLyricsFromLetrasHtml(string html)
        {
            if (string.IsNullOrWhiteSpace(html)) return "";
            Match m = LetrasLyricOrigRegex.Match(html);
            if (!m.Success) m = LetrasCntRegex.Match(html);
            if (!m.Success) return "";

            string block = m.Groups[1].Value;
            block = Regex.Replace(block, @"<\s*br\s*/?\s*>", "\n", RegexOptions.IgnoreCase);
            block = Regex.Replace(block, @"</\s*p\s*>", "\n\n", RegexOptions.IgnoreCase);
            block = Regex.Replace(block, @"<\s*p\b[^>]*>", "", RegexOptions.IgnoreCase);
            block = HtmlTagRegex.Replace(block, "");
            block = WebUtility.HtmlDecode(block).Replace("\r\n", "\n").Replace('\r', '\n');
            block = Regex.Replace(block, @"\n{3,}", "\n\n").Trim();
            return block;
        }

        private async Task<List<LyricSearchCandidate>> SearchLetrasMusBrAsync(string cleanTitle, string cleanArtist, int limit)
        {
            var list = new List<LyricSearchCandidate>();
            string query = string.IsNullOrWhiteSpace(cleanArtist)
                ? (cleanTitle ?? "").Trim()
                : (cleanTitle + " " + cleanArtist).Trim();
            if (string.IsNullOrWhiteSpace(query)) return list;

            string sugUrl = string.Format("{0}/?q={1}", _letrasSugBaseUrl, Uri.EscapeDataString(query));
            try
            {
                using (var res = await SendWithTimeoutAsync(sugUrl, 5000))
                {
                    if (res == null || !res.IsSuccessStatusCode) return list;
                    string raw = (await res.Content.ReadAsStringAsync()).Trim();
                    int openIdx = raw.IndexOf('(');
                    int closeIdx = raw.LastIndexOf(')');
                    if (openIdx >= 0 && closeIdx > openIdx)
                    {
                        raw = raw.Substring(openIdx + 1, closeIdx - openIdx - 1);
                    }
                    var root = Json.Deserialize<Dictionary<string, object>>(raw);
                    var resp = root != null && root.ContainsKey("response") ? root["response"] as Dictionary<string, object> : null;
                    var docs = resp != null && resp.ContainsKey("docs") ? resp["docs"] as System.Collections.ArrayList : null;
                    if (docs == null) return list;

                    int added = 0;
                    foreach (object item in docs)
                    {
                        if (added >= limit) break;
                        var d = item as Dictionary<string, object>;
                        if (d == null) continue;
                        string dns = GetDictStr(d, "dns").Trim('/');
                        string slug = GetDictStr(d, "url").Trim('/');
                        string sTitle = GetDictStr(d, "txt").Trim();
                        string sArtist = GetDictStr(d, "art").Trim();
                        if (string.IsNullOrEmpty(dns) || string.IsNullOrEmpty(slug) || string.IsNullOrEmpty(sTitle)) continue;

                        string webUrl = string.Format("{0}/{1}/{2}/", _letrasWebBaseUrl, dns, slug);
                        string fetchedPlain = "";
                        try
                        {
                            using (var cts = new CancellationTokenSource(4500))
                            {
                                var req = new HttpRequestMessage(HttpMethod.Get, webUrl);
                                req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/131.0.0.0 Safari/537.36");
                                req.Headers.TryAddWithoutValidation("Accept", "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8");
                                req.Headers.TryAddWithoutValidation("Accept-Language", "pt-BR,pt;q=0.9,en;q=0.8");
                                using (var pageRes = await _http.SendAsync(req, cts.Token))
                                {
                                    if (pageRes != null && pageRes.IsSuccessStatusCode)
                                    {
                                        string html = await pageRes.Content.ReadAsStringAsync();
                                        fetchedPlain = ExtractLyricsFromLetrasHtml(html);
                                    }
                                }
                            }
                        }
                        catch
                        {
                        }

                        bool hasLyrics = !string.IsNullOrWhiteSpace(fetchedPlain) && fetchedPlain.Length >= 30;
                        list.Add(new LyricSearchCandidate
                        {
                            Id = "letras:" + dns + "/" + slug,
                            Title = sTitle,
                            Artist = sArtist,
                            Album = hasLyrics ? "letras.mus.br" : "Abrir no site letras.mus.br",
                            DurationMs = 0,
                            Source = hasLyrics ? "Letras.mus.br" : "Letras.mus.br (Site)",
                            IsSynced = false,
                            SyncedLyrics = "",
                            PlainLyrics = hasLyrics ? fetchedPlain : "",
                            Preview = hasLyrics
                                ? BuildPreview(fetchedPlain)
                                : "Site letras.mus.br bloqueou download automatico (403); clique em Abrir no Site para copiar a letra.",
                            ExternalUrl = webUrl
                        });
                        added++;
                    }
                }
            }
            catch
            {
            }
            return list;
        }

        private async Task<LyricSearchCandidate> TryLyricsOvhAsync(string cleanTitle, string cleanArtist)
        {
            if (string.IsNullOrWhiteSpace(cleanTitle) || string.IsNullOrWhiteSpace(cleanArtist)) return null;
            string url = string.Format("{0}/{1}/{2}",
                _lyricsOvhBaseUrl,
                Uri.EscapeDataString(cleanArtist),
                Uri.EscapeDataString(cleanTitle));
            try
            {
                using (var res = await SendWithTimeoutAsync(url, 5500))
                {
                    if (res == null || !res.IsSuccessStatusCode) return null;
                    string body = await res.Content.ReadAsStringAsync();
                    var data = Json.Deserialize<Dictionary<string, object>>(body);
                    string lyrics = GetDictStr(data, "lyrics");
                    if (string.IsNullOrWhiteSpace(lyrics)) return null;

                    return new LyricSearchCandidate
                    {
                        Id = "ovh:" + cleanArtist + "::" + cleanTitle,
                        Title = cleanTitle,
                        Artist = cleanArtist,
                        Album = "",
                        DurationMs = 0,
                        Source = "Lyrics.ovh",
                        IsSynced = false,
                        SyncedLyrics = "",
                        PlainLyrics = lyrics.Trim(),
                        Preview = BuildPreview(lyrics)
                    };
                }
            }
            catch
            {
                return null;
            }
        }

        private async Task<HttpResponseMessage> SendWithTimeoutAsync(string url, int timeoutMs)
        {
            using (var cts = new CancellationTokenSource(timeoutMs))
            {
                var req = new HttpRequestMessage(HttpMethod.Get, url);
                req.Headers.TryAddWithoutValidation("User-Agent", "EchoStatus/2.0 (https://github.com/EchoStatus)");
                return await _http.SendAsync(req, cts.Token);
            }
        }

        private static async Task<List<LyricSearchCandidate>> SafeRunAsync(Func<Task<List<LyricSearchCandidate>>> fn)
        {
            try { return await fn(); } catch { return new List<LyricSearchCandidate>(); }
        }

        private static async Task<LyricSearchCandidate> SafeRunSingleAsync(Func<Task<LyricSearchCandidate>> fn)
        {
            try { return await fn(); } catch { return null; }
        }

        private static string GetDictStr(Dictionary<string, object> dict, string key)
        {
            object val;
            return dict != null && dict.TryGetValue(key, out val) && val != null ? val.ToString() : "";
        }

        private static string BuildPreview(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string clean = TagTimestampRegex.Replace(raw, "").Replace('\r', ' ').Replace('\n', ' ').Trim();
            clean = SpaceRegex.Replace(clean, " ");
            return clean.Length > 110 ? clean.Substring(0, 107) + "..." : clean;
        }

        private void CacheResult(string trackId, LyricFetchResult res)
        {
            if (string.IsNullOrEmpty(trackId)) return;
            lock (_cacheLock)
            {
                _cache[trackId] = res;
            }
        }

        public static string RemoveDiacritics(string text)
        {
            if (string.IsNullOrEmpty(text)) return "";
            string norm = text.Normalize(NormalizationForm.FormD);
            var sb = new StringBuilder(norm.Length);
            for (int i = 0; i < norm.Length; i++)
            {
                UnicodeCategory cat = CharUnicodeInfo.GetUnicodeCategory(norm[i]);
                if (cat != UnicodeCategory.NonSpacingMark)
                {
                    sb.Append(norm[i]);
                }
            }
            return sb.ToString().Normalize(NormalizationForm.FormC);
        }

        public async Task<DeepResearchResult> DeepMusicResearchAsync(
            string trackId,
            string rawTitle,
            string rawArtist,
            long durationMs,
            CancellationToken ct)
        {
            string cleanTitle, cleanArtist;
            NormalizeQuery(rawTitle, rawArtist, out cleanTitle, out cleanArtist);

            var res = new DeepResearchResult
            {
                CanonicalTitle = cleanTitle,
                CanonicalArtist = cleanArtist,
                OfficialDurationMs = durationMs
            };
            var metaNotes = new List<string>();
            var variants = new List<KeyValuePair<string, string>>();
            var seenVar = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            Action<string, string> addVariant = delegate(string t, string a)
            {
                string ct2, ca2;
                NormalizeQuery(t, a, out ct2, out ca2);
                if (string.IsNullOrWhiteSpace(ct2)) return;
                string key = ct2 + "||" + ca2;
                if (seenVar.Add(key))
                {
                    variants.Add(new KeyValuePair<string, string>(ct2, ca2));
                }
                string noAccT = RemoveDiacritics(ct2);
                string noAccA = RemoveDiacritics(ca2);
                string keyNoAcc = noAccT + "||" + noAccA;
                if (!string.IsNullOrWhiteSpace(noAccT) && seenVar.Add(keyNoAcc))
                {
                    variants.Add(new KeyValuePair<string, string>(noAccT, noAccA));
                }
            };

            addVariant(cleanTitle, cleanArtist);
            if (!string.IsNullOrWhiteSpace(cleanArtist))
            {
                addVariant(cleanArtist, cleanTitle);
            }

            // 1. Consulta metadados oficiais no Deezer, iTunes e Letras Solr em paralelo
            string q = string.IsNullOrWhiteSpace(cleanArtist) ? cleanTitle : (cleanTitle + " " + cleanArtist);
            Task tDeezer = EnrichFromDeezerAsync(q, res, metaNotes, addVariant, ct);
            Task tItunes = EnrichFromItunesAsync(q, res, metaNotes, addVariant, ct);
            Task<List<LyricSearchCandidate>> tLetras = SafeRunAsync(() => SearchLetrasMusBrAsync(cleanTitle, cleanArtist, 2));

            await Task.WhenAll(tDeezer, tItunes, tLetras);
            if (ct.IsCancellationRequested) return res;

            if (tLetras.Result != null)
            {
                foreach (var lc in tLetras.Result)
                {
                    if (!string.IsNullOrWhiteSpace(lc.Title))
                    {
                        addVariant(lc.Title, lc.Artist);
                        if (string.IsNullOrWhiteSpace(res.CanonicalTitle)) res.CanonicalTitle = lc.Title;
                        if (string.IsNullOrWhiteSpace(res.CanonicalArtist) && !string.IsNullOrWhiteSpace(lc.Artist)) res.CanonicalArtist = lc.Artist;
                    }
                    if (!res.FoundPlain && !string.IsNullOrWhiteSpace(lc.PlainLyrics))
                    {
                        res.PlainLyrics = lc.PlainLyrics;
                        res.PlainSource = "Letras.mus.br";
                    }
                }
                if (tLetras.Result.Count > 0) metaNotes.Add("Letras.mus.br");
            }

            long bestDur = res.OfficialDurationMs > 0 ? res.OfficialDurationMs : durationMs;

            // 2. Testa todas as variantes canonicas em LRCLIB, KuGou, NetEase e Lyrics.ovh
            foreach (var v in variants)
            {
                if (ct.IsCancellationRequested) break;
                var lrcExact = await SafeRunSingleAsync(() => TryLrcLibExactAsync(v.Key, v.Value, res.Album, bestDur));
                if (lrcExact != null && !string.IsNullOrWhiteSpace(lrcExact.SyncedLyrics))
                {
                    var lines = ParseLrc(lrcExact.SyncedLyrics);
                    if (lines.Count > 0)
                    {
                        res.SyncedLines = lines;
                        res.SyncedSource = "Pesquisa Profunda (LRCLIB)";
                        break;
                    }
                }
                if (!res.FoundPlain && lrcExact != null && !string.IsNullOrWhiteSpace(lrcExact.PlainLyrics))
                {
                    res.PlainLyrics = lrcExact.PlainLyrics;
                    res.PlainSource = "LRCLIB";
                }

                var lrcSearch = await SafeRunAsync(() => SearchLrcLibAsync(v.Key, v.Value, bestDur));
                foreach (var c in lrcSearch)
                {
                    if (c.IsSynced && !string.IsNullOrWhiteSpace(c.SyncedLyrics))
                    {
                        var lines = ParseLrc(c.SyncedLyrics);
                        if (lines.Count > 0)
                        {
                            res.SyncedLines = lines;
                            res.SyncedSource = "Pesquisa Profunda (LRCLIB)";
                            break;
                        }
                    }
                    if (!res.FoundPlain && !string.IsNullOrWhiteSpace(c.PlainLyrics))
                    {
                        res.PlainLyrics = c.PlainLyrics;
                        res.PlainSource = "LRCLIB Search";
                    }
                }
                if (res.FoundSynced) break;

                var kg = await SafeRunAsync(() => SearchKugouAsync(v.Key, v.Value, bestDur, 1));
                foreach (var c in kg)
                {
                    if (!string.IsNullOrWhiteSpace(c.SyncedLyrics))
                    {
                        var lines = ParseLrc(c.SyncedLyrics);
                        if (lines.Count > 0)
                        {
                            res.SyncedLines = lines;
                            res.SyncedSource = "Pesquisa Profunda (KuGou)";
                            break;
                        }
                    }
                }
                if (res.FoundSynced) break;

                var ne = await SafeRunAsync(() => SearchNeteaseAsync(v.Key, v.Value, bestDur, 1));
                foreach (var c in ne)
                {
                    if (c.IsSynced && !string.IsNullOrWhiteSpace(c.SyncedLyrics))
                    {
                        var lines = ParseLrc(c.SyncedLyrics);
                        if (lines.Count >= 3)
                        {
                            res.SyncedLines = lines;
                            res.SyncedSource = "Pesquisa Profunda (NetEase)";
                            break;
                        }
                    }
                    if (!res.FoundPlain && !string.IsNullOrWhiteSpace(c.PlainLyrics))
                    {
                        res.PlainLyrics = c.PlainLyrics;
                        res.PlainSource = "NetEase";
                    }
                }
                if (res.FoundSynced) break;

                if (!res.FoundPlain && !string.IsNullOrWhiteSpace(v.Value))
                {
                    var ovh = await SafeRunSingleAsync(() => TryLyricsOvhAsync(v.Key, v.Value));
                    if (ovh != null && !string.IsNullOrWhiteSpace(ovh.PlainLyrics))
                    {
                        res.PlainLyrics = ovh.PlainLyrics;
                        res.PlainSource = "Lyrics.ovh";
                    }
                }
            }

            if (res.FoundSynced && !string.IsNullOrEmpty(trackId))
            {
                CacheResult(trackId, new LyricFetchResult
                {
                    Lines = res.SyncedLines,
                    SourceLabel = res.SyncedSource,
                    IsSynced = true,
                    IsAutoEstimated = false
                });
            }

            var sumSb = new StringBuilder();
            sumSb.Append(string.IsNullOrWhiteSpace(res.CanonicalArtist) ? res.CanonicalTitle : (res.CanonicalTitle + " — " + res.CanonicalArtist));
            if (!string.IsNullOrEmpty(res.Isrc)) sumSb.Append(" • ISRC ").Append(res.Isrc);
            if (res.OfficialDurationMs > 0) sumSb.Append(" • ").Append(TimeSpan.FromMilliseconds(res.OfficialDurationMs).ToString(@"mm\:ss"));
            if (metaNotes.Count > 0) sumSb.Append(" (").Append(string.Join(", ", metaNotes.ToArray())).Append(")");
            res.Summary = sumSb.ToString();
            return res;
        }

        private async Task EnrichFromDeezerAsync(
            string query,
            DeepResearchResult res,
            List<string> metaNotes,
            Action<string, string> addVariant,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            try
            {
                string baseUrl = string.IsNullOrEmpty(DeezerBaseUrlOverride) ? DefaultDeezerBaseUrl : DeezerBaseUrlOverride.TrimEnd('/');
                string url = string.Format("{0}/search?q={1}&limit=3", baseUrl, Uri.EscapeDataString(query));
                using (var httpRes = await SendWithTimeoutAsync(url, 5000))
                {
                    if (ct.IsCancellationRequested || httpRes == null || !httpRes.IsSuccessStatusCode) return;
                    string body = await httpRes.Content.ReadAsStringAsync();
                    var root = Json.Deserialize<Dictionary<string, object>>(body);
                    var data = root != null && root.ContainsKey("data") ? root["data"] as System.Collections.ArrayList : null;
                    if (data == null || data.Count == 0) return;

                    var first = data[0] as Dictionary<string, object>;
                    if (first == null) return;
                    string dzTitle = GetDictStr(first, "title").Trim();
                    string dzShort = GetDictStr(first, "title_short").Trim();
                    var dzArtObj = first.ContainsKey("artist") ? first["artist"] as Dictionary<string, object> : null;
                    string dzArtist = dzArtObj != null ? GetDictStr(dzArtObj, "name").Trim() : "";
                    var dzAlbObj = first.ContainsKey("album") ? first["album"] as Dictionary<string, object> : null;
                    string dzAlbum = dzAlbObj != null ? GetDictStr(dzAlbObj, "title").Trim() : "";
                    string isrc = GetDictStr(first, "isrc").Trim();
                    string preview = GetDictStr(first, "preview").Trim();

                    long dzDurMs = 0;
                    object durObj;
                    if (first.TryGetValue("duration", out durObj) && durObj != null)
                    {
                        long sec;
                        if (long.TryParse(durObj.ToString(), out sec) && sec > 0) dzDurMs = sec * 1000L;
                    }

                    lock (res)
                    {
                        if (!string.IsNullOrEmpty(dzShort)) addVariant(dzShort, dzArtist);
                        if (!string.IsNullOrEmpty(dzTitle)) addVariant(dzTitle, dzArtist);
                        if (string.IsNullOrEmpty(res.CanonicalTitle) && !string.IsNullOrEmpty(dzTitle)) res.CanonicalTitle = dzTitle;
                        if (string.IsNullOrEmpty(res.CanonicalArtist) && !string.IsNullOrEmpty(dzArtist)) res.CanonicalArtist = dzArtist;
                        if (string.IsNullOrEmpty(res.Album) && !string.IsNullOrEmpty(dzAlbum)) res.Album = dzAlbum;
                        if (string.IsNullOrEmpty(res.Isrc) && !string.IsNullOrEmpty(isrc)) res.Isrc = isrc;
                        if (string.IsNullOrEmpty(res.PreviewUrl) && !string.IsNullOrEmpty(preview)) res.PreviewUrl = preview;
                        if (res.OfficialDurationMs <= 0 && dzDurMs > 0) res.OfficialDurationMs = dzDurMs;
                        metaNotes.Add("Deezer");
                    }
                }
            }
            catch
            {
            }
        }

        private async Task EnrichFromItunesAsync(
            string query,
            DeepResearchResult res,
            List<string> metaNotes,
            Action<string, string> addVariant,
            CancellationToken ct)
        {
            if (string.IsNullOrWhiteSpace(query)) return;
            try
            {
                string baseUrl = string.IsNullOrEmpty(ItunesBaseUrlOverride) ? DefaultItunesBaseUrl : ItunesBaseUrlOverride.TrimEnd('/');
                string url = string.Format("{0}/search?term={1}&entity=song&limit=3", baseUrl, Uri.EscapeDataString(query));
                using (var httpRes = await SendWithTimeoutAsync(url, 5000))
                {
                    if (ct.IsCancellationRequested || httpRes == null || !httpRes.IsSuccessStatusCode) return;
                    string body = await httpRes.Content.ReadAsStringAsync();
                    var root = Json.Deserialize<Dictionary<string, object>>(body);
                    var items = root != null && root.ContainsKey("results") ? root["results"] as System.Collections.ArrayList : null;
                    if (items == null || items.Count == 0) return;

                    var first = items[0] as Dictionary<string, object>;
                    if (first == null) return;
                    string itTitle = GetDictStr(first, "trackName").Trim();
                    string itArtist = GetDictStr(first, "artistName").Trim();
                    string itAlbum = GetDictStr(first, "collectionName").Trim();
                    string preview = GetDictStr(first, "previewUrl").Trim();

                    long itDurMs = 0;
                    object durObj;
                    if (first.TryGetValue("trackTimeMillis", out durObj) && durObj != null)
                    {
                        long ms;
                        if (long.TryParse(durObj.ToString(), out ms) && ms > 0) itDurMs = ms;
                    }

                    lock (res)
                    {
                        if (!string.IsNullOrEmpty(itTitle)) addVariant(itTitle, itArtist);
                        if (string.IsNullOrEmpty(res.CanonicalTitle) && !string.IsNullOrEmpty(itTitle)) res.CanonicalTitle = itTitle;
                        if (string.IsNullOrEmpty(res.CanonicalArtist) && !string.IsNullOrEmpty(itArtist)) res.CanonicalArtist = itArtist;
                        if (string.IsNullOrEmpty(res.Album) && !string.IsNullOrEmpty(itAlbum)) res.Album = itAlbum;
                        if (string.IsNullOrEmpty(res.PreviewUrl) && !string.IsNullOrEmpty(preview)) res.PreviewUrl = preview;
                        if (res.OfficialDurationMs <= 0 && itDurMs > 0) res.OfficialDurationMs = itDurMs;
                        metaNotes.Add("iTunes");
                    }
                }
            }
            catch
            {
            }
        }
    }
}
