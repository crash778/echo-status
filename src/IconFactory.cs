using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Runtime.InteropServices;

namespace DiscordLyricsStatus
{
    /// <summary>
    /// Desenha o icone personalizado combinando Discord (#5865F2) + Spotify (#1DB954)
    /// com ondas musicais brancas para bandeja do sistema e executavel.
    /// </summary>
    public static class IconFactory
    {
        [DllImport("user32.dll", SetLastError = true)]
        private static extern bool DestroyIcon(IntPtr hIcon);

        public static Bitmap RenderBadgeBitmap(int size)
        {
            var bmp = new Bitmap(size, size, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(bmp))
            {
                g.SmoothingMode = SmoothingMode.AntiAlias;
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                g.Clear(Color.Transparent);

                float pad = size * 0.06f;
                float boxSize = size - pad * 2f;
                float radius = size * 0.26f;

                using (var path = CreateRoundedRect(pad, pad, boxSize, boxSize, radius))
                using (var grad = new LinearGradientBrush(
                    new PointF(pad, pad),
                    new PointF(pad + boxSize, pad + boxSize),
                    Color.FromArgb(88, 101, 242),   // Discord Blurple
                    Color.FromArgb(29, 185, 84)))   // Spotify Green
                {
                    g.FillPath(grad, path);

                    // Borda sutil clara para destacar em temas escuros e claros da bandeja
                    using (var borderPen = new Pen(Color.FromArgb(75, 255, 255, 255), Math.Max(1f, size * 0.04f)))
                    {
                        g.DrawPath(borderPen, path);
                    }
                }

                // Desenha tres arcos estilizados estilo Spotify + nota musical / antena Discord
                float cx = size * 0.50f;
                float cy = size * 0.52f;
                float penW = Math.Max(1.4f, size * 0.105f);

                using (var wavePen = new Pen(Color.White, penW))
                {
                    wavePen.StartCap = LineCap.Round;
                    wavePen.EndCap = LineCap.Round;

                    // Arco superior (maior)
                    g.DrawArc(wavePen, cx - size * 0.28f, cy - size * 0.24f, size * 0.56f, size * 0.34f, 205, 130);
                    // Arco medio
                    g.DrawArc(wavePen, cx - size * 0.21f, cy - size * 0.09f, size * 0.42f, size * 0.26f, 205, 130);
                    // Arco inferior (menor)
                    g.DrawArc(wavePen, cx - size * 0.14f, cy + size * 0.05f, size * 0.28f, size * 0.18f, 205, 130);
                }

                // Dois olhinhos/pontos discretos no rodape remetendo ao emblema do Discord
                float dotR = Math.Max(1.1f, size * 0.065f);
                float dotY = size * 0.74f;
                using (var dotBrush = new SolidBrush(Color.FromArgb(245, 255, 255, 255)))
                {
                    g.FillEllipse(dotBrush, size * 0.34f - dotR, dotY - dotR, dotR * 2f, dotR * 2f);
                    g.FillEllipse(dotBrush, size * 0.66f - dotR, dotY - dotR, dotR * 2f, dotR * 2f);
                }
            }
            return bmp;
        }

        public static Icon CreateTrayIcon(int size)
        {
            using (var bmp = RenderBadgeBitmap(size))
            {
                IntPtr hIcon = bmp.GetHicon();
                try
                {
                    using (var temp = Icon.FromHandle(hIcon))
                    {
                        return (Icon)temp.Clone();
                    }
                }
                finally
                {
                    DestroyIcon(hIcon);
                }
            }
        }

        public static void WriteMultiSizeIco(string outputPath)
        {
            int[] sizes = new[] { 16, 32, 48, 64, 256 };
            var entries = new List<byte[]>();

            foreach (int sz in sizes)
            {
                entries.Add(sz >= 256 ? BuildPngIconEntry(sz) : BuildBmpIconEntry(sz));
            }

            string dir = Path.GetDirectoryName(outputPath);
            if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
            {
                Directory.CreateDirectory(dir);
            }

            using (var fs = new FileStream(outputPath, FileMode.Create, FileAccess.Write))
            using (var bw = new BinaryWriter(fs))
            {
                // ICONDIR header
                bw.Write((ushort)0);
                bw.Write((ushort)1);
                bw.Write((ushort)sizes.Length);

                int offset = 6 + sizes.Length * 16;
                for (int i = 0; i < sizes.Length; i++)
                {
                    byte dim = sizes[i] >= 256 ? (byte)0 : (byte)sizes[i];
                    bw.Write(dim);
                    bw.Write(dim);
                    bw.Write((byte)0);
                    bw.Write((byte)0);
                    bw.Write((ushort)1);
                    bw.Write((ushort)32);
                    bw.Write((uint)entries[i].Length);
                    bw.Write((uint)offset);
                    offset += entries[i].Length;
                }

                for (int i = 0; i < entries.Count; i++)
                {
                    bw.Write(entries[i]);
                }
            }
        }

        private static byte[] BuildPngIconEntry(int size)
        {
            using (var bmp = RenderBadgeBitmap(size))
            using (var ms = new MemoryStream())
            {
                bmp.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
                return ms.ToArray();
            }
        }

        private static byte[] BuildBmpIconEntry(int size)
        {
            using (var bmp = RenderBadgeBitmap(size))
            using (var ms = new MemoryStream())
            using (var bw = new BinaryWriter(ms))
            {
                int andStride = ((size + 31) / 32) * 4;
                int xorBytes = size * size * 4;
                int andBytes = andStride * size;

                // BITMAPINFOHEADER (40 bytes)
                bw.Write((uint)40);
                bw.Write((int)size);
                bw.Write((int)(size * 2)); // XOR + AND mask height
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write((uint)0);
                bw.Write((uint)(xorBytes + andBytes));
                bw.Write((int)0);
                bw.Write((int)0);
                bw.Write((uint)0);
                bw.Write((uint)0);

                // Pixel data bottom-up BGRA
                for (int y = size - 1; y >= 0; y--)
                {
                    for (int x = 0; x < size; x++)
                    {
                        Color c = bmp.GetPixel(x, y);
                        bw.Write(c.B);
                        bw.Write(c.G);
                        bw.Write(c.R);
                        bw.Write(c.A);
                    }
                }

                // AND mask (all 0s because 32bpp alpha handles transparency)
                byte[] mask = new byte[andBytes];
                bw.Write(mask);

                return ms.ToArray();
            }
        }

        private static GraphicsPath CreateRoundedRect(float x, float y, float w, float h, float r)
        {
            float d = r * 2f;
            var path = new GraphicsPath();
            path.AddArc(x, y, d, d, 180, 90);
            path.AddArc(x + w - d, y, d, d, 270, 90);
            path.AddArc(x + w - d, y + h - d, d, d, 0, 90);
            path.AddArc(x, y + h - d, d, d, 90, 90);
            path.CloseFigure();
            return path;
        }
    }
}
