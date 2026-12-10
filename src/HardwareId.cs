using System;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using Microsoft.Win32;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Gera fingerprint de hardware (HWID) combinando MachineGuid do Windows,
    /// SMBIOS System UUID / Placa-mae (GetSystemFirmwareTable 'RSMB'), BIOS e serial do volume do sistema.
    /// Formatacao ou troca de placa-mae altera o HWID e invalida sessoes "Lembre de mim".
    /// </summary>
    public static class HardwareId
    {
        private const uint FirmwareProviderRsmb = 0x52534D42; // 'RSMB'

        internal static string OverrideFingerprintForTests { get; set; }

        [DllImport("kernel32.dll", SetLastError = true)]
        private static extern uint GetSystemFirmwareTable(
            uint firmwareTableProviderSignature,
            uint firmwareTableId,
            byte[] firmwareTableBuffer,
            uint bufferSize);

        [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
        private static extern bool GetVolumeInformation(
            string rootPathName,
            StringBuilder volumeNameBuffer,
            int volumeNameSize,
            out uint volumeSerialNumber,
            out uint maximumComponentLength,
            out uint fileSystemFlags,
            StringBuilder fileSystemNameBuffer,
            int fileSystemNameSize);

        public static string ComputeFingerprint()
        {
            if (!string.IsNullOrWhiteSpace(OverrideFingerprintForTests))
            {
                return NormalizeOrHash(OverrideFingerprintForTests);
            }

            string machineGuid = ReadWindowsMachineGuid();
            string smbiosIdentity = ReadSmbiosBoardAndSystemIdentity();
            string biosReg = ReadBiosRegistryIdentity();
            string sysVolume = ReadSystemVolumeSerial();

            string material = string.Format(
                "ECHO-HWID-v1|mg:{0}|sm:{1}|bios:{2}|vol:{3}",
                machineGuid,
                smbiosIdentity,
                biosReg,
                sysVolume);

            using (var sha = SHA256.Create())
            {
                byte[] hash = sha.ComputeHash(Encoding.UTF8.GetBytes(material));
                return ToLowerHex(hash);
            }
        }

        private static string NormalizeOrHash(string raw)
        {
            string s = (raw ?? "").Trim().ToLowerInvariant();
            if (s.Length == 64 && IsHex(s)) return s;
            using (var sha = SHA256.Create())
            {
                return ToLowerHex(sha.ComputeHash(Encoding.UTF8.GetBytes(s)));
            }
        }

        private static bool IsHex(string s)
        {
            for (int i = 0; i < s.Length; i++)
            {
                char c = s[i];
                bool ok = (c >= '0' && c <= '9') || (c >= 'a' && c <= 'f');
                if (!ok) return false;
            }
            return true;
        }

        public static string ReadWindowsMachineGuid()
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey key = hklm.OpenSubKey(@"SOFTWARE\Microsoft\Cryptography"))
                {
                    if (key == null) return "";
                    object val = key.GetValue("MachineGuid");
                    return val != null ? val.ToString().Trim().ToLowerInvariant() : "";
                }
            }
            catch
            {
                return "";
            }
        }

        private static string ReadSystemVolumeSerial()
        {
            try
            {
                string root = Path.GetPathRoot(Environment.SystemDirectory) ?? "C:\\";
                uint serial, maxComp, flags;
                if (GetVolumeInformation(root, null, 0, out serial, out maxComp, out flags, null, 0))
                {
                    return serial.ToString("x8");
                }
            }
            catch
            {
            }
            return "";
        }

        private static string ReadBiosRegistryIdentity()
        {
            try
            {
                using (RegistryKey hklm = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, RegistryView.Registry64))
                using (RegistryKey key = hklm.OpenSubKey(@"HARDWARE\DESCRIPTION\System\BIOS"))
                {
                    if (key == null) return "";
                    string bm = Convert.ToString(key.GetValue("BaseBoardManufacturer") ?? "").Trim();
                    string bp = Convert.ToString(key.GetValue("BaseBoardProduct") ?? "").Trim();
                    string sm = Convert.ToString(key.GetValue("SystemManufacturer") ?? "").Trim();
                    string sp = Convert.ToString(key.GetValue("SystemProductName") ?? "").Trim();
                    return (bm + "|" + bp + "|" + sm + "|" + sp).ToLowerInvariant();
                }
            }
            catch
            {
                return "";
            }
        }

        private static string ReadSmbiosBoardAndSystemIdentity()
        {
            try
            {
                uint size = GetSystemFirmwareTable(FirmwareProviderRsmb, 0, null, 0);
                if (size < 16 || size > 1024 * 1024) return "";
                byte[] buf = new byte[size];
                uint read = GetSystemFirmwareTable(FirmwareProviderRsmb, 0, buf, size);
                if (read < 16) return "";

                // RawSMBIOSData header: 8 bytes (Used20CallingMethod, Major, Minor, DmiRev, Length DWORD)
                int offset = 8;
                int limit = (int)read;
                var sysSb = new StringBuilder();
                var boardSb = new StringBuilder();

                while (offset + 4 <= limit)
                {
                    byte type = buf[offset];
                    byte len = buf[offset + 1];
                    if (len < 4 || offset + len > limit) break;

                    if (type == 1 && len >= 24)
                    {
                        // System Information: Manufacturer (0x04), Product (0x05), Serial (0x07), UUID (0x08..0x17)
                        byte[] uuidBytes = new byte[16];
                        Buffer.BlockCopy(buf, offset + 8, uuidBytes, 0, 16);
                        string mfg = ReadSmbiosString(buf, offset, len, limit, buf[offset + 4]);
                        string prod = ReadSmbiosString(buf, offset, len, limit, buf[offset + 5]);
                        string ser = ReadSmbiosString(buf, offset, len, limit, buf[offset + 7]);
                        sysSb.Append(ToLowerHex(uuidBytes)).Append('|').Append(mfg).Append('|').Append(prod).Append('|').Append(ser);
                    }
                    else if (type == 2 && len >= 8)
                    {
                        // Baseboard (Placa-mae): Manufacturer (0x04), Product (0x05), Version (0x06), Serial (0x07)
                        string mfg = ReadSmbiosString(buf, offset, len, limit, buf[offset + 4]);
                        string prod = ReadSmbiosString(buf, offset, len, limit, buf[offset + 5]);
                        string ser = ReadSmbiosString(buf, offset, len, limit, buf[offset + 7]);
                        if (boardSb.Length > 0) boardSb.Append(';');
                        boardSb.Append(mfg).Append('|').Append(prod).Append('|').Append(ser);
                    }

                    // Avanca ate o terminador duplo 00 00 da secao de strings
                    int strPos = offset + len;
                    while (strPos + 1 < limit)
                    {
                        if (buf[strPos] == 0 && buf[strPos + 1] == 0)
                        {
                            strPos += 2;
                            break;
                        }
                        strPos++;
                    }
                    if (type == 127 || strPos <= offset) break;
                    offset = strPos;
                }

                return (sysSb.ToString() + "#" + boardSb.ToString()).ToLowerInvariant();
            }
            catch
            {
                return "";
            }
        }

        private static string ReadSmbiosString(byte[] buf, int structOffset, int structLen, int limit, byte index)
        {
            if (index == 0) return "";
            int pos = structOffset + structLen;
            int currentIdx = 1;
            while (pos < limit)
            {
                if (buf[pos] == 0)
                {
                    if (pos + 1 < limit && buf[pos + 1] == 0) return "";
                    pos++;
                    continue;
                }
                int end = pos;
                while (end < limit && buf[end] != 0) end++;
                if (currentIdx == index)
                {
                    return Encoding.ASCII.GetString(buf, pos, end - pos).Trim();
                }
                currentIdx++;
                pos = end + 1;
            }
            return "";
        }

        private static string ToLowerHex(byte[] bytes)
        {
            if (bytes == null || bytes.Length == 0) return "";
            var sb = new StringBuilder(bytes.Length * 2);
            for (int i = 0; i < bytes.Length; i++)
            {
                sb.Append(bytes[i].ToString("x2"));
            }
            return sb.ToString();
        }
    }
}
