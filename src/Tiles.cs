using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;

partial class Inspect
{
    public static int[] CountTiles(string path, Shot shot)
    {
        if (!shot.parts[0].Matches(path))
            return null;
        using (var f = Frame.Load(path, 3200))
        {
            var img = f.image;
            if (img == null)
                return null;
            var faces = new List<Rectangle>();
            const int step = 800, margin = 130;
            // Each face belongs to the tile containing its center. Overlap retains edge context.
            for (int y = 0; y < img.Height; y += step)
                for (int x = 0; x < img.Width; x += step)
                {
                    var rect = Rectangle.Intersect(new Rectangle(0, 0, img.Width, img.Height), new Rectangle(x - margin, y - margin, step + 2 * margin, step + 2 * margin));
                    int w = rect.Width, h = rect.Height;
                    if (w < 40 || h < 40)
                        continue;
                    var data = img.LockBits(rect, ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                    byte[] row = new byte[w * 4], pixels = new byte[w * h];
                    try
                    {
                        for (int i = 0; i < h; i++)
                        {
                            Marshal.Copy(IntPtr.Add(data.Scan0, i * data.Stride), row, 0, row.Length);
                            for (int j = 0; j < w; j++)
                            {
                                int n = j * 4;
                                pixels[i * w + j] = (byte)((row[n] + 2 * row[n + 1] + row[n + 2]) / 4);
                            }
                        }
                    }
                    finally
                    {
                        img.UnlockBits(data);
                    }

                    var found = new List<Rectangle>();
                    var reading = new Reading();
                    Locate(pixels, w, h, reading, found);
                    if (reading.DetectorOff)
                        return null;
                    foreach (var local in found)
                    {
                        var b = local;
                        b.Offset(rect.Location);
                        int cx = b.X + b.Width / 2, cy = b.Y + b.Height / 2;
                        if (cx < x || cy < y || cx >= x + step || cy >= y + step)
                            continue;
                        if (!faces.Any(other => Rectangle.Intersect(other, b).Width * Rectangle.Intersect(other, b).Height > .5 * Math.Min(other.Width * other.Height, b.Width * b.Height)))
                            faces.Add(b);
                    }
                }

            if (!shot.parts[0].Matches(path))
                return null;
            return new[]
            {
                faces.Count,
                CountSubjects(faces.Select(b => b.Width))
            };
        }
    }
}
