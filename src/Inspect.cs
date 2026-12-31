using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Security.Cryptography;
using System.Runtime.InteropServices;
using Windows.Graphics.Imaging;
using Windows.Media.FaceAnalysis;
using Windows.Storage.Streams;
using System.Threading;

// All measurements use a read-only preview. No face images or identities are stored.
public class Reading
{
    public string Key, Hash, Signature, Error;
    public double FaceX, FaceY;
    public int Subjects, DetailCount;
    public bool Refined;
    public int Visible
    {
        get
        {
            return Math.Max(DetailCount, FaceCount);
        }
    }

    public int Focus, Overall, Face, FaceWidth, FaceCount, Edges, Regions, Motion, Angle, Aspect;
    public bool Unclear, Shake, DetectorOff, Slow, Preview;
    public long Taken;
    public int Rank
    {
        get
        {
            return (Unclear ? -120 : 0) + Focus * 3 + Overall - (Shake ? 25 : Motion > 0 ? 12 : 0);
        }
    }

    public int Kind
    {
        get
        {
            return Shake ? 2 : Motion > 0 ? 1 : FaceWidth > 0 ? 3 : 0;
        }
    }
}

partial class Inspect
{
    public static int CountSubjects(IEnumerable<int> widths)
    {
        var sizes = widths.Where(n => n > 0).ToArray();
        if (sizes.Length == 0)
            return 0;
        double cutoff = sizes.Max() * .45;
        return sizes.Count(n => n >= cutoff);
    }

    [ThreadStatic]
    static FaceDetector detector;
    static Rectangle Locate(byte[] pixels, int w, int h, Reading r, List<Rectangle> boxes = null)
    {
        try
        {
            if (detector == null)
            {
                if (!FaceDetector.IsSupported)
                    throw new NotSupportedException();
                var make = FaceDetector.CreateAsync();
                int n = 0;
                while ((int)make.Status == 0)
                {
                    if (++n > 500)
                    {
                        make.Cancel();
                        throw new TimeoutException();
                    }

                    Thread.Sleep(5);
                }

                detector = make.GetResults();
            }

            using (var writer = new DataWriter())
            {
                writer.WriteBytes(pixels);
                using (var bmp = SoftwareBitmap.CreateCopyFromBuffer(writer.DetachBuffer(), BitmapPixelFormat.Gray8, w, h))
                {
                    var op = detector.DetectFacesAsync(bmp);
                    int waits = 0;
                    while ((int)op.Status == 0)
                    {
                        if (++waits > 1500)
                        {
                            op.Cancel();
                            throw new TimeoutException();
                        }

                        Thread.Sleep(2);
                    }

                    var found = op.GetResults();
                    r.FaceCount = found.Count;
                    r.Subjects = CountSubjects(found.Select(v => (int)v.FaceBox.Width));
                    double best = 0;
                    var box = Rectangle.Empty;
                    foreach (var face in found)
                    {
                        var f = face.FaceBox;
                        if (boxes != null)
                            boxes.Add(new Rectangle((int)f.X, (int)f.Y, (int)f.Width, (int)f.Height));
                        double weight = f.Width * (1 - .45 * Math.Abs((f.X + f.Width * .5) / w - .5));
                        if (weight > best)
                        {
                            best = weight;
                            box = new Rectangle((int)f.X, (int)f.Y, (int)f.Width, (int)f.Height);
                        }
                    }

                    r.FaceWidth = box.Width;
                    return box;
                }
            }
        }
        catch
        {
            detector = null;
            r.DetectorOff = true;
            return Rectangle.Empty;
        }
    }

    // Compare the strongest two-pixel transition to a wider neighbourhood.
    // Track edge widths by direction, instead of treating a vertical stage prop as shake.
    class Region
    {
        public int[] n = new int[4];
        double[] sum = new double[4];
        public int count;
        double total;
        public void Add(int k, double val)
        {
            sum[k] += val;
            n[k]++;
            total += val;
            count++;
        }

        public int Score
        {
            get
            {
                return count == 0 ? 0 : (int)Math.Min(100, Math.Max(0, 100 * (total / count - .25) / .59));
            }
        }

        public int Direction()
        {
            int best = -1;
            double gap = .20;
            for (int k = 0; k < 4; k++)
            {
                int j = (k + 2) % 4;
                if (Math.Min(n[k], n[j]) < 12)
                    continue;
                double a = sum[k] / n[k], b = sum[j] / n[j];
                if (a < .53 && b - a > gap)
                {
                    gap = b - a;
                    best = k;
                }
            }

            return best;
        }
    }

    public static Reading Run(string path, Shot s)
    {
        var r = new Reading
        {
            Key = s.Key,
            Face = -1
        };
        try
        {
            if (!s.parts[0].Matches(path))
                throw new IOException();
            using (var frame = Frame.Load(path, 1280))
            {
                var img = frame.image;
                if (img == null)
                    throw new IOException();
                r.Slow = frame.slow;
                r.Taken = frame.taken;
                r.Preview = frame.meta.Contains("pratinjau");
                int w = img.Width, h = img.Height;
                r.Aspect = (int)(1000.0 * w / h);
                if (Math.Min(w, h) < 40)
                {
                    r.Unclear = true;
                    return r;
                }

                var bits = img.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] raw = new byte[bits.Stride * h], p = new byte[w * h];
                try
                {
                    Marshal.Copy(bits.Scan0, raw, 0, raw.Length);
                }
                finally
                {
                    img.UnlockBits(bits);
                }

                long total = 0, sq = 0;
                int visible = 0;
                for (int i = 0; i < p.Length; i++)
                {
                    int j = i * 4, b = raw[j], g = raw[j + 1], red = raw[j + 2];
                    int v = (red + g * 2 + b + Math.Max(red, Math.Max(g, b)) * 4) / 8;
                    p[i] = (byte)v;
                    total += v;
                    sq += v * v;
                    if (v > 24 && v < 242)
                        visible++;
                }

                double mean = (double)total / p.Length;
                using (var small = new Bitmap(img, 16, 16))
                {
                    var sig = new byte[256];
                    for (int i = 0; i < 256; i++)
                    {
                        var c = small.GetPixel(i % 16, i / 16);
                        sig[i] = (byte)((c.R + 2 * c.G + c.B + 4 * Math.Max(c.R, Math.Max(c.G, c.B))) / 8);
                    }

                    r.Signature = Convert.ToBase64String(sig);
                }

                var face = Locate(p, w, h, r);
                if (face.Width > 0)
                {
                    r.FaceX = (face.X + face.Width * .5) / w;
                    r.FaceY = (face.Y + face.Height * .5) / h;
                }

                if (face.Width > 0)
                    face.Inflate(-face.Width / 10, -face.Height / 10);
                var mid = new Rectangle(w / 4, h / 6, w / 2, h * 2 / 3);
                var all = new Region();
                var center = new Region();
                var head = new Region();
                var blocks = Enumerable.Range(0, 16).Select(i => new Region()).ToArray();
                int[] offsets =
                {
                    1,
                    w + 1,
                    w,
                    w - 1
                };
                for (int y = 5; y < h - 5; y++)
                    for (int x = 5; x < w - 5; x++)
                    {
                        int i = y * w + x;
                        int dx = p[i + 1] - p[i - 1], dy = p[i + w] - p[i - w], ax = Math.Abs(dx), ay = Math.Abs(dy);
                        if (ax + ay < 7)
                            continue;
                        int k = ax > 2.414 * ay ? 0 : ay > 2.414 * ax ? 2 : dx * dy > 0 ? 1 : 3;
                        int step = offsets[k];
                        int a = Math.Abs(p[i + step] - p[i - step]);
                        if (a < Math.Abs(p[i] - p[i - 2 * step]) || a <= Math.Abs(p[i + 2 * step] - p[i]))
                            continue;
                        int d = Math.Abs(p[i + 4 * step] - p[i - 4 * step]);
                        if (d < 27 || d < a * .78)
                            continue;
                        double value = Math.Min(1, (double)a / d);
                        if ((k & 1) != 0)
                            value = Math.Pow(value, 1.28);
                        all.Add(k, value);
                        blocks[(y * 4 / h) * 4 + x * 4 / w].Add(k, value);
                        if (mid.Contains(x, y))
                            center.Add(k, value);
                        if (face.Contains(x, y))
                            head.Add(k, value);
                    }

                r.Edges = all.count;
                r.Overall = all.Score;
                bool reliable = face.Width >= 45 && head.count >= 32;
                if (reliable)
                    r.Face = head.Score;
                var target = reliable ? head : center;
                r.Focus = target.count >= 35 ? target.Score : all.Score;
                r.Regions = blocks.Count(z => z.count >= 40);
                int[] votes = new int[4];
                foreach (var z in blocks)
                {
                    int k = z.Direction();
                    if (k >= 0)
                        votes[k]++;
                }

                int axis = Array.IndexOf(votes, votes.Max());
                int focusDir = target.Direction();
                r.Shake = votes[axis] >= Math.Max(4, (r.Regions + 2) / 3) && all.Direction() == axis && r.Overall < 65;
                if (r.Shake)
                {
                    r.Motion = 2;
                    r.Angle = axis;
                }
                else if (focusDir >= 0 && target.count >= 70 && r.Focus < 66)
                {
                    r.Motion = 1;
                    r.Angle = focusDir;
                }

                r.Unclear = all.count < 120 || r.Regions < 2 || Math.Max(w, h) < 420 || sq / (double)p.Length - mean * mean < 95 || visible < p.Length * .045 || (!reliable && center.count < 48);
            }

            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 131072, FileOptions.SequentialScan))
            using (var sha = SHA256.Create())
                r.Hash = Convert.ToBase64String(sha.ComputeHash(fs));
            if (!s.parts[0].Matches(path))
                throw new IOException();
        }
        catch
        {
            r = new Reading
            {
                Key = s.Key,
                Unclear = true,
                Error = "File berubah atau gagal dibaca. Tekan F5 untuk mencoba lagi."
            };
        }

        return r;
    }
}
