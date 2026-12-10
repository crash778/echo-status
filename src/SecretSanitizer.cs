using System;
using System.Text.RegularExpressions;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Remove tokens do Discord e cabecalhos Bearer/Authorization antes de gravar logs ou responder erros.
    /// </summary>
    public static class SecretSanitizer
    {
        private static readonly Regex MfaTokenRegex = new Regex(
            @"mfa\.[A-Za-z0-9_-]{20,}",
            RegexOptions.Compiled);

        private static readonly Regex StandardTokenRegex = new Regex(
            @"\b[A-Za-z0-9_-]{18,}\.[A-Za-z0-9_-]{4,12}\.[A-Za-z0-9_-]{18,}\b",
            RegexOptions.Compiled);

        private static readonly Regex AuthHeaderRegex = new Regex(
            @"(?i)\b(Authorization\s*[:=]?\s*(?:Bearer\s+)?|Bearer\s+)([^\s,;""']+)",
            RegexOptions.Compiled);

        public static string Redact(string text)
        {
            if (string.IsNullOrEmpty(text)) return text ?? "";

            string clean = text;
            string activeToken = TokenVault.GetLoadedToken();
            if (!string.IsNullOrEmpty(activeToken) && activeToken.Length >= 10 && clean.Contains(activeToken))
            {
                clean = clean.Replace(activeToken, "[TOKEN_OCULTO]");
            }

            clean = MfaTokenRegex.Replace(clean, "[TOKEN_OCULTO]");
            clean = StandardTokenRegex.Replace(clean, "[TOKEN_OCULTO]");
            clean = AuthHeaderRegex.Replace(clean, "$1[OCULTO]");
            return clean;
        }
    }
}
