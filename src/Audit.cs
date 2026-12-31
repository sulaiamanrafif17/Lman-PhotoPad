using System;
using System.IO;
using System.Text;
using System.Diagnostics;
using System.Collections.Generic;
using System.Threading;
using System.Linq;

static class Audit
{
    static readonly object gate = new object (), writing = new object ();
    static Queue<string> events = new Queue<string>();
    static bool active;
    static string path, session = Guid.NewGuid().ToString("N").Substring(0, 8);
    static Stopwatch clock = Stopwatch.StartNew();
    public static volatile bool fault;
    public static string Location
    {
        get
        {
            return path;
        }
    }

    public static void Start(string folder)
    {
        path = Path.Combine(folder, "audit38.tsv");
        Log("open");
    }

    // Event codes only. No exception messages, paths, filenames or image data.
    public static void Log(string code, long ms = 0, int n = 0, int other = 0, Exception ex = null)
    {
        if (path == null)
            return;
        string line = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ") + "\t" + session + "\t" + code + "\t" + ms + "\t" + n + "\t" + other + "\t" + (ex == null ? "-" : ex.GetType().Name + "/0x" + ex.HResult.ToString("X8"));
        lock (gate)
        {
            if (events.Count >= 1500)
            {
                fault = true;
                return;
            }

            events.Enqueue(line);
            if (active)
                return;
            active = true;
            ThreadPool.QueueUserWorkItem(_ =>
            {
                Thread.Sleep(200);
                Drain();
            });
        }
    }

    public static void Drain()
    {
        lock (writing)
        {
            string[] lines;
            lock (gate)
            {
                lines = events.ToArray();
                events.Clear();
                active = false;
            }

            if (lines.Length == 0)
                return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                if (File.Exists(path) && new FileInfo(path).Length > 2097152)
                {
                    string tmp = path + ".rolling";
                    File.WriteAllText(tmp, "");
                    File.Replace(tmp, path, path + ".previous");
                }

                using (var file = new FileStream(path, FileMode.Append, FileAccess.Write, FileShare.Read))
                using (var sw = new StreamWriter(file, new UTF8Encoding(false)))
                {
                    if (file.Length == 0)
                        sw.WriteLine("utc\tsession\tevent\tms\tcount_or_size\treused_or_trash\terror");
                    foreach (var line in lines)
                        sw.WriteLine(line);
                }
            }
            catch
            {
                fault = true;
            }
        }
    }

    public static void Stop()
    {
        Log("close", clock.ElapsedMilliseconds);
        Drain();
    }

    public static string Summary()
    {
        Drain();
        try
        {
            var rows = File.ReadLines(path).Select(x => x.Split('\t')).Where(x => x.Length == 7 && x[1] == session).ToList();
            var times = rows.Where(x => x[2] == "display").Select(x => long.Parse(x[3])).OrderBy(x => x).ToList();
            var errors = rows.Where(x => x[2].EndsWith("_error")).ToList();
            return (fault ? "Log tidak lengkap. " : "") + "Tampil " + times.Count + "   /   P95 " + (times.Count == 0 ? "-" : times[(int)Math.Ceiling(times.Count * .95) - 1] + " ms") + "   /   Stik putus " + rows.Count(x => x[2] == "pad_drop") + "   /   Galat " + errors.Count + (errors.Count > 0 ? "\r\nTerakhir   " + errors.Last()[2] + "   " + errors.Last()[6] : "");
        }
        catch
        {
            return "Log belum tersedia.";
        }
    }
}
