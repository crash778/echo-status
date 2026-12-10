using System;
using System.Diagnostics;
using Microsoft.Win32;

namespace DiscordLyricsStatus
{
    public sealed class VoiceCallStatus
    {
        public bool InVoiceCall { get; set; }
        public string Source { get; set; }
    }

    /// <summary>
    /// Detecta se o usuario esta em call no Chat do EchoStatus ou usando microfone no Discord Desktop.
    /// </summary>
    public static class VoiceCallDetector
    {
        private const string MicConsentSubKey =
            @"SOFTWARE\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\microphone\NonPackaged";

        public static Func<VoiceCallStatus> OverrideForTests { get; set; }

        private static readonly object _cacheLock = new object();
        private static long _lastSysCheckTicks;
        private static bool _cachedDiscordMicActive;
        private const long CacheTtlTicks = 2500 * TimeSpan.TicksPerMillisecond;

        public static bool IsDiscordMicKeyActive(string keyName, long startVal, long stopVal)
        {
            if (string.IsNullOrEmpty(keyName)) return false;
            string low = keyName.ToLowerInvariant();
            bool isDiscord =
                low.Contains("discord.exe") ||
                low.Contains("discordptb.exe") ||
                low.Contains("discordcanary.exe");
            return isDiscord && startVal > 0 && stopVal == 0;
        }

        private static bool HasRunningDiscordProcess()
        {
            string[] names = new[] { "Discord", "DiscordPTB", "DiscordCanary" };
            foreach (string procName in names)
            {
                try
                {
                    Process[] procs = Process.GetProcessesByName(procName);
                    bool found = procs.Length > 0;
                    for (int i = 0; i < procs.Length; i++)
                    {
                        try { procs[i].Dispose(); } catch { }
                    }
                    if (found) return true;
                }
                catch
                {
                }
            }
            return false;
        }

        public static VoiceCallStatus Detect(ChatRoomSnapshot chatSnapshot)
        {
            if (OverrideForTests != null)
            {
                return OverrideForTests() ?? new VoiceCallStatus { InVoiceCall = false, Source = "" };
            }

            if (chatSnapshot != null && chatSnapshot.Peers != null)
            {
                foreach (ChatPeerInfo peer in chatSnapshot.Peers)
                {
                    if (peer != null && peer.IsSelf && peer.InVoiceCall)
                    {
                        return new VoiceCallStatus { InVoiceCall = true, Source = "EchoStatus Call" };
                    }
                }
            }

            long nowTicks = DateTime.UtcNow.Ticks;
            lock (_cacheLock)
            {
                if (_lastSysCheckTicks > 0 && (nowTicks - _lastSysCheckTicks) < CacheTtlTicks)
                {
                    return _cachedDiscordMicActive
                        ? new VoiceCallStatus { InVoiceCall = true, Source = "Discord Desktop" }
                        : new VoiceCallStatus { InVoiceCall = false, Source = "" };
                }
            }

            bool foundDiscordMic = false;
            try
            {
                using (RegistryKey baseKey = Registry.CurrentUser.OpenSubKey(MicConsentSubKey, false))
                {
                    if (baseKey != null)
                    {
                        foreach (string subName in baseKey.GetSubKeyNames())
                        {
                            using (RegistryKey sub = baseKey.OpenSubKey(subName, false))
                            {
                                if (sub == null) continue;
                                long startVal = ReadInt64(sub.GetValue("LastUsedTimeStart"));
                                long stopVal = ReadInt64(sub.GetValue("LastUsedTimeStop"));
                                if (IsDiscordMicKeyActive(subName, startVal, stopVal) && HasRunningDiscordProcess())
                                {
                                    foundDiscordMic = true;
                                    break;
                                }
                            }
                        }
                    }
                }
            }
            catch
            {
            }

            lock (_cacheLock)
            {
                _lastSysCheckTicks = nowTicks;
                _cachedDiscordMicActive = foundDiscordMic;
            }

            return foundDiscordMic
                ? new VoiceCallStatus { InVoiceCall = true, Source = "Discord Desktop" }
                : new VoiceCallStatus { InVoiceCall = false, Source = "" };
        }

        private static long ReadInt64(object val)
        {
            if (val == null) return 0;
            try
            {
                return Convert.ToInt64(val);
            }
            catch
            {
                return 0;
            }
        }
    }
}
