using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Text;
using System.Web.Script.Serialization;

namespace DiscordLyricsStatus
{
    public sealed class GameRule
    {
        public string ProcessName { get; set; }
        public string DisplayName { get; set; }
        public string RpcDetails { get; set; }
        public string RpcState { get; set; }
        public bool Builtin { get; set; }
    }

    public sealed class DetectedGameInfo
    {
        public bool Detected { get; set; }
        public string ProcessName { get; set; }
        public string DisplayName { get; set; }
        public string RpcDetails { get; set; }
        public string RpcState { get; set; }
    }

    public sealed class GameDetectorConfig
    {
        public bool Enabled { get; set; }
        public bool AutoGameMode { get; set; }
        public bool AutoRpcSwitch { get; set; }
        public List<GameRule> CustomRules { get; set; }
    }

    /// <summary>
    /// Detector leve de jogos em execucao no Windows (Toolhelp32 + cache 5s)
    /// para ativar Modo Jogo (Anti-Lag) e perfil de Rich Presence automaticamente.
    /// </summary>
    public static class GameDetector
    {
        private const uint TH32CS_SNAPPROCESS = 0x00000002;
        private const long CacheTtlTicks = 5000 * TimeSpan.TicksPerMillisecond;
        private static readonly JavaScriptSerializer Json = new JavaScriptSerializer();
        private static readonly object _lock = new object();

        private static GameDetectorConfig _cfgCache;
        private static string _cfgCachePath;
        private static long _lastScanTicks;
        private static DetectedGameInfo _lastDetected = new DetectedGameInfo { Detected = false };

        public static Func<DetectedGameInfo> OverrideForTests { get; set; }

        [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
        private struct PROCESSENTRY32W
        {
            public uint dwSize;
            public uint cntUsage;
            public uint th32ProcessID;
            public IntPtr th32DefaultHeapID;
            public uint th32ModuleID;
            public uint cntThreads;
            public uint th32ParentProcessID;
            public int pcPriClassBase;
            public uint dwFlags;
            [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
            public string szExeFile;
        }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern IntPtr CreateToolhelp32Snapshot(uint dwFlags, uint th32ProcessID);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool Process32FirstW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

        [DllImport("kernel32.dll", SetLastError = true, CharSet = CharSet.Unicode)]
        private static extern bool Process32NextW(IntPtr hSnapshot, ref PROCESSENTRY32W lppe);

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern bool CloseHandle(IntPtr hObject);

        public static readonly GameRule[] BuiltinRules = new[]
        {
            new GameRule { ProcessName = "valorant-win64-shipping", DisplayName = "VALORANT", RpcDetails = "Jogando VALORANT", RpcState = "Na partida · Modo Jogo", Builtin = true },
            new GameRule { ProcessName = "valorant", DisplayName = "VALORANT", RpcDetails = "Jogando VALORANT", RpcState = "Em jogo", Builtin = true },
            new GameRule { ProcessName = "cs2", DisplayName = "Counter-Strike 2", RpcDetails = "Jogando CS2", RpcState = "Competitivo · Anti-Lag", Builtin = true },
            new GameRule { ProcessName = "league of legends", DisplayName = "League of Legends", RpcDetails = "League of Legends", RpcState = "Em Summoner's Rift", Builtin = true },
            new GameRule { ProcessName = "fortniteclient-win64-shipping", DisplayName = "Fortnite", RpcDetails = "Jogando Fortnite", RpcState = "Battle Royale", Builtin = true },
            new GameRule { ProcessName = "gta5", DisplayName = "GTA V", RpcDetails = "Grand Theft Auto V", RpcState = "Em Los Santos", Builtin = true },
            new GameRule { ProcessName = "fivem_b", DisplayName = "FiveM RP", RpcDetails = "Jogando FiveM", RpcState = "Em servidor RP", Builtin = true },
            new GameRule { ProcessName = "robloxplayerbeta", DisplayName = "Roblox", RpcDetails = "Jogando Roblox", RpcState = "Em sessao", Builtin = true },
            new GameRule { ProcessName = "minecraft.windows", DisplayName = "Minecraft", RpcDetails = "Jogando Minecraft", RpcState = "Construindo", Builtin = true },
            new GameRule { ProcessName = "rocketleague", DisplayName = "Rocket League", RpcDetails = "Rocket League", RpcState = "Em campo", Builtin = true },
            new GameRule { ProcessName = "r5apex", DisplayName = "Apex Legends", RpcDetails = "Apex Legends", RpcState = "Na arena", Builtin = true },
            new GameRule { ProcessName = "overwatch", DisplayName = "Overwatch 2", RpcDetails = "Overwatch 2", RpcState = "Em partida", Builtin = true },
            new GameRule { ProcessName = "dota2", DisplayName = "Dota 2", RpcDetails = "Jogando Dota 2", RpcState = "Em partida", Builtin = true },
            new GameRule { ProcessName = "rainbowsix", DisplayName = "Rainbow Six Siege", RpcDetails = "Rainbow Six Siege", RpcState = "Em operacao", Builtin = true },
            new GameRule { ProcessName = "eldenring", DisplayName = "ELDEN RING", RpcDetails = "ELDEN RING", RpcState = "Terras Intermedias", Builtin = true },
            new GameRule { ProcessName = "genshinimpact", DisplayName = "Genshin Impact", RpcDetails = "Genshin Impact", RpcState = "Explorando Teyvat", Builtin = true },
            new GameRule { ProcessName = "deadbydaylight-win64-shipping", DisplayName = "Dead by Daylight", RpcDetails = "Dead by Daylight", RpcState = "Na nevoa", Builtin = true },
            new GameRule { ProcessName = "cod", DisplayName = "Call of Duty", RpcDetails = "Call of Duty", RpcState = "Em combate", Builtin = true },
            new GameRule { ProcessName = "cyberpunk2077", DisplayName = "Cyberpunk 2077", RpcDetails = "Cyberpunk 2077", RpcState = "Night City", Builtin = true },
            new GameRule { ProcessName = "osu!", DisplayName = "osu!", RpcDetails = "Jogando osu!", RpcState = "Clicando circulos", Builtin = true }
        };

        private static string ConfigFilePath
        {
            get { return Path.Combine(TokenVault.ConfigDir, "game_rules.json"); }
        }

        public static string NormalizeProcName(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s.EndsWith(".exe")) s = s.Substring(0, s.Length - 4);
            return s.Trim();
        }

        public static GameDetectorConfig LoadConfig()
        {
            string path = ConfigFilePath;
            lock (_lock)
            {
                if (_cfgCache != null && string.Equals(_cfgCachePath, path, StringComparison.OrdinalIgnoreCase))
                {
                    return CloneConfig(_cfgCache);
                }
                var cfg = new GameDetectorConfig
                {
                    Enabled = true,
                    AutoGameMode = true,
                    AutoRpcSwitch = false,
                    CustomRules = new List<GameRule>()
                };
                try
                {
                    if (File.Exists(path))
                    {
                        var d = Json.Deserialize<Dictionary<string, object>>(File.ReadAllText(path, Encoding.UTF8));
                        if (d != null)
                        {
                            if (d.ContainsKey("enabled") && d["enabled"] != null) cfg.Enabled = Convert.ToBoolean(d["enabled"]);
                            if (d.ContainsKey("autoGameMode") && d["autoGameMode"] != null) cfg.AutoGameMode = Convert.ToBoolean(d["autoGameMode"]);
                            if (d.ContainsKey("autoRpcSwitch") && d["autoRpcSwitch"] != null) cfg.AutoRpcSwitch = Convert.ToBoolean(d["autoRpcSwitch"]);
                            if (d.ContainsKey("customRules") && d["customRules"] is object[])
                            {
                                foreach (object item in (object[])d["customRules"])
                                {
                                    var r = item as Dictionary<string, object>;
                                    if (r == null) continue;
                                    string pn = NormalizeProcName(r.ContainsKey("processName") ? Convert.ToString(r["processName"]) : "");
                                    string dn = r.ContainsKey("displayName") ? Convert.ToString(r["displayName"]) : pn;
                                    if (string.IsNullOrEmpty(pn)) continue;
                                    cfg.CustomRules.Add(new GameRule
                                    {
                                        ProcessName = pn,
                                        DisplayName = string.IsNullOrWhiteSpace(dn) ? pn : dn.Trim(),
                                        RpcDetails = r.ContainsKey("rpcDetails") ? Convert.ToString(r["rpcDetails"]) ?? "" : "",
                                        RpcState = r.ContainsKey("rpcState") ? Convert.ToString(r["rpcState"]) ?? "" : "",
                                        Builtin = false
                                    });
                                }
                            }
                        }
                    }
                }
                catch
                {
                }
                _cfgCache = cfg;
                _cfgCachePath = path;
                return CloneConfig(cfg);
            }
        }

        public static GameDetectorConfig SaveConfig(GameDetectorConfig next)
        {
            string path = ConfigFilePath;
            lock (_lock)
            {
                var clean = CloneConfig(next);
                var listPayload = new List<Dictionary<string, object>>();
                foreach (var r in clean.CustomRules)
                {
                    if (string.IsNullOrWhiteSpace(r.ProcessName)) continue;
                    listPayload.Add(new Dictionary<string, object>
                    {
                        { "processName", NormalizeProcName(r.ProcessName) },
                        { "displayName", string.IsNullOrWhiteSpace(r.DisplayName) ? r.ProcessName : r.DisplayName.Trim() },
                        { "rpcDetails", r.RpcDetails ?? "" },
                        { "rpcState", r.RpcState ?? "" }
                    });
                }
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    File.WriteAllText(path, Json.Serialize(new Dictionary<string, object>
                    {
                        { "enabled", clean.Enabled },
                        { "autoGameMode", clean.AutoGameMode },
                        { "autoRpcSwitch", clean.AutoRpcSwitch },
                        { "customRules", listPayload }
                    }), Encoding.UTF8);
                }
                catch
                {
                }
                _cfgCache = CloneConfig(clean);
                _cfgCachePath = path;
                _lastScanTicks = 0;
                return CloneConfig(clean);
            }
        }

        public static void InvalidateCache()
        {
            lock (_lock)
            {
                _cfgCache = null;
                _cfgCachePath = null;
                _lastScanTicks = 0;
            }
        }

        private static GameDetectorConfig CloneConfig(GameDetectorConfig c)
        {
            var outRules = new List<GameRule>();
            if (c != null && c.CustomRules != null)
            {
                foreach (var r in c.CustomRules)
                {
                    outRules.Add(new GameRule
                    {
                        ProcessName = r.ProcessName,
                        DisplayName = r.DisplayName,
                        RpcDetails = r.RpcDetails,
                        RpcState = r.RpcState,
                        Builtin = r.Builtin
                    });
                }
            }
            return new GameDetectorConfig
            {
                Enabled = c == null || c.Enabled,
                AutoGameMode = c == null || c.AutoGameMode,
                AutoRpcSwitch = c != null && c.AutoRpcSwitch,
                CustomRules = outRules
            };
        }

        public static DetectedGameInfo MatchRunningExecutables(IEnumerable<string> exeNames, IEnumerable<GameRule> customRules)
        {
            if (exeNames == null) return new DetectedGameInfo { Detected = false };
            var procs = new List<string>();
            foreach (string raw in exeNames)
            {
                string n = NormalizeProcName(raw);
                if (!string.IsNullOrEmpty(n)) procs.Add(n);
            }
            if (procs.Count == 0) return new DetectedGameInfo { Detected = false };

            // Prioriza regras personalizadas do usuario antes das integradas
            var combined = new List<GameRule>();
            if (customRules != null) combined.AddRange(customRules);
            combined.AddRange(BuiltinRules);

            foreach (var rule in combined)
            {
                string target = NormalizeProcName(rule.ProcessName);
                if (string.IsNullOrEmpty(target)) continue;
                for (int i = 0; i < procs.Count; i++)
                {
                    if (string.Equals(procs[i], target, StringComparison.OrdinalIgnoreCase)
                        || (target.Length >= 5 && procs[i].StartsWith(target, StringComparison.OrdinalIgnoreCase)))
                    {
                        string disp = string.IsNullOrWhiteSpace(rule.DisplayName) ? rule.ProcessName : rule.DisplayName;
                        return new DetectedGameInfo
                        {
                            Detected = true,
                            ProcessName = procs[i] + ".exe",
                            DisplayName = disp,
                            RpcDetails = string.IsNullOrWhiteSpace(rule.RpcDetails) ? ("Jogando " + disp) : rule.RpcDetails,
                            RpcState = string.IsNullOrWhiteSpace(rule.RpcState) ? "Modo Jogo Ativo" : rule.RpcState
                        };
                    }
                }
            }
            return new DetectedGameInfo { Detected = false };
        }

        private static List<string> EnumerateProcessNamesFast()
        {
            var names = new List<string>(96);
            IntPtr snap = IntPtr.Zero;
            try
            {
                snap = CreateToolhelp32Snapshot(TH32CS_SNAPPROCESS, 0);
                if (snap == IntPtr.Zero || snap == new IntPtr(-1)) return names;
                var entry = new PROCESSENTRY32W { dwSize = (uint)Marshal.SizeOf(typeof(PROCESSENTRY32W)) };
                if (Process32FirstW(snap, ref entry))
                {
                    do
                    {
                        if (!string.IsNullOrEmpty(entry.szExeFile))
                        {
                            names.Add(entry.szExeFile);
                        }
                    } while (Process32NextW(snap, ref entry));
                }
            }
            catch
            {
            }
            finally
            {
                if (snap != IntPtr.Zero && snap != new IntPtr(-1))
                {
                    try { CloseHandle(snap); } catch { }
                }
            }
            return names;
        }

        public static DetectedGameInfo DetectActiveGame()
        {
            if (OverrideForTests != null)
            {
                return OverrideForTests() ?? new DetectedGameInfo { Detected = false };
            }

            GameDetectorConfig cfg = LoadConfig();
            if (!cfg.Enabled) return new DetectedGameInfo { Detected = false };

            long nowTicks = DateTime.UtcNow.Ticks;
            lock (_lock)
            {
                if (_lastScanTicks > 0 && (nowTicks - _lastScanTicks) < CacheTtlTicks)
                {
                    return _lastDetected;
                }
            }

            DetectedGameInfo found = MatchRunningExecutables(EnumerateProcessNamesFast(), cfg.CustomRules);
            lock (_lock)
            {
                _lastScanTicks = nowTicks;
                _lastDetected = found;
            }
            return found;
        }
    }
}
