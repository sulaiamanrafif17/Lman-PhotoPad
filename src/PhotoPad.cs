using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Drawing;
using System.Windows.Forms;
using System.Runtime.InteropServices;
using System.Diagnostics;
using System.Drawing.Drawing2D;

partial class PhotoPad : Form
{
    static string store = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "PhotoPad2", "Sessions");
    Album album;
    Pool pool = new Pool();
    int pos, zoom, old, repeat, hold, trigger;
    double cx = .5, cy = .5;
    bool bin, full, details = true, dirty, armed;
    string confirm;
    bool approved;
    Shot pin;
    string pad = "", msg = "", initial, home;
    DateTime until, started, lastSave;
    int count;
    List<Shot> items
    {
        get
        {
            return bin ? album.deleted : album.live;
        }
    }

    Shot current
    {
        get
        {
            return album == null || pos < 0 || pos >= items.Count ? null : items[pos];
        }
    }

    Color bg = Color.FromArgb(16, 17, 19), panel = Color.FromArgb(27, 29, 33), mint = Color.FromArgb(104, 179, 255), muted = Color.FromArgb(181, 189, 200), red = Color.FromArgb(255, 151, 131);
    Font normal = new Font("Segoe UI", 14, GraphicsUnit.Pixel), bold = new Font("Segoe UI", 14, FontStyle.Bold, GraphicsUnit.Pixel), large = new Font("Segoe UI Semibold", 20);
    Dictionary<Rectangle, Action> hits = new Dictionary<Rectangle, Action>();
    Rectangle area;
    Point? drag;
    FormWindowState previous;
    PhotoPad(string start)
    {
        Audit.Start(store);
        Icon = System.Drawing.Icon.ExtractAssociatedIcon(Application.ExecutablePath);
        hub = new PadHub(store);
        Text = "PhotoPad " + Release.Number + "  |  Sortir foto";
        BackColor = bg;
        DoubleBuffered = true;
        MinimumSize = new Size(980, 720);
        ClientSize = new Size(1280, 790);
        WindowState = FormWindowState.Maximized;
        StartPosition = FormStartPosition.CenterScreen;
        AllowDrop = true;
        KeyPreview = true;
        RestoreWindowSize();
        pool.changed = RefreshFrame;
        Shown += (s, e) =>
        {
            CaptureWindow();
            if (start != null)
                Open(start);
            else
                ResumeLast();
        };
        DragEnter += (s, e) =>
        {
            if (e.Data.GetDataPresent(DataFormats.FileDrop))
                e.Effect = DragDropEffects.Copy;
        };
        DragDrop += (s, e) => Open(((string[])e.Data.GetData(DataFormats.FileDrop))[0]);
        rememberedSize = RestoreBounds.Size;
        Resize += (s, e) =>
        {
            CaptureWindow();
            Invalidate();
        };
        Deactivate += (s, e) =>
        {
            ClearPointer();
            hub.rumble.Stop();
            armed = false;
            hold = 0;
            drag = null;
            CancelSeek();
        };
        var t = new Timer
        {
            Interval = 25
        };
        t.Tick += (s, e) =>
        {
            try
            {
                Tick();
            }
            catch (Exception ex)
            {
                Audit.Log("tick_error", 0, 0, 0, ex);
                Notice(ex.Message);
            }
        };
        t.Start();
        FormClosing += ClosingSafely;
        FormClosed += (s, e) =>
        {
            DisposeGraphics();
            hub.rumble.Stop();
            RememberWindowSize();
            t.Stop();
            if (scan != null)
                scan.disposed = true;
            pool.Dispose();
            if (album != null)
                album.Dispose();
            Audit.Stop();
        };
    }

    void Notice(string text)
    {
        msg = text;
        until = DateTime.Now.AddSeconds(4);
        Invalidate();
    }

    bool saveFailed, rememberFolder, backUsed;
    string startupInfo = "";
    string lastPath
    {
        get
        {
            return Path.Combine(store, "last.txt");
        }
    }

    void ResumeLast()
    {
        try
        {
            foreach (var path in new[]
            {
                lastPath,
                lastPath + ".bak"
            }

            )
            {
                if (!File.Exists(path))
                    continue;
                var saved = File.ReadAllText(path).Trim();
                if (String.IsNullOrWhiteSpace(saved))
                    continue;
                initial = saved;
                break;
            }

            if (initial == null)
                return;
            if (Directory.Exists(initial))
                Open(initial);
            else
            {
                startupInfo = "Folder terakhir belum tersedia. Sambungkan drive, lalu tekan A untuk melanjutkan.";
                Invalidate();
            }
        }
        catch (Exception ex)
        {
            startupInfo = "Gagal membaca sesi. " + ex.Message;
            Invalidate();
        }
    }

    void WriteLast()
    {
        var tmp = lastPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
        using (var stream = File.Create(tmp))
        using (var writer = new StreamWriter(stream))
        {
            writer.Write(album.root);
            writer.Flush();
            stream.Flush(true);
        }

        if (File.Exists(lastPath))
            File.Replace(tmp, lastPath, lastPath + ".bak");
        else
            File.Move(tmp, lastPath);
        rememberFolder = false;
    }

    void Flush()
    {
        if (album == null || (!dirty && !rememberFolder))
            return;
        lastSave = DateTime.Now;
        var sw = Stopwatch.StartNew();
        try
        {
            if (dirty)
            {
                album.Save();
                dirty = false;
            }

            if (rememberFolder)
                WriteLast();
            saveFailed = false;
            Audit.Log("save", sw.ElapsedMilliseconds);
        }
        catch (Exception e)
        {
            Audit.Log("save_error", sw.ElapsedMilliseconds, 0, 0, e);
            saveFailed = true;
            throw;
        }
        finally
        {
            Invalidate();
        }
    }

    void Pick()
    {
        using (var d = new FolderBrowserDialog
        {
            Description = "Pilih folder foto",
            ShowNewFolderButton = false
        }

        )
            if (d.ShowDialog(this) == DialogResult.OK)
                Open(d.SelectedPath);
    }

    void Open(string p)
    {
        CancelSeek();
        var timer = Stopwatch.StartNew();
        try
        {
            Flush();
            bool file = File.Exists(p);
            string dir = file ? Path.GetDirectoryName(p) : p;
            dir = Path.GetFullPath(dir);
            if (dir.Length > Path.GetPathRoot(dir).Length)
                dir = dir.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!Directory.Exists(dir))
                throw new IOException("Folder tidak tersedia.");
            if (album != null && String.Equals(album.root, dir, StringComparison.OrdinalIgnoreCase))
                album.Scan();
            else
            {
                var next = new Album(dir, store);
                if (album != null)
                    album.Dispose();
                album = next;
            }

            pool.Dispose();
            pool = new Pool
            {
                changed = RefreshFrame
            };
            bin = false;
            pin = null;
            zoom = 0;
            cx = cy = .5;
            count = 0;
            started = DateTime.Now;
            string name = file ? Path.GetFileName(p) : album.log.current;
            int index = items.FindIndex(t => t.parts.Any(x => String.Equals(x.name, name, StringComparison.OrdinalIgnoreCase)));
            bool missing = index < 0 && !String.IsNullOrEmpty(name);
            if (missing && items.Count > 0)
            {
                var key = new Shot
                {
                    parts =
                    {
                        new Piece
                        {
                            name = name
                        }
                    }
                };
                index = items.FindIndex(t => Album.Sort(t, key) > 0);
                if (index < 0)
                    index = items.Count - 1;
            }

            pos = Math.Max(0, index);
            StartScan();
            Audit.Log("folder", timer.ElapsedMilliseconds, album.live.Count, album.deleted.Count);
            initial = album.root;
            rememberFolder = true;
            startupInfo = "";
            ShowShot();
            try
            {
                Flush();
            }
            catch (Exception err)
            {
                Notice("Progres belum tersimpan. " + err.Message);
                return;
            }

            if (album.recovered)
            {
                Notice("Sesi dipulihkan dari cadangan.");
                album.recovered = false;
            }
            else if (current != null && !file && !String.IsNullOrEmpty(name))
                Notice((missing ? "Foto terakhir tidak ditemukan. Posisi terdekat    /    " : "Melanjutkan    /    ") + current.Name + "    \u00B7    " + (pos + 1) + " dari " + items.Count);
        }
        catch (Exception ex)
        {
            Audit.Log("folder_error", timer.ElapsedMilliseconds, 0, 0, ex);
            MessageBox.Show(this, ex.Message, "Tidak dapat membuka folder");
        }
    }

    Job JobFor(Shot s, int limit)
    {
        var p = s.parts[0];
        var path = album.PathOf(p, bin);
        return new Job
        {
            path = path,
            paths = limit == 160 ? null : s.parts.Select(part => album.PathOf(part, bin)).ToArray(),
            key = limit + "|" + path + "|" + s.Key,
            limit = limit
        };
    }

    Frame Get(Shot s, int limit)
    {
        Frame f;
        if (s != null && pool.cache.TryGetValue(JobFor(s, limit).key, out f))
            return f;
        return null;
    }

    int quality
    {
        get
        {
            return zoom == 0 ? 2000 : 0;
        }
    }

    bool Ready()
    {
        var f = Get(current, quality);
        return f != null && f.image != null;
    }

    Stopwatch displayTime = new Stopwatch();
    void ShowShot()
    {
        displayTime.Restart();
        subjectAfter = DateTime.UtcNow.AddMilliseconds(380);
        technical = false;
        faceRequest++;
        reviewPage = 0;
        expandReview = false;
        if (!bin && scan != null)
            scan.Prioritize(pos);
        confirm = null;
        hold = 0;
        msg = "";
        var jobs = new List<Job>();
        if (current != null)
        {
            if (!bin && album.log.current != current.Name)
            {
                album.log.current = current.Name;
                dirty = true;
            }

            jobs.Add(JobFor(current, quality));
            if (pin != null)
                jobs.Add(JobFor(pin, quality));
            foreach (int i in new[]
            {
                0,
                1,
                -1,
                2,
                -2,
                3,
                -3,
                4,
                -4,
                5
            }

            )
            {
                int k = pos + i;
                if (k < 0 || k >= items.Count)
                    continue;
                if (i != 0 || zoom > 0)
                    jobs.Add(JobFor(items[k], 2000));
                if (Math.Abs(i) <= 4)
                    jobs.Add(JobFor(items[k], 160));
            }
        }

        pool.Update(jobs);
        RefreshFrame();
    }

    void RefreshFrame()
    {
        if (finishing)
        {
            Invalidate();
            return;
        }

        if (displayTime.IsRunning && current != null && Ready())
        {
            displayTime.Stop();
            Audit.Log("display", displayTime.ElapsedMilliseconds);
        }

        if (!bin && current != null && Ready() && album.seen.Add(current.Key))
        {
            dirty = true;
            count++;
        }

        Invalidate();
    }

    void Go(int i)
    {
        if (album == null || i < 0 || i >= items.Count || i == pos || items[i] == pin || (!bin && !MatchesFilter(items[i], filter)))
            return;
        pos = i;
        ShowShot();
        if (!bin && pos == items.Count - 1)
            hub.Buzz(padId, Pulse.Last);
    }

    void Bin()
    {
        if (album == null)
            return;
        if (!bin)
            home = current == null ? null : current.Name;
        bin = !bin;
        pin = null;
        pos = bin ? 0 : Math.Max(0, items.FindIndex(x => x.Name == home));
        if (!bin && filter != 7)
            Align();
        ShowShot();
    }

    void Apply(string op)
    {
        if (album == null)
            return;
        hold = 0;
        armed = false;
        var action = Stopwatch.StartNew();
        try
        {
            Shot s = op == "undo" ? album.log.undo.LastOrDefault() : op == "redo" ? album.log.redo.LastOrDefault() : current;
            if (s == null)
            {
                Notice("Tidak ada aksi tersedia.");
                return;
            }

            if (op == "redo")
            {
                if (bin)
                    Bin();
                int i = items.FindIndex(x => x.Key == s.Key);
                if (i < 0)
                {
                    Notice("Target Redo berubah. Muat ulang dengan F5.");
                    return;
                }

                if (!MatchesFilter(items[i], filter))
                {
                    Notice("Target Redo di luar filter. Pilih Semua dahulu.");
                    return;
                }

                if (current != items[i] || pin != null)
                {
                    pin = null;
                    pos = i;
                    ShowShot();
                    Notice("Periksa target Redo. Tekan \uE031Y lagi untuk memindahkan " + s.Name);
                    return;
                }
            }

            if (op == "delete" || op == "redo")
            {
                if (bin || pin != null || !Ready())
                {
                    Notice("Tunggu foto tampil dan keluar dari mode banding.");
                    return;
                }

                if (!approved && (s.parts.Count > 1 || scan.Choice(s) == 1))
                {
                    confirm = op;
                    Invalidate();
                    return;
                }

                CheckContent(s);
            }

            if (op == "restore" && !bin)
                return;
            album.Apply(s, op);
            Audit.Log(op, action.ElapsedMilliseconds, album.live.Count, album.deleted.Count);
            if (op == "delete" || op == "undo")
                hub.Buzz(padId, op == "delete" ? Pulse.Delete : Pulse.Undo);
            RefreshScan();
            pin = null;
            bin = false;
            if (op == "restore" || op == "undo")
                pos = items.IndexOf(s);
            pos = Math.Max(0, Math.Min(pos, items.Count - 1));
            Align();
            ShowShot();
            Flush();
            Notice(s.Name + (op == "undo" ? " dipulihkan    /    \uE031Y Redo untuk hapus lagi" : op == "restore" ? " dipulihkan" : " dipindahkan ke _Trash    /    \uE031X Undo untuk pulihkan"));
        }
        catch (Exception ex)
        {
            Audit.Log("action_error", 0, 0, 0, ex);
            Notice(ex.Message);
        }
    }

    void Zoom(int z)
    {
        if (current == null)
            return;
        zoom = Math.Max(0, Math.Min(z, 3));
        if (zoom == 0)
            cx = cy = .5;
        ShowShot();
        if (full)
            Notice(zoom == 0 ? "Fit" : (100 << (zoom - 1)) + "%");
    }

    void ScreenMode()
    {
        full = !full;
        if (full)
        {
            previous = WindowState;
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.None;
            WindowState = FormWindowState.Maximized;
        }
        else
        {
            WindowState = FormWindowState.Normal;
            FormBorderStyle = FormBorderStyle.Sizable;
            WindowState = previous;
        }

        Invalidate();
    }

    void Pan(double x, double y)
    {
        var f = Get(current, quality);
        if (zoom == 0 || f == null || f.image == null)
            return;
        int z = 1 << (zoom - 1);
        cx = Math.Max(0, Math.Min(1, cx + x / (f.w * z)));
        cy = Math.Max(0, Math.Min(1, cy + y / (f.h * z)));
        Invalidate();
    }

    void ConfirmPair(bool yes)
    {
        string op = confirm;
        confirm = null;
        armed = false;
        Invalidate();
        if (yes && op != null)
        {
            approved = true;
            try
            {
                Apply(op);
            }
            finally
            {
                approved = false;
            }
        }
    }

    void Tick()
    {
        if (finishing)
            return;
        if (!refining && DateTime.UtcNow >= subjectAfter && showPanel && !bin && current != null && confirm == null && hold == 0 && seekIndex < 0)
            RefineSubjects();
        if (scan != null && confirm == null && !bin && hold == 0)
            scan.Step(() =>
            {
                if (finishing)
                    return;
                if (filter >= 0 && filter < 4 && pin == null && !bin && hold == 0 && confirm == null && seekIndex < 0)
                {
                    int oldPos = pos;
                    Align();
                    if (pos != oldPos)
                        ShowShot();
                }

                Invalidate();
            });
        if ((dirty || rememberFolder) && (DateTime.Now - lastSave).TotalMilliseconds > (saveFailed ? 4000 : 450))
        {
            try
            {
                Flush();
            }
            catch (Exception ex)
            {
                Notice("Gagal menyimpan. " + ex.Message);
            }
        }

        if (msg != "" && DateTime.Now > until)
        {
            msg = "";
            Invalidate();
        }

        int b = Read();
        if (seekIndex >= 0 || padId == "" || Form.ActiveForm != this || !Enabled)
        {
            armed = false;
            hold = 0;
            return;
        }

        PadInput(b, Environment.TickCount);
    }

    void PadInput(int b, int now)
    {
        int press = b & ~old, released = old & ~b;
        old = b;
        int trig = rt > 130 ? 1 : lt > 130 ? -1 : 0;
        if (!armed)
        {
            armed = b == 0 && trig == 0;
            trigger = 0;
            return;
        }

        if (confirm != null)
        {
            if (press == 4096)
                ConfirmPair(true);
            else if (press == 8192)
                ConfirmPair(false);
            return;
        }

        if ((b & 32) != 0)
        {
            if ((press & 32) != 0)
                backUsed = false;
            if ((press & 128) != 0)
            {
                backUsed = true;
                FaceZoom();
                return;
            }

            if ((press & 76) != 0)
            {
                SeekPoint((press & 4) != 0 ? -1 : (press & 8) != 0 ? 1 : 0);
                backUsed = true;
                return;
            }

            if ((press & 3) != 0 && !bin)
            {
                backUsed = true;
                Feedback((b & 1) != 0 ? 1 : -1);
            }

            if ((b & ~32) != 0)
                backUsed = true;
            hold = 0;
            return;
        }

        if ((released & 32) != 0 && !backUsed && b == 0)
        {
            Bin();
            return;
        }

        if (trig != trigger && trig != 0)
            Zoom(zoom + trig);
        trigger = trig;
        if (zoom > 0 && (Math.Abs(ax) > 8500 || Math.Abs(ay) > 8500))
            Pan(ax / 850.0, -ay / 850.0);
        if (press == 8192 && !bin && (pin != null || !Ready()))
            Notice(pin != null ? "Keluar dari Banding dengan L3 sebelum menghapus." : "Tunggu foto tampil, lalu tahan B 0,7 detik.");
        if (b == 8192 && !bin && pin == null && Ready())
        {
            if (press == 8192)
                hold = now;
            if (hold != 0)
            {
                Invalidate();
                if (unchecked(now - hold) >= 700)
                    Apply("delete");
            }

            return;
        }

        if (hold != 0)
        {
            hold = 0;
            Invalidate();
        }

        if ((b & 780) != 0)
        {
            bool first = (press & 780) != 0;
            if (first || unchecked(now - repeat) >= 0)
            {
                MoveBy((b & 260) != 0 ? -1 : 1);
                repeat = unchecked(now + (first ? 380 : 105));
            }

            return;
        }

        if (press == 1)
            Jump(1, true);
        else if (press == 2)
            Jump(-1, true);
        else if (press == 16384)
            Apply("undo");
        else if (press == 32768)
            Apply("redo");
        else if (press == 128)
            Zoom(zoom == 0 ? 1 : 0);
        else if (press == 64)
            Compare();
        else if (press == 16)
            ScreenMode();
        else if (press == 4096)
        {
            if (bin)
                Apply("restore");
            else if (album == null)
            {
                if (initial != null)
                    Open(initial);
                else
                    Pick();
            }
            else
                Info();
        }
    }

    protected override bool ProcessCmdKey(ref Message m, Keys k)
    {
        if (seekIndex >= 0)
        {
            if (k == Keys.Escape)
                CancelSeek();
            else if (k == Keys.Left || k == Keys.Right)
                NudgeSeek(k == Keys.Left ? -1 : 1);
            return true;
        }

        if (HandleTabKey(k))
            return true;
        if (confirm != null)
        {
            if (k == Keys.Escape)
                ConfirmPair(false);
            else if (k == Keys.Enter)
                ConfirmPair(true);
            return true;
        }

        switch (k)
        {
            case Keys.Control | Keys.S:
                QuickSave();
                break;
            case Keys.F10:
                FinishSession();
                break;
            case Keys.D:
                Technical();
                break;
            case Keys.F:
                FaceZoom();
                break;
            case Keys.U:
                SelectFilter(6);
                break;
            case Keys.J:
                SwitchList();
                break;
            case Keys.Home:
                SeekPoint(-1);
                break;
            case Keys.End:
                SeekPoint(1);
                break;
            case Keys.M:
                SeekPoint(0);
                break;
            case Keys.G:
            case Keys.Control | Keys.G:
                GoNumber();
                break;
            case Keys.F4:
                Preferences();
                break;
            case Keys.F2:
                Settings();
                break;
            case Keys.F3:
                EditLayout();
                break;
            case Keys.Left:
                MoveBy(-1);
                break;
            case Keys.Right:
                MoveBy(1);
                break;
            case Keys.O:
            case Keys.Control | Keys.O:
                Pick();
                break;
            case Keys.F5:
                if (album != null)
                    Open(album.root);
                break;
            case Keys.F11:
                ScreenMode();
                break;
            case Keys.Escape:
                if (full)
                    ScreenMode();
                else if (pin != null)
                    Compare();
                else if (bin)
                    Bin();
                else
                    Zoom(0);
                break;
            case Keys.Add:
            case Keys.Oemplus:
                Zoom(zoom + 1);
                break;
            case Keys.Subtract:
            case Keys.OemMinus:
                Zoom(zoom - 1);
                break;
            case Keys.D0:
                Zoom(0);
                break;
            case Keys.C:
                Compare();
                break;
            case Keys.I:
                Info();
                break;
            case Keys.K:
                Feedback(1);
                break;
            case Keys.R:
                Feedback(-1);
                break;
            case Keys.P:
                Pause();
                break;
            case Keys.Up:
                Jump(1, true);
                break;
            case Keys.Down:
                Jump(-1, true);
                break;
            case Keys.T:
                Bin();
                break;
            case Keys.Enter:
                if (bin)
                    Apply("restore");
                break;
            case Keys.Control | Keys.Z:
                Apply("undo");
                break;
            case Keys.Control | Keys.Y:
                Apply("redo");
                break;
            case Keys.Delete:
                AskDelete();
                break;
            default:
                return base.ProcessCmdKey(ref m, k);
        }

        return true;
    }

    void AskDelete()
    {
        if (bin || current == null || confirm != null)
            return;
        if (pin != null || !Ready())
        {
            Notice(pin != null ? "Keluar dari Banding sebelum menghapus." : "Pratinjau belum siap. Coba lagi setelah foto tampil.");
            return;
        }

        if (current.parts.Count > 1 || scan.Choice(current) == 1 || MessageBox.Show(this, "Pindahkan " + current.Name + " ke _Trash?", "PhotoPad", MessageBoxButtons.YesNo, MessageBoxIcon.Question, MessageBoxDefaultButton.Button2) == DialogResult.Yes)
            Apply("delete");
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        if (seekIndex >= 0)
        {
            NudgeSeek(-Math.Sign(e.Delta));
            return;
        }

        if (confirm == null && area.Contains(e.Location))
            Zoom(zoom + Math.Sign(e.Delta));
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        if (e.Button != MouseButtons.Left || seekIndex >= 0)
            return;
        if (confirm == null && !seekRect.IsEmpty && Rectangle.Inflate(seekRect, U(7), 0).Contains(e.Location))
        {
            ResetPad();
            drag = null;
            Capture = true;
            seekMouseX = e.X;
            seekIndex = IndexAt(e.X);
            Invalidate();
            return;
        }

        if (PressTarget(e.Location))
            return;
        if (confirm == null && area.Contains(e.Location) && current != null)
        {
            if (e.Clicks == 2)
            {
                if (zoom == 0)
                {
                    var f = Get(current, quality);
                    if (f != null && f.image != null)
                    {
                        int width = pin == null ? area.Width : area.Width / 2;
                        double scale = Math.Min(width / (double)f.w, area.Height / (double)f.h);
                        cx = Math.Max(0, Math.Min(1, .5 + ((e.X - area.X) % width - width * .5) / (scale * f.w)));
                        cy = Math.Max(0, Math.Min(1, .5 + (e.Y - area.Top - area.Height * .5) / (scale * f.h)));
                    }

                    Zoom(1);
                }
                else
                    Zoom(0);
            }
            else
                drag = e.Location;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        if (seekIndex >= 0)
        {
            if (e.X == seekMouseX)
                return;
            seekMouseX = e.X;
            int i = IndexAt(e.X);
            if (i != seekIndex)
            {
                seekIndex = i;
                Invalidate();
            }

            return;
        }

        TrackTarget(e.Location);
        if (drag.HasValue && e.Button == MouseButtons.Left)
        {
            Pan(drag.Value.X - e.X, drag.Value.Y - e.Y);
            drag = e.Location;
        }
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        drag = null;
        if (e.Button == MouseButtons.Left && ReleaseTarget(e.Location))
            return;
        if (seekIndex >= 0 && e.Button == MouseButtons.Left)
        {
            int i = e.X == seekMouseX ? seekIndex : IndexAt(e.X);
            CancelSeek();
            SeekTo(i);
        }
    }

    Graphics g;
    void Box(Rectangle rect, Color c)
    {
        using (var brush = new SolidBrush(c))
            g.FillRectangle(brush, rect);
    }

    void Label(string text, int x, int y, int w, int h, Color c, Font f = null, bool center = false)
    {
        TextRenderer.DrawText(g, text, f ?? normal, new Rectangle(x, y, w, h), c, TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine | (center ? TextFormatFlags.HorizontalCenter : 0));
    }

    void Round(Rectangle r, Color fill)
    {
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var b = new SolidBrush(fill))
        using (var path = new GraphicsPath())
        {
            int d = Math.Min(U(12), Math.Min(r.Height, r.Width) - 1);
            path.AddArc(r.X, r.Y, d, d, 180, 90);
            path.AddArc(r.Right - d - 1, r.Y, d, d, 270, 90);
            path.AddArc(r.Right - d - 1, r.Bottom - d - 1, d, d, 0, 90);
            path.AddArc(r.X, r.Bottom - d - 1, d, d, 90, 90);
            path.CloseFigure();
            g.FillPath(b, path);
        }

        g.Restore(state);
    }

    Font keyFont = new Font("Segoe UI", 13, FontStyle.Bold, GraphicsUnit.Pixel);
    Font uiFont = new Font("Segoe UI", 14, FontStyle.Regular, GraphicsUnit.Pixel);
    Font actionFont = new Font("Segoe UI Semibold", 14, FontStyle.Regular, GraphicsUnit.Pixel);
    Color danger = Color.FromArgb(201, 35, 53);
    void KeyLabel(string str, Rectangle r, Color ink, bool destructive = false)
    {
        int mark = str.LastIndexOf('\uE031');
        if (mark < 0 || mark + 1 >= str.Length || !"ABXY".Contains(str[mark + 1]))
        {
            Label(str, r.X, r.Y, r.Width, r.Height, ink, uiFont, true);
            return;
        }

        string left = str.Substring(0, mark).TrimEnd(), right = str.Substring(mark + 2).TrimStart(), key = str.Substring(mark + 1, 1);
        var font = destructive ? actionFont : uiFont;
        const TextFormatFlags flags = TextFormatFlags.NoPadding | TextFormatFlags.NoPrefix | TextFormatFlags.VerticalCenter | TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
        int gap = U(7), dia = U(22);
        int a = left.Length == 0 ? 0 : TextRenderer.MeasureText(g, left, font, new Size(10000, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + gap;
        int b = right.Length == 0 ? 0 : TextRenderer.MeasureText(g, right, font, new Size(10000, 100), TextFormatFlags.NoPadding | TextFormatFlags.SingleLine | TextFormatFlags.NoPrefix).Width + gap;
        int width = r.Width - U(12);
        if (a + b + dia > width)
        {
            a = Math.Min(a, (width - dia) / 2);
            b = Math.Min(b, width - dia - a);
        }

        int x = r.X + (r.Width - a - b - dia) / 2, y = r.Y + (r.Height - dia) / 2;
        if (a > 0)
            TextRenderer.DrawText(g, left, font, new Rectangle(x, r.Y, a - gap + 1, r.Height), ink, flags);
        x += a;
        var baseColor = key == "A" ? Color.FromArgb(134, 204, 255) : key == "X" ? Color.FromArgb(124, 158, 255) : key == "Y" ? Color.FromArgb(255, 211, 69) : destructive ? Color.White : Color.FromArgb(255, 110, 113);
        var state = g.Save();
        g.SmoothingMode = SmoothingMode.AntiAlias;
        using (var brush = new SolidBrush(baseColor))
            g.FillEllipse(brush, x, y, dia, dia);
        g.Restore(state);
        TextRenderer.DrawText(g, key, keyFont, new Rectangle(x, y, dia, dia), destructive ? danger : Color.FromArgb(15, 23, 34), flags | TextFormatFlags.HorizontalCenter);
        if (b > 0)
            TextRenderer.DrawText(g, right, font, new Rectangle(x + dia + gap, r.Y, b - gap + 1, r.Height), ink, flags);
    }

    void Btn(string str, int x, int y, int w, Action act, Color c, bool flat = false)
    {
        var rect = new Rectangle(x, y, w, U(32));
        bool del = str == "Tahan \uE031B Hapus";
        if (!flat || del)
            Round(rect, del ? danger : Color.FromArgb(44, 48, 54));
        KeyLabel(str, rect, del || str.StartsWith("\uE031") ? Color.White : c, del);
        Target(rect, str.Replace("\uE031", ""), act);
    }

    void DrawImage(Bitmap img, Rectangle r, bool main)
    {
        var save = g.Save();
        g.SetClip(r);
        double scale = main && zoom > 0 ? 1 << (zoom - 1) : Math.Min((double)r.Width / img.Width, (double)r.Height / img.Height);
        int w = Math.Max(1, (int)(scale * img.Width)), h = Math.Max(1, (int)(scale * img.Height));
        int x = r.X + (w <= r.Width ? (r.Width - w) / 2 : Math.Min(0, Math.Max(r.Width - w, (int)(r.Width * .5 - w * cx))));
        int y = r.Y + (h <= r.Height ? (r.Height - h) / 2 : Math.Min(0, Math.Max(r.Height - h, (int)(r.Height * .5 - h * cy))));
        g.InterpolationMode = scale >= 1 ? InterpolationMode.NearestNeighbor : InterpolationMode.Bilinear;
        g.PixelOffsetMode = PixelOffsetMode.Half;
        g.DrawImage(img, new Rectangle(x, y, w, h), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel);
        g.Restore(save);
    }

    [DllImport("user32.dll")]
    static extern bool SetProcessDPIAware();
    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        Application.Run(new PhotoPad(args.Length == 0 ? null : Path.GetFullPath(args[0])));
    }
}
