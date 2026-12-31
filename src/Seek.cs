using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

partial class PhotoPad
{
    Rectangle seekRect;
    int seekIndex = -1, seekMouseX;
    void NudgeSeek(int delta)
    {
        seekIndex = Math.Max(0, Math.Min(items.Count - 1, seekIndex + delta));
        Invalidate();
    }

    int SeekX(int i)
    {
        return seekRect.Left + (int)Math.Round((seekRect.Width - 1) * (double)i / Math.Max(1, items.Count - 1));
    }

    int IndexAt(int x)
    {
        if (Math.Abs(x - (seekRect.Left + (seekRect.Width - 1) / 2.0)) <= Math.Max(1, U(2)))
            return items.Count / 2;
        if (x <= seekRect.Left + U(2))
            return 0;
        if (x >= seekRect.Right - 1 - U(2))
            return items.Count - 1;
        double ratio = (x - seekRect.Left) / (double)Math.Max(1, seekRect.Width - 1);
        return (int)Math.Round(Math.Max(0, Math.Min(1, ratio)) * Math.Max(0, items.Count - 1), MidpointRounding.AwayFromZero);
    }

    void DrawSeek(int w, int y, int col)
    {
        int x = w - col + U(10), length = col - U(28);
        string file = current == null ? "" : current.Name;
        string tag = current == null ? "" : (current.parts.Count > 1 ? "RAW  " : "") + (bin ? "" : scan.Choice(current) == 1 ? "[S]  " : scan.Choice(current) == -1 ? "[L]  " : "");
        string text = current == null ? (items.Count == 0 ? "0 / 0" : "Filter kosong") : (pos + 1) + " / " + items.Count + "    " + tag + file;
        var label = new Rectangle(x, y + U(1), length, U(23));
        bool tight = TextRenderer.MeasureText(g, text, actionFont).Width > length;
        Label(text, label.X, label.Y, label.Width, label.Height, paper, tight ? keyFont : actionFont, true);
        if (current != null)
            Target(label, "Ke nomor foto   " + text, GoNumber);
        if (items.Count == 0)
            return;
        var target = new Rectangle(x, y + U(26), length, U(29));
        int jumpWidth = U(53);
        var jump = new Rectangle(target.Right - jumpWidth, target.Y, jumpWidth, target.Height);
        Round(jump, Color.FromArgb(42, 54, 72));
        Label("Ke  G", jump.X, jump.Y, jump.Width, jump.Height, mint, keyFont, true);
        Target(jump, "Ke nomor foto  G", GoNumber);
        seekRect = new Rectangle(x + U(5), target.Y, length - jumpWidth - U(21), target.Height);
        int mid = seekRect.Top + seekRect.Height / 2;
        int sel = seekIndex >= 0 ? seekIndex : Math.Max(0, pos);
        int knob = SeekX(sel);
        int t = Math.Max(3, U(5));
        Round(new Rectangle(seekRect.Left, mid - t / 2, seekRect.Width, t), Color.FromArgb(71, 82, 98));
        if (knob - seekRect.Left >= t)
            Round(new Rectangle(seekRect.Left, mid - t / 2, knob - seekRect.Left, t), mint);
        for (int j = 1; j <= 3; j++)
            Box(new Rectangle(seekRect.Left + seekRect.Width * j / 4, mid - U(3), Math.Max(1, U(1)), U(6)), Color.FromArgb(148, 181, 218));
        var oldState = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        int r = U(seekIndex >= 0 ? 9 : 7);
        using (var brush = new SolidBrush(mint))
            g.FillEllipse(brush, knob - r, mid - r, 2 * r, 2 * r);
        g.FillEllipse(Brushes.White, knob - r / 2, mid - r / 2, r, r);
        g.Restore(oldState);
    }

    void SeekHint(int w)
    {
        if (album == null || seekIndex < 0 || seekIndex >= items.Count)
            return;
        string hint = (seekIndex + 1) + " / " + items.Count + "     " + items[seekIndex].Name + "     /     Roda mouse   \u00B11";
        int width = Math.Min(w - U(36), Math.Max(U(242), TextRenderer.MeasureText(g, hint, actionFont).Width + U(42)));
        var tip = new Rectangle(w - width - U(17), stage.Bottom - U(54), width, U(42));
        Round(tip, Color.FromArgb(31, 59, 91));
        Label(hint, tip.X, tip.Y, tip.Width, tip.Height, Color.White, actionFont, true);
    }

    void CancelSeek()
    {
        if (seekIndex < 0)
            return;
        seekIndex = -1;
        Capture = false;
        ResetPad();
        Invalidate();
    }

    void SeekTo(int i)
    {
        if (album == null || confirm != null || items.Count == 0)
            return;
        ResetPad();
        if (!bin)
            filter = -1;
        if (i >= 0 && i < items.Count && items[i] == pin)
            pin = null;
        Go(Math.Max(0, Math.Min(items.Count - 1, i)));
        Invalidate();
    }

    void SeekPoint(int direction)
    {
        if (album == null || items.Count == 0)
            return;
        SeekTo(direction < 0 ? 0 : direction > 0 ? items.Count - 1 : items.Count / 2);
    }

    void GoNumber()
    {
        if (album == null || confirm != null || items.Count == 0)
            return;
        ResetPad();
        int result = -1;
        using (var dialog = new Form())
        {
            dialog.AutoScaleMode = AutoScaleMode.None;
            dialog.Text = "PhotoPad   /   Ke nomor foto";
            dialog.BackColor = panel;
            dialog.ForeColor = Color.White;
            dialog.Font = new Font("Segoe UI", U(16), GraphicsUnit.Pixel);
            dialog.StartPosition = FormStartPosition.CenterParent;
            dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
            dialog.MaximizeBox = dialog.MinimizeBox = false;
            dialog.ClientSize = new Size(U(382), U(230));
            dialog.Controls.Add(new Label { Text = "Nomor foto   (1 - " + items.Count + ")", Bounds = new Rectangle(U(22), U(16), U(340), U(28)) });
            var num = new NumericUpDown
            {
                Minimum = 1,
                Maximum = items.Count,
                Value = pos + 1,
                Bounds = new Rectangle(U(22), U(50), U(337), U(40)),
                Font = new Font("Segoe UI", U(22), GraphicsUnit.Pixel),
                BackColor = bg,
                ForeColor = Color.White,
                TextAlign = HorizontalAlignment.Center
            };
            dialog.Controls.Add(num);
            dialog.Shown += (s, e) =>
            {
                num.Focus();
                num.Select(0, num.Text.Length);
            };
            Func<string, int, int, int, Button> button = (text, x, y, width) =>
            {
                var b = new Button
                {
                    Text = text,
                    Bounds = new Rectangle(U(x), U(y), U(width), U(37)),
                    BackColor = Color.FromArgb(45, 53, 64),
                    ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat
                };
                b.FlatAppearance.BorderSize = 0;
                dialog.Controls.Add(b);
                return b;
            };
            string[] names =
            {
                "Awal",
                "Tengah",
                "Akhir"
            };
            for (int j = 0; j < 3; j++)
            {
                int index = j == 0 ? 0 : j == 1 ? items.Count / 2 : items.Count - 1;
                button(names[j], 22 + 114 * j, 102, 108).Click += (s, e) =>
                {
                    result = index;
                    dialog.DialogResult = DialogResult.OK;
                };
            }

            var cancel = button("Batal", 129, 170, 110);
            cancel.DialogResult = DialogResult.Cancel;
            dialog.CancelButton = cancel;
            var go = button("Buka", 247, 170, 112);
            go.BackColor = Color.FromArgb(31, 100, 192);
            dialog.AcceptButton = go;
            go.Click += (s, e) =>
            {
                result = (int)num.Value - 1;
                dialog.DialogResult = DialogResult.OK;
            };
            if (dialog.ShowDialog(this) == DialogResult.OK && result >= 0)
                SeekTo(result);
        }

        ResetPad();
    }

    protected override void OnMouseCaptureChanged(EventArgs e)
    {
        base.OnMouseCaptureChanged(e);
        if (!Capture)
        {
            CancelSeek();
            ClearPress();
        }
    }
}
