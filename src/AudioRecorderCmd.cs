using System;
using System.IO;
using System.Media;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Gravador e reprodutor de audio nativo em C# (.NET 4.0 P/Invoke + WASAPI COM)
    /// sem dependencias externas para a versao CMD do EchoStatus:
    /// - Audio do sistema/PC via WASAPI Loopback (.wav PCM 16-bit)
    /// - Microfone via winmm MCI (.wav) para gravacao longa ou mensagens de voz no Chat
    /// </summary>
    public static class AudioRecorderCmd
    {
        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern int mciSendString(string command, StringBuilder buffer, int bufferSize, IntPtr hwndCallback);

        [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
        private static extern bool mciGetErrorString(int errorCode, StringBuilder errorText, int size);

        [DllImport("winmm.dll")]
        private static extern uint waveInGetNumDevs();

        [ComImport]
        [Guid("BCDE0395-E52F-467C-8E3D-C4579291692E")]
        internal class MMDeviceEnumeratorCom { }

        [ComImport]
        [Guid("A95664D2-9614-4F35-A746-DE8DB63617E6")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMMDeviceEnumerator
        {
            [PreserveSig] int EnumAudioEndpoints(int dataFlow, int dwStateMask, out IntPtr ppDevices);
            [PreserveSig] int GetDefaultAudioEndpoint(int dataFlow, int role, out IMMDevice ppEndpoint);
            [PreserveSig] int GetDevice([MarshalAs(UnmanagedType.LPWStr)] string pwstrId, out IMMDevice ppDevice);
            [PreserveSig] int RegisterEndpointNotificationCallback(IntPtr pClient);
            [PreserveSig] int UnregisterEndpointNotificationCallback(IntPtr pClient);
        }

        [ComImport]
        [Guid("D666063F-1587-4E43-81F1-B948E807363F")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IMMDevice
        {
            [PreserveSig] int Activate(ref Guid iid, int dwClsCtx, IntPtr pActivationParams, [MarshalAs(UnmanagedType.IUnknown)] out object ppInterface);
        }

        [ComImport]
        [Guid("1CB9AD4C-DBFA-4c32-B178-C2F568A703B2")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IAudioClient
        {
            [PreserveSig] int Initialize(int ShareMode, int StreamFlags, long hnsBufferDuration, long hnsPeriodicity, IntPtr pFormat, IntPtr AudioSessionGuid);
            [PreserveSig] int GetBufferSize(out int pNumBufferFrames);
            [PreserveSig] int GetStreamLatency(out long phnsLatency);
            [PreserveSig] int GetCurrentPadding(out int pNumPaddingFrames);
            [PreserveSig] int IsFormatSupported(int ShareMode, IntPtr pFormat, out IntPtr ppClosestMatch);
            [PreserveSig] int GetMixFormat(out IntPtr ppDeviceFormat);
            [PreserveSig] int GetDevicePeriod(out long phnsDefaultDevicePeriod, out long phnsMinimumDevicePeriod);
            [PreserveSig] int Start();
            [PreserveSig] int Stop();
            [PreserveSig] int Reset();
            [PreserveSig] int SetEventHandle(IntPtr eventHandle);
            [PreserveSig] int GetService(ref Guid riid, [MarshalAs(UnmanagedType.IUnknown)] out object ppv);
        }

        [ComImport]
        [Guid("C8ADBD64-E71E-48a0-A4DE-185C395CD317")]
        [InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
        internal interface IAudioCaptureClient
        {
            [PreserveSig] int GetBuffer(out IntPtr ppData, out int pNumFramesToRead, out int pdwFlags, out long pu64DevicePosition, out long pu64QPCPosition);
            [PreserveSig] int ReleaseBuffer(int NumFramesRead);
            [PreserveSig] int GetNextPacketSize(out int pNumFramesInNextPacket);
        }

        public static bool HasMicrophone()
        {
            try { return waveInGetNumDevs() > 0; } catch { return false; }
        }

        public static string RecordMicToWav(
            int sampleRate,
            int channels,
            int maxSeconds,
            CancellationToken stopToken,
            out int durationMs,
            string dirOverride = null,
            string fileNameOverride = null)
        {
            durationMs = 0;
            if (!HasMicrophone())
            {
                throw new InvalidOperationException("Nenhum microfone conectado detectado no Windows.");
            }

            string outDir = string.IsNullOrEmpty(dirOverride) ? ScreenRecorderCmd.OutputDirectory : dirOverride;
            Directory.CreateDirectory(outDir);
            string filePath = string.IsNullOrEmpty(fileNameOverride)
                ? Path.Combine(outDir, string.Format("EchoStatus_Mic_{0}.wav", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")))
                : fileNameOverride;

            string alias = "echoMic" + Guid.NewGuid().ToString("N").Substring(0, 8);
            try
            {
                ExecMci(string.Format("open new Type waveaudio Alias {0}", alias));
                ExecMci(string.Format(
                    "set {0} time format ms bitspersample 16 channels {1} samplespersec {2} alignment {3} bytespersec {4}",
                    alias,
                    Math.Max(1, Math.Min(2, channels)),
                    Math.Max(8000, Math.Min(48000, sampleRate)),
                    Math.Max(1, Math.Min(2, channels)) * 2,
                    Math.Max(8000, Math.Min(48000, sampleRate)) * Math.Max(1, Math.Min(2, channels)) * 2));

                ExecMci(string.Format("record {0}", alias));
                var sw = System.Diagnostics.Stopwatch.StartNew();
                while (!stopToken.IsCancellationRequested && sw.Elapsed.TotalSeconds < Math.Max(1, maxSeconds))
                {
                    Thread.Sleep(60);
                }
                durationMs = (int)Math.Max(200, sw.ElapsedMilliseconds);
                ExecMci(string.Format("stop {0}", alias));
                ExecMci(string.Format("save {0} \"{1}\"", alias, filePath));
                return filePath;
            }
            finally
            {
                try { mciSendString(string.Format("close {0}", alias), null, 0, IntPtr.Zero); } catch { }
            }
        }

        public static string RecordSystemAudioToWav(
            CancellationToken stopToken,
            out int durationMs,
            string dirOverride = null)
        {
            durationMs = 0;
            string outDir = string.IsNullOrEmpty(dirOverride) ? ScreenRecorderCmd.OutputDirectory : dirOverride;
            Directory.CreateDirectory(outDir);
            string filePath = Path.Combine(outDir, string.Format("EchoStatus_PC_{0}.wav", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")));

            IMMDeviceEnumerator enumerator = null;
            IMMDevice device = null;
            IAudioClient client = null;
            IAudioCaptureClient capture = null;
            IntPtr pMixFmt = IntPtr.Zero;

            try
            {
                enumerator = (IMMDeviceEnumerator)new MMDeviceEnumeratorCom();
                int hr = enumerator.GetDefaultAudioEndpoint(0, 1, out device); // eRender = 0, eMultimedia = 1
                if (hr != 0 || device == null)
                {
                    throw new InvalidOperationException("Nenhum dispositivo de saida de audio ativo encontrado.");
                }

                Guid iidClient = typeof(IAudioClient).GUID;
                object clientObj;
                hr = device.Activate(ref iidClient, 23, IntPtr.Zero, out clientObj); // CLSCTX_ALL
                client = clientObj as IAudioClient;
                if (hr != 0 || client == null)
                {
                    throw new InvalidOperationException("Falha ao iniciar captura WASAPI Loopback.");
                }

                hr = client.GetMixFormat(out pMixFmt);
                if (hr != 0 || pMixFmt == IntPtr.Zero)
                {
                    throw new InvalidOperationException("Falha ao ler formato de audio do sistema.");
                }

                ushort wFormatTag = (ushort)Marshal.ReadInt16(pMixFmt, 0);
                short nChannels = Marshal.ReadInt16(pMixFmt, 2);
                int nSamplesPerSec = Marshal.ReadInt32(pMixFmt, 4);
                short nBlockAlign = Marshal.ReadInt16(pMixFmt, 12);
                short wBitsPerSample = Marshal.ReadInt16(pMixFmt, 14);
                bool isFloat = (wFormatTag == 3) || (wFormatTag == 0xFFFE && wBitsPerSample == 32);

                const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
                hr = client.Initialize(0, AUDCLNT_STREAMFLAGS_LOOPBACK, 10000000L, 0, pMixFmt, IntPtr.Zero);
                if (hr != 0)
                {
                    throw new InvalidOperationException(string.Format("WASAPI Initialize falhou (0x{0:X}).", hr));
                }

                Guid iidCapture = typeof(IAudioCaptureClient).GUID;
                object capObj;
                hr = client.GetService(ref iidCapture, out capObj);
                capture = capObj as IAudioCaptureClient;
                if (hr != 0 || capture == null)
                {
                    throw new InvalidOperationException("Falha ao obter IAudioCaptureClient.");
                }

                int outChannels = Math.Max(1, Math.Min(2, (int)nChannels));
                int outBlockAlign = outChannels * 2;
                int outByteRate = nSamplesPerSec * outBlockAlign;

                uint dataBytes = 0;
                using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read))
                using (var bw = new BinaryWriter(fs, Encoding.ASCII))
                {
                    bw.Write(Encoding.ASCII.GetBytes("RIFF"));
                    bw.Write((uint)0);
                    bw.Write(Encoding.ASCII.GetBytes("WAVE"));
                    bw.Write(Encoding.ASCII.GetBytes("fmt "));
                    bw.Write((uint)16);
                    bw.Write((ushort)1); // PCM 16-bit
                    bw.Write((ushort)outChannels);
                    bw.Write((uint)nSamplesPerSec);
                    bw.Write((uint)outByteRate);
                    bw.Write((ushort)outBlockAlign);
                    bw.Write((ushort)16);
                    bw.Write(Encoding.ASCII.GetBytes("data"));
                    bw.Write((uint)0);

                    client.Start();
                    var sw = System.Diagnostics.Stopwatch.StartNew();
                    byte[] rawBuf = new byte[65536];
                    byte[] pcmOut = new byte[65536];
                    float[] silenceFrame = new float[outChannels];

                    while (!stopToken.IsCancellationRequested)
                    {
                        int nextPacket = 0;
                        capture.GetNextPacketSize(out nextPacket);
                        if (nextPacket == 0)
                        {
                            Thread.Sleep(15);
                            continue;
                        }

                        while (nextPacket > 0)
                        {
                            IntPtr pData;
                            int framesRead;
                            int flags;
                            long devPos, qpcPos;
                            int ghr = capture.GetBuffer(out pData, out framesRead, out flags, out devPos, out qpcPos);
                            if (ghr != 0) break;

                            try
                            {
                                int inBytes = framesRead * Math.Max(1, (int)nBlockAlign);
                                int outBytes = framesRead * outBlockAlign;
                                if (outBytes > pcmOut.Length) pcmOut = new byte[outBytes];

                                if ((flags & 2) != 0 || pData == IntPtr.Zero) // AUDCLNT_BUFFERFLAGS_SILENT
                                {
                                    Array.Clear(pcmOut, 0, outBytes);
                                }
                                else
                                {
                                    if (inBytes > rawBuf.Length) rawBuf = new byte[inBytes];
                                    Marshal.Copy(pData, rawBuf, 0, inBytes);

                                    if (isFloat)
                                    {
                                        for (int f = 0; f < framesRead; f++)
                                        {
                                            for (int ch = 0; ch < outChannels; ch++)
                                            {
                                                int srcIdx = f * nBlockAlign + ch * 4;
                                                float val = srcIdx + 4 <= inBytes ? BitConverter.ToSingle(rawBuf, srcIdx) : 0f;
                                                if (val > 1f) val = 1f;
                                                else if (val < -1f) val = -1f;
                                                short s = (short)(val * 32767f);
                                                int dstIdx = f * outBlockAlign + ch * 2;
                                                pcmOut[dstIdx] = (byte)(s & 0xFF);
                                                pcmOut[dstIdx + 1] = (byte)((s >> 8) & 0xFF);
                                            }
                                        }
                                    }
                                    else if (wBitsPerSample == 16 && nChannels == outChannels)
                                    {
                                        Buffer.BlockCopy(rawBuf, 0, pcmOut, 0, Math.Min(inBytes, outBytes));
                                    }
                                    else
                                    {
                                        Array.Clear(pcmOut, 0, outBytes);
                                    }
                                }

                                fs.Write(pcmOut, 0, outBytes);
                                dataBytes += (uint)outBytes;
                            }
                            finally
                            {
                                capture.ReleaseBuffer(framesRead);
                            }

                            capture.GetNextPacketSize(out nextPacket);
                        }
                    }

                    client.Stop();
                    durationMs = (int)Math.Max(0, sw.ElapsedMilliseconds);

                    fs.Seek(4, SeekOrigin.Begin);
                    bw.Write((uint)(36 + dataBytes));
                    fs.Seek(40, SeekOrigin.Begin);
                    bw.Write(dataBytes);
                }
                return filePath;
            }
            finally
            {
                if (pMixFmt != IntPtr.Zero) Marshal.FreeCoTaskMem(pMixFmt);
                if (capture != null) Marshal.ReleaseComObject(capture);
                if (client != null) Marshal.ReleaseComObject(client);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }

        public static bool TryPlayDataUrlAudio(string dataUrl)
        {
            if (string.IsNullOrEmpty(dataUrl)) return false;
            try
            {
                int comma = dataUrl.IndexOf(',');
                if (comma <= 0) return false;
                string head = dataUrl.Substring(0, comma).ToLowerInvariant();
                if (!head.Contains("audio/wav") && !head.Contains("audio/x-wav") && !head.Contains("audio/wave"))
                {
                    return false;
                }
                byte[] wavBytes = Convert.FromBase64String(dataUrl.Substring(comma + 1));
                using (var ms = new MemoryStream(wavBytes))
                using (var player = new SoundPlayer(ms))
                {
                    player.Play();
                }
                return true;
            }
            catch
            {
                return false;
            }
        }

        private static void ExecMci(string cmd)
        {
            var sb = new StringBuilder(256);
            int err = mciSendString(cmd, sb, sb.Capacity, IntPtr.Zero);
            if (err != 0)
            {
                var errTxt = new StringBuilder(256);
                mciGetErrorString(err, errTxt, errTxt.Capacity);
                throw new InvalidOperationException("MCI (" + cmd.Split(' ')[0] + "): " + errTxt);
            }
        }
    }
}
