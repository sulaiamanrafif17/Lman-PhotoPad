using System;
using System.Drawing;
using System.IO;
using System.Windows.Forms;

public class ViewPrefs
{
    public static readonly int[] Presets =
    {
        100,
        85,
        114,
        130
    };
    public int ui = 100, info = 100, chat = 100, column = 100, width = 100, height = 100, thumbW = 100, thumbH = 100;
    public ViewPrefs Copy()
    {
        return (ViewPrefs)MemberwiseClone();
    }

    static int Bound(int v, int min, int max)
    {
        return Math.Max(min, Math.Min(max, v));
    }

    public void Normalize()
    {
        ui = Bound(ui, 65, 150);
        info = Bound(info, 70, 180);
        chat = Bound(chat, 70, 170);
        column = Bound(column, 70, 155);
        width = Bound(width, 20, 100);
        height = Bound(height, 20, 100);
        thumbW = Bound(thumbW, 50, 175);
        thumbH = Bound(thumbH, 0, 180);
    }
}

class LayoutEditor : Form
{
    readonly ViewPrefs draft;
    readonly Action repaint;
    readonly Action commit;
    readonly NumericUpDown[] values = new NumericUpDown[8];
    readonly float factor;
    readonly Color ink = Color.FromArgb(229, 235, 245), accent = Color.FromArgb(127, 193, 255);
    int D(int n)
    {
        return (int)Math.Round(n * factor);
    }

    Rectangle R(int x, int y, int w, int h)
    {
        return new Rectangle(D(x), D(y), D(w), D(h));
    }

    Label Caption(string text, int x, int y, int w, int h, bool title = false)
    {
        var label = new Label
        {
            UseMnemonic = false,
            Text = text,
            TextAlign = ContentAlignment.MiddleLeft,
            Bounds = R(x, y, w, h),
            ForeColor = title ? accent : ink
        };
        if (title)
            label.Font = new Font("Segoe UI", D(15), FontStyle.Bold, GraphicsUnit.Pixel);
        Controls.Add(label);
        return label;
    }

    Button AddButton(string text, int x, int w, bool primary, Action click)
    {
        var b = new Button
        {
            Text = text,
            Bounds = R(x, 546, w, 39),
            FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(30, 99, 190) : Color.FromArgb(45, 51, 63),
            ForeColor = Color.White
        };
        b.FlatAppearance.BorderSize = 0;
        b.Click += (s, e) => click();
        Controls.Add(b);
        return b;
    }

    void Row(int i, string name, int y, int min, int max, int value, Action<int> update)
    {
        Caption(name, 18, y, 155, 34);
        var slider = new TrackBar
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            SmallChange = 1,
            LargeChange = 5,
            TickStyle = TickStyle.None,
            AutoSize = false,
            Bounds = R(171, y + 3, 188, 33),
            TabStop = false
        };
        var box = new NumericUpDown
        {
            Minimum = min,
            Maximum = max,
            Value = value,
            Bounds = R(366, y + 3, 68, 30),
            BackColor = Color.FromArgb(38, 45, 56),
            ForeColor = Color.White,
            TextAlign = HorizontalAlignment.Center,
            BorderStyle = BorderStyle.FixedSingle
        };
        Controls.Add(slider);
        Controls.Add(box);
        values[i] = box;
        Caption("%", 439, y, 22, 32);
        slider.ValueChanged += (s, e) =>
        {
            if (box.Value != slider.Value)
                box.Value = slider.Value;
        };
        box.ValueChanged += (s, e) =>
        {
            int n = (int)box.Value;
            slider.Value = n;
            update(n);
            repaint();
        };
    }

    public LayoutEditor(ViewPrefs p, Rectangle room, Action paint, Action save)
    {
        draft = p;
        repaint = paint;
        commit = save;
        factor = (float)Math.Max(.9, Math.Min(2.15, Math.Min((room.Height - 85) / 609.0, room.Width / 1460.0)));
        AutoScaleMode = AutoScaleMode.None;
        StartPosition = FormStartPosition.Manual;
        Text = "PhotoPad   /   Tata letak";
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        Font = new Font("Segoe UI", D(15), GraphicsUnit.Pixel);
        BackColor = Color.FromArgb(24, 28, 35);
        ForeColor = ink;
        ClientSize = new Size(D(466), Math.Min(D(604), room.Height - 66));
        AutoScroll = true;
        Location = new Point(room.X + Math.Max(0, Math.Min(D(14), room.Width - Width)), room.Y + Math.Max(0, (room.Height - Height) / 2));
        Caption("TAMPILAN", 18, 12, 425, 28, true);
        Row(0, "Skala UI", 45, 65, 150, p.ui, v => draft.ui = v);
        Row(1, "Info kamera & file", 86, 70, 180, p.info, v => draft.info = v);
        Row(2, "Teks ulasan", 127, 70, 170, p.chat, v => draft.chat = v);
        Row(3, "Lebar komentar", 168, 70, 155, p.column, v => draft.column = v);
        Caption("AREA FOTO", 18, 218, 430, 27, true);
        Row(4, "Lebar maksimal", 249, 20, 100, p.width, v => draft.width = v);
        Row(5, "Tinggi maksimal", 290, 20, 100, p.height, v => draft.height = v);
        Caption("Mode Fit menjaga rasio foto. F11 memakai seluruh layar.", 18, 327, 430, 42);
        Caption("THUMBNAIL", 18, 377, 423, 27, true);
        Row(6, "Lebar", 409, 50, 175, p.thumbW, v => draft.thumbW = v);
        Row(7, "Tinggi", 450, 0, 180, p.thumbH, v => draft.thumbH = v);
        Caption("Tinggi 0% menyembunyikan deretan thumbnail.", 18, 490, 430, 42);
        AddButton("Reset", 18, 101, false, ResetValues);
        CancelButton = AddButton("Batal", 218, 100, false, () =>
        {
            DialogResult = DialogResult.Cancel;
        });
        AcceptButton = AddButton("Simpan", 327, 121, true, SaveDraft);
    }

    void ResetValues()
    {
        foreach (var v in values)
            v.Value = 100;
    }

    void SaveDraft()
    {
        try
        {
            ValidateChildren();
            commit();
            DialogResult = DialogResult.OK;
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Tampilan belum tersimpan. " + ex.Message);
        }
    }
}

partial class PhotoPad
{
    ViewPrefs sizes
    {
        get
        {
            return hub.prefs.layout;
        }
    }

    void EditLayout()
    {
        if (confirm != null)
            return;
        ResetPad();
        if (full)
            ScreenMode();
        var prev = hub.prefs.layout;
        int preset = hub.prefs.scale;
        hub.prefs.layout = prev.Copy();
        bool ok = false;
        try
        {
            using (var dialog = new LayoutEditor(sizes, Screen.FromControl(this).WorkingArea, () =>
            {
                reviewPage = 0;
                Invalidate();
            }, () =>
            {
                int i = Array.IndexOf(ViewPrefs.Presets, sizes.ui);
                hub.prefs.scale = i < 0 ? 4 : i;
                hub.Save();
            }))
            {
                ok = dialog.ShowDialog(this) == DialogResult.OK;
            }
        }
        finally
        {
            if (!ok)
            {
                hub.prefs.layout = prev;
                hub.prefs.scale = preset;
            }

            ResetPad();
            Invalidate();
        }

        if (ok)
            Notice("Tata letak tersimpan");
    }

    string windowPath
    {
        get
        {
            return Path.Combine(store, "window32.txt");
        }
    }

    void RestoreWindowSize()
    {
        try
        {
            if (!File.Exists(windowPath))
                return;
            var parts = File.ReadAllText(windowPath).Split(',');
            var screen = Screen.FromPoint(Cursor.Position).WorkingArea;
            int w = Math.Min(screen.Width, Math.Max(MinimumSize.Width, int.Parse(parts[0])));
            int h = Math.Min(screen.Height, Math.Max(MinimumSize.Height, int.Parse(parts[1])));
            WindowState = FormWindowState.Normal;
            Size = new Size(w, h);
            if (parts[2] == "max")
                WindowState = FormWindowState.Maximized;
        }
        catch
        {
            WindowState = FormWindowState.Maximized;
        }
    }

    Size rememberedSize;
    bool wasMax = true;
    void CaptureWindow()
    {
        if (full || WindowState == FormWindowState.Minimized)
            return;
        wasMax = WindowState == FormWindowState.Maximized;
        if (!wasMax)
            rememberedSize = Size;
    }

    void RememberWindowSize()
    {
        try
        {
            Directory.CreateDirectory(store);
            File.WriteAllText(windowPath, rememberedSize.Width + "," + rememberedSize.Height + "," + (wasMax ? "max" : "normal"));
        }
        catch
        {
        }
    }
}
