using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class AccountProfile
    {
        public string AccountName { get; set; }
        public string UserId { get; set; }
        public string Username { get; set; }
        public string GlobalName { get; set; }
        public string AvatarUrl { get; set; }
        public string BannerUrl { get; set; }
        public string BannerColor { get; set; }
        public string Bio { get; set; }
        public string ProfileMode { get; set; }
        public string CustomDisplayName { get; set; }
        public string CustomHandle { get; set; }
        public string CustomAvatarDataUrl { get; set; }
        public string CustomBannerDataUrl { get; set; }
        public string CustomBannerColor { get; set; }
        public string CustomBio { get; set; }
        public bool HasCustomBio { get; set; }
        public string UpdatedAt { get; set; }
    }

    /// <summary>
    /// Armazena metadados de perfil do Discord e perfil personalizado local do Desktop
    /// em %APPDATA%\EchoStatus\profiles.json, preservando ambos ao alternar o modo.
    /// </summary>
    public static class ProfileStore
    {
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer { MaxJsonLength = 8388608 };
        private static readonly object _lock = new object();
        private static Dictionary<string, AccountProfile> _cachedMap;
        private static string _cachedFilePath;

        public static void InvalidateCache()
        {
            lock (_lock)
            {
                _cachedMap = null;
                _cachedFilePath = null;
            }
        }

        public static string ProfilesFilePath
        {
            get { return Path.Combine(TokenVault.ConfigDir, "profiles.json"); }
        }

        public static AccountProfile Get(string accountName)
        {
            string key = NormalizeKey(accountName);
            if (string.IsNullOrEmpty(key)) return new AccountProfile { AccountName = accountName ?? "" };

            lock (_lock)
            {
                var map = LoadMapInternal();
                AccountProfile prof;
                if (map.TryGetValue(key, out prof) && prof != null)
                {
                    return Clone(prof);
                }
                return new AccountProfile { AccountName = accountName ?? "" };
            }
        }

        public static void UpdateDiscordMetadata(string accountName, DiscordTokenValidationResult info)
        {
            if (string.IsNullOrWhiteSpace(accountName) || info == null || !info.Ok) return;
            string key = NormalizeKey(accountName);

            lock (_lock)
            {
                var map = LoadMapInternal();
                AccountProfile prof;
                if (!map.TryGetValue(key, out prof) || prof == null)
                {
                    prof = new AccountProfile();
                }

                prof.AccountName = accountName.Trim();
                if (!string.IsNullOrEmpty(info.UserId)) prof.UserId = info.UserId;
                if (!string.IsNullOrEmpty(info.Username)) prof.Username = info.Username;
                prof.GlobalName = info.GlobalName ?? prof.GlobalName ?? "";
                prof.AvatarUrl = info.AvatarUrl ?? prof.AvatarUrl ?? "";
                prof.BannerUrl = info.BannerUrl ?? prof.BannerUrl ?? "";
                prof.BannerColor = info.BannerColor ?? prof.BannerColor ?? "";
                if (info.Bio != null) prof.Bio = info.Bio;
                if (string.IsNullOrEmpty(prof.ProfileMode)) prof.ProfileMode = "discord";
                prof.UpdatedAt = DateTime.UtcNow.ToString("o");

                map[key] = prof;
                SaveMapInternal(map);
            }
        }

        public static AccountProfile UpdateCustom(
            string accountName,
            bool setMode, string profileMode,
            bool setDisplayName, string customDisplayName,
            bool setHandle, string customHandle,
            bool setAvatar, string customAvatarDataUrl,
            bool setBanner, string customBannerDataUrl,
            bool setBannerColor, string customBannerColor,
            bool setBio, string customBio,
            bool resetCustom)
        {
            string key = NormalizeKey(accountName);
            if (string.IsNullOrEmpty(key)) return new AccountProfile();

            lock (_lock)
            {
                var map = LoadMapInternal();
                AccountProfile prof;
                if (!map.TryGetValue(key, out prof) || prof == null)
                {
                    prof = new AccountProfile { AccountName = accountName.Trim() };
                }

                if (resetCustom)
                {
                    prof.CustomDisplayName = "";
                    prof.CustomHandle = "";
                    prof.CustomAvatarDataUrl = "";
                    prof.CustomBannerDataUrl = "";
                    prof.CustomBannerColor = "";
                    prof.CustomBio = "";
                    prof.HasCustomBio = false;
                }
                else
                {
                    bool editedCustomField = false;
                    if (setDisplayName)
                    {
                        string dn = (customDisplayName ?? "").Trim();
                        if (dn.Length > 40) dn = dn.Substring(0, 40);
                        prof.CustomDisplayName = dn;
                        editedCustomField = true;
                    }
                    if (setHandle)
                    {
                        string hd = (customHandle ?? "").Trim().TrimStart('@');
                        if (hd.Length > 32) hd = hd.Substring(0, 32);
                        prof.CustomHandle = hd;
                        editedCustomField = true;
                    }
                    if (setAvatar)
                    {
                        prof.CustomAvatarDataUrl = SanitizeImageUrlOrData(customAvatarDataUrl);
                        editedCustomField = true;
                    }
                    if (setBanner)
                    {
                        prof.CustomBannerDataUrl = SanitizeImageUrlOrData(customBannerDataUrl);
                        editedCustomField = true;
                    }
                    if (setBannerColor)
                    {
                        string norm;
                        RgbColor unused;
                        prof.CustomBannerColor = ThemeManager.TryParseHex(customBannerColor, out norm, out unused) ? norm : "";
                        editedCustomField = true;
                    }
                    if (setBio)
                    {
                        string b = (customBio ?? "").Trim();
                        if (b.Length > 190) b = b.Substring(0, 190);
                        prof.CustomBio = b;
                        prof.HasCustomBio = true;
                        editedCustomField = true;
                    }

                    if (setMode)
                    {
                        string normMode = (profileMode ?? "").Trim().ToLowerInvariant();
                        prof.ProfileMode = normMode == "custom" ? "custom" : "discord";
                    }
                    else if (editedCustomField)
                    {
                        prof.ProfileMode = "custom";
                    }
                }

                if (string.IsNullOrEmpty(prof.ProfileMode))
                {
                    prof.ProfileMode = "discord";
                }
                prof.UpdatedAt = DateTime.UtcNow.ToString("o");
                map[key] = prof;
                SaveMapInternal(map);
                return Clone(prof);
            }
        }

        public static void Remove(string accountName)
        {
            string key = NormalizeKey(accountName);
            if (string.IsNullOrEmpty(key)) return;
            lock (_lock)
            {
                var map = LoadMapInternal();
                if (map.Remove(key))
                {
                    SaveMapInternal(map);
                }
            }
        }

        public static void ResolveEffectiveIdentity(
            AccountSummary sum,
            out string displayName,
            out string handle,
            out string avatarUrl,
            out string bannerColor)
        {
            string name = sum != null ? (sum.Name ?? "") : "";
            AccountProfile p = Get(name);
            string discordUsername = !string.IsNullOrEmpty(sum != null ? sum.Username : null) ? sum.Username : (p.Username ?? "");
            bool isCustom = string.Equals(p.ProfileMode, "custom", StringComparison.OrdinalIgnoreCase);

            displayName = isCustom && !string.IsNullOrEmpty(p.CustomDisplayName)
                ? p.CustomDisplayName
                : (!string.IsNullOrEmpty(p.GlobalName) ? p.GlobalName : (!string.IsNullOrEmpty(discordUsername) ? discordUsername : name));
            handle = isCustom && !string.IsNullOrEmpty(p.CustomHandle)
                ? p.CustomHandle
                : discordUsername;
            avatarUrl = isCustom && !string.IsNullOrEmpty(p.CustomAvatarDataUrl)
                ? p.CustomAvatarDataUrl
                : (p.AvatarUrl ?? "");
            bannerColor = isCustom && !string.IsNullOrEmpty(p.CustomBannerColor)
                ? p.CustomBannerColor
                : (p.BannerColor ?? "");
        }

        public static Dictionary<string, object> BuildEffectivePayload(AccountSummary sum)
        {
            string name = sum != null ? (sum.Name ?? "") : "";
            AccountProfile p = Get(name);
            string discordUsername = !string.IsNullOrEmpty(sum != null ? sum.Username : null) ? sum.Username : (p.Username ?? "");
            bool isCustom = string.Equals(p.ProfileMode, "custom", StringComparison.OrdinalIgnoreCase);

            string effectiveGlobalName = isCustom && !string.IsNullOrEmpty(p.CustomDisplayName)
                ? p.CustomDisplayName
                : (p.GlobalName ?? "");
            string effectiveHandle = isCustom && !string.IsNullOrEmpty(p.CustomHandle)
                ? p.CustomHandle
                : discordUsername;
            string effectiveAvatar = isCustom && !string.IsNullOrEmpty(p.CustomAvatarDataUrl)
                ? p.CustomAvatarDataUrl
                : (p.AvatarUrl ?? "");
            string effectiveBanner = isCustom && !string.IsNullOrEmpty(p.CustomBannerDataUrl)
                ? p.CustomBannerDataUrl
                : (p.BannerUrl ?? "");
            string effectiveColor = isCustom && !string.IsNullOrEmpty(p.CustomBannerColor)
                ? p.CustomBannerColor
                : (p.BannerColor ?? "");
            string effectiveBio = isCustom && p.HasCustomBio
                ? (p.CustomBio ?? "")
                : (p.Bio ?? "");

            bool hasAnyCustomSaved =
                !string.IsNullOrEmpty(p.CustomDisplayName) ||
                !string.IsNullOrEmpty(p.CustomHandle) ||
                !string.IsNullOrEmpty(p.CustomAvatarDataUrl) ||
                !string.IsNullOrEmpty(p.CustomBannerDataUrl) ||
                !string.IsNullOrEmpty(p.CustomBannerColor) ||
                (p.HasCustomBio && !string.IsNullOrEmpty(p.CustomBio));

            return new Dictionary<string, object>
            {
                { "name", name },
                { "username", discordUsername },
                { "displayUsername", effectiveHandle },
                { "updatedAt", sum != null ? (sum.UpdatedAt ?? "") : (p.UpdatedAt ?? "") },
                { "userId", p.UserId ?? "" },
                { "profileMode", isCustom ? "custom" : "discord" },
                { "globalName", effectiveGlobalName },
                { "avatarUrl", effectiveAvatar },
                { "bannerUrl", effectiveBanner },
                { "bannerColor", effectiveColor },
                { "bio", effectiveBio },
                { "discordGlobalName", p.GlobalName ?? "" },
                { "discordAvatarUrl", p.AvatarUrl ?? "" },
                { "discordBannerUrl", p.BannerUrl ?? "" },
                { "discordBannerColor", p.BannerColor ?? "" },
                { "discordBio", p.Bio ?? "" },
                { "customDisplayName", p.CustomDisplayName ?? "" },
                { "customHandle", p.CustomHandle ?? "" },
                { "customAvatarDataUrl", p.CustomAvatarDataUrl ?? "" },
                { "customBannerDataUrl", p.CustomBannerDataUrl ?? "" },
                { "customBannerColor", p.CustomBannerColor ?? "" },
                { "customBio", p.HasCustomBio ? (p.CustomBio ?? "") : "" },
                { "hasCustomOverrides", hasAnyCustomSaved }
            };
        }

        private static string SanitizeImageUrlOrData(string raw)
        {
            if (string.IsNullOrWhiteSpace(raw)) return "";
            string s = raw.Trim();
            if (s.Length > 2000000) return "";
            if (s.StartsWith("data:image/", StringComparison.OrdinalIgnoreCase)) return s;
            if (s.StartsWith("https://", StringComparison.OrdinalIgnoreCase)) return s;
            return "";
        }

        private static string NormalizeKey(string name)
        {
            return string.IsNullOrWhiteSpace(name) ? "" : name.Trim().ToLowerInvariant();
        }

        private static Dictionary<string, AccountProfile> LoadMapInternal()
        {
            string targetFile = ProfilesFilePath;
            if (_cachedMap != null && string.Equals(_cachedFilePath, targetFile, StringComparison.OrdinalIgnoreCase))
            {
                return _cachedMap;
            }

            var result = new Dictionary<string, AccountProfile>(StringComparer.OrdinalIgnoreCase);
            try
            {
                if (File.Exists(targetFile))
                {
                    string raw = File.ReadAllText(targetFile, Encoding.UTF8);
                    var parsed = Json.Deserialize<Dictionary<string, object>>(raw);
                    if (parsed != null)
                    {
                        foreach (var kv in parsed)
                        {
                            var d = kv.Value as Dictionary<string, object>;
                            if (d == null) continue;
                            result[kv.Key] = new AccountProfile
                            {
                                AccountName = GetStr(d, "AccountName"),
                                UserId = GetStr(d, "UserId"),
                                Username = GetStr(d, "Username"),
                                GlobalName = GetStr(d, "GlobalName"),
                                AvatarUrl = GetStr(d, "AvatarUrl"),
                                BannerUrl = GetStr(d, "BannerUrl"),
                                BannerColor = GetStr(d, "BannerColor"),
                                Bio = GetStr(d, "Bio"),
                                ProfileMode = GetStr(d, "ProfileMode"),
                                CustomDisplayName = GetStr(d, "CustomDisplayName"),
                                CustomHandle = GetStr(d, "CustomHandle"),
                                CustomAvatarDataUrl = GetStr(d, "CustomAvatarDataUrl"),
                                CustomBannerDataUrl = GetStr(d, "CustomBannerDataUrl"),
                                CustomBannerColor = GetStr(d, "CustomBannerColor"),
                                CustomBio = GetStr(d, "CustomBio"),
                                HasCustomBio = GetBool(d, "HasCustomBio"),
                                UpdatedAt = GetStr(d, "UpdatedAt")
                            };
                        }
                    }
                }
            }
            catch
            {
            }
            _cachedMap = result;
            _cachedFilePath = targetFile;
            return result;
        }

        private static void SaveMapInternal(Dictionary<string, AccountProfile> map)
        {
            _cachedMap = map;
            _cachedFilePath = ProfilesFilePath;
            try
            {
                if (!Directory.Exists(TokenVault.ConfigDir))
                {
                    Directory.CreateDirectory(TokenVault.ConfigDir);
                }
                File.WriteAllText(ProfilesFilePath, Json.Serialize(map), Encoding.UTF8);
            }
            catch
            {
            }
        }

        private static AccountProfile Clone(AccountProfile p)
        {
            return new AccountProfile
            {
                AccountName = p.AccountName,
                UserId = p.UserId,
                Username = p.Username,
                GlobalName = p.GlobalName,
                AvatarUrl = p.AvatarUrl,
                BannerUrl = p.BannerUrl,
                BannerColor = p.BannerColor,
                Bio = p.Bio,
                ProfileMode = p.ProfileMode,
                CustomDisplayName = p.CustomDisplayName,
                CustomHandle = p.CustomHandle,
                CustomAvatarDataUrl = p.CustomAvatarDataUrl,
                CustomBannerDataUrl = p.CustomBannerDataUrl,
                CustomBannerColor = p.CustomBannerColor,
                CustomBio = p.CustomBio,
                HasCustomBio = p.HasCustomBio,
                UpdatedAt = p.UpdatedAt
            };
        }

        private static string GetStr(Dictionary<string, object> d, string key)
        {
            object v;
            return d != null && d.TryGetValue(key, out v) && v != null ? v.ToString() : "";
        }

        private static bool GetBool(Dictionary<string, object> d, string key)
        {
            object v;
            bool b;
            return d != null && d.TryGetValue(key, out v) && v != null && bool.TryParse(v.ToString(), out b) && b;
        }
    }
}
