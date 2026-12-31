using System;
using System.Linq;
using System.IO;
using System.Collections.Generic;
using System.Text;
using System.Web.Script.Serialization;
using System.Threading.Tasks;
using System.Diagnostics;

class Advice
{
    public int state;
    public bool duplicate;
    public string why, similar = "No close match yet", motion = "Pending", face = "Pending", focus = "Pending", preference;
    public Shot best, other;
    public int group;
    public string Title
    {
        get
        {
            return new[]
            {
                "Belum pasti",
                "Layak disimpan",
                "Perlu ditinjau",
                "Sebaiknya disisihkan"
            }[state];
        }
    }
}

class ConcertScan
{
    public Taste taste = new Taste();
    public readonly Dictionary<string, Reading> data = new Dictionary<string, Reading>();
    public readonly Dictionary<string, int> votes = new Dictionary<string, int>();
    public readonly Dictionary<string, Advice> info = new Dictionary<string, Advice>();
    public int[] totals = new int[4];
    public int done;
    public bool paused, disposed, cacheFault, busy;
    public DateTime next = DateTime.MinValue;
    public double average;
    public string warning = "";
    readonly string cache, prefs, root;
    readonly JavaScriptSerializer json = new JavaScriptSerializer();
    List<Shot> list;
    List<string> keys;
    int anchor, serial;
    Dictionary<string, byte[]> masks = new Dictionary<string, byte[]>();
    public ConcertScan(Album a)
    {
        root = a.root;
        cache = a.db + ".p0-v1";
        prefs = a.db + ".taste";
        try
        {
            if (File.Exists(cache))
                foreach (string line in File.ReadLines(cache))
                {
                    if (line.Length < 10 || line.Length > 8000)
                        continue;
                    try
                    {
                        var result = json.Deserialize<Reading>(line);
                        if (result != null && result.Error == null && result.Key != null && result.Hash != null && result.Signature != null && Convert.FromBase64String(result.Signature).Length == 256)
                            data[result.Key] = result;
                    }
                    catch
                    {
                    }
                }

            if (File.Exists(prefs))
                foreach (var pair in json.Deserialize<Dictionary<string, int>>(File.ReadAllText(prefs)))
                    if (Math.Abs(pair.Value) == 1)
                        votes[pair.Key] = pair.Value;
        }
        catch (Exception ex)
        {
            cacheFault = true;
            Audit.Log("cache_error", 0, 0, 0, ex);
        }

        taste = Taste.Load(a, data, votes);
        Set(a.live);
    }

    public void Set(List<Shot> live)
    {
        list = live.ToList();
        keys = list.Select(x => x.Key).ToList();
        Build();
    }

    public void Prioritize(int index)
    {
        anchor = Math.Max(0, Math.Min(list.Count - 1, index));
    }

    public void Mark(Shot s, int vote)
    {
        if (s == null)
            return;
        var changed = new Dictionary<string, int>(votes);
        string k = s.Key;
        if (changed.ContainsKey(k) && changed[k] == vote)
            changed.Remove(k);
        else
            changed[k] = vote;
        string tmp = prefs + ".tmp";
        File.WriteAllText(tmp, json.Serialize(changed));
        if (File.Exists(prefs))
            File.Replace(tmp, prefs, prefs + ".bak");
        else
            File.Move(tmp, prefs);
        votes.Clear();
        foreach (var pair in changed)
            votes.Add(pair.Key, pair.Value);
        Build();
    }

    public int Choice(Shot s)
    {
        int v;
        return s != null && votes.TryGetValue(s.Key, out v) ? v : 0;
    }

    public Advice Get(Shot s)
    {
        Advice a;
        if (s == null || !info.TryGetValue(s.Key, out a))
            return new Advice
            {
                why = paused ? "Pemindaian dijeda." : "Menunggu hasil pemindaian."
            };
        return a;
    }

    int Pick()
    {
        if (list.Count == 0)
            return -1;
        int start = Math.Min(anchor, list.Count - 1);
        for (int d = 0; d <= 6; d++)
        {
            int n = start + d;
            if (n < list.Count && !data.ContainsKey(keys[n]))
                return n;
            n = start - d;
            if (n >= 0 && !data.ContainsKey(keys[n]))
                return n;
        }

        for (int i = 0; i < list.Count; i++)
        {
            int n = (i + start) % list.Count;
            if (!data.ContainsKey(keys[n]))
                return n;
        }

        return -1;
    }

    readonly System.Threading.SynchronizationContext ui = new System.Windows.Forms.WindowsFormsSynchronizationContext();
    public void Step(Action update)
    {
        if (disposed || paused || busy || done == list.Count || DateTime.UtcNow < next)
            return;
        int slot = Pick();
        if (slot < 0)
            return;
        var shot = list[slot];
        busy = true;
        var timer = Stopwatch.StartNew();
        Task.Run(() => Inspect.Run(Path.Combine(root, shot.Name), shot)).ContinueWith(t =>
        {
            try
            {
                ui.Post(_ => Finish(t, timer, update), null);
            }
            catch (InvalidOperationException)
            {
            }
        });
    }

    void Finish(Task<Reading> task, Stopwatch timer, Action update)
    {
        try
        {
            var r = task.GetAwaiter().GetResult();
            if (disposed)
                return;
            if (r.Error == null && r.Hash != null)
            {
                try
                {
                    File.AppendAllText(cache, "\n" + json.Serialize(r) + "\n", Encoding.UTF8);
                }
                catch
                {
                    cacheFault = true;
                }
            }

            data[r.Key] = r;
            Build();
            serial++;
            Audit.Log(r.Error != null ? "scan_error" : "scan", timer.ElapsedMilliseconds);
            double ms = timer.Elapsed.TotalMilliseconds + 65;
            average = serial == 1 ? ms : .88 * average + .12 * ms;
        }
        catch (Exception e)
        {
            Audit.Log("scan_error", timer.ElapsedMilliseconds, 0, 0, e);
            paused = true;
            warning = e.Message;
        }
        finally
        {
            busy = false;
            next = DateTime.UtcNow.AddMilliseconds(65);
            if (!disposed)
                update();
        }
    }

    byte[] Mask(Reading a)
    {
        byte[] m;
        if (!masks.TryGetValue(a.Key, out m))
            masks[a.Key] = m = Convert.FromBase64String(a.Signature);
        return m;
    }

    Dictionary<Reading, Dictionary<Reading, bool>> pairs = new Dictionary<Reading, Dictionary<Reading, bool>>();
    bool Near(Reading a, Reading b)
    {
        Dictionary<Reading, bool> row;
        bool v;
        if (!pairs.TryGetValue(a, out row))
            pairs[a] = row = new Dictionary<Reading, bool>();
        if (!row.TryGetValue(b, out v))
            row[b] = v = Similar(a, b);
        return v;
    }

    bool Similar(Reading a, Reading b)
    {
        if (a.Hash == null || b.Hash == null || Math.Abs(a.Aspect - b.Aspect) > 20)
            return false;
        if (a.Hash == b.Hash)
            return true;
        if (a.Taken != 0 && b.Taken != 0 && Math.Abs(a.Taken - b.Taken) > TimeSpan.TicksPerSecond * 7)
            return false;
        var x = Mask(a);
        var y = Mask(b);
        double sx = 0, sy = 0, xx = 0, yy = 0, xy = 0, err = 0;
        for (int i = 0; i < 256; i++)
        {
            int u = x[i], v = y[i];
            sx += u;
            sy += v;
            xx += u * u;
            yy += v * v;
            xy += u * v;
            err += Math.Abs(u - v);
            if (err > 256 * 16)
                return false;
        }

        xx -= sx * sx / 256;
        yy -= sy * sy / 256;
        xy -= sx * sy / 256;
        return Math.Min(xx, yy) > 256 * 96 && xy > .929 * Math.Sqrt(xx * yy);
    }

    int[] tolerance = new int[4];
    void Learn()
    {
        var n = new int[4];
        var v = new int[4];
        foreach (var item in votes)
        {
            Reading r;
            if (data.TryGetValue(item.Key, out r) && !r.Unclear)
            {
                n[r.Kind]++;
                v[r.Kind] += item.Value;
            }
        }

        for (int i = 0; i < 4; i++)
            tolerance[i] = n[i] < 3 ? 0 : Math.Max(-9, Math.Min(9, v[i] * 2));
    }

    int Preference(string k)
    {
        int v;
        return votes.TryGetValue(k, out v) ? v : 0;
    }

    // Cluster against an anchor, never via a chain of increasingly dissimilar frames.
    public void Build()
    {
        Learn();
        done = 0;
        Array.Clear(totals, 0, 4);
        info.Clear();
        var hashes = new Dictionary<string, List<int>>();
        var clusters = new List<int>[list.Count];
        var measurements = new Reading[list.Count];
        for (int i = 0; i < list.Count; i++)
        {
            Reading r;
            if (!data.TryGetValue(keys[i], out r))
                continue;
            measurements[i] = r;
            done++;
            List<int> group = null;
            if (r.Hash != null && !hashes.TryGetValue(r.Hash, out group))
            {
                for (int j = i - 1; j >= 0 && j >= i - 10; j--)
                {
                    if (clusters[j] == null)
                        continue;
                    int first = clusters[j][0];
                    if (first != j)
                        continue;
                    if (Near(r, measurements[first]))
                    {
                        group = clusters[j];
                        break;
                    }
                }
            }

            if (group == null)
                group = new List<int>();
            group.Add(i);
            clusters[i] = group;
            if (r.Hash != null)
                hashes[r.Hash] = group;
        }

        for (int i = 0; i < list.Count; i++)
        {
            var group = clusters[i];
            if (group == null || group[0] != i)
                continue;
            bool portrait = group.Any(j => measurements[j].Face >= 0 && !measurements[j].Unclear && Preference(keys[j]) >= 0);
            var ranked = group.Where(j => !measurements[j].Unclear && Preference(keys[j]) >= 0).OrderByDescending(j => Preference(keys[j])).ThenByDescending(j => !portrait || measurements[j].Face >= 0).ThenByDescending(j => measurements[j].Rank + tolerance[measurements[j].Kind]).ToList();
            int best = ranked.Count == 0 ? -1 : ranked[0];
            var counts = new Dictionary<string, int>();
            foreach (int j in group)
            {
                var h = measurements[j].Hash;
                if (h != null)
                {
                    if (!counts.ContainsKey(h))
                        counts[h] = 0;
                    counts[h]++;
                }
            }

            foreach (int j in group)
            {
                var r = measurements[j];
                bool repeated = r.Hash != null && counts[r.Hash] > 1;
                bool paired = group.Count > 1 && best >= 0 && (j == best || Near(r, measurements[best]));
                var advice = Evaluate(r, paired ? measurements[best] : null, repeated && best != j);
                advice.group = group.Count;
                if (group.Count > 1)
                {
                    advice.similar = (repeated ? "Exact copy" : "Similar frames") + "  ·  " + group.Count + " shots";
                    if (paired)
                    {
                        advice.best = list[best];
                        advice.other = best != j ? list[best] : ranked.Count > 1 ? list[ranked[1]] : null;
                    }
                }

                int pref = Preference(keys[j]);
                if (pref != 0)
                {
                    advice.preference = pref == 1 ? "You chose Keep" : "You chose Pass";
                    if (pref == 1 && advice.state == 3)
                    {
                        advice.state = 2;
                    }
                }

                info[keys[j]] = advice;
                totals[advice.state]++;
            }
        }

        totals[0] += list.Count - done;
    }

    Advice Evaluate(Reading r, Reading best, bool duplicate)
    {
        var a = new Advice
        {
            duplicate = duplicate
        };
        int adjust = tolerance[r.Kind];
        // Small face crops are mostly skin and have fewer high-contrast edges than a stage.
        int floor = Taste.Floor(r);
        int focusAdjust = adjust + (r.Motion == 0 && !r.Shake && !r.Preview ? taste.Value : 0);
        if (r.Error != null)
        {
            a.why = "File tidak terbaca. Tekan F5 untuk mencoba lagi.";
            return a;
        }

        a.face = r.DetectorOff ? "Detector unavailable" : r.FaceCount == 0 ? "No face detected" : r.Face < 0 ? "Too small to assess" : (r.Face >= floor ? "Sharp" : r.Face >= 32 ? "Slightly soft" : "Low detail") + "  ·  " + r.FaceCount + (r.FaceCount == 1 ? " face" : " faces");
        string angle = new[]
        {
            "horizontal",
            "diagonal",
            "vertical",
            "diagonal"
        }[Math.Max(0, Math.Min(3, r.Angle))];
        a.motion = r.Shake ? "Possible camera shake · " + angle : r.Motion > 0 ? "Motion trail · " + angle : "No clear motion trail";
        a.focus = (r.Face >= 0 ? "Main face" : "Center") + "  ·  " + (r.Focus >= floor ? "sharp" : r.Focus >= 32 ? "slightly soft" : "soft");
        if (r.Unclear)
        {
            a.motion = "Not enough detail";
            a.why = "Detail belum cukup untuk menilai fokus.";
            a.focus = "Not enough detail";
            return a;
        }

        bool severe = r.Focus < 18 && r.Overall < 24 && r.Edges >= 500 && r.Regions >= 6 && r.FaceCount <= 1 && (r.FaceCount == 0 || r.Face >= 0) && !r.Preview;
        bool stronger = best != null && best != r && (r.Face < 0 || best.Face >= 0) && best.Focus >= 65 && best.Overall >= 53 && best.Rank > r.Rank + 120;
        bool soft = r.Focus + focusAdjust < floor || r.Overall + adjust < 35;
        if (duplicate)
        {
            a.state = 2;
            a.why = "File yang dianalisis identik dengan salinan lain.";
        }
        else if (severe && stronger && adjust <= 0)
        {
            a.state = 3;
            a.why = (r.Shake ? "Jejak gerak terlihat di seluruh foto. " : "Hampir seluruh foto tampak sangat buram. ") + "Ada foto serupa yang lebih tajam.";
        }
        else if (r.Motion > 0 && (r.Focus + adjust < 62 || r.Shake))
        {
            a.state = 2;
            a.why = r.Shake ? "Jejak gerak searah terlihat di beberapa bagian. Kamera mungkin bergoyang." : "Subjek mungkin bergerak saat foto diambil.";
            if (r.Slow)
                a.why += " Rana lambat bisa memperkuat efek ini.";
        }
        else if (soft)
        {
            a.state = 2;
            a.why = r.Face >= 0 ? (r.Focus < 32 ? "Detail wajah utama tampak buram." : "Wajah utama kurang tajam.") : "Detail di tengah foto kurang tajam.";
            if (r.Focus + focusAdjust >= floor)
                a.why = "Sebagian besar foto kurang tajam.";
            else if (r.Focus >= floor)
                a.why = "Fokus di bawah batas ketat pilihanmu.";
            else if (r.Overall > r.Focus + 18)
                a.why += " Bagian lain terlihat lebih tajam.";
            if (r.FaceCount > 0 && r.Face < 0)
                a.why += " Wajah terlalu kecil untuk dinilai.";
        }
        else if (r.FaceCount > 0 && r.Face < 0)
        {
            a.state = 2;
            a.why = "Wajah terlalu kecil untuk dinilai.";
        }
        else
        {
            a.state = 1;
            a.why = r.Focus < floor ? "Fokus sedikit lunak, masih dalam toleransimu. Perhatikan ekspresi dan gestur." : r.Face >= 0 ? "Wajah utama tampak tajam." : "Bagian tengah foto tampak tajam.";
        }

        return a;
    }
}
