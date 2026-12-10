using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace DiscordLyricsStatus
{
    public sealed class AudioPulseSample
    {
        public bool Active { get; set; }
        public bool Silent { get; set; }
        public double Rms { get; set; }
        public double Beat { get; set; }
        public double Bass { get; set; }
        public double Mid { get; set; }
        public double Vocal { get; set; }
        public double Flux { get; set; }
    }

    /// <summary>
    /// Medidor leve sob demanda de energia sonora (4 bandas + batida) via WASAPI Loopback,
    /// sem gravar disco e desligando automaticamente apos 4s sem uso do Overlay de Musica.
    /// </summary>
    public static class AudioPulseMonitor
    {
        private const long IdleStopMs = 4000;
        private static readonly object _lock = new object();
        private static Thread _worker;
        private static volatile bool _running;
        private static long _lastTouchMs;
        private static AudioPulseSample _latest = new AudioPulseSample { Silent = true };

        public static AudioPulseSample OverrideForTests { get; set; }

        public static AudioPulseSample GetCurrentPulse()
        {
            if (OverrideForTests != null)
            {
                return OverrideForTests;
            }

            long nowMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
            lock (_lock)
            {
                Interlocked.Exchange(ref _lastTouchMs, nowMs);
                if (!_running)
                {
                    _running = true;
                    _worker = new Thread(CaptureLoop)
                    {
                        IsBackground = true,
                        Name = "EchoAudioPulse"
                    };
                    _worker.Start();
                }
                return new AudioPulseSample
                {
                    Active = _latest.Active,
                    Silent = _latest.Silent,
                    Rms = Math.Round(_latest.Rms, 3),
                    Beat = Math.Round(_latest.Beat, 3),
                    Bass = Math.Round(_latest.Bass, 3),
                    Mid = Math.Round(_latest.Mid, 3),
                    Vocal = Math.Round(_latest.Vocal, 3),
                    Flux = Math.Round(_latest.Flux, 3)
                };
            }
        }

        public static void ComputeBandsFromMono(
            float[] samples,
            int count,
            ref double prevRms,
            ref double smoothBass,
            ref double smoothMid,
            ref double smoothVocal,
            ref double smoothFlux,
            ref double smoothBeat)
        {
            if (samples == null || count <= 0)
            {
                smoothBass *= 0.80;
                smoothMid *= 0.80;
                smoothVocal *= 0.80;
                smoothFlux *= 0.72;
                smoothBeat *= 0.78;
                prevRms *= 0.80;
                return;
            }

            double lpLow = 0;
            double lpMid = 0;
            double sumSq = 0;
            double sumBass = 0;
            double sumMid = 0;
            double sumVocal = 0;
            double prevSample = 0;

            for (int i = 0; i < count; i++)
            {
                double x = samples[i];
                if (double.IsNaN(x) || double.IsInfinity(x)) x = 0;
                if (x > 1.0) x = 1.0;
                else if (x < -1.0) x = -1.0;

                sumSq += x * x;

                // Filtros IIR leves (sub-grave, medio, presenca vocal)
                lpLow += 0.045 * (x - lpLow);
                lpMid += 0.28 * (x - lpMid);
                double bandMid = lpMid - lpLow;
                double high = (x - lpMid) + 0.35 * (x - prevSample);
                prevSample = x;

                sumBass += lpLow * lpLow;
                sumMid += bandMid * bandMid;
                sumVocal += high * high;
            }

            double rms = Math.Sqrt(sumSq / count);
            double rawBass = Math.Sqrt(sumBass / count);
            double rawMid = Math.Sqrt(sumMid / count);
            double rawVocal = Math.Sqrt(sumVocal / count);

            double deltaRms = Math.Max(0, rms - prevRms);
            prevRms = rms;

            double nBass = Math.Min(1.0, rawBass * 5.2);
            double nMid = Math.Min(1.0, rawMid * 6.5);
            double nVocal = Math.Min(1.0, rawVocal * 7.5);
            double nFlux = Math.Min(1.0, deltaRms * 12.0);
            double targetBeat = Math.Min(1.0, nBass * 0.65 + nFlux * 0.75);

            smoothBass = smoothBass * 0.55 + nBass * 0.45;
            smoothMid = smoothMid * 0.55 + nMid * 0.45;
            smoothVocal = smoothVocal * 0.55 + nVocal * 0.45;
            smoothFlux = smoothFlux * 0.50 + nFlux * 0.50;
            smoothBeat = Math.Max(targetBeat, smoothBeat * 0.82);
        }

        private static void CaptureLoop()
        {
            AudioRecorderCmd.IMMDeviceEnumerator enumerator = null;
            AudioRecorderCmd.IMMDevice device = null;
            AudioRecorderCmd.IAudioClient client = null;
            AudioRecorderCmd.IAudioCaptureClient capture = null;
            IntPtr pMixFmt = IntPtr.Zero;

            try
            {
                enumerator = (AudioRecorderCmd.IMMDeviceEnumerator)new AudioRecorderCmd.MMDeviceEnumeratorCom();
                if (enumerator.GetDefaultAudioEndpoint(0, 1, out device) != 0 || device == null)
                {
                    return;
                }

                Guid iidClient = typeof(AudioRecorderCmd.IAudioClient).GUID;
                object clientObj;
                if (device.Activate(ref iidClient, 23, IntPtr.Zero, out clientObj) != 0)
                {
                    return;
                }
                client = clientObj as AudioRecorderCmd.IAudioClient;
                if (client == null || client.GetMixFormat(out pMixFmt) != 0 || pMixFmt == IntPtr.Zero)
                {
                    return;
                }

                ushort wFormatTag = (ushort)Marshal.ReadInt16(pMixFmt, 0);
                short nChannels = Marshal.ReadInt16(pMixFmt, 2);
                short nBlockAlign = Marshal.ReadInt16(pMixFmt, 12);
                short wBitsPerSample = Marshal.ReadInt16(pMixFmt, 14);
                bool isFloat = (wFormatTag == 3) || (wFormatTag == 0xFFFE && wBitsPerSample == 32);

                const int AUDCLNT_STREAMFLAGS_LOOPBACK = 0x00020000;
                if (client.Initialize(0, AUDCLNT_STREAMFLAGS_LOOPBACK, 10000000L, 0, pMixFmt, IntPtr.Zero) != 0)
                {
                    return;
                }

                Guid iidCap = typeof(AudioRecorderCmd.IAudioCaptureClient).GUID;
                object capObj;
                if (client.GetService(ref iidCap, out capObj) != 0)
                {
                    return;
                }
                capture = capObj as AudioRecorderCmd.IAudioCaptureClient;
                if (capture == null || client.Start() != 0)
                {
                    return;
                }

                byte[] rawBuf = new byte[32768];
                float[] monoBuf = new float[8192];
                double prevRms = 0, sBass = 0, sMid = 0, sVocal = 0, sFlux = 0, sBeat = 0;

                while (true)
                {
                    long idleMs = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds() - Interlocked.Read(ref _lastTouchMs);
                    if (idleMs > IdleStopMs) break;

                    int nextPacket = 0;
                    capture.GetNextPacketSize(out nextPacket);
                    if (nextPacket == 0)
                    {
                        Thread.Sleep(24);
                        continue;
                    }

                    bool anySilent = true;
                    while (nextPacket > 0)
                    {
                        IntPtr pData;
                        int framesRead, flags;
                        long devPos, qpcPos;
                        if (capture.GetBuffer(out pData, out framesRead, out flags, out devPos, out qpcPos) != 0)
                        {
                            break;
                        }

                        try
                        {
                            bool packetSilent = (flags & 2) != 0 || pData == IntPtr.Zero;
                            if (!packetSilent && framesRead > 0)
                            {
                                anySilent = false;
                                int inBytes = framesRead * Math.Max(1, (int)nBlockAlign);
                                if (inBytes > rawBuf.Length) rawBuf = new byte[inBytes];
                                if (framesRead > monoBuf.Length) monoBuf = new float[framesRead];
                                Marshal.Copy(pData, rawBuf, 0, inBytes);

                                int chCount = Math.Max(1, (int)nChannels);
                                if (isFloat)
                                {
                                    for (int f = 0; f < framesRead; f++)
                                    {
                                        double sum = 0;
                                        for (int c = 0; c < chCount; c++)
                                        {
                                            int idx = f * nBlockAlign + c * 4;
                                            if (idx + 4 <= inBytes) sum += BitConverter.ToSingle(rawBuf, idx);
                                        }
                                        monoBuf[f] = (float)(sum / chCount);
                                    }
                                    ComputeBandsFromMono(monoBuf, framesRead, ref prevRms, ref sBass, ref sMid, ref sVocal, ref sFlux, ref sBeat);
                                }
                                else if (wBitsPerSample == 16)
                                {
                                    for (int f = 0; f < framesRead; f++)
                                    {
                                        double sum = 0;
                                        for (int c = 0; c < chCount; c++)
                                        {
                                            int idx = f * nBlockAlign + c * 2;
                                            if (idx + 2 <= inBytes) sum += BitConverter.ToInt16(rawBuf, idx) / 32768.0;
                                        }
                                        monoBuf[f] = (float)(sum / chCount);
                                    }
                                    ComputeBandsFromMono(monoBuf, framesRead, ref prevRms, ref sBass, ref sMid, ref sVocal, ref sFlux, ref sBeat);
                                }
                            }
                        }
                        finally
                        {
                            capture.ReleaseBuffer(framesRead);
                        }
                        capture.GetNextPacketSize(out nextPacket);
                    }

                    if (anySilent)
                    {
                        ComputeBandsFromMono(null, 0, ref prevRms, ref sBass, ref sMid, ref sVocal, ref sFlux, ref sBeat);
                    }

                    lock (_lock)
                    {
                        _latest = new AudioPulseSample
                        {
                            Active = true,
                            Silent = anySilent && sBass < 0.01 && sMid < 0.01,
                            Rms = prevRms,
                            Beat = sBeat,
                            Bass = sBass,
                            Mid = sMid,
                            Vocal = sVocal,
                            Flux = sFlux
                        };
                    }
                    Thread.Sleep(24);
                }

                try { client.Stop(); } catch { }
            }
            catch
            {
                // Ignora falhas de dispositivo ausente/mudanca de endpoint
            }
            finally
            {
                lock (_lock)
                {
                    _running = false;
                    _latest = new AudioPulseSample { Active = false, Silent = true };
                }
                if (pMixFmt != IntPtr.Zero) Marshal.FreeCoTaskMem(pMixFmt);
                if (capture != null) Marshal.ReleaseComObject(capture);
                if (client != null) Marshal.ReleaseComObject(client);
                if (device != null) Marshal.ReleaseComObject(device);
                if (enumerator != null) Marshal.ReleaseComObject(enumerator);
            }
        }
    }
}
