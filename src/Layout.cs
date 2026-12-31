using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Forms;
using System.Drawing;
using System.Drawing.Drawing2D;

partial class PhotoPad
{
    double unit;
    int infoPct, reviewPct, reviewPage, footHeight, metaHeight, nameHeight, thumbHeight, side;
    Font infoFont, fileFont, commentFont;
    Rectangle stage;
    string metaText;
    int U(int n)
    {
        return (int)Math.Round(n * unit);
    }

    void LayoutScale(int w, int h)
    {
        double fit = Math.Min(w / 1000.0, h / 700.0);
        double auto = Math.Max(1, Math.Min(w / 1540.0, h / 865.0));
        double factor = sizes.ui / 100.0;
        double desired = Math.Max(.73, Math.Min(fit, auto * factor));
        if (Math.Abs(desired - unit) < .001 && infoPct == sizes.info && reviewPct == sizes.chat)
            return;
        infoPct = sizes.info;
        reviewPct = sizes.chat;
        if (infoFont != null)
        {
            infoFont.Dispose();
            fileFont.Dispose();
            commentFont.Dispose();
            logoFont.Dispose();
            iconFont.Dispose();
            faceHeading.Dispose();
        }

        unit = desired;
        logoFont = new Font("Segoe UI Semibold", U(18), GraphicsUnit.Pixel);
        iconFont = new Font("Segoe MDL2 Assets", U(16), GraphicsUnit.Pixel);
        faceHeading = new Font("Segoe UI Semibold", U(17), GraphicsUnit.Pixel);
        infoFont = new Font("Segoe UI", Math.Max(10, (float)(unit * 15 * infoPct / 100)), GraphicsUnit.Pixel);
        fileFont = new Font("Segoe UI", Math.Max(11, (float)(unit * 16 * infoPct / 100)), FontStyle.Bold, GraphicsUnit.Pixel);
        commentFont = new Font("Segoe UI", Math.Max(10, (float)(unit * 15 * reviewPct / 100)), GraphicsUnit.Pixel);
        foreach (var f in new[]
        {
            normal,
            bold,
            keyFont,
            uiFont,
            actionFont,
            large
        }

        )
            f.Dispose();
        normal = new Font("Segoe UI", U(15), GraphicsUnit.Pixel);
        bold = new Font("Segoe UI", U(16), FontStyle.Bold, GraphicsUnit.Pixel);
        keyFont = new Font("Segoe UI", U(13), FontStyle.Bold, GraphicsUnit.Pixel);
        uiFont = new Font("Segoe UI", U(14), GraphicsUnit.Pixel);
        actionFont = new Font("Segoe UI Semibold", U(15), GraphicsUnit.Pixel);
        large = new Font("Segoe UI Semibold", U(28), GraphicsUnit.Pixel);
    }

    Color paper = Color.FromArgb(243, 245, 248), line = Color.FromArgb(54, 58, 65), subpanel = Color.FromArgb(22, 24, 27);
    void Rule(int x, int y, int w, int h)
    {
        Box(new Rectangle(x, y, w, h), line);
    }

    void Glyph(string code, int x, int y, int w, int h, Color ink, int size = 16)
    {
        if (code == "\uE8B7" || code == "\uE89C")
        {
            var prev = g.Save();
            g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
            g.TranslateTransform(x + w / 2f - U(8), y + h / 2f - U(8));
            g.ScaleTransform(U(16) / 16f, U(16) / 16f);
            using (var p = new Pen(ink, 1.2f))
            {
                if (code == "\uE89C")
                {
                    g.DrawRectangle(p, 0, 2, 16, 12);
                    g.DrawLine(p, 8, 2, 8, 14);
                }
                else
                {
                    g.DrawPolygon(p, new[] { new Point(0, 2), new Point(6, 2), new Point(8, 4), new Point(16, 4), new Point(16, 14), new Point(0, 14) });
                    g.DrawLine(p, 0, 6, 16, 6);
                }
            }

            g.Restore(prev);
            return;
        }

        TextRenderer.DrawText(g, code, iconFont, new Rectangle(x, y, w, h), ink, TextFormatFlags.NoPadding | TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine);
    }

    void Tool(string icon, string text, int x, int y, int w, Action click, Color ink, bool lit = false)
    {
        var r = new Rectangle(x, y, w, U(32));
        if (lit)
            Round(r, Color.FromArgb(32, 54, 76));
        int iw = U(22);
        if (text.Length == 0)
            Glyph(icon, x, y, w, r.Height, ink);
        else
        {
            int a = TextRenderer.MeasureText(g, text, uiFont, new Size(4000, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine).Width;
            int l = Math.Max(U(3), (w - a - iw - U(6)) / 2);
            Glyph(icon, x + l, y, iw, r.Height, ink);
            Label(text, x + l + iw + U(2), y, w - l - iw - U(2), r.Height, ink, uiFont);
        }

        Target(r, text, click);
    }

    void DrawHeader(int w)
    {
        int h = U(48), y = U(8);
        Box(new Rectangle(0, 0, w, h), panel);
        Rule(0, h - 1, w, 1);
        var logo = new Rectangle(U(14), U(11), U(26), U(26));
        if (brand == null && Icon != null)
            brand = Icon.ToBitmap();
        if (brand != null)
            g.DrawImage(brand, logo);
        Label("PhotoPad", U(44), 0, U(92), h, paper, logoFont);
        Rule(U(141), U(13), 1, U(22));
        bool narrow = w < U(1220);
        Tool("\uE8B7", "Buka folder", U(154), y, U(118), Pick, paper);
        if (album != null)
        {
            Tool("\uE74D", bin ? "Kembali" : "Sampah  " + album.deleted.Count, U(276), y, U(124), Bin, bin ? mint : muted);
            Tool("\uE89C", pin == null ? "Banding  C" : "Tutup  C", U(404), y, U(118), Compare, pin != null ? mint : paper, pin != null);
            var rev = new Rectangle(U(530), y, U(100), U(32));
            if (showPanel && !bin)
                Round(rev, Color.FromArgb(32, 54, 76));
            KeyLabel(bin ? "Info  I" : "\uE031A Ulasan", rev, showPanel ? mint : paper);
            Target(rev, bin ? "Info  I" : "A Ulasan", Info);
        }

        int edge = w - U(16);
        if (album != null)
        {
            int bw = U(narrow ? 144 : 182);
            edge -= bw;
            var r = new Rectangle(edge, y, bw, U(32));
            Round(r, Color.FromArgb(24, 95, 189));
            Label(narrow ? "Selesai & Simpan" : "Selesai & Simpan   F10", edge, y, bw, r.Height, Color.White, uiFont, true);
            Target(r, "Selesai & Simpan  F10", FinishSession);
            edge -= U(10);
        }

        int ww = U(narrow ? 64 : 186);
        edge -= ww;
        Tool("\uE7FC", narrow ? "F2" : padId == "" ? "Stik offline   F2" : (pad.Length > 15 ? pad.Substring(0, 14) + "\u2026" : pad) + "   F2", edge, y, ww, Settings, padId == "" ? red : mint);
        int sw = U(narrow ? 56 : 72);
        edge -= sw;
        Tool("\uE740", "F11", edge, y, sw, ScreenMode, muted);
        int lw = U(narrow ? 56 : 112);
        edge -= lw;
        Tool("\uE713", narrow ? "F3" : "Layout  F3", edge, y, lw, EditLayout, muted);
        if (album != null && edge > U(760))
            Tool(saveFailed ? "\uE7BA" : "\uE73E", saveFailed ? "Gagal simpan" : (dirty || rememberFolder) ? "Menyimpan" : "Tersimpan", edge - U(128), y, U(125), QuickSave, saveFailed ? red : muted);
    }

    void ScanLine(int w, int y)
    {
        Box(new Rectangle(0, y, w, U(36)), subpanel);
        Rule(0, y, w, 1);
        int n = album.live.Count;
        bool end = scan.done == n;
        int left = U(16);
        int total = album.live.Count + album.deleted.Count, done = Math.Min(total, album.seen.Count);
        int slot = Math.Min(U(129), (w - U(366)) / 6), x = w / 2 - 3 * slot;
        int available = x - left - U(4);
        string eta = "";
        if (end && count >= 3 && total > done)
            eta = "   ~" + Math.Ceiling((DateTime.Now - started).TotalMinutes * (total - done) / count) + " mnt";
        else if (!end && !scan.paused && scan.average > 0)
            eta = "   ~" + Math.Ceiling((n - scan.done) * scan.average / 60000) + " mnt";
        string status = scan.cacheFault ? "Cache gagal" : scan.warning != "" ? "Scan gagal" : (scan.paused && !end ? "Dijeda " : end ? "Dilihat  " : "Memindai  ") + (end ? done : scan.done) + " / " + (end ? total : n);
        int statusWidth = TextRenderer.MeasureText(g, status + eta, uiFont).Width + U(40);
        if (available > statusWidth && scan.warning == "" && !scan.cacheFault)
            status += eta;
        else if (available < TextRenderer.MeasureText(g, status, uiFont).Width + U(38))
            status = status.Replace("Memindai  ", "Scan ").Replace(" / ", "/");
        Tool(end ? "\uE7B3" : scan.paused ? "\uE768" : "\uE769", status, left - U(5), y + U(2), Math.Min(available, Math.Max(U(160), statusWidth)), end ? null : (Action)Pause, scan.cacheFault || scan.warning != "" ? red : muted);
        if (!end)
            Box(new Rectangle(left, y + U(33), U(150) * scan.done / Math.Max(n, 1), U(2)), mint);
        Tool("\uE9E9", "Selera   F4", w - U(134), y + U(2), U(118), Preferences, muted);
        int[] ratings = new int[4];
        if (manual)
            foreach (var s in album.live)
            {
                int v = scan.Choice(s);
                ratings[v == 1 ? 0 : v == -1 ? 1 : 2]++;
                if (!album.seen.Contains(s.Key))
                    ratings[3]++;
            }

        string[] names =
        {
            "Simpan",
            "Lewati",
            "Belum dipilih",
            "Belum dilihat"
        };
        Tool("\uE71C", manual ? "Manual  J" : "Auto  J", x, y + U(2), slot, SwitchList, muted);
        x += slot;
        Rule(x, y + U(10), 1, U(16));
        for (int j = -1; j < 4; j++)
        {
            int index = j < 0 ? -1 : manual ? j + 4 : j;
            bool sel = filter == index;
            var r = new Rectangle(x + U(2), y + U(1), slot - U(4), U(34));
            string txt = j < 0 ? "Semua  " + n : manual ? names[j] + "  " + ratings[j] : categories[j] + "  " + scan.totals[j];
            Color ink = sel ? paper : manual || j < 0 ? muted : signals[j];
            string visible = txt;
            if (TextRenderer.MeasureText(g, visible, actionFont).Width > r.Width)
                visible = txt.Replace("Belum pasti", "Ragu").Replace("Belum dipilih", "Kosong").Replace("Belum dilihat", "Baru");
            Label(visible, r.X, r.Y, r.Width, r.Height, ink, sel ? actionFont : uiFont, true);
            if (sel)
                Box(new Rectangle(x + U(18), y + U(34), slot - U(36), U(2)), mint);
            Target(r, txt, () => SelectFilter(index));
            x += slot;
        }
    }

    const TextFormatFlags MetaFlags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak | TextFormatFlags.HorizontalCenter | TextFormatFlags.EndEllipsis;
    void SizeFooter(int w)
    {
        side = Math.Min(U(items.Count > 999 ? 268 : 240), w / 4);
        var f = Get(current, quality);
        metaText = f != null && details && f.image != null ? f.w + " \u00D7 " + f.h + "     " + f.meta.Trim() : "";
        nameHeight = Math.Max(U(30), fileFont.Height + U(6));
        metaHeight = metaText.Length == 0 ? 0 : Math.Min(infoFont.Height * 3, TextRenderer.MeasureText(g, metaText, infoFont, new Size(w - U(40), 2000), MetaFlags).Height);
        thumbHeight = sizes.thumbH == 0 ? 0 : Math.Max(U(16), U(60) * sizes.thumbH / 100);
        footHeight = Math.Max(U(60), thumbHeight + U(12)) + Math.Max(nameHeight, metaHeight + U(8)) + U(44);
    }

    void DrawFooter(int w, int h)
    {
        int y = h - footHeight, barH = Math.Max(nameHeight, metaHeight + U(8));
        Box(new Rectangle(0, y, w, footHeight), panel);
        var f = Get(current, quality);
        string z = zoom == 0 ? "Fit" : (100 << (zoom - 1)) + "%";
        if (metaHeight > 0)
            TextRenderer.DrawText(g, metaText, infoFont, new Rectangle(U(20), y + (barH - metaHeight) / 2, w - U(40), metaHeight), paper, MetaFlags);
        y += barH;
        int stripH = h - U(44) - y, mid = y + stripH / 2;
        if (f != null && details && f.image != null)
        {
            int max = Math.Max(1, f.hist.Max()), bar = Math.Min(side - U(32), U(148));
            for (int i = 0; i < 128; i++)
            {
                int v = (int)(U(39) * Math.Sqrt(Math.Max(f.hist[i * 2], f.hist[i * 2 + 1]) / (double)max));
                Box(new Rectangle(U(20) + i * bar / 128, mid + U(20) - v, (i + 1) * bar / 128 - i * bar / 128, v), muted);
            }

            Rule(U(20), mid + U(21), bar, 1);
        }

        DrawSeek(w, mid - U(27), side);
        int tw = Math.Min(U(96) * sizes.thumbW / 100, (w - 2 * side - U(18)) / 3);
        int span = Math.Max(1, Math.Min(4, ((w - 2 * side - U(12)) / tw - 1) / 2));
        if (thumbHeight > 0)
            for (int d = -span; d <= span; d++)
            {
                int i = pos + d;
                if (i < 0 || i >= items.Count)
                    continue;
                var rect = new Rectangle(w / 2 - tw / 2 + d * tw + U(5), mid - thumbHeight / 2 + U(3), tw - U(10), thumbHeight - U(6));
                Box(rect, bg);
                var thumb = Get(items[i], 160);
                if (thumb != null && thumb.image != null)
                    DrawImage(thumb.image, rect, false);
                Outline(Rectangle.Inflate(rect, 1, 1), signals[scan.Get(items[i]).state], Math.Max(1, U(1)));
                if (d == 0)
                    Outline(Rectangle.Inflate(rect, U(4), U(4)), paper, U(2));
                if (!bin && scan.Choice(items[i]) != 0)
                {
                    int v = scan.Choice(items[i]);
                    var badge = new Rectangle(rect.X, rect.Y, U(21), Math.Min(U(19), rect.Height));
                    Round(badge, v == 1 ? Color.FromArgb(26, 93, 176) : Color.FromArgb(140, 64, 70));
                    Label(v == 1 ? "S" : "L", badge.X, badge.Y, badge.Width, badge.Height, Color.White, keyFont, true);
                }

                Target(rect, items[i].Name + "   " + scan.Get(items[i]).Title, () =>
                {
                    if (!bin && !MatchesFilter(items[i], filter))
                        Notice("Di luar filter aktif.");
                    else
                        Go(i);
                });
            }

        y = h - U(44);
        Rule(0, y, w, 1);
        y += U(6);
        Btn("<  LB", U(14), y, U(60), () => MoveBy(-1), paper);
        Btn("RB  >", U(80), y, U(60), () => MoveBy(1), paper);
        Btn("\u2212", U(158), y, U(32), () => Zoom(zoom - 1), muted);
        Btn(z, U(194), y, U(58), () => Zoom(0), mint);
        Btn("+", U(256), y, U(32), () => Zoom(zoom + 1), muted);
        if (!bin)
            Tool("\uE77B", "Wajah  F", U(296), y, U(104), FaceZoom, muted);
        if (bin)
            Btn("\uE031A Pulihkan", w - U(166), y, U(151), () => Apply("restore"), mint);
        else
        {
            Btn("\uE031X Undo", w - U(363), y, U(92), () => Apply("undo"), muted, true);
            Btn("\uE031Y Redo", w - U(265), y, U(92), () => Apply("redo"), muted, true);
            Btn("Tahan \uE031B Hapus", w - U(164), y, U(148), AskDelete, red);
        }

        Label(w < U(1130) ? "L3  Banding" : "LT / RT  Zoom       RS  Geser       L3  Banding", U(404), y, w - U(808), U(32), muted, uiFont, true);
    }

    void ReviewBubbles()
    {
        var a = scan.Get(current);
        var color = signals[a.state];
        int right = stage.Right - U(20), top = stage.Top + U(17);
        var f = Get(current, quality);
        int free = f == null || f.image == null ? U(330) : right - ImageRect(f.image, Rectangle.Inflate(area, -6, -6)).Right - U(14);
        int width = U(286) * sizes.column / 100;
        compactReview = free < Math.Min(U(252), width) || pin != null;
        if (!compactReview)
            width = Math.Min(width, free);
        bool compact = compactReview && !expandReview;
        if (pin != null)
            top = stage.Top + U(2);
        int end = stage.Bottom - U(12);
        Reading reading;
        scan.data.TryGetValue(current.Key, out reading);
        int v = scan.Choice(current);
        bool chosen = a.best == current;
        bool face = reading != null && reading.FaceCount > 0 && !reading.DetectorOff;
        bool compare = a.other != null && pin == null;
        int headWidth = compact ? U(228) : Math.Max(U(216), width);
        bool small = end - top < U(392);
        width = headWidth;
        var head = new Rectangle(right - width, top, width, U(34));
        if (compact || compactReview)
            Round(head, panel);
        Glyph(a.state == 1 ? "\uE930" : a.state == 2 ? "\uE946" : "\uE7BA", head.X + U(4), top, U(24), head.Height, color, 17);
        Label(a.Title, head.X + U(31), top, width - U(57), head.Height, color, TextRenderer.MeasureText(g, a.Title, faceHeading).Width > width - U(57) ? actionFont : faceHeading);
        Glyph(compact ? "\uE710" : "\uE711", right - U(27), top, U(25), head.Height, muted, 13);
        Target(head, a.Title + (compact ? "  Buka ulasan" : "  Tutup ulasan"), Info);
        top += U(36);
        if (compact)
            return;
        string composition = Composition(reading).Replace("Perkiraan   \u00B7   ", "").Replace(" (1)", "").Replace(" (2)", "").Replace(" (3)", "").Replace(" (4)", "");
        var tag = new Rectangle(right - width, top, width, U(27));
        if (compactReview)
            Round(tag, panel);
        Label(composition + (face ? "    \u00B7    " + reading.Visible + " wajah terdeteksi" : ""), tag.X + U(3), tag.Y, width - U(4), tag.Height, muted, uiFont);
        Target(tag, composition + "  Detail teknis", Technical);
        top += U(35);
        Rule(right - width, top, width, 1);
        top += U(14);
        if (v == 1 && !small)
        {
            var protect = new Rectangle(right - U(156), top, U(27), U(27));
            using (var pen = new Pen(mint, Math.Max(2, U(2))))
                g.DrawArc(pen, protect.X + U(8), top + U(3), U(11), U(14), 180, 180);
            Box(new Rectangle(protect.X + U(5), top + U(10), U(17), U(13)), mint);
            Label("Dilindungi", protect.Right, top, U(120), U(27), mint, actionFont, true);
            top += U(32);
        }

        var messages = Comments(a, reading, technical);
        bool best = a.best != null && !small;
        int reserve = U(88) + (best ? U(37) : 0);
        var flags = TextFormatFlags.NoPrefix | TextFormatFlags.NoPadding | TextFormatFlags.WordBreak;
        int start = Math.Max(0, Math.Min(reviewPage, messages.Count - 1)), next = start;
        for (int i = start; i < messages.Count; i++)
        {
            string line = messages[i];
            Font bubbleFont = small ? uiFont : commentFont;
            var size = TextRenderer.MeasureText(g, line, bubbleFont, new Size(width - U(30), 2000), flags);
            int bw = Math.Min(width, size.Width + U(30)), bh = size.Height + U(20);
            int limit = end - reserve - ((start > 0 || i + 1 < messages.Count) ? U(42) : 0);
            if (i == start && bh + U(8) > limit - top)
            {
                bubbleFont = uiFont;
                size = TextRenderer.MeasureText(g, line, bubbleFont, new Size(width - U(30), 2000), flags);
                bw = width;
                bh = size.Height + U(20);
            }

            if (top + bh + U(8) > limit && i > start)
                break;
            if (bh > limit - top - U(8) && i == start)
            {
                bh = Math.Max(U(34), limit - top - U(8));
            }
            else if (bh > limit - top - U(8))
                break;
            var r = new Rectangle(right - width, top, bw, bh);
            Round(r, Color.FromArgb(35, 39, 46));
            TextRenderer.DrawText(g, line, bubbleFont, Rectangle.Inflate(r, -U(14), -U(9)), i == 0 ? Color.White : Color.FromArgb(222, 229, 241), flags | TextFormatFlags.EndEllipsis);
            Target(r, line, Info);
            top += bh + U(8);
            next++;
        }

        if (start > 0 || next < messages.Count)
        {
            bool more = next < messages.Count;
            Btn(more ? "Selanjutnya  >" : "Kembali ke awal", right - width, top, width, () =>
            {
                reviewPage = more ? next : 0;
                Invalidate();
            }, mint);
            top += U(42);
        }

        if (best)
        {
            var badge = new Rectangle(right - width, top, width, U(31));
            Round(badge, Color.FromArgb(67, 46, 107));
            Label(chosen ? "Kandidat teknis" : ("Kandidat   /   " + a.best.Name), badge.X + U(3), top, width - U(6), badge.Height, Color.FromArgb(232, 215, 255), actionFont, true);
            if (compare)
                Target(badge, "Bandingkan dengan " + a.best.Name, Compare);
            top += U(37);
        }

        top += U(5);
        int gap = U(6), cell = (width - gap) / 2;
        Btn(technical ? "Ringkas  D" : "Detail  D", right - width, top, cell, Technical, muted);
        if (compare)
            Btn("Banding  L3", right - cell, top, cell, Compare, mint);
        else if (face)
            Btn("Cek wajah  F", right - cell, top, cell, FaceZoom, mint);
        else
            Btn("Zoom  R3", right - cell, top, cell, () => Zoom(zoom == 0 ? 1 : 0), mint);
        top += U(38);
        Btn(v == 1 ? "\u2713 Simpan  K" : "Simpan  K", right - width, top, cell, () => Feedback(1), v == 1 ? mint : Color.White);
        Btn(v == -1 ? "\u2713 Lewati  R" : "Lewati  R", right - cell, top, cell, () => Feedback(-1), v == -1 ? red : Color.White);
    }

    int renderWidth;
    bool compactReview, expandReview;
    void Toast(string text, int y, Color c)
    {
        int w = Math.Min(renderWidth - U(38), Math.Max(U(215), TextRenderer.MeasureText(g, text, uiFont).Width + U(66)));
        var r = new Rectangle((renderWidth - w) / 2, y, w, U(39));
        Round(r, Color.FromArgb(252, 35, 41, 51));
        KeyLabel(text, r, c);
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        PaintSize(e.Graphics, ClientSize.Width, ClientSize.Height);
        Highlight();
    }

    void PaintSize(Graphics canvas, int w, int h)
    {
        g = canvas;
        renderWidth = w;
        ClearTargets();
        seekRect = Rectangle.Empty;
        if (w < 300 || h < 300)
            return;
        LayoutScale(w, h);
        g.Clear(bg);
        bool clean = full && current != null;
        if (!clean)
            DrawHeader(w);
        if (album == null)
        {
            Label("Pilih foto terbaikmu", 0, h / 2 - U(100), w, U(48), Color.White, large, true);
            Label("Seret folder dari File Explorer atau pilih folder untuk memulai.", 0, h / 2 - U(50), w, U(34), muted, normal, true);
            Btn("Pilih folder", w / 2 - U(85), h / 2, U(170), Pick, mint);
            if (startupInfo != "")
                Label(startupInfo, U(20), h / 2 + U(98), w - U(40), U(34), red, normal, true);
            if (initial != null)
                Btn("Lanjutkan   /   " + initial, w / 2 - U(300), h / 2 + U(50), U(600), () => Open(initial), muted);
            Label(padId == "" ? "← / →   Navigasi     ·     + / −   Zoom     ·     C   Banding     ·     F2   Gamepad" : "LB / RB   Navigasi      \u00B7      LT / RT   Zoom      \u00B7      L3   Banding      \u00B7      F2   Gamepad & tampilan", 0, h - U(67), w, U(34), muted, normal, true);
            if (padToast != "")
                Toast(padToast, U(67), mint);
            return;
        }

        SizeFooter(w);
        stage = clean ? new Rectangle(0, 0, w, h) : new Rectangle(0, U(48), w, Math.Max(1, h - U(48) - footHeight - (bin ? 0 : U(36))));
        area = stage;
        if (!clean)
        {
            int offset = pin == null ? 0 : U(38);
            area.Width = stage.Width * sizes.width / 100;
            area.Height = (stage.Height - offset) * sizes.height / 100;
            area.X += (stage.Width - area.Width) / 2;
            area.Y += offset + (stage.Height - offset - area.Height) / 2;
        }

        if (current != null)
        {
            if (pin != null)
            {
                var half = area;
                half.Width = area.Width / 2 - 2;
                ViewShot(pin, half);
                half.X = area.X + area.Width / 2 + 2;
                ViewShot(current, half);
            }
            else
                ViewShot(current, area);
            if (!clean && !bin && showPanel)
                ReviewBubbles();
        }
        else
            Label(bin ? "Sampah kosong" : filter >= 0 ? "Filter kosong. Pilih Semua." : "Tidak ada foto yang didukung di folder ini.", 0, h / 2 - U(70), w, U(48), muted, normal, true);
        if (!clean)
        {
            if (!bin)
                ScanLine(w, stage.Bottom);
            DrawFooter(w, h);
        }

        if (confirm != null && current != null)
        {
            ClearTargets();
            seekRect = Rectangle.Empty;
            int x = w / 2 - U(265), y = h / 2 - U(88);
            Box(new Rectangle(0, 0, w, h), Color.FromArgb(165, 0, 0, 0));
            Round(new Rectangle(x, y, U(530), U(176)), panel);
            Label(scan.Choice(current) == 1 ? "Foto dilindungi. Tetap pindahkan ke _Trash?" : "Pindahkan kedua file ke _Trash?", x + U(20), y + U(14), U(490), U(32), red, bold, true);
            Label(String.Join("    +    ", current.parts.Select(p => p.name)), x + U(20), y + U(50), U(490), U(38), Color.White, normal, true);
            Btn("\uE031B Batal", x + U(44), y + U(110), U(210), () => ConfirmPair(false), muted);
            Btn("\uE031A Pindahkan", x + U(276), y + U(110), U(210), () => ConfirmPair(true), red);
        }
        else
        {
            string toast = saveFailed ? "Progres belum tersimpan. PhotoPad akan mencoba lagi." : hold != 0 ? "Pindah ke _Trash    " + Math.Min(100, unchecked(Environment.TickCount - hold) / 7) + "%" : msg;
            if (toast != "" || clean && bin)
                Toast(toast == "" ? "SAMPAH    /    \uE031A untuk memulihkan" : toast, stage.Bottom - U(52), hold != 0 ? red : mint);
        }

        if (seekIndex >= 0)
            SeekHint(w);
        if (padToast != "")
            Toast(padToast, stage.Top + U(12), padId == "" ? red : mint);
    }
}
