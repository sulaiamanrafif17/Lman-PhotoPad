using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Collections.Generic;
using System.Windows.Forms;
using System.Web.Script.Serialization;
using System.Xml.Serialization;

class Taste
{
    public int Keep, Removed, Soft, Recommended, Offset;
    public bool Personal = true;
    public int Value
    {
        get
        {
            return Personal ? Recommended : Offset;
        }
    }

    public static int Floor(Reading r)
    {
        return r.Face < 0 ? 55 : r.FaceWidth < 110 ? 42 : 47;
    }

    public static Taste Train(IEnumerable<string> live, IEnumerable<string> trash, Dictionary<string, Reading> data, Dictionary<string, int> votes)
    {
        var gaps = new List<int>();
        var t = new Taste();
        var gone = new HashSet<string>(trash);
        foreach (string key in live.Concat(gone).Distinct())
        {
            Reading r;
            int vote;
            if (!data.TryGetValue(key, out r) || r.Unclear || r.Error != null || r.Preview || r.DetectorOff)
                continue;
            bool keep = votes.TryGetValue(key, out vote) ? vote > 0 : !gone.Contains(key);
            if (!keep)
            {
                t.Removed++;
                continue;
            }

            t.Keep++;
            int gap = Floor(r) - r.Focus;
            if (gap > 0)
            {
                t.Soft++;
                if (r.Motion == 0 && !r.Shake && r.Overall >= 35)
                    gaps.Add(gap);
            }
        }

        if (t.Keep < 30 || t.Removed < 15)
            return null;
        gaps.Sort();
        if (gaps.Count >= 10 && gaps.Count * 10 >= t.Keep)
            t.Recommended = Math.Min(7, gaps[(gaps.Count - 1) / 2]);
        return t;
    }

    public void Save(string dir)
    {
        Directory.CreateDirectory(dir);
        string path = Path.Combine(dir, "taste38.json"), temp = path + "." + Guid.NewGuid().ToString("N");
        File.WriteAllText(temp, new JavaScriptSerializer().Serialize(this));
        if (File.Exists(path))
            File.Replace(temp, path, path + ".bak");
        else
            File.Move(temp, path);
    }

    public static Taste Load(Album a, Dictionary<string, Reading> data, Dictionary<string, int> votes)
    {
        var dir = Path.GetDirectoryName(a.db);
        var path = Path.Combine(dir, "taste38.json");
        try
        {
            if (File.Exists(path))
            {
                var t = new JavaScriptSerializer().Deserialize<Taste>(File.ReadAllText(path));
                if (t == null || t.Offset < -10 || t.Offset > 10 || t.Recommended < 0 || t.Recommended > 7)
                    throw new InvalidDataException();
                return t;
            }

            string folder = Path.Combine(dir, "Final", Path.GetFileNameWithoutExtension(a.db));
            if (Directory.Exists(folder))
            {
                foreach (var f in new DirectoryInfo(folder).GetDirectories().Where(d => !d.Name.EndsWith(".partial")).OrderByDescending(d => d.Name))
                {
                    string summary = Path.Combine(f.FullName, "ringkasan.txt");
                    if (!File.Exists(summary) || !File.ReadAllText(summary).Contains("Nama, ukuran dan waktu modifikasi cocok."))
                        continue;
                    LogBook log;
                    using (var fs = File.OpenRead(Path.Combine(f.FullName, "sesi.xml")))
                        log = (LogBook)new XmlSerializer(typeof(LogBook)).Deserialize(fs);
                    if (log.pending != null || !String.Equals(log.folder, a.root, StringComparison.OrdinalIgnoreCase))
                        continue;
                    var removed = new HashSet<string>(log.undo.Select(s => s.Key));
                    var kept = new HashSet<string>(log.viewed.Where(k => !removed.Contains(k)));
                    if (!kept.SetEquals(a.live.Select(s => s.Key)) || !removed.SetEquals(a.deleted.Select(s => s.Key)))
                        continue;
                    var t = Train(kept, removed, data, votes);
                    if (t != null)
                    {
                        t.Save(dir);
                        Audit.Log("taste_init", 0, t.Keep, t.Soft);
                        return t;
                    }

                    break;
                }
            }
        }
        catch (Exception e)
        {
            Audit.Log("taste_error", 0, 0, 0, e);
        }

        return new Taste();
    }
}

partial class PhotoPad
{
    void Preferences()
    {
        if (scan == null || finishing || confirm != null)
            return;
        ResetPad();
        using (var d = new Form())
        {
            d.Text = "PhotoPad   /   Selera & audit";
            d.StartPosition = FormStartPosition.CenterParent;
            d.BackColor = panel;
            d.ForeColor = Color.White;
            d.FormBorderStyle = FormBorderStyle.FixedDialog;
            d.MinimizeBox = d.MaximizeBox = false;
            d.AutoScaleMode = AutoScaleMode.None;
            double sc = Math.Max(.85, Math.Min(2, Math.Min(Screen.FromControl(this).WorkingArea.Height / 670.0, Screen.FromControl(this).WorkingArea.Width / 840.0)));
            Func<int, int> px = n => (int)(n * sc);
            d.ClientSize = new Size(px(652), px(519));
            d.Font = new Font("Segoe UI", px(16), GraphicsUnit.Pixel);
            Action<Control, int, int, int, int> put = (c, x, y, w, h) =>
            {
                c.Bounds = new Rectangle(px(x), px(y), px(w), px(h));
                d.Controls.Add(c);
            };
            Func<string, int, int, Label> label = (s, y, h) =>
            {
                var l = new Label
                {
                    Text = s,
                    TextAlign = ContentAlignment.MiddleLeft
                };
                put(l, 24, y, 604, h);
                return l;
            };
            var heading = label("Toleransi fokus  /  Konser", 12, 38);
            heading.ForeColor = mint;
            heading.Font = new Font("Segoe UI", px(21), FontStyle.Bold, GraphicsUnit.Pixel);
            var desc = label("", 52, 58);
            var auto = new CheckBox
            {
                Text = "Pakai profil pribadi",
                Checked = scan.taste.Personal
            };
            put(auto, 24, 115, 255, 34);
            var learn = new Button
            {
                Text = "Pelajari sesi ini",
                FlatStyle = FlatStyle.Flat
            };
            put(learn, 420, 112, 205, 37);
            var range = new TrackBar
            {
                Minimum = -10,
                Maximum = 10,
                Value = scan.taste.Offset,
                TickFrequency = 2,
                AutoSize = false
            };
            put(range, 21, 160, 610, 42);
            var hint = label("", 199, 32);
            label("Fokus sedikit lunak bisa lolos. Cek ekspresi dan gestur saat membandingkan. Keputusan manual tetap berlaku.", 235, 58);
            label("Audit sesi ini", 303, 31).ForeColor = mint;
            label(Audit.Summary(), 335, 55);
            put(new TextBox { ReadOnly = true, Text = Audit.Location, BackColor = bg, ForeColor = muted }, 24, 394, 604, 31);
            var cancel = new Button
            {
                Text = "Batal",
                FlatStyle = FlatStyle.Flat,
                DialogResult = DialogResult.Cancel
            };
            put(cancel, 24, 451, 147, 43);
            d.CancelButton = cancel;
            var apply = new Button
            {
                Text = "Terapkan",
                FlatStyle = FlatStyle.Flat,
                BackColor = Color.FromArgb(30, 102, 193)
            };
            put(apply, 456, 451, 170, 43);
            var model = scan.taste;
            Action refresh = () =>
            {
                desc.Text = model.Keep > 0 ? model.Keep + " dipertahankan, " + model.Removed + " disisihkan. Dari foto yang dipertahankan, " + model.Soft + " di bawah ambang fokus bawaan." : "Belum ada profil. Selesaikan kurasi dan pelajari sesi untuk menyesuaikan toleransi.";
                range.Enabled = !auto.Checked;
                int val = auto.Checked ? model.Recommended : range.Value;
                hint.Text = "Lebih ketat     /     " + val.ToString("+0;-0;0") + " poin  " + (val == 0 ? "(bawaan)" : "") + "     /     Lebih toleran";
                if (auto.Checked)
                    range.Value = val;
            };
            range.Scroll += (s, e) => refresh();
            auto.CheckedChanged += (s, e) => refresh();
            refresh();
            learn.Click += (s, e) =>
            {
                var t = Taste.Train(album.live.Select(x => x.Key), album.deleted.Select(x => x.Key), scan.data, scan.votes);
                if (t == null || album.log.pending != null || album.live.Any(x => !album.seen.Contains(x.Key) || !scan.data.ContainsKey(x.Key)))
                {
                    MessageBox.Show(d, "Tinjau dan pindai semua foto terlebih dahulu. Perlu sedikitnya 30 foto disimpan dan 15 disisihkan dengan hasil analisis valid.");
                    return;
                }

                model = t;
                auto.Checked = true;
                refresh();
                desc.Text = "Profil baru   /   " + desc.Text;
            };
            apply.Click += (s, e) =>
            {
                try
                {
                    var next = new Taste
                    {
                        Keep = model.Keep,
                        Removed = model.Removed,
                        Soft = model.Soft,
                        Recommended = model.Recommended,
                        Personal = auto.Checked,
                        Offset = range.Value
                    };
                    next.Save(store);
                    scan.taste = next;
                    scan.Build();
                    Audit.Log("taste_saved", 0, next.Value, next.Keep);
                    d.DialogResult = DialogResult.OK;
                }
                catch (Exception ex)
                {
                    Audit.Log("taste_error", 0, 0, 0, ex);
                    MessageBox.Show(d, ex.Message);
                }
            };
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                reviewPage = 0;
                if (filter >= 0 && filter < 4 && !bin && pin == null)
                {
                    Align();
                    ShowShot();
                }

                Invalidate();
                Notice("Toleransi fokus tersimpan.");
            }
        }

        ResetPad();
    }
}
