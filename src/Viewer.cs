using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Linq;
using System.Windows.Forms;

partial class PhotoPad
{
    ConcertScan scan;
    int filter = -1;
    bool showPanel = true;
    readonly Color[] signals =
    {
        Color.FromArgb(154, 165, 182),
        Color.FromArgb(69, 161, 255),
        Color.FromArgb(255, 199, 76),
        Color.FromArgb(255, 86, 108)
    };
    readonly string[] categories =
    {
        "Belum pasti",
        "Simpan",
        "Tinjau",
        "Sisihkan"
    };
    void StartScan()
    {
        if (scan != null)
            scan.disposed = true;
        filter = -1;
        manual = false;
        scan = new ConcertScan(album);
        scan.Prioritize(pos);
    }

    void RefreshScan()
    {
        if (scan != null)
        {
            scan.Set(album.live);
            scan.Prioritize(pos);
        }
    }

    void Pause()
    {
        if (scan == null)
            return;
        scan.paused = !scan.paused;
        scan.warning = "";
        Invalidate();
    }

    void Info()
    {
        technical = false;
        reviewPage = 0;
        if (bin)
            details = !details;
        else if (!showPanel)
        {
            showPanel = true;
            expandReview = true;
        }
        else if (compactReview)
            expandReview = !expandReview;
        else
        {
            showPanel = false;
            expandReview = false;
        }

        Invalidate();
    }

    void Feedback(int vote)
    {
        if (current == null || bin || scan == null || confirm != null)
            return;
        try
        {
            scan.Mark(current, vote);
            int decision = scan.Choice(current);
            var before = current;
            Align();
            if (before != current)
                ShowShot();
            Notice(decision == 0 ? "Pilihan dibatalkan" : vote == 1 ? "Ditandai Simpan dan dilindungi." : "Ditandai Lewati. File tetap di tempatnya.");
        }
        catch (Exception ex)
        {
            Notice("Masukan tidak tersimpan. " + ex.Message);
        }
    }

    void SelectFilter(int n)
    {
        if (bin || scan == null)
            return;
        filter = filter == n ? -1 : n;
        pin = null;
        if (filter >= 0)
            manual = filter >= 4;
        if (pos < 0)
            pos = Math.Max(0, items.FindIndex(s => s.Name == album.log.current));
        Align();
        ShowShot();
        if (pos < 0)
            Notice("Tidak ada foto dalam filter ini.");
    }

    void Jump(int dir, bool problems)
    {
        if (bin || scan == null || items.Count < 1)
            return;
        if (pos < 0)
        {
            Notice("Filter kosong. Pilih Semua untuk menampilkan foto.");
            return;
        }

        for (int k = 1; k <= items.Count; k++)
        {
            int j = (pos + dir * k + items.Count) % items.Count;
            int st = scan.Get(items[j]).state;
            if (items[j] != pin && MatchesFilter(items[j], filter) && (!problems || st >= 2))
            {
                if (pos != j)
                    Go(j);
                else
                    Notice("Hanya foto ini yang sesuai.");
                return;
            }
        }

        Notice("Belum ada foto yang sesuai.");
    }

    void MoveBy(int delta)
    {
        if (filter >= 0 && !bin)
            Jump(delta, false);
        else
        {
            int i = pos + delta;
            if (pin != null && i >= 0 && i < items.Count && items[i] == pin)
                i += delta;
            Go(i);
        }
    }

    void Compare()
    {
        if (bin || current == null)
            return;
        if (pin != null)
        {
            pin = null;
            ShowShot();
            return;
        }

        if (items.Count < 2)
        {
            Notice("Perlu dua foto untuk membandingkan.");
            return;
        }

        var a = scan.Get(current);
        pin = a.other;
        bool adjacent = pin == null;
        if (adjacent)
            pin = items[pos + 1 < items.Count ? pos + 1 : pos - 1];
        ShowShot();
        Notice(adjacent ? "Belum ada foto serupa. Foto sebelah menjadi pembanding." : a.best == current ? "Kandidat teknis di kanan. Bandingkan ekspresi dan gestur." : "Kandidat teknis di kiri. Bandingkan ekspresi dan gestur.");
    }

    Rectangle ImageRect(Bitmap img, Rectangle r)
    {
        double scale = zoom > 0 ? 1 << (zoom - 1) : Math.Min((double)r.Width / img.Width, (double)r.Height / img.Height);
        int w = Math.Min(r.Width, Math.Max(1, (int)(scale * img.Width))), h = Math.Min(r.Height, Math.Max(1, (int)(scale * img.Height)));
        return new Rectangle(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2, w, h);
    }

    void Outline(Rectangle r, Color color, int size)
    {
        if (r.Width < 10 || r.Height < 10)
            return;
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var pen = new Pen(color, size))
        using (var path = new GraphicsPath())
        {
            int d = Math.Min(12, Math.Min(r.Width, r.Height) - 2);
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            path.CloseFigure();
            g.DrawPath(pen, path);
        }

        g.Restore(state);
    }

    void ViewShot(Shot s, Rectangle rect)
    {
        var r = Rectangle.Inflate(rect, -6, -6);
        if (r.Width <= 0 || r.Height <= 0)
            return;
        var f = Get(s, quality);
        var a = scan.Get(s);
        if (f == null || f.image == null)
        {
            Label(f == null ? "Memuat\u2026" : f.error, r.X, r.Top + r.Height / 2 - 20, r.Width, 40, muted, uiFont, true);
            Outline(r, signals[0], 2);
        }
        else
        {
            DrawImage(f.image, r, true);
            Outline(Rectangle.Inflate(ImageRect(f.image, r), 2, 2), signals[a.state], Math.Max(2, U(2)));
        }

        if (pin != null)
        {
            var text = (s == pin ? (a.best == s ? "Kandidat" : "Pembanding") : "Aktif") + "    /    " + s.Name;
            int width = Math.Max(U(70), Math.Min(U(305), full ? r.Width - 20 : rect.Width - U(16) - (s == current && showPanel && !bin ? U(234) : 0)));
            int py = full ? r.Y + 10 : stage.Y + U(4), px = r.X + U(8);
            if (full)
                Round(new Rectangle(px, py, width, U(29)), panel);
            Label(text, px, py, width, U(29), signals[a.state], actionFont);
        }
    }
}
