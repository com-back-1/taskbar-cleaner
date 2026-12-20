using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

class IconGen
{
    static Bitmap RenderIcon(int size)
    {
        Bitmap bmp = new Bitmap(size, size, PixelFormat.Format32bppArgb);
        using (Graphics g = Graphics.FromImage(bmp))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.InterpolationMode = InterpolationMode.HighQualityBicubic;
            g.PixelOffsetMode = PixelOffsetMode.HighQuality;
            g.Clear(Color.Transparent);

            float pad = size * 0.06f;
            float rectSize = size - pad * 2;
            float radius = size * 0.24f;

            using (GraphicsPath path = RoundedRect(new RectangleF(pad, pad, rectSize, rectSize), radius))
            {
                using (LinearGradientBrush bg = new LinearGradientBrush(
                    new PointF(0, 0), new PointF(size, size),
                    Color.FromArgb(255, 59, 130, 246),   // Bright Blue
                    Color.FromArgb(255, 124, 58, 237)))  // Rich Violet
                {
                    g.FillPath(bg, path);
                }

                using (Pen borderPen = new Pen(Color.FromArgb(70, 255, 255, 255), Math.Max(1f, size * 0.025f)))
                {
                    g.DrawPath(borderPen, path);
                }
            }

            // Draw stylized bottom taskbar bar
            float barY = size * 0.74f;
            float barH = size * 0.10f;
            float barX = size * 0.20f;
            float barW = size * 0.60f;
            using (GraphicsPath barPath = RoundedRect(new RectangleF(barX, barY, barW, barH), barH * 0.5f))
            using (SolidBrush barBrush = new SolidBrush(Color.FromArgb(190, 255, 255, 255)))
            {
                g.FillPath(barBrush, barPath);
            }

            // Draw crisp white lightning bolt (instant clean symbol)
            PointF[] bolt = new PointF[]
            {
                new PointF(size * 0.56f, size * 0.17f),
                new PointF(size * 0.31f, size * 0.47f),
                new PointF(size * 0.48f, size * 0.47f),
                new PointF(size * 0.42f, size * 0.69f),
                new PointF(size * 0.69f, size * 0.39f),
                new PointF(size * 0.52f, size * 0.39f)
            };
            using (SolidBrush boltBrush = new SolidBrush(Color.White))
            {
                g.FillPolygon(boltBrush, bolt);
            }
        }
        return bmp;
    }

    static GraphicsPath RoundedRect(RectangleF bounds, float radius)
    {
        float d = radius * 2;
        GraphicsPath path = new GraphicsPath();
        path.AddArc(bounds.X, bounds.Y, d, d, 180, 90);
        path.AddArc(bounds.Right - d, bounds.Y, d, d, 270, 90);
        path.AddArc(bounds.Right - d, bounds.Bottom - d, d, d, 0, 90);
        path.AddArc(bounds.X, bounds.Bottom - d, d, d, 90, 90);
        path.CloseFigure();
        return path;
    }

    static void Main(string[] args)
    {
        string outPath = args.Length > 0 ? args[0] : "app.ico";
        int[] sizes = new int[] { 256, 64, 48, 32, 16 };
        byte[][] pngData = new byte[sizes.Length][];

        for (int i = 0; i < sizes.Length; i++)
        {
            using (Bitmap bmp = RenderIcon(sizes[i]))
            using (MemoryStream ms = new MemoryStream())
            {
                bmp.Save(ms, ImageFormat.Png);
                pngData[i] = ms.ToArray();
            }
        }

        using (FileStream fs = new FileStream(outPath, FileMode.Create, FileAccess.Write))
        using (BinaryWriter bw = new BinaryWriter(fs))
        {
            // ICONDIR header
            bw.Write((ushort)0);
            bw.Write((ushort)1); // Icon
            bw.Write((ushort)sizes.Length);

            int offset = 6 + (16 * sizes.Length);
            for (int i = 0; i < sizes.Length; i++)
            {
                int s = sizes[i];
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)(s >= 256 ? 0 : s));
                bw.Write((byte)0);
                bw.Write((byte)0);
                bw.Write((ushort)1);
                bw.Write((ushort)32);
                bw.Write(pngData[i].Length);
                bw.Write(offset);
                offset += pngData[i].Length;
            }

            for (int i = 0; i < sizes.Length; i++)
            {
                bw.Write(pngData[i]);
            }
        }
        Console.WriteLine("Generated icon: " + outPath);
    }
}
