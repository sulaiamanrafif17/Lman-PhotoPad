using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Linq;
using System.Diagnostics;
using System.Collections.Generic;
using System.Windows.Media.Imaging;
using System.Windows.Media;
using System.Runtime.InteropServices;
using System.Threading;
using System.Threading.Tasks;

class Frame : IDisposable
{
    public string[] hashes;
    public long taken;
    public bool slow;
    public Bitmap image;
    public string meta = "", error;
    public int w, h;
    public int[] hist = new int[256];
    public long Bytes
    {
        get
        {
            return image == null ? 1024 : 4L * image.Width * image.Height;
        }
    }

    public void Dispose()
    {
        if (image != null)
            image.Dispose();
    }

    static object Tag(BitmapMetadata m, string key)
    {
        try
        {
            return m.GetQuery(key);
        }
        catch
        {
            return null;
        }
    }

    static string Ratio(object o, string unit)
    {
        if (!(o is ulong))
            return "";
        ulong n = (ulong)o;
        double d = n >> 32;
        if (d == 0)
            return "";
        double v = (uint)n / d;
        return unit == "s" && v > 0 && v < 1 ? "1/" + Math.Round(1 / v) + " s   " : unit == "f" ? "f/" + v.ToString("0.#") + "   " : v.ToString("0.#") + unit + "   ";
    }

    void Decode(Stream stream, int limit, string label)
    {
        var decoder = BitmapDecoder.Create(stream, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
        var f = decoder.Frames[0];
        int rot = 1;
        meta = label;
        try
        {
            var m = f.Metadata as BitmapMetadata;
            if (m != null)
            {
                string prefix = Tag(m, "/app1/ifd/{ushort=274}") != null || decoder is JpegBitmapDecoder ? "/app1/ifd/" : "/ifd/";
                rot = Convert.ToInt32(Tag(m, prefix + "{ushort=274}") ?? 1);
                string e = prefix + "exif/";
                var iso = Tag(m, e + "{ushort=34855}");
                DateTime dt;
                if (DateTime.TryParse(m.DateTaken, out dt))
                    taken = dt.Ticks;
                var exp = Tag(m, e + "{ushort=33434}");
                if (exp is ulong)
                {
                    ulong u = (ulong)exp;
                    if ((u >> 32) > 0)
                        slow = (double)(uint)u / (u >> 32) >= 1.0 / 100;
                }

                meta += (m.CameraModel ?? "") + "   " + Ratio(Tag(m, e + "{ushort=33434}"), "s") + Ratio(Tag(m, e + "{ushort=33437}"), "f") + Ratio(Tag(m, e + "{ushort=37386}"), " mm") + (iso == null ? "" : "ISO " + iso + "   ") + (m.DateTaken ?? "");
            }
        }
        catch
        {
        }

        int x = f.PixelWidth, y = f.PixelHeight;
        w = rot >= 5 ? y : x;
        h = rot >= 5 ? x : y;
        if (x < 1 || y < 1 || (long)x * y > 130000000)
            throw new IOException("Ukuran di luar batas.");
        BitmapSource src = f;
        if (limit > 0 && Math.Max(x, y) > limit)
        {
            double r = (double)limit / Math.Max(x, y);
            src = new TransformedBitmap(src, new ScaleTransform(r, r));
        }

        src = new FormatConvertedBitmap(src, PixelFormats.Bgra32, null, 0);
        var b = new Bitmap(src.PixelWidth, src.PixelHeight, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
        try
        {
            var data = b.LockBits(new Rectangle(0, 0, b.Width, b.Height), ImageLockMode.WriteOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            try
            {
                src.CopyPixels(System.Windows.Int32Rect.Empty, data.Scan0, data.Stride * data.Height, data.Stride);
            }
            finally
            {
                b.UnlockBits(data);
            }

            if (rot > 1 && rot <= 8)
                b.RotateFlip((RotateFlipType)new[] { 0, 0, 4, 2, 6, 5, 1, 7, 3 }[rot]);
            image = b;
        }
        catch
        {
            b.Dispose();
            throw;
        }
    }

    void Embedded(FileStream fs, int limit)
    {
        fs.Position = 0;
        byte[] bytes = new byte[(int)Math.Min(fs.Length, 96L * 1024 * 1024)];
        int read = 0;
        while (read < bytes.Length)
        {
            int n = fs.Read(bytes, read, bytes.Length - read);
            if (n == 0)
                break;
            read += n;
        }

        int best = 0, start = -1;
        for (int i = 0; i < read - 3; i++)
            if (bytes[i] == 255 && bytes[i + 1] == 216 && bytes[i + 2] == 255)
            {
                try
                {
                    using (var m = new MemoryStream(bytes, i, read - i, false))
                    {
                        var d = new JpegBitmapDecoder(m, BitmapCreateOptions.DelayCreation, BitmapCacheOption.None);
                        int size = d.Frames[0].PixelWidth * d.Frames[0].PixelHeight;
                        if (size > best)
                        {
                            best = size;
                            start = i;
                        }
                    }
                }
                catch
                {
                }

                if (best >= 24000000)
                    break;
            }

        if (start < 0)
            throw new IOException("RAW tanpa pratinjau JPEG. Perlu codec RAW.");
        using (var m = new MemoryStream(bytes, start, read - start, false))
            Decode(m, limit, "RAW / JPEG pratinjau   ");
    }

    // Only resolve an explicit installation. Never probe the current album or a relative path.
    internal static string FindFfmpeg(string configured, string search)
    {
        foreach (var part in new[]
        {
            configured
        }.Concat((search ?? "").Split(Path.PathSeparator)))
        {
            if (String.IsNullOrWhiteSpace(part))
                continue;
            try
            {
                string name = part.Trim().Trim('"');
                if (name.Length < 3 || name[1] != ':' || name[2] != '\\' || !Char.IsLetter(name[0]))
                    continue;
                string file = Path.GetFileName(name).Equals("ffmpeg.exe", StringComparison.OrdinalIgnoreCase) ? name : Path.Combine(name, "ffmpeg.exe");
                if (File.Exists(file))
                    return Path.GetFullPath(file);
            }
            catch (ArgumentException)
            {
            }
            catch (NotSupportedException)
            {
            }
            catch (IOException)
            {
            }
        }

        return null;
    }

    void FF(string path, int limit)
    {
        string exe = FindFfmpeg(Environment.GetEnvironmentVariable("PHOTOPAD_FFMPEG"), Environment.GetEnvironmentVariable("PATH"));
        if (exe == null)
            throw new IOException("Pasang codec Windows atau atur PHOTOPAD_FFMPEG ke ffmpeg.exe.");
        var psi = new ProcessStartInfo(exe, "-nostdin -v error -protocol_whitelist file -i \"" + path + "\" -frames:v 1 -f image2pipe -vcodec bmp pipe:1")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(exe)
        };
        using (var proc = Process.Start(psi))
        using (var ms = new MemoryStream())
        {
            try
            {
                var task = proc.StandardOutput.BaseStream.CopyToAsync(ms);
                if (!task.Wait(18000))
                    throw new IOException("Decoder melewati batas waktu.");
                ms.Position = 0;
                Decode(ms, limit, "FFmpeg   ");
            }
            finally
            {
                if (!proc.HasExited)
                    proc.Kill();
            }
        }
    }

    public static Frame Load(string path, int limit)
    {
        var r = new Frame();
        try
        {
            using (var f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
            {
                try
                {
                    r.Decode(f, limit, Album.Raw(path) ? "RAW / Windows   " : "");
                }
                catch
                {
                    if (Album.Raw(path))
                        r.Embedded(f, limit);
                    else if (new[]
                    {
                        ".heic",
                        ".heif",
                        ".webp"
                    }.Contains(Path.GetExtension(path).ToLowerInvariant()))
                        r.FF(path, limit);
                    else
                        throw;
                }
            }

            if (limit != 160)
                using (var mini = new Bitmap(r.image, 160, 100))
                    for (int i = 0; i < 160; i++)
                        for (int j = 0; j < 100; j++)
                        {
                            var c = mini.GetPixel(i, j);
                            r.hist[(54 * c.R + 183 * c.G + 19 * c.B) / 256]++;
                        }
        }
        catch (Exception ex)
        {
            r.Dispose();
            r.image = null;
            r.error = "Pratinjau gagal  /  " + ex.Message;
        }

        return r;
    }
}

class Job
{
    public string[] paths;
    public string key, path;
    public int limit;
}

class Pool : IDisposable
{
    public Dictionary<string, Frame> cache = new Dictionary<string, Frame>();
    public List<Job> wanted = new List<Job>();
    public long bytes;
    public const long Budget = 512L * 1024 * 1024;
    HashSet<string> busy = new HashSet<string>();
    bool closed;
    public Action changed;
    public void Update(List<Job> jobs)
    {
        wanted = jobs.GroupBy(j => j.key).Select(g => g.First()).ToList();
        Pump();
    }

    void Pump()
    {
        if (closed)
            return;
        foreach (var k in cache.Keys.Where(k => !wanted.Any(j => j.key == k)).ToArray())
            Drop(k);
        while (busy.Count < 2)
        {
            var item = wanted.FirstOrDefault(j => !cache.ContainsKey(j.key) && !busy.Contains(j.key));
            if (item == null)
                break;
            if (bytes > Budget - 20000000 && wanted.IndexOf(item) > 1)
                break;
            Fetch(item);
        }
    }

    void Drop(string k)
    {
        bytes -= cache[k].Bytes;
        cache[k].Dispose();
        cache.Remove(k);
    }

    readonly SynchronizationContext ui = new System.Windows.Forms.WindowsFormsSynchronizationContext();
    void Fetch(Job j)
    {
        busy.Add(j.key);
        var timer = System.Diagnostics.Stopwatch.StartNew();
        Task.Run(() =>
        {
            Frame value;
            try
            {
                if (j.paths == null)
                    value = Frame.Load(j.path, j.limit);
                else
                {
                    using (var f = new FileStream(j.path, FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete))
                    {
                        var hashes = new string[j.paths.Length];
                        hashes[0] = Piece.Digest(f);
                        for (int i = 1; i < hashes.Length; i++)
                            using (var raw = File.OpenRead(j.paths[i]))
                                hashes[i] = Piece.Digest(raw);
                        value = Frame.Load(j.path, j.limit);
                        value.hashes = hashes;
                    }
                }
            }
            catch (Exception e)
            {
                value = new Frame
                {
                    error = e.Message
                };
            }

            if (value.error != null || j.limit != 160)
                Audit.Log(value.error == null ? "preview" : "preview_error", timer.ElapsedMilliseconds, j.limit);
            try
            {
                ui.Post(_ => Accept(j, value), null);
            }
            catch (InvalidOperationException)
            {
                value.Dispose();
            }
        });
    }

    void Accept(Job j, Frame value)
    {
        busy.Remove(j.key);
        if (closed || !wanted.Any(x => x.key == j.key))
            value.Dispose();
        else
        {
            int rank = wanted.FindIndex(x => x.key == j.key);
            foreach (var other in wanted.Skip(rank + 1).Reverse())
                if (bytes + value.Bytes > Budget && cache.ContainsKey(other.key))
                    Drop(other.key);
            if (bytes + value.Bytes <= Budget)
            {
                cache[j.key] = value;
                bytes += value.Bytes;
            }
            else
            {
                value.Dispose();
                cache[j.key] = new Frame
                {
                    error = "Batas cache 512 MB. Kembali ke Fit."
                };
                bytes += 1024;
            }

            changed();
        }

        Pump();
    }

    public void Dispose()
    {
        closed = true;
        foreach (var v in cache.Values)
            v.Dispose();
        cache.Clear();
    }
}
