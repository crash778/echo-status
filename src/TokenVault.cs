using System;
using System.Collections.Generic;
using System.IO;
using System.Security.AccessControl;
using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class AccountSummary
    {
        public string Name { get; set; }
        public string Username { get; set; }
        public string UpdatedAt { get; set; }
    }

    /// <summary>
    /// Cofre multi-contas em dupla camada: AES-256-CBC + HMAC-SHA256 com chave unica por instalacao
    /// (vault.key) envelopada via Windows DPAPI (CurrentUser) + ACL restrita em %APPDATA%\EchoStatus.
    /// </summary>
    public static class TokenVault
    {
        private const int VaultVersion = 4;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();

        public static string ConfigDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "EchoStatus"
        );
        public static string LegacyAppDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
            "discord-lyrics-status"
        );
        public static string VaultFile = Path.Combine(ConfigDir, "accounts.dat");
        public static string VaultKeyFile = Path.Combine(ConfigDir, "vault.key");
        public static string LegacySingleVaultFile = Path.Combine(ConfigDir, "config.dat");
        public static string LegacyPlaintextFile = Path.Combine(ConfigDir, "config.json");

        private static string _activeAccountName;
        private static string _cachedToken;
        private static Dictionary<string, Dictionary<string, object>> _cachedAccountMap;
        private static string _cachedVaultFile;
        private static readonly object _lock = new object();

        public static void MigrateLegacyDirectoryIfNeeded()
        {
            try
            {
                if (!Directory.Exists(LegacyAppDir)) return;
                if (!Directory.Exists(ConfigDir))
                {
                    Directory.CreateDirectory(ConfigDir);
                }

                string oldAccounts = Path.Combine(LegacyAppDir, "accounts.dat");
                if (File.Exists(oldAccounts) && !File.Exists(VaultFile))
                {
                    File.Copy(oldAccounts, VaultFile, false);
                    HardenFileAcl(VaultFile);
                }

                string oldTheme = Path.Combine(LegacyAppDir, "theme.json");
                string newTheme = Path.Combine(ConfigDir, "theme.json");
                if (File.Exists(oldTheme) && !File.Exists(newTheme))
                {
                    File.Copy(oldTheme, newTheme, false);
                }
            }
            catch
            {
            }
        }

        internal static void OverrideDirectoryForTests(string dir)
        {
            ConfigDir = dir;
            VaultFile = Path.Combine(dir, "accounts.dat");
            VaultKeyFile = Path.Combine(dir, "vault.key");
            LegacySingleVaultFile = Path.Combine(dir, "config.dat");
            LegacyPlaintextFile = Path.Combine(dir, "config.json");
            lock (_lock)
            {
                _activeAccountName = null;
                _cachedToken = null;
                _cachedAccountMap = null;
                _cachedVaultFile = null;
            }
            ProfileStore.InvalidateCache();
        }

        public static bool HasEnvToken()
        {
            string env = Environment.GetEnvironmentVariable("DISCORD_USER_TOKEN");
            return !string.IsNullOrWhiteSpace(env);
        }

        public static string GetEnvToken()
        {
            string env = Environment.GetEnvironmentVariable("DISCORD_USER_TOKEN");
            return string.IsNullOrWhiteSpace(env) ? null : env.Trim();
        }

        public static bool HasLegacyPlaintextFile()
        {
            return File.Exists(LegacyPlaintextFile);
        }

        public static string GetLoadedToken()
        {
            string env = GetEnvToken();
            if (env != null) return env;

            lock (_lock)
            {
                return _cachedToken;
            }
        }

        public static string GetActiveAccountName()
        {
            if (HasEnvToken()) return "env";
            lock (_lock)
            {
                return _activeAccountName;
            }
        }

        public static string GetLastUsedAccountName()
        {
            if (HasEnvToken()) return "env";
            if (!File.Exists(VaultFile)) return null;
            try
            {
                string raw = File.ReadAllText(VaultFile, Encoding.UTF8);
                var root = Json.Deserialize<Dictionary<string, object>>(raw);
                string last = GetDictStr(root, "lastAccount");
                if (!string.IsNullOrWhiteSpace(last) && AccountExists(last))
                {
                    return last;
                }
            }
            catch
            {
            }

            var list = ListAccounts();
            return list.Count == 1 ? list[0].Name : (list.Count > 0 ? list[0].Name : null);
        }

        public static void ClearMemorySession()
        {
            lock (_lock)
            {
                _activeAccountName = null;
                _cachedToken = null;
                _cachedAccountMap = null;
                _cachedVaultFile = null;
            }
            ProfileStore.InvalidateCache();
        }

        public static List<AccountSummary> ListAccounts()
        {
            var result = new List<AccountSummary>();
            var accounts = LoadAccountMap();
            foreach (var kv in accounts)
            {
                var rec = kv.Value;
                if (rec == null) continue;
                result.Add(new AccountSummary
                {
                    Name = GetDictStr(rec, "name") ?? kv.Key,
                    Username = GetDictStr(rec, "username") ?? "",
                    UpdatedAt = GetDictStr(rec, "updatedAt") ?? ""
                });
            }
            result.Sort(delegate(AccountSummary a, AccountSummary b)
            {
                return string.Compare(a.Name, b.Name, StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public static bool AccountExists(string accountName)
        {
            string key = NormalizeKey(accountName);
            if (string.IsNullOrEmpty(key)) return false;
            var accounts = LoadAccountMap();
            return accounts.ContainsKey(key);
        }

        public static void SaveAccount(string accountName, string token, string discordUsername)
        {
            if (string.IsNullOrWhiteSpace(accountName))
            {
                throw new ArgumentException("Nome da conta vazio.", "accountName");
            }
            if (string.IsNullOrWhiteSpace(token))
            {
                throw new ArgumentException("Token vazio.", "token");
            }

            string displayName = accountName.Trim();
            string key = NormalizeKey(displayName);
            string cleanToken = token.Trim();
            if (HasControlChars(displayName) || HasControlChars(cleanToken))
            {
                throw new ArgumentException("Caracteres de controle invalidos nos dados da conta.");
            }

            EnsureSecureDirectory(ConfigDir);

            byte[] tokenBytes = Encoding.UTF8.GetBytes(cleanToken);
            byte[] protectedBlob = null;
            try
            {
                protectedBlob = ProtectTokenV4(key, tokenBytes);

                var accounts = LoadAccountMap();
                accounts[key] = new Dictionary<string, object>
                {
                    { "name", displayName },
                    { "username", (discordUsername ?? "").Trim() },
                    { "mode", "dpapi-aes-hmac" },
                    { "v", VaultVersion },
                    { "blob", Convert.ToBase64String(protectedBlob) },
                    { "updatedAt", DateTime.UtcNow.ToString("o") }
                };

                WriteAccountMap(accounts, displayName);
                SecureDeleteFile(LegacyPlaintextFile);
                SecureDeleteFile(LegacySingleVaultFile);

                lock (_lock)
                {
                    _activeAccountName = displayName;
                    _cachedToken = cleanToken;
                }
            }
            finally
            {
                Array.Clear(tokenBytes, 0, tokenBytes.Length);
                if (protectedBlob != null) Array.Clear(protectedBlob, 0, protectedBlob.Length);
            }
        }

        public static AccountSummary LoginAccount(string accountName)
        {
            string key = NormalizeKey(accountName);
            if (string.IsNullOrEmpty(key)) return null;

            var accounts = LoadAccountMap();
            Dictionary<string, object> rec;
            if (!accounts.TryGetValue(key, out rec) || rec == null)
            {
                return null;
            }

            string blobB64 = GetDictStr(rec, "blob");
            if (string.IsNullOrEmpty(blobB64))
            {
                throw new InvalidOperationException("Registro da conta corrompido.");
            }

            string mode = (GetDictStr(rec, "mode") ?? "dpapi").Trim().ToLowerInvariant();
            byte[] protectedBytes = Convert.FromBase64String(blobB64);
            byte[] plainBytes;
            bool upgradedToV4 = false;

            if (mode == "dpapi-aes-hmac")
            {
                plainBytes = UnprotectTokenV4(key, protectedBytes);
            }
            else
            {
                try
                {
                    plainBytes = ProtectedData.Unprotect(protectedBytes, BuildEntropy(key), DataProtectionScope.CurrentUser);
                }
                catch (CryptographicException)
                {
                    plainBytes = ProtectedData.Unprotect(protectedBytes, BuildLegacyEntropy(key), DataProtectionScope.CurrentUser);
                }

                byte[] v4Blob = ProtectTokenV4(key, plainBytes);
                try
                {
                    rec["mode"] = "dpapi-aes-hmac";
                    rec["v"] = VaultVersion;
                    rec["blob"] = Convert.ToBase64String(v4Blob);
                    rec["updatedAt"] = DateTime.UtcNow.ToString("o");
                    upgradedToV4 = true;
                }
                finally
                {
                    Array.Clear(v4Blob, 0, v4Blob.Length);
                }
            }

            try
            {
                string token = Encoding.UTF8.GetString(plainBytes);
                string displayName = GetDictStr(rec, "name") ?? accountName.Trim();
                string username = GetDictStr(rec, "username") ?? "";
                string updatedAt = GetDictStr(rec, "updatedAt") ?? "";

                lock (_lock)
                {
                    _activeAccountName = displayName;
                    _cachedToken = token;
                }

                if (upgradedToV4)
                {
                    accounts[key] = rec;
                }
                WriteAccountMap(accounts, displayName);

                return new AccountSummary
                {
                    Name = displayName,
                    Username = username,
                    UpdatedAt = updatedAt
                };
            }
            finally
            {
                Array.Clear(plainBytes, 0, plainBytes.Length);
            }
        }

        public static bool RemoveAccount(string accountName)
        {
            string key = NormalizeKey(accountName);
            if (string.IsNullOrEmpty(key)) return false;

            var accounts = LoadAccountMap();
            if (!accounts.Remove(key)) return false;

            WriteAccountMap(accounts, null);

            lock (_lock)
            {
                if (_activeAccountName != null && string.Equals(NormalizeKey(_activeAccountName), key, StringComparison.Ordinal))
                {
                    _activeAccountName = null;
                    _cachedToken = null;
                }
            }
            return true;
        }

        public static void ClearAllAccounts()
        {
            ClearMemorySession();
            SecureDeleteFile(VaultFile);
            SecureDeleteFile(LegacySingleVaultFile);
            SecureDeleteFile(LegacyPlaintextFile);
        }

        public static void SecureDeleteFile(string path)
        {
            try
            {
                if (!File.Exists(path)) return;
                var info = new FileInfo(path);
                long len = Math.Max(64, info.Length);
                byte[] zeros = new byte[Math.Min(len, 65536)];
                using (var fs = new FileStream(path, FileMode.Open, FileAccess.Write, FileShare.None))
                {
                    long remaining = len;
                    while (remaining > 0)
                    {
                        int chunk = (int)Math.Min(remaining, zeros.Length);
                        fs.Write(zeros, 0, chunk);
                        remaining -= chunk;
                    }
                    fs.Flush(true);
                }
                File.Delete(path);
            }
            catch
            {
                try
                {
                    if (File.Exists(path)) File.Delete(path);
                }
                catch
                {
                }
            }
        }

        private static string NormalizeKey(string accountName)
        {
            return string.IsNullOrWhiteSpace(accountName) ? "" : accountName.Trim().ToLowerInvariant();
        }

        private static byte[] BuildEntropy(string normalizedKey)
        {
            return Encoding.UTF8.GetBytes("EchoStatus::Vault::v3::" + normalizedKey);
        }

        private static byte[] BuildLegacyEntropy(string normalizedKey)
        {
            return Encoding.UTF8.GetBytes("DiscordLyricsStatus::Vault::v3::" + normalizedKey);
        }

        private static bool HasControlChars(string s)
        {
            if (string.IsNullOrEmpty(s)) return false;
            foreach (char c in s)
            {
                if (c < 0x20 || c == 0x7F) return true;
            }
            return false;
        }

        private static byte[] LoadOrCreateVaultMasterKey()
        {
            EnsureSecureDirectory(ConfigDir);
            byte[] keyEntropy = Encoding.UTF8.GetBytes("EchoStatus::VaultMasterKey::v4");
            string keyPath = VaultKeyFile;

            if (File.Exists(keyPath))
            {
                try
                {
                    byte[] rawB64 = Convert.FromBase64String(File.ReadAllText(keyPath, Encoding.UTF8).Trim());
                    byte[] rawKey = ProtectedData.Unprotect(rawB64, keyEntropy, DataProtectionScope.CurrentUser);
                    Array.Clear(rawB64, 0, rawB64.Length);
                    if (rawKey.Length == 64)
                    {
                        HardenFileAcl(keyPath);
                        return rawKey;
                    }
                    Array.Clear(rawKey, 0, rawKey.Length);
                }
                catch
                {
                }
            }

            byte[] master = new byte[64];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(master);
            }
            byte[] wrapped = ProtectedData.Protect(master, keyEntropy, DataProtectionScope.CurrentUser);
            try
            {
                string tmpKey = keyPath + ".tmp";
                File.WriteAllText(tmpKey, Convert.ToBase64String(wrapped), Encoding.UTF8);
                HardenFileAcl(tmpKey);
                if (File.Exists(keyPath)) SecureDeleteFile(keyPath);
                File.Move(tmpKey, keyPath);
                HardenFileAcl(keyPath);
            }
            finally
            {
                Array.Clear(wrapped, 0, wrapped.Length);
            }
            return master;
        }

        private static byte[] ProtectTokenV4(string normalizedKey, byte[] tokenBytes)
        {
            byte[] master = LoadOrCreateVaultMasterKey();
            byte[] aesKey = new byte[32];
            byte[] hmacKey = new byte[32];
            Buffer.BlockCopy(master, 0, aesKey, 0, 32);
            Buffer.BlockCopy(master, 32, hmacKey, 0, 32);
            Array.Clear(master, 0, master.Length);

            byte[] iv = new byte[16];
            using (var rng = new RNGCryptoServiceProvider())
            {
                rng.GetBytes(iv);
            }

            byte[] cipherBytes = null;
            byte[] envelope = null;
            try
            {
                using (var aes = new AesCryptoServiceProvider())
                {
                    aes.KeySize = 256;
                    aes.BlockSize = 128;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = aesKey;
                    aes.IV = iv;
                    using (ICryptoTransform enc = aes.CreateEncryptor())
                    {
                        cipherBytes = enc.TransformFinalBlock(tokenBytes, 0, tokenBytes.Length);
                    }
                }

                byte[] keyBytes = Encoding.UTF8.GetBytes("v4|" + normalizedKey + "|");
                byte[] mac;
                using (var hmac = new HMACSHA256(hmacKey))
                {
                    hmac.TransformBlock(keyBytes, 0, keyBytes.Length, null, 0);
                    hmac.TransformBlock(iv, 0, iv.Length, null, 0);
                    hmac.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
                    mac = hmac.Hash;
                }

                envelope = new byte[16 + 32 + cipherBytes.Length];
                Buffer.BlockCopy(iv, 0, envelope, 0, 16);
                Buffer.BlockCopy(mac, 0, envelope, 16, 32);
                Buffer.BlockCopy(cipherBytes, 0, envelope, 48, cipherBytes.Length);

                return ProtectedData.Protect(envelope, BuildEntropy(normalizedKey), DataProtectionScope.CurrentUser);
            }
            finally
            {
                Array.Clear(aesKey, 0, aesKey.Length);
                Array.Clear(hmacKey, 0, hmacKey.Length);
                Array.Clear(iv, 0, iv.Length);
                if (cipherBytes != null) Array.Clear(cipherBytes, 0, cipherBytes.Length);
                if (envelope != null) Array.Clear(envelope, 0, envelope.Length);
            }
        }

        private static byte[] UnprotectTokenV4(string normalizedKey, byte[] protectedBytes)
        {
            byte[] envelope = ProtectedData.Unprotect(protectedBytes, BuildEntropy(normalizedKey), DataProtectionScope.CurrentUser);
            byte[] master = LoadOrCreateVaultMasterKey();
            byte[] aesKey = new byte[32];
            byte[] hmacKey = new byte[32];
            Buffer.BlockCopy(master, 0, aesKey, 0, 32);
            Buffer.BlockCopy(master, 32, hmacKey, 0, 32);
            Array.Clear(master, 0, master.Length);

            try
            {
                if (envelope.Length <= 48)
                {
                    throw new CryptographicException("Envelope v4 invalido.");
                }

                byte[] iv = new byte[16];
                byte[] expectedMac = new byte[32];
                int cipherLen = envelope.Length - 48;
                byte[] cipherBytes = new byte[cipherLen];

                Buffer.BlockCopy(envelope, 0, iv, 0, 16);
                Buffer.BlockCopy(envelope, 16, expectedMac, 0, 32);
                Buffer.BlockCopy(envelope, 48, cipherBytes, 0, cipherLen);

                byte[] keyBytes = Encoding.UTF8.GetBytes("v4|" + normalizedKey + "|");
                byte[] actualMac;
                using (var hmac = new HMACSHA256(hmacKey))
                {
                    hmac.TransformBlock(keyBytes, 0, keyBytes.Length, null, 0);
                    hmac.TransformBlock(iv, 0, iv.Length, null, 0);
                    hmac.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
                    actualMac = hmac.Hash;
                }

                int diff = 0;
                for (int i = 0; i < 32; i++) diff |= expectedMac[i] ^ actualMac[i];
                if (diff != 0)
                {
                    throw new CryptographicException("Falha na verificacao HMAC do cofre v4.");
                }

                using (var aes = new AesCryptoServiceProvider())
                {
                    aes.KeySize = 256;
                    aes.BlockSize = 128;
                    aes.Mode = CipherMode.CBC;
                    aes.Padding = PaddingMode.PKCS7;
                    aes.Key = aesKey;
                    aes.IV = iv;
                    using (ICryptoTransform dec = aes.CreateDecryptor())
                    {
                        return dec.TransformFinalBlock(cipherBytes, 0, cipherBytes.Length);
                    }
                }
            }
            finally
            {
                Array.Clear(envelope, 0, envelope.Length);
                Array.Clear(aesKey, 0, aesKey.Length);
                Array.Clear(hmacKey, 0, hmacKey.Length);
            }
        }

        private static Dictionary<string, Dictionary<string, object>> LoadAccountMap()
        {
            lock (_lock)
            {
                string targetFile = VaultFile;
                if (_cachedAccountMap != null && string.Equals(_cachedVaultFile, targetFile, StringComparison.OrdinalIgnoreCase))
                {
                    return new Dictionary<string, Dictionary<string, object>>(_cachedAccountMap, StringComparer.OrdinalIgnoreCase);
                }

                var map = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);
                if (File.Exists(targetFile))
                {
                    try
                    {
                        string raw = File.ReadAllText(targetFile, Encoding.UTF8);
                        var root = Json.Deserialize<Dictionary<string, object>>(raw);
                        object accountsObj;
                        if (root != null && root.TryGetValue("accounts", out accountsObj))
                        {
                            var dict = accountsObj as Dictionary<string, object>;
                            if (dict != null)
                            {
                                foreach (var kv in dict)
                                {
                                    var entry = kv.Value as Dictionary<string, object>;
                                    if (entry != null)
                                    {
                                        map[kv.Key.ToLowerInvariant()] = entry;
                                    }
                                }
                            }
                        }
                    }
                    catch
                    {
                    }
                }
                _cachedAccountMap = map;
                _cachedVaultFile = targetFile;
                return new Dictionary<string, Dictionary<string, object>>(map, StringComparer.OrdinalIgnoreCase);
            }
        }

        private static void WriteAccountMap(Dictionary<string, Dictionary<string, object>> map, string lastAccount)
        {
            EnsureSecureDirectory(ConfigDir);

            var plainMap = new Dictionary<string, object>();
            foreach (var kv in map)
            {
                plainMap[kv.Key] = kv.Value;
            }

            var root = new Dictionary<string, object>
            {
                { "v", VaultVersion },
                { "accounts", plainMap }
            };
            if (!string.IsNullOrWhiteSpace(lastAccount))
            {
                root["lastAccount"] = lastAccount.Trim();
            }

            string json = Json.Serialize(root);
            string tmpFile = VaultFile + ".tmp";
            File.WriteAllText(tmpFile, json, Encoding.UTF8);
            HardenFileAcl(tmpFile);

            if (File.Exists(VaultFile))
            {
                SecureDeleteFile(VaultFile);
            }
            File.Move(tmpFile, VaultFile);
            HardenFileAcl(VaultFile);

            lock (_lock)
            {
                _cachedAccountMap = new Dictionary<string, Dictionary<string, object>>(map, StringComparer.OrdinalIgnoreCase);
                _cachedVaultFile = VaultFile;
            }
        }

        private static string GetDictStr(Dictionary<string, object> dict, string key)
        {
            object val;
            if (dict != null && dict.TryGetValue(key, out val) && val != null)
            {
                return val.ToString();
            }
            return null;
        }

        private static void EnsureSecureDirectory(string dir)
        {
            if (!Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }
            try
            {
                var identity = WindowsIdentity.GetCurrent();
                if (identity != null && identity.User != null)
                {
                    var sec = new DirectorySecurity();
                    sec.SetAccessRuleProtection(true, false);
                    sec.AddAccessRule(new FileSystemAccessRule(
                        identity.User,
                        FileSystemRights.FullControl,
                        InheritanceFlags.ContainerInherit | InheritanceFlags.ObjectInherit,
                        PropagationFlags.None,
                        AccessControlType.Allow));
                    Directory.SetAccessControl(dir, sec);
                }
            }
            catch
            {
            }
        }

        public static void HardenFileAcl(string filePath)
        {
            try
            {
                var identity = WindowsIdentity.GetCurrent();
                if (identity != null && identity.User != null)
                {
                    var sec = new FileSecurity();
                    sec.SetAccessRuleProtection(true, false);
                    sec.AddAccessRule(new FileSystemAccessRule(
                        identity.User,
                        FileSystemRights.FullControl,
                        AccessControlType.Allow));
                    File.SetAccessControl(filePath, sec);
                }
            }
            catch
            {
            }
        }
    }
}
