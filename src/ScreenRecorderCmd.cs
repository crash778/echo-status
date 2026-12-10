using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Captura de tela e gravador de video nativo em C# (AVI Motion-JPEG sem dependencias externas)
    /// para a versao CMD do EchoStatus, salvando em Videos\EchoStatus.
    /// </summary>
    public static class ScreenRecorderCmd
    {
        public static string OutputDirectory
        {
            get
            {
                string videos = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
                if (string.IsNullOrEmpty(videos))
                {
                    videos = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
                }
                return Path.Combine(videos, "EchoStatus");
            }
        }

        public static string CaptureScreenshotPng(string dirOverride = null)
        {
            string outDir = string.IsNullOrEmpty(dirOverride) ? OutputDirectory : dirOverride;
            Directory.CreateDirectory(outDir);
            string filePath = Path.Combine(outDir, string.Format("EchoStatus_Print_{0}.png", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")));

            Rectangle bounds = SystemInformation.VirtualScreen;
            if (bounds.Width <= 0 || bounds.Height <= 0)
            {
                bounds = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.Bounds : new Rectangle(0, 0, 1280, 720);
            }

            using (var bmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb))
            using (var g = Graphics.FromImage(bmp))
            {
                g.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                bmp.Save(filePath, ImageFormat.Png);
            }
            return filePath;
        }

        public static string RecordScreenToAvi(
            int fps,
            CancellationToken stopToken,
            out int frameCount,
            string dirOverride = null)
        {
            frameCount = 0;
            fps = Math.Max(4, Math.Min(20, fps));
            string outDir = string.IsNullOrEmpty(dirOverride) ? OutputDirectory : dirOverride;
            Directory.CreateDirectory(outDir);
            string filePath = Path.Combine(outDir, string.Format("EchoStatus_Rec_{0}.avi", DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss")));

            Rectangle bounds = Screen.PrimaryScreen != null ? Screen.PrimaryScreen.Bounds : new Rectangle(0, 0, 1280, 720);
            int width = Math.Max(320, bounds.Width);
            int height = Math.Max(240, bounds.Height);
            // Escala maxima 1280px de largura no CMD MJPEG para gravacao fluida com baixo uso de CPU/disco
            int targetW = width > 1280 ? 1280 : width;
            int targetH = (int)Math.Round(height * ((double)targetW / width));
            if ((targetW & 1) != 0) targetW--;
            if ((targetH & 1) != 0) targetH--;

            ImageCodecInfo jpegCodec = FindJpegCodec();
            var encParams = new EncoderParameters(1);
            encParams.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, 75L);

            var chunkOffsets = new List<uint>();
            var chunkSizes = new List<uint>();
            uint maxChunkSize = 0;

            using (var fs = new FileStream(filePath, FileMode.Create, FileAccess.ReadWrite, FileShare.Read))
            using (var bw = new BinaryWriter(fs, Encoding.ASCII))
            using (var captureBmp = new Bitmap(bounds.Width, bounds.Height, PixelFormat.Format24bppRgb))
            using (var scaledBmp = new Bitmap(targetW, targetH, PixelFormat.Format24bppRgb))
            using (var capG = Graphics.FromImage(captureBmp))
            using (var sclG = Graphics.FromImage(scaledBmp))
            {
                sclG.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.Bilinear;

                // Reserva espaco para o header RIFF AVI + strh/strf + hdrl
                long posRiffSize = 4;
                WriteFourCc(bw, "RIFF");
                bw.Write((uint)0);
                WriteFourCc(bw, "AVI ");

                WriteFourCc(bw, "LIST");
                long posHdrlSize = fs.Position;
                bw.Write((uint)0);
                long startHdrl = fs.Position;
                WriteFourCc(bw, "hdrl");

                // avih (MainAVIHeader = 56 bytes)
                WriteFourCc(bw, "avih");
                bw.Write((uint)56);
                long posAvih = fs.Position;
                bw.Write(new byte[56]);

                // strl
                WriteFourCc(bw, "LIST");
                long posStrlSize = fs.Position;
                bw.Write((uint)0);
                long startStrl = fs.Position;
                WriteFourCc(bw, "strl");

                // strh (AVIStreamHeader = 56 bytes)
                WriteFourCc(bw, "strh");
                bw.Write((uint)56);
                long posStrh = fs.Position;
                bw.Write(new byte[56]);

                // strf (BITMAPINFOHEADER = 40 bytes)
                WriteFourCc(bw, "strf");
                bw.Write((uint)40);
                bw.Write((uint)40);             // biSize
                bw.Write((int)targetW);         // biWidth
                bw.Write((int)targetH);         // biHeight
                bw.Write((ushort)1);            // biPlanes
                bw.Write((ushort)24);           // biBitCount
                WriteFourCc(bw, "MJPG");        // biCompression
                bw.Write((uint)(targetW * targetH * 3));
                bw.Write((int)0);
                bw.Write((int)0);
                bw.Write((uint)0);
                bw.Write((uint)0);

                long endStrl = fs.Position;
                PatchUint(fs, bw, posStrlSize, (uint)(endStrl - startStrl));
                long endHdrl = fs.Position;
                PatchUint(fs, bw, posHdrlSize, (uint)(endHdrl - startHdrl));

                // movi list
                WriteFourCc(bw, "LIST");
                long posMoviSize = fs.Position;
                bw.Write((uint)0);
                long startMovi = fs.Position;
                WriteFourCc(bw, "movi");

                int intervalMs = Math.Max(40, 1000 / fps);
                var sw = System.Diagnostics.Stopwatch.StartNew();
                long nextTickMs = 0;

                using (var frameMs = new MemoryStream(131072))
                {
                    while (!stopToken.IsCancellationRequested)
                    {
                        capG.CopyFromScreen(bounds.Location, Point.Empty, bounds.Size);
                        if (targetW == bounds.Width && targetH == bounds.Height)
                        {
                            frameMs.SetLength(0);
                            SaveJpeg(captureBmp, frameMs, jpegCodec, encParams);
                        }
                        else
                        {
                            sclG.DrawImage(captureBmp, 0, 0, targetW, targetH);
                            frameMs.SetLength(0);
                            SaveJpeg(scaledBmp, frameMs, jpegCodec, encParams);
                        }

                        byte[] jpg = frameMs.GetBuffer();
                        int jpgLen = (int)frameMs.Length;
                        uint relOffset = (uint)(fs.Position - startMovi);

                        WriteFourCc(bw, "00dc");
                        bw.Write((uint)jpgLen);
                        bw.Write(jpg, 0, jpgLen);
                        if ((jpgLen & 1) != 0) bw.Write((byte)0);

                        chunkOffsets.Add(relOffset);
                        chunkSizes.Add((uint)jpgLen);
                        if ((uint)jpgLen > maxChunkSize) maxChunkSize = (uint)jpgLen;
                        frameCount++;

                        nextTickMs += intervalMs;
                        long sleep = nextTickMs - sw.ElapsedMilliseconds;
                        if (sleep > 4)
                        {
                            Thread.Sleep((int)sleep);
                        }
                    }
                }

                sw.Stop();
                long endMovi = fs.Position;
                PatchUint(fs, bw, posMoviSize, (uint)(endMovi - startMovi));

                // Indice idx1 para busca rapida no player
                WriteFourCc(bw, "idx1");
                bw.Write((uint)(chunkOffsets.Count * 16));
                for (int i = 0; i < chunkOffsets.Count; i++)
                {
                    WriteFourCc(bw, "00dc");
                    bw.Write((uint)0x10); // AVIIF_KEYFRAME
                    bw.Write(chunkOffsets[i]);
                    bw.Write(chunkSizes[i]);
                }

                long fileEnd = fs.Position;
                PatchUint(fs, bw, posRiffSize, (uint)(fileEnd - 8));

                double actualSeconds = Math.Max(0.25, sw.Elapsed.TotalSeconds);
                double realFps = frameCount > 0 ? frameCount / actualSeconds : fps;
                uint usecPerFrame = (uint)Math.Max(10000, Math.Round(1000000.0 / realFps));
                uint fpsScaled = (uint)Math.Max(100, Math.Round(realFps * 100.0));

                // Preenche avih
                fs.Position = posAvih;
                bw.Write(usecPerFrame);
                bw.Write((uint)(maxChunkSize * realFps));
                bw.Write((uint)0);
                bw.Write((uint)0x10); // AVIF_HASINDEX
                bw.Write((uint)frameCount);
                bw.Write((uint)0);
                bw.Write((uint)1); // streams
                bw.Write(maxChunkSize);
                bw.Write((uint)targetW);
                bw.Write((uint)targetH);
                bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0); bw.Write((uint)0);

                // Preenche strh
                fs.Position = posStrh;
                WriteFourCc(bw, "vids");
                WriteFourCc(bw, "MJPG");
                bw.Write((uint)0);
                bw.Write((ushort)0);
                bw.Write((ushort)0);
                bw.Write((uint)0);
                bw.Write((uint)100);          // dwScale
                bw.Write(fpsScaled);          // dwRate
                bw.Write((uint)0);
                bw.Write((uint)frameCount);
                bw.Write(maxChunkSize);
                bw.Write((uint)0);
                bw.Write((uint)0);
                bw.Write((short)0); bw.Write((short)0);
                bw.Write((short)targetW); bw.Write((short)targetH);
            }

            return filePath;
        }

        private static void WriteFourCc(BinaryWriter bw, string code)
        {
            byte[] b = Encoding.ASCII.GetBytes(code);
            bw.Write(b, 0, 4);
        }

        private static void PatchUint(FileStream fs, BinaryWriter bw, long pos, uint val)
        {
            long prev = fs.Position;
            fs.Position = pos;
            bw.Write(val);
            fs.Position = prev;
        }

        private static ImageCodecInfo FindJpegCodec()
        {
            foreach (ImageCodecInfo codec in ImageCodecInfo.GetImageEncoders())
            {
                if (codec.FormatID == ImageFormat.Jpeg.Guid) return codec;
            }
            return null;
        }

        private static void SaveJpeg(Bitmap bmp, Stream target, ImageCodecInfo codec, EncoderParameters encParams)
        {
            if (codec != null)
            {
                bmp.Save(target, codec, encParams);
            }
            else
            {
                bmp.Save(target, ImageFormat.Jpeg);
            }
        }
    }
}
