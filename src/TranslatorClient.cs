using System;
using System.Collections;
using System.Collections.Generic;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class TranslationOutcome
    {
        public List<LyricLine> Lines { get; set; }
        public string DetectedSourceLang { get; set; }
        public int TranslatedCount { get; set; }
        public bool WasTranslated { get; set; }
    }

    public sealed class ChatTextTranslation
    {
        public string TranslatedText { get; set; }
        public string DetectedSourceLang { get; set; }
        public bool WasTranslated { get; set; }
    }

    /// <summary>
    /// Traduz letras sincronizadas automaticamente para portugues (ou idioma alvo),
    /// preservando timestamps LRC, com envio em lote, fallback por divisao e cache por faixa.
    /// </summary>
    public sealed class TranslatorClient
    {
        private const string DefaultTranslateUrl = "https://translate.googleapis.com/translate_a/single";
        private const int MaxBatchLines = 18;
        private const int MaxBatchChars = 1100;

        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        private readonly HttpClient _http;
        private readonly string _translateUrl;
        private readonly Dictionary<string, TranslationOutcome> _trackCache = new Dictionary<string, TranslationOutcome>();
        private readonly Dictionary<string, ChatTextTranslation> _textCache = new Dictionary<string, ChatTextTranslation>(StringComparer.Ordinal);
        private readonly object _cacheLock = new object();

        public TranslatorClient(HttpClient http)
            : this(http, DefaultTranslateUrl)
        {
        }

        public TranslatorClient(HttpClient http, string translateUrl)
        {
            _http = http;
            _translateUrl = string.IsNullOrWhiteSpace(translateUrl) ? DefaultTranslateUrl : translateUrl;
        }

        public async Task<ChatTextTranslation> TranslateTextAsync(string text, string targetLang = "pt")
        {
            string raw = (text ?? "").Trim();
            string lang = string.IsNullOrWhiteSpace(targetLang) ? "pt" : targetLang.Trim().ToLowerInvariant();
            if (string.IsNullOrEmpty(raw) || !ContainsLetter(raw))
            {
                return new ChatTextTranslation { TranslatedText = text ?? "", DetectedSourceLang = "", WasTranslated = false };
            }

            string cacheKey = lang + "|" + raw;
            lock (_cacheLock)
            {
                ChatTextTranslation cached;
                if (_textCache.TryGetValue(cacheKey, out cached) && cached != null)
                {
                    return new ChatTextTranslation
                    {
                        TranslatedText = cached.TranslatedText,
                        DetectedSourceLang = cached.DetectedSourceLang,
                        WasTranslated = cached.WasTranslated
                    };
                }
            }

            HttpTranslateResponse res = await SendTranslateRequestAsync(raw, lang);
            string detected = res.DetectedSourceLang ?? "";
            bool sameLang = !string.IsNullOrEmpty(detected) && detected.StartsWith(lang, StringComparison.OrdinalIgnoreCase);
            string translated = res.Success && !sameLang && !string.IsNullOrWhiteSpace(res.TranslatedText)
                ? res.TranslatedText.Trim()
                : raw;
            bool wasTranslated = res.Success && !sameLang && !string.Equals(translated, raw, StringComparison.OrdinalIgnoreCase);

            var outcome = new ChatTextTranslation
            {
                TranslatedText = wasTranslated ? translated : raw,
                DetectedSourceLang = detected,
                WasTranslated = wasTranslated
            };

            if (res.Success)
            {
                lock (_cacheLock)
                {
                    if (_textCache.Count > 500) _textCache.Clear();
                    _textCache[cacheKey] = outcome;
                }
            }

            return new ChatTextTranslation
            {
                TranslatedText = outcome.TranslatedText,
                DetectedSourceLang = outcome.DetectedSourceLang,
                WasTranslated = outcome.WasTranslated
            };
        }

        public void InvalidateTrack(string trackId)
        {
            if (string.IsNullOrEmpty(trackId)) return;
            string prefix = trackId + "|";
            lock (_cacheLock)
            {
                var keys = new List<string>(_trackCache.Keys);
                foreach (string k in keys)
                {
                    if (k.StartsWith(prefix, StringComparison.Ordinal))
                    {
                        _trackCache.Remove(k);
                    }
                }
            }
        }

        public static bool IsHanCharacter(char c)
        {
            return (c >= '\u4E00' && c <= '\u9FFF')
                || (c >= '\u3400' && c <= '\u4DBF')
                || (c >= '\uF900' && c <= '\uFAFF');
        }

        public static bool IsJapaneseKana(char c)
        {
            return (c >= '\u3040' && c <= '\u30FF')
                || (c >= '\uFF65' && c <= '\uFF9F');
        }

        public static bool IsKoreanHangul(char c)
        {
            return (c >= '\uAC00' && c <= '\uD7AF')
                || (c >= '\u1100' && c <= '\u11FF')
                || (c >= '\u3130' && c <= '\u318F');
        }

        public static bool ContainsChineseHanzi(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (IsHanCharacter(text[i])) return true;
            }
            return false;
        }

        public static bool IsChineseLyrics(IEnumerable<LyricLine> lines)
        {
            if (lines == null) return false;
            int hanCount = 0;
            int kanaCount = 0;
            int hangulCount = 0;

            foreach (LyricLine item in lines)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Text)) continue;
                string txt = item.Text;
                for (int i = 0; i < txt.Length; i++)
                {
                    char c = txt[i];
                    if (IsHanCharacter(c)) hanCount++;
                    else if (IsJapaneseKana(c)) kanaCount++;
                    else if (IsKoreanHangul(c)) hangulCount++;
                }
            }

            // Japones e Coreano usam Hiragana/Katakana ou Hangul; Chines puro usa Hanzi sem Kana/Hangul
            return hanCount >= 2 && kanaCount == 0 && hangulCount == 0;
        }

        public Task<TranslationOutcome> TranslateLyricsAsync(string trackId, List<LyricLine> sourceLines, string targetLang = "pt")
        {
            return TranslateLyricsAsync(trackId, sourceLines, targetLang, false);
        }

        public async Task<TranslationOutcome> TranslateLyricsAsync(string trackId, List<LyricLine> sourceLines, string targetLang, bool chineseOnly)
        {
            if (sourceLines == null || sourceLines.Count == 0)
            {
                return new TranslationOutcome
                {
                    Lines = sourceLines,
                    TranslatedCount = 0,
                    WasTranslated = false
                };
            }

            if (chineseOnly && !IsChineseLyrics(sourceLines))
            {
                return new TranslationOutcome
                {
                    Lines = CloneLines(sourceLines),
                    TranslatedCount = 0,
                    WasTranslated = false
                };
            }

            string lang = string.IsNullOrWhiteSpace(targetLang) ? "pt" : targetLang.Trim().ToLowerInvariant();
            string cacheKey = (trackId ?? "") + "|" + lang + (chineseOnly ? "|zh" : "|all");

            lock (_cacheLock)
            {
                TranslationOutcome cached;
                if (_trackCache.TryGetValue(cacheKey, out cached) && cached != null)
                {
                    return CloneOutcome(cached);
                }
            }

            var lineMap = new Dictionary<string, string>(StringComparer.Ordinal);
            var uniqueLines = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);

            foreach (LyricLine item in sourceLines)
            {
                if (item == null || string.IsNullOrWhiteSpace(item.Text)) continue;
                string txt = item.Text.Trim();
                if (!ContainsLetter(txt)) continue;
                if (chineseOnly && !ContainsChineseHanzi(txt)) continue;
                if (seen.Add(txt))
                {
                    uniqueLines.Add(txt);
                }
            }

            if (uniqueLines.Count == 0)
            {
                return new TranslationOutcome
                {
                    Lines = CloneLines(sourceLines),
                    TranslatedCount = 0,
                    WasTranslated = false
                };
            }

            var batches = BuildBatches(uniqueLines);
            string firstDetected = null;
            bool hadNetworkFailure = false;
            string sourceLang = chineseOnly ? "zh-CN" : "auto";

            foreach (List<string> batch in batches)
            {
                BatchState state = await TranslateBatchWithFallbackAsync(batch, lang, lineMap, sourceLang);
                if (!string.IsNullOrEmpty(state.DetectedLang) && string.IsNullOrEmpty(firstDetected))
                {
                    firstDetected = state.DetectedLang;
                }
                if (state.Failed)
                {
                    hadNetworkFailure = true;
                }
            }

            int translatedCount = 0;
            var resultLines = new List<LyricLine>(sourceLines.Count);
            foreach (LyricLine item in sourceLines)
            {
                if (item == null) continue;
                string orig = item.Text ?? "";
                string key = orig.Trim();
                string nextText = orig;

                string mapped;
                if (!string.IsNullOrEmpty(key) && lineMap.TryGetValue(key, out mapped) && !string.IsNullOrWhiteSpace(mapped))
                {
                    nextText = mapped.Trim();
                    if (!string.Equals(nextText, key, StringComparison.Ordinal))
                    {
                        translatedCount++;
                    }
                }

                resultLines.Add(new LyricLine
                {
                    TimeMs = item.TimeMs,
                    Text = nextText
                });
            }

            var outcome = new TranslationOutcome
            {
                Lines = resultLines,
                DetectedSourceLang = firstDetected ?? "",
                TranslatedCount = translatedCount,
                WasTranslated = translatedCount > 0
            };

            if (!hadNetworkFailure || translatedCount > 0)
            {
                lock (_cacheLock)
                {
                    _trackCache[cacheKey] = CloneOutcome(outcome);
                }
            }

            return outcome;
        }

        private sealed class BatchState
        {
            public string DetectedLang { get; set; }
            public bool Failed { get; set; }
        }

        private async Task<BatchState> TranslateBatchWithFallbackAsync(List<string> batch, string targetLang, Dictionary<string, string> lineMap, string sourceLang)
        {
            if (batch == null || batch.Count == 0) return new BatchState();
            return await TranslateChunkInternalAsync(batch, targetLang, lineMap, sourceLang);
        }

        private sealed class HttpTranslateResponse
        {
            public bool Success { get; set; }
            public string TranslatedText { get; set; }
            public string DetectedSourceLang { get; set; }
        }

        private async Task<BatchState> TranslateChunkInternalAsync(List<string> batch, string targetLang, Dictionary<string, string> lineMap, string sourceLang)
        {
            var state = new BatchState();
            if (batch == null || batch.Count == 0) return state;

            string joined = string.Join("\n", batch.ToArray());
            HttpTranslateResponse res = await SendTranslateRequestAsync(joined, targetLang, sourceLang);
            if (!res.Success || string.IsNullOrEmpty(res.TranslatedText))
            {
                state.Failed = true;
                return state;
            }

            state.DetectedLang = res.DetectedSourceLang;

            if (!string.IsNullOrEmpty(res.DetectedSourceLang) &&
                res.DetectedSourceLang.StartsWith(targetLang, StringComparison.OrdinalIgnoreCase))
            {
                for (int i = 0; i < batch.Count; i++)
                {
                    lineMap[batch[i]] = batch[i];
                }
                return state;
            }

            string normalized = res.TranslatedText.Replace("\r\n", "\n").Replace('\r', '\n');
            string[] parts = normalized.Split(new[] { '\n' }, StringSplitOptions.None);
            if (parts.Length == batch.Count + 1 && string.IsNullOrWhiteSpace(parts[parts.Length - 1]))
            {
                var trimmed = new string[batch.Count];
                Array.Copy(parts, 0, trimmed, 0, batch.Count);
                parts = trimmed;
            }

            if (parts.Length == batch.Count)
            {
                for (int i = 0; i < batch.Count; i++)
                {
                    string clean = parts[i] != null ? parts[i].Trim() : "";
                    if (!string.IsNullOrEmpty(clean))
                    {
                        lineMap[batch[i]] = clean;
                    }
                }
                return state;
            }

            if (batch.Count > 1)
            {
                int mid = batch.Count / 2;
                var left = batch.GetRange(0, mid);
                var right = batch.GetRange(mid, batch.Count - mid);
                BatchState s1 = await TranslateChunkInternalAsync(left, targetLang, lineMap, sourceLang);
                BatchState s2 = await TranslateChunkInternalAsync(right, targetLang, lineMap, sourceLang);
                if (string.IsNullOrEmpty(state.DetectedLang))
                {
                    state.DetectedLang = !string.IsNullOrEmpty(s1.DetectedLang) ? s1.DetectedLang : s2.DetectedLang;
                }
                state.Failed = s1.Failed || s2.Failed;
                return state;
            }

            string singleClean = normalized.Replace('\n', ' ').Trim();
            if (!string.IsNullOrEmpty(singleClean))
            {
                lineMap[batch[0]] = singleClean;
            }
            return state;
        }

        private async Task<HttpTranslateResponse> SendTranslateRequestAsync(string text, string targetLang, string sourceLang = "auto")
        {
            var result = new HttpTranslateResponse { Success = false };
            try
            {
                string sep = _translateUrl.IndexOf('?') >= 0 ? "&" : "?";
                string sl = string.IsNullOrWhiteSpace(sourceLang) ? "auto" : sourceLang.Trim();
                string url = string.Format(
                    "{0}{1}client=gtx&sl={2}&tl={3}&dt=t",
                    _translateUrl,
                    sep,
                    Uri.EscapeDataString(sl),
                    Uri.EscapeDataString(targetLang));

                using (var req = new HttpRequestMessage(HttpMethod.Post, url))
                using (var cts = new CancellationTokenSource(5000))
                {
                    req.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36 (KHTML, like Gecko) Chrome/124.0.0.0 Safari/537.36");
                    req.Content = new FormUrlEncodedContent(new[]
                    {
                        new KeyValuePair<string, string>("q", text ?? "")
                    });
                    using (var res = await _http.SendAsync(req, cts.Token))
                    {
                        if (!res.IsSuccessStatusCode)
                        {
                            return result;
                        }
                        string raw = await res.Content.ReadAsStringAsync();
                        string detected;
                        string joined = ExtractTranslationFromGtxJson(raw, out detected);
                        if (string.IsNullOrEmpty(joined))
                        {
                            return result;
                        }
                        result.Success = true;
                        result.TranslatedText = joined;
                        result.DetectedSourceLang = detected;
                        return result;
                    }
                }
            }
            catch (Exception ex)
            {
                ErrorLogger.LogError("TranslatorClient", "Erro ao traduzir letra", ex);
                return result;
            }
        }

        private static string ExtractTranslationFromGtxJson(string rawJson, out string detectedLang)
        {
            detectedLang = null;
            if (string.IsNullOrWhiteSpace(rawJson)) return null;

            object parsed = Json.DeserializeObject(rawJson);
            IList root = ToIList(parsed);
            if (root == null || root.Count == 0) return null;

            if (root.Count > 2 && root[2] != null)
            {
                detectedLang = root[2].ToString().Trim();
            }

            IList segments = ToIList(root[0]);
            if (segments == null || segments.Count == 0) return null;

            var sb = new StringBuilder();
            foreach (object segObj in segments)
            {
                IList seg = ToIList(segObj);
                if (seg != null && seg.Count > 0 && seg[0] != null)
                {
                    sb.Append(seg[0].ToString());
                }
            }
            return sb.ToString();
        }

        private static IList ToIList(object obj)
        {
            return obj as IList;
        }

        private static List<List<string>> BuildBatches(List<string> uniqueLines)
        {
            var batches = new List<List<string>>();
            var current = new List<string>();
            int currentChars = 0;

            foreach (string line in uniqueLines)
            {
                if (current.Count > 0 && (current.Count >= MaxBatchLines || currentChars + line.Length + 1 > MaxBatchChars))
                {
                    batches.Add(current);
                    current = new List<string>();
                    currentChars = 0;
                }
                current.Add(line);
                currentChars += line.Length + 1;
            }

            if (current.Count > 0)
            {
                batches.Add(current);
            }
            return batches;
        }

        private static bool ContainsLetter(string text)
        {
            if (string.IsNullOrEmpty(text)) return false;
            for (int i = 0; i < text.Length; i++)
            {
                if (char.IsLetter(text[i])) return true;
            }
            return false;
        }

        private static TranslationOutcome CloneOutcome(TranslationOutcome src)
        {
            return new TranslationOutcome
            {
                Lines = CloneLines(src.Lines),
                DetectedSourceLang = src.DetectedSourceLang,
                TranslatedCount = src.TranslatedCount,
                WasTranslated = src.WasTranslated
            };
        }

        private static List<LyricLine> CloneLines(List<LyricLine> lines)
        {
            if (lines == null) return null;
            var copy = new List<LyricLine>(lines.Count);
            foreach (LyricLine item in lines)
            {
                if (item == null) continue;
                copy.Add(new LyricLine { TimeMs = item.TimeMs, Text = item.Text });
            }
            return copy;
        }
    }
}
