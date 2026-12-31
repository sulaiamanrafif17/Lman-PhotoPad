using System;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;

class InputSettings : Form
{
    PadHub hub;
    ComboBox device, scale;
    ComboBox[] assign = new ComboBox[18];
    CheckBox flip, vibration;
    List<string> ids = new List<string>();
    Label status, guide;
    string chosen;
    Label[] hints = new Label[18];
    Button xbox, generic, wgp12, saveProfile;
    ComboBox profile;
    TextBox profileName;
    bool standardMode, loading;
    string group;
    static readonly string[] physical =
    {
        "RB",
        "LB",
        "A",
        "B",
        "X",
        "Y",
        "Back / View",
        "Start / Menu",
        "L3",
        "R3",
        "D-pad atas",
        "D-pad bawah",
        "D-pad kiri",
        "D-pad kanan",
        "RT",
        "LT"
    };
    const string Fantech = "Fantech WGP12 · 3.8";
    const string StandardLabel = "Standar · Xbox / WGP12";
    Timer timer = new Timer();
    int available, axisCount;
    Label Caption(string s, int x, int y, int w, int h)
    {
        var a = new Label
        {
            Text = s,
            Bounds = new Rectangle(x, y, w, h),
            TextAlign = ContentAlignment.MiddleLeft,
            AutoEllipsis = true
        };
        Controls.Add(a);
        return a;
    }

    ComboBox Choose(int x, int y, int w)
    {
        var b = new ComboBox
        {
            DropDownStyle = ComboBoxStyle.DropDownList,
            Bounds = new Rectangle(x, y, w, 32),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(45, 50, 60),
            ForeColor = Color.White
        };
        Controls.Add(b);
        return b;
    }

    Button Press(string name, int x, int y, int w, Action action)
    {
        var b = new Button
        {
            Text = name,
            Bounds = new Rectangle(x, y, w, 40),
            FlatStyle = FlatStyle.Flat,
            BackColor = Color.FromArgb(39, 60, 87),
            ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (s, e) => action();
        Controls.Add(b);
        return b;
    }

    public InputSettings(PadHub h)
    {
        hub = h;
        AutoScaleMode = AutoScaleMode.None;
        Text = "PhotoPad   /   Gamepad & tampilan";
        BackColor = Color.FromArgb(23, 26, 31);
        ForeColor = Color.White;
        Font = new Font("Segoe UI", 16, GraphicsUnit.Pixel);
        StartPosition = FormStartPosition.CenterParent;
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        ClientSize = new Size(796, Math.Min(690, Screen.FromPoint(Cursor.Position).WorkingArea.Height - 58));
        AutoScroll = true;
        AutoScrollMinSize = new Size(748, 686);
        Caption("Sumber input", 24, 12, 340, 28);
        Caption("Ukuran tampilan", 535, 12, 210, 28);
        device = Choose(24, 46, 378);
        device.AccessibleName = "Sumber input";
        Press("Deteksi", 412, 40, 99, () => Reload());
        scale = Choose(535, 46, 218);
        scale.AccessibleName = "Ukuran tampilan";
        scale.Items.AddRange(new object[] { "Otomatis", "Ringkas", "Besar", "Ekstra besar" });
        if (hub.prefs.scale == 4)
            scale.Items.Add("Kustom  /  F3");
        scale.SelectedIndex = hub.prefs.scale;
        status = Caption("", 24, 83, 730, 35);
        status.ForeColor = Color.FromArgb(120, 193, 255);
        guide = Caption("Pilih profil", 24, 117, 310, 23);
        profile = Choose(24, 144, 308);
        profile.AccessibleName = "Profil input";
        Caption("Nama profil kustom", 349, 117, 220, 23);
        profileName = new TextBox
        {
            Bounds = new Rectangle(349, 144, 234, 32),
            MaxLength = 40,
            AccessibleName = "Nama profil kustom",
            BackColor = Color.FromArgb(45, 50, 60),
            ForeColor = Color.White,
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(profileName);
        saveProfile = Press("Simpan profil", 594, 136, 159, () => Commit(true));
        profile.SelectedIndexChanged += (sender, e) => LoadProfile();
        string[] standard =
        {
            "RB",
            "LB",
            "A",
            "B   (0,7 detik)",
            "X",
            "Y",
            "Back / View",
            "Start / Menu",
            "L3",
            "R3",
            "D-pad atas",
            "D-pad bawah",
            "D-pad kiri",
            "D-pad kanan",
            "RT",
            "LT",
            "Analog kanan X",
            "Analog kanan Y"
        };
        for (int i = 0; i < 18; i++)
        {
            int x = 24 + (i % 2) * 370, y = 183 + i / 2 * 42;
            Caption(i == 3 ? "B / Hapus 0,7 dtk" : i < 16 ? PadHub.names[i] : i == 16 ? "Pan horizontal" : "Pan vertikal", x, y, 155, 30);
            assign[i] = Choose(x + 158, y, 182);
            assign[i].SelectionChangeCommitted += (sender, e) => Edited();
            hints[i] = Caption("   " + standard[i], x + 158, y, 182, 31);
            hints[i].BackColor = Color.FromArgb(37, 44, 54);
            hints[i].ForeColor = Color.FromArgb(173, 212, 255);
        }

        flip = new CheckBox
        {
            Text = "Balik sumbu vertikal",
            Bounds = new Rectangle(24, 563, 195, 34)
        };
        Controls.Add(flip);
        flip.Click += (sender, e) => Edited();
        wgp12 = Press("Fantech WGP12", 232, 559, 165, () =>
        {
            profile.SelectedIndex = 1;
            LoadProfile();
        });
        xbox = Press("Xbox", 408, 559, 105, () =>
        {
            Edited();
            Fill(new PadMap());
        });
        generic = Press("Generic / PS", 523, 559, 192, () =>
        {
            Edited();
            Fill(PadMap.Generic());
        });
        CancelButton = Press("Batal", 473, 625, 121, () => Close());
        Press("Simpan", 604, 625, 147, () => Commit(false));
        vibration = new CheckBox
        {
            Text = "Getaran stik",
            Checked = hub.prefs.vibration,
            Bounds = new Rectangle(24, 625, 160, 40)
        };
        Controls.Add(vibration);
        var test = Press("Tes getaran", 197, 625, 155, () =>
        {
            if (!hub.Buzz(chosen, Pulse.Last, true))
                MessageBox.Show(this, "Getaran tidak tersedia. Coba XInput atau Windows Gamepad.");
        });
        test.Enabled = vibration.Checked;
        vibration.CheckedChanged += (s, e) =>
        {
            test.Enabled = vibration.Checked;
            hub.rumble.Stop();
        };
        Deactivate += (s, e) => hub.rumble.Stop();
        var room = Screen.FromPoint(Cursor.Position).WorkingArea;
        float factor = (float)Math.Min(1.85, Math.Min((room.Width - 60) / 796.0, (room.Height - 95) / 690.0));
        if (factor > 1.05f)
        {
            Scale(new SizeF(factor, factor));
            Font = new Font("Segoe UI", 16 * factor, GraphicsUnit.Pixel);
        }

        device.SelectedIndexChanged += (s, e) => ShowMap();
        Reload();
        timer.Interval = 100;
        timer.Tick += (s, e) =>
        {
            if (device.SelectedIndex == 0 && chosen != hub.AutoDevice)
            {
                ShowMap();
            }
            else if (available == 0 && hub.choices.ContainsKey(chosen))
            {
                ShowMap();
            }
            else
                Sample();
        };
        timer.Start();
        FormClosed += (s, e) => timer.Dispose();
    }

    void Reload()
    {
        hub.Discover();
        device.Items.Clear();
        ids.Clear();
        ids.Add("auto");
        device.Items.Add("Otomatis  ·  disarankan");
        foreach (var kv in hub.choices)
        {
            ids.Add(kv.Key);
            device.Items.Add(kv.Value);
        }

        if (!ids.Contains(hub.prefs.selected))
        {
            ids.Add(hub.prefs.selected);
            device.Items.Add("Perangkat tersimpan (offline)");
        }

        device.SelectedIndex = ids.IndexOf(hub.prefs.selected == "auto" ? "auto" : hub.ResolveDevice(hub.prefs.selected));
    }

    bool IsFantech
    {
        get
        {
            return standardMode || PadMap.IsWgp12(chosen, available);
        }
    }

    PadMap Preset()
    {
        return standardMode ? PadMap.Standard() : PadMap.DefaultFor(chosen, available);
    }

    void ShowMap()
    {
        if (device.SelectedIndex < 0)
            return;
        chosen = ids[device.SelectedIndex] == "auto" ? hub.AutoDevice : ids[device.SelectedIndex];
        var s = hub.ReadDevice(chosen, false);
        standardMode = s != null && s.raw == null;
        available = s == null ? 0 : standardMode ? 16 : s.raw.Length;
        axisCount = s != null && !standardMode ? s.axes.Length : 0;
        group = PadHub.Group(chosen, available, standardMode);
        loading = true;
        profile.Items.Clear();
        profileName.Clear();
        profile.Enabled = profileName.Enabled = saveProfile.Enabled = available > 0;
        wgp12.Visible = IsFantech;
        guide.Text = available == 0 ? "Stik belum terhubung" : standardMode ? "Profil input · standar" : "Profil input · Raw";
        profile.Items.Add("Kustom / aktif");
        profile.Items.Add(standardMode ? StandardLabel : IsFantech ? Fantech : "Generic / PS");
        var current = hub.ActiveMap(chosen, available, standardMode) ?? Preset();
        string activeName;
        hub.prefs.activeNames.TryGetValue(PadHub.MapKey(chosen, available), out activeName);
        int at = current.Same(Preset()) ? 1 : 0;
        foreach (var row in hub.prefs.Profiles(group).OrderBy(k => k.Key))
        {
            if (row.Value == null || !row.Value.Valid(available))
                continue;
            int n = profile.Items.Add(row.Key);
            if (current.Same(row.Value) && row.Key == activeName)
            {
                at = n;
                profileName.Text = row.Key;
            }
        }

        profile.SelectedIndex = at;
        loading = false;
        Fill(current);
        Sample();
    }

    void Edited()
    {
        if (loading)
            return;
        loading = true;
        profile.SelectedIndex = 0;
        loading = false;
    }

    void LoadProfile()
    {
        if (loading || profile.SelectedIndex < 0)
            return;
        var i = profile.SelectedIndex;
        profileName.Text = i > 1 ? profile.Text : "";
        var m = i == 0 ? (hub.ActiveMap(chosen, available, standardMode) ?? Preset()) : i == 1 ? Preset() : hub.prefs.Profiles(group)[profile.Text];
        Fill(m);
    }

    void Fill(PadMap m)
    {
        for (int i = 0; i < 18; i++)
        {
            var cb = assign[i];
            cb.Items.Clear();
            cb.Visible = available > 0 && (i < 16 || !standardMode);
            hints[i].Visible = !cb.Visible;
            cb.Items.Add(available == 0 ? "Otomatis" : "Nonaktif");
            int n = i < 16 ? available : axisCount;
            for (int j = 0; j < n; j++)
                cb.Items.Add(standardMode ? physical[j] : (i < 16 ? "Tombol " : "Sumbu ") + (j + 1));
            int v = i < 16 ? m.buttons[i] : i == 16 ? m.x : m.y;
            cb.SelectedIndex = v >= 0 && v < n ? v + 1 : 0;
        }

        flip.Visible = available > 0;
        generic.Visible = xbox.Visible = available > 0 && !standardMode;
        flip.Checked = m.flip;
    }

    void Sample()
    {
        var s = hub.ReadDevice(chosen, false);
        if (s == null)
        {
            status.Text = "Belum terhubung. Sambungkan stik, lalu klik Deteksi.";
            return;
        }

        var pressed = Enumerable.Range(0, s.raw == null ? 16 : s.raw.Length).Where(i => PadHub.Value(s, i) > 130).ToArray();
        string input = "siap";
        if (pressed.Length > 0)
        {
            var labels = Enumerable.Range(0, 16).Where(i => pressed.Contains(assign[i].SelectedIndex - 1)).Select(i => PadHub.names[i]);
            input = String.Join(", ", pressed.Select(i => s.raw == null ? physical[i] : (i + 1).ToString())) + "  →  " + String.Join(", ", labels);
        }

        status.Text = s.label + "   /   " + input + (s.raw == null ? "" : "    ·    " + string.Join(" ", s.axes.Take(6).Select((v, i) => (i + 1) + "=" + v.ToString("0.00"))));
    }

    void Commit(bool named)
    {
        if (device.SelectedIndex < 0)
            return;
        var saved = hub.prefs;
        var p = saved.Copy();
        if (available > 0)
        {
            var sample = hub.ReadDevice(chosen, false);
            if (sample == null || standardMode != (sample.raw == null) || (!standardMode && sample.raw.Length != available))
            {
                MessageBox.Show(this, "Gamepad berubah. Klik Deteksi sebelum menyimpan pemetaan.");
                return;
            }

            var m = new PadMap
            {
                x = assign[16].SelectedIndex - 1,
                y = assign[17].SelectedIndex - 1,
                flip = flip.Checked
            };
            for (int i = 0; i < 16; i++)
                m.buttons[i] = assign[i].SelectedIndex - 1;
            if (!m.Valid(available))
            {
                MessageBox.Show(this, "Gunakan satu tombol untuk satu aksi.");
                return;
            }

            string mapKey = PadHub.MapKey(chosen, available);
            p.activeNames.Remove(mapKey);
            if (named)
            {
                var name = profileName.Text.Trim();
                if (name.Length == 0 || new[]
                {
                    Fantech,
                    StandardLabel,
                    "Kustom / aktif",
                    "Generic / PS"
                }.Contains(name, StringComparer.OrdinalIgnoreCase))
                {
                    MessageBox.Show(this, "Isi nama profil kustom yang berbeda dari preset bawaan.");
                    profileName.Focus();
                    return;
                }

                var profiles = p.Profiles(group);
                var prior = profiles.Keys.FirstOrDefault(n => String.Equals(n, name, StringComparison.OrdinalIgnoreCase));
                if (prior != null && !m.Same(profiles[prior]) && MessageBox.Show(this, "Timpa profil " + prior + "?", "Simpan profil", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
                profiles[prior ?? name] = m;
                p.activeNames[mapKey] = prior ?? name;
            }
            else if (profile.SelectedIndex > 1 && m.Same(p.Profiles(group)[profile.Text]))
            {
                p.activeNames[mapKey] = profile.Text;
            }

            var prev = hub.ActiveMap(chosen, available, standardMode) ?? (standardMode ? PadMap.Standard() : null);
            int[] critical =
            {
                3,
                4,
                5,
                2
            };
            if (prev == null || critical.Any(i => m.buttons[i] != prev.buttons[i]))
            {
                string actions = String.Join(", ", critical.Where(i => m.buttons[i] >= 0).Select(i => PadHub.names[i] + " = " + (standardMode ? physical[m.buttons[i]] : (m.buttons[i] + 1).ToString())));
                if (actions.Length > 0 && MessageBox.Show(this, "Aktifkan tombol ini untuk mengubah file?\n\n" + actions + "\n\nPeriksa nomor tombol stik terlebih dahulu.", "Konfirmasi pemetaan", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    return;
            }

            p.maps[mapKey] = m;
        }

        p.vibration = vibration.Checked;
        p.selected = ids[device.SelectedIndex];
        p.scale = scale.SelectedIndex;
        p.layout = saved.layout.Copy();
        if (p.scale < 4)
            p.layout.ui = ViewPrefs.Presets[p.scale];
        try
        {
            hub.prefs = p;
            hub.Save();
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            hub.prefs = saved;
            MessageBox.Show(this, ex.Message);
        }
    }
}
