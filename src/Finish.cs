using System.Threading;
using System;
using System.IO;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Windows.Forms;
using System.Collections.Generic;
using System.Xml.Serialization;
using System.Web.Script.Serialization;
using System.Threading.Tasks;

partial class PhotoPad
{
    bool finishing;
    static void Durable(string file, byte[] bytes)
    {
        using (var f = new FileStream(file, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            f.Write(bytes, 0, bytes.Length);
            f.Flush(true);
        }

        if (!File.ReadAllBytes(file).SequenceEqual(bytes))
            throw new IOException("Salinan tidak cocok. Periksa ruang penyimpanan.");
    }

    byte[] SaveChecked()
    {
        if (album.log.pending != null)
            throw new IOException("Pemindahan belum selesai. Periksa folder dan Sampah sebelum menyelesaikan sesi.");
        dirty = rememberFolder = true;
        Flush();
        var bytes = File.ReadAllBytes(album.db);
        var xml = new XmlSerializer(typeof(LogBook));
        using (var stream = new MemoryStream(bytes))
            xml.Deserialize(stream);
        using (var expected = new MemoryStream())
        {
            xml.Serialize(expected, album.log);
            if (!expected.ToArray().SequenceEqual(bytes) || !String.Equals(File.ReadAllText(lastPath), album.root, StringComparison.OrdinalIgnoreCase))
                throw new IOException("Catatan yang dibaca ulang berbeda dari sesi aktif.");
        }

        if (!File.Exists(album.db + ".good") || !File.ReadAllBytes(album.db + ".good").SequenceEqual(bytes))
            throw new IOException("Salinan pemulihan belum terverifikasi.");
        return bytes;
    }

    void ClosingSafely(object sender, FormClosingEventArgs e)
    {
        if (finishing)
        {
            e.Cancel = true;
            return;
        }

        if (album == null)
            return;
        if (album.log.pending != null)
        {
            e.Cancel = MessageBox.Show(this, "Ada pemindahan tertunda. Tutup tanpa mengubah catatan pemulihan? Saat folder dibuka lagi, PhotoPad akan mencoba memulihkannya.", "Pemindahan tertunda", MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes;
            return;
        }

        try
        {
            SaveChecked();
        }
        catch (Exception ex)
        {
            e.Cancel = true;
            dirty = saveFailed = true;
            MessageBox.Show(this, "PhotoPad tetap terbuka. Periksa ruang penyimpanan lalu coba lagi.\n\n" + ex.Message, "Simpan belum terverifikasi", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    void QuickSave()
    {
        if (album == null || finishing || confirm != null)
            return;
        ResetPad();
        try
        {
            SaveChecked();
            Notice("Progres tersimpan dan terverifikasi.");
        }
        catch (Exception ex)
        {
            saveFailed = true;
            Notice(ex.Message);
        }
    }

    static string FilesFor(List<Shot> shots, bool trash, Dictionary<string, int> votes)
    {
        var lines = new StringBuilder("Nama asli\tNama di disk\tUkuran (byte)\tKeputusan manual\r\n");
        foreach (var s in shots)
        {
            int vote;
            votes.TryGetValue(s.Key, out vote);
            foreach (var p in s.parts)
                lines.AppendLine(p.name + "\t" + (trash ? p.bin : p.name) + "\t" + p.size + "\t" + (vote == 1 ? "Simpan" : vote == -1 ? "Lewati" : "-"));
        }

        return lines.ToString();
    }

    static bool FolderMatches(string folder, List<Shot> list, bool bin)
    {
        var files = new DirectoryInfo(folder).GetFiles().Where(f => Album.Valid(f.Name)).ToDictionary(f => f.Name, StringComparer.OrdinalIgnoreCase);
        foreach (var p in list.SelectMany(s => s.parts))
        {
            FileInfo info;
            string name = bin ? p.bin : p.name;
            if (!files.TryGetValue(name, out info) || (info.Attributes & FileAttributes.ReparsePoint) != 0 || info.Length != p.size || info.LastWriteTimeUtc.Ticks != p.mtime)
                return false;
            files.Remove(name);
        }

        return files.Count == 0;
    }

    string Archive(byte[] session, out bool checkedFiles)
    {
        var parent = Path.Combine(store, "Final", Path.GetFileNameWithoutExtension(album.db));
        Directory.CreateDirectory(parent);
        string tag = DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8);
        string dest = Path.Combine(parent, tag), tmp = dest + ".partial";
        Directory.CreateDirectory(tmp);
        var utf = new UTF8Encoding(false);
        Durable(Path.Combine(tmp, "sesi.xml"), session);
        Durable(Path.Combine(tmp, "pilihan.json"), utf.GetBytes(new JavaScriptSerializer().Serialize(scan.votes)));
        Durable(Path.Combine(tmp, "tersisa.txt"), utf.GetBytes(FilesFor(album.live, false, scan.votes)));
        Durable(Path.Combine(tmp, "sampah.txt"), utf.GetBytes(FilesFor(album.deleted, true, scan.votes)));
        checkedFiles = false;
        try
        {
            checkedFiles = FolderMatches(album.root, album.live, false) && (Directory.Exists(album.trash) ? FolderMatches(album.trash, album.deleted, true) : album.deleted.Count == 0) && album.log.undo.All(s => album.deleted.Contains(s));
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }

        string report = "PhotoPad " + Release.Number + "    " + DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "\r\n" + album.root + "\r\nTerakhir  " + album.log.current + "\r\nTersisa  " + album.live.Count + "\r\nSampah  " + album.deleted.Count + "\r\nDilihat  " + album.seen.Count + "\r\n" + (checkedFiles ? "Nama, ukuran dan waktu modifikasi cocok." : "Daftar file di disk belum terverifikasi.") + "\r\nCadangan catatan kurasi. Foto asli tidak disalin.";
        Durable(Path.Combine(tmp, "ringkasan.txt"), utf.GetBytes(report));
        Directory.Move(tmp, dest);
        return dest;
    }

    void FinishSession()
    {
        if (album == null || finishing || confirm != null)
            return;
        ResetPad();
        CancelSeek();
        finishing = true;
        bool close = false;
        try
        {
            using (var dialog = new Form())
            {
                var screen = Screen.FromControl(this).WorkingArea;
                double scale = Math.Max(.86, Math.Min(2.25, Math.Min(screen.Width / 1020.0, screen.Height / 690.0)));
                Func<int, int> px = n => (int)Math.Round(n * scale);
                dialog.Text = "PhotoPad   /   Selesai & Simpan";
                dialog.AutoScaleMode = AutoScaleMode.None;
                dialog.StartPosition = FormStartPosition.CenterParent;
                dialog.FormBorderStyle = FormBorderStyle.FixedDialog;
                dialog.MinimizeBox = dialog.MaximizeBox = false;
                dialog.BackColor = panel;
                dialog.ForeColor = Color.White;
                dialog.ClientSize = new Size(px(570), px(394));
                dialog.Font = new Font("Segoe UI", px(15), GraphicsUnit.Pixel);
                Func<string, int, int, int, int, Label> label = (text, x, y, w, h) =>
                {
                    var l = new Label
                    {
                        Text = text,
                        Bounds = new Rectangle(px(x), px(y), px(w), px(h)),
                        TextAlign = ContentAlignment.MiddleLeft,
                        UseMnemonic = false,
                        AutoEllipsis = true
                    };
                    dialog.Controls.Add(l);
                    return l;
                };
                var title = label("Menyimpan dan memeriksa sesi...", 24, 12, 522, 47);
                title.Font = new Font("Segoe UI", px(22), FontStyle.Bold, GraphicsUnit.Pixel);
                title.ForeColor = mint;
                label(Path.GetFileName(album.root) + "    /    " + album.log.current, 24, 60, 522, 28).ForeColor = muted;
                int unseen = album.live.Count(s => !album.seen.Contains(s.Key));
                string[] names =
                {
                    "Tersisa",
                    "Di Sampah",
                    "Belum dilihat"
                };
                int[] counts =
                {
                    album.live.Count,
                    album.deleted.Count,
                    unseen
                };
                for (int i = 0; i < 3; i++)
                {
                    int x = 24 + 176 * i;
                    var n = label(counts[i].ToString("N0", System.Globalization.CultureInfo.GetCultureInfo("id-ID")), x, 104, 167, 43);
                    n.BackColor = bg;
                    n.Font = new Font("Segoe UI", px(24), FontStyle.Bold, GraphicsUnit.Pixel);
                    n.TextAlign = ContentAlignment.BottomCenter;
                    var cap = label(names[i], x, 147, 167, 33);
                    cap.BackColor = bg;
                    cap.ForeColor = muted;
                    cap.TextAlign = ContentAlignment.TopCenter;
                }

                var note = label("Menyiapkan cadangan lokal dan memeriksa daftar foto...", 24, 190, 522, 75);
                var pathBox = new TextBox
                {
                    ReadOnly = true,
                    Multiline = true,
                    BorderStyle = BorderStyle.None,
                    BackColor = panel,
                    ForeColor = muted,
                    Bounds = new Rectangle(px(24), px(267), px(522), px(57)),
                    Font = new Font("Segoe UI", px(12), GraphicsUnit.Pixel),
                    TabStop = false
                };
                dialog.Controls.Add(pathBox);
                Func<string, int, int, Button> btn = (text, x, w) =>
                {
                    var b = new Button
                    {
                        Text = text,
                        Bounds = new Rectangle(px(x), px(332), px(w), px(42)),
                        Enabled = false,
                        FlatStyle = FlatStyle.Flat,
                        BackColor = Color.FromArgb(47, 55, 67),
                        ForeColor = Color.White
                    };
                    b.FlatAppearance.BorderSize = 0;
                    dialog.Controls.Add(b);
                    return b;
                };
                var back = btn("Kembali ke foto", 24, 181);
                back.DialogResult = DialogResult.Cancel;
                dialog.CancelButton = back;
                var quit = btn("Tutup PhotoPad", 344, 202);
                quit.BackColor = Color.FromArgb(28, 100, 190);
                quit.DialogResult = DialogResult.OK;
                bool busy = true;
                string saved = null;
                var export = btn("Ekspor / Lanjut", 208, 154);
                back.Width = px(170);
                quit.Left = px(371);
                quit.Width = px(175);
                var bar = new ProgressBar
                {
                    Bounds = new Rectangle(px(24), px(248), px(522), px(10)),
                    Visible = false
                };
                dialog.Controls.Add(bar);
                bar.BringToFront();
                CancellationTokenSource cancel = null;
                export.Click += async (sender, args) =>
                {
                    if (cancel != null)
                    {
                        cancel.Cancel();
                        export.Enabled = false;
                        return;
                    }

                    string parent;
                    using (var picker = new FolderBrowserDialog())
                    {
                        picker.Description = "Pilih folder tujuan baru, folder induk ekspor, atau folder .partial dari PhotoPad 3.8 atau lebih baru untuk melanjutkan.";
                        if (picker.ShowDialog(dialog) != DialogResult.OK)
                            return;
                        parent = picker.SelectedPath;
                    }

                    string job = null;
                    try
                    {
                        job = FindJob(parent, album);
                    }
                    catch (Exception err)
                    {
                        Audit.Log("target_error", 0, 0, 0, err);
                        MessageBox.Show(dialog, err.Message);
                        return;
                    }

                    if (job != null && !IsPartial(parent))
                    {
                        var choice = MessageBox.Show(dialog, "Ada ekspor yang belum selesai di\n" + job + "\n\nYa untuk melanjutkan, Tidak untuk membuat salinan baru.", "Lanjutkan ekspor?", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
                        if (choice == DialogResult.Cancel)
                            return;
                        if (choice == DialogResult.Yes)
                            parent = job;
                    }

                    bool resume = IsPartial(parent);
                    long size = album.live.SelectMany(p => p.parts).Sum(p => p.size);
                    if (MessageBox.Show(dialog, resume ? "Lanjutkan ekspor ke\n" + parent + "?\n\nFoto yang sudah ada diperiksa ulang (SHA-256). Hanya yang belum lengkap yang disalin." : "Salin " + album.live.Count + " foto tersisa, termasuk pasangan RAW bila ada (" + (size / 1000000000.0).ToString("0.00") + " GB), dan catatan kurasi ke subfolder baru di\n" + parent + "?\n\nFoto di Sampah tidak disalin. Sumber tetap utuh.", "Ekspor hasil kurasi", MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK)
                        return;
                    busy = true;
                    back.Enabled = quit.Enabled = false;
                    export.Text = "Batalkan";
                    cancel = new CancellationTokenSource();
                    bar.Value = 0;
                    bar.Visible = true;
                    title.ForeColor = mint;
                    title.Text = resume ? "Memeriksa salinan sebelumnya..." : "Menyiapkan ekspor...";
                    pathBox.Text = parent;
                    note.Text = "Tunggu sampai verifikasi selesai sebelum melepas drive.";
                    try
                    {
                        var dest = await Task.Run(() => ExportPhotos(album, saved, parent, cancel.Token, (i, total) =>
                        {
                            dialog.BeginInvoke(new Action(() =>
                            {
                                if (cancel != null)
                                {
                                    bar.Value = (int)(100L * i / total);
                                    title.Text = "Terverifikasi   " + i + " / " + total + " file";
                                }
                            }));
                        }));
                        title.Text = "Ekspor selesai dan terverifikasi";
                        note.Text = album.live.Count + " foto tersisa dan catatan kurasi berhasil disalin.\nPemeriksaan SHA-256 cocok. Sumber tetap utuh.";
                        pathBox.Text = dest;
                    }
                    catch (Exception ex)
                    {
                        title.Text = ex is OperationCanceledException ? "Ekspor dibatalkan" : "Ekspor gagal";
                        title.ForeColor = Color.Gold;
                        note.Text = ex is OperationCanceledException ? "Sesi lokal aman. Pilih folder tujuan yang sama untuk melanjutkan." : ex.Message;
                        pathBox.Text = "Jika drive terputus, sambungkan lagi lalu pilih Ekspor / Lanjut dan folder .partial.\r\n" + parent;
                    }
                    finally
                    {
                        cancel.Dispose();
                        cancel = null;
                        busy = false;
                        bar.Visible = false;
                        export.Text = "Ekspor / Lanjut";
                        back.Enabled = quit.Enabled = export.Enabled = true;
                    }
                };
                dialog.FormClosing += (s, e) =>
                {
                    if (busy)
                        e.Cancel = true;
                };
                dialog.Shown += async (s, e) =>
                {
                    try
                    {
                        var bytes = SaveChecked();
                        bool ok = false;
                        var folder = await Task.Run(() => Archive(bytes, out ok));
                        Audit.Log(ok ? "archive" : "archive_check_error", 0, album.live.Count, album.deleted.Count);
                        title.Text = ok ? "Hasil kurasi tersimpan" : "Sesi tersimpan, periksa folder";
                        if (!ok)
                            title.ForeColor = Color.Gold;
                        note.Text = (ok ? "Daftar foto cocok dengan isi folder." : "Daftar di disk belum cocok atau drive tidak terbaca.") + "\nCadangan berisi daftar file, pilihan, dan riwayat Undo.\nFoto tidak disalin. Sampah tetap utuh.";
                        saved = folder;
                        pathBox.Text = folder;
                        quit.Enabled = true;
                        export.Enabled = ok && album.live.Count > 0;
                    }
                    catch (Exception ex)
                    {
                        Audit.Log("archive_error", 0, 0, 0, ex);
                        title.Text = "Penyimpanan belum selesai";
                        title.ForeColor = red;
                        note.Text = ex.Message;
                        pathBox.Text = "Kembali ke foto dan coba simpan lagi.";
                    }
                    finally
                    {
                        busy = false;
                        back.Enabled = true;
                        back.Focus();
                    }
                };
                close = dialog.ShowDialog(this) == DialogResult.OK;
            }
        }
        finally
        {
            finishing = false;
            ResetPad();
            Invalidate();
        }

        if (close)
            Close();
        else
            RefreshFrame();
    }
}
