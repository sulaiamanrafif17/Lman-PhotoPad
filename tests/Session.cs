using System;
using System.IO;
using System.Linq;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using System.Windows.Forms;
using System.Reflection;
using System.Threading;

class Verify
{
    static void Check(bool ok, string name)
    {
        if (!ok)
            throw new Exception(name);
        Console.WriteLine("PASS " + name);
    }

    static string dir, store;
    static void Put(string name, int w = 640, int h = 420)
    {
        using (var b = new Bitmap(w, h))
        using (var g = Graphics.FromImage(b))
        {
            g.Clear(Color.DarkSlateBlue);
            g.FillEllipse(Brushes.Coral, 50, 50, 200, 300);
            g.DrawString(name, SystemFonts.DefaultFont, Brushes.White, 50, 80);
            b.Save(Path.Combine(dir, name), ImageFormat.Jpeg);
        }
    }

    static BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
    static object Call(object app, string name, params object[] args)
    {
        return typeof(PhotoPad).GetMethod(name, flags).Invoke(app, args);
    }

    static void Pump(int ms)
    {
        var sw = Stopwatch.StartNew();
        while (sw.ElapsedMilliseconds < ms)
        {
            Application.DoEvents();
            Thread.Sleep(6);
        }
    }

    static Form Start(string arg = null)
    {
        var a = (Form)Activator.CreateInstance(typeof(PhotoPad), flags, null, new object[] { arg }, null);
        a.Show();
        Pump(130);
        return a;
    }

    static Shot Now(Form a)
    {
        return (Shot)typeof(PhotoPad).GetProperty("current", flags).GetValue(a, null);
    }

    static ConcertScan Scanner(Form a)
    {
        return (ConcertScan)typeof(PhotoPad).GetField("scan", flags).GetValue(a);
    }

    static object Field(object o, string n)
    {
        return o.GetType().GetField(n, flags).GetValue(o);
    }

    static void Set(object o, string n, object val)
    {
        o.GetType().GetField(n, flags).SetValue(o, val);
    }

    [STAThread]
    static int Main()
    {
        try
        {
            typeof(PhotoPad).GetMethod("SetProcessDPIAware", BindingFlags.Static | BindingFlags.NonPublic).Invoke(null, null);
            Application.EnableVisualStyles();
            string root = Samples.Root();
            dir = Directory.CreateDirectory(Path.Combine(root, "pics")).FullName;
            store = Path.Combine(root, "store");
            typeof(PhotoPad).GetField("store", BindingFlags.NonPublic | BindingFlags.Static).SetValue(null, store);
            Put("1.jpg");
            Put("2.jpg");
            Put("3.jpg");
            using (var a = Start(dir))
            {
                for (int n = 0; n < 100 && !(bool)Call(a, "Ready"); n++)
                    Pump(60);
                var book = (Album)Field(a, "album");
                var prefTimer = new System.Windows.Forms.Timer
                {
                    Interval = 125
                };
                bool prefsOk = false;
                prefTimer.Tick += (sender, args) =>
                {
                    var dialog = Application.OpenForms.Cast<Form>().FirstOrDefault(d => d.Text.Contains("Selera & audit"));
                    if (dialog == null)
                        return;
                    prefTimer.Stop();
                    var slider = dialog.Controls.OfType<TrackBar>().Single();
                    dialog.Controls.OfType<CheckBox>().Single().Checked = false;
                    slider.Value = 6;
                    prefsOk = slider.Enabled && dialog.Controls.OfType<TextBox>().Single().Text.Contains("audit38");
                    dialog.Controls.OfType<Button>().Single(b => b.Text == "Terapkan").PerformClick();
                };
                prefTimer.Start();
                Call(a, "Preferences");
                prefTimer.Dispose();
                Check(prefsOk && Scanner(a).taste.Value == 6, "F4 dialog and manual tolerance");
                Call(a, "Feedback", 1);
                Call(a, "Go", 1);
                Pump(250);
                Call(a, "Apply", "delete");
                Pump(330);
                Check(book.deleted.Count == 1, "one trashed");
                var xml = (byte[])Call(a, "SaveChecked");
                object[] test =
                {
                    xml,
                    false
                };
                string path = (string)Call(a, "Archive", test);
                Check((bool)test[1] && File.ReadAllBytes(Path.Combine(path, "sesi.xml")).SequenceEqual(xml), "verified archive");
                Check(File.ReadAllText(Path.Combine(path, "tersisa.txt")).Contains("Simpan") && File.ReadAllText(Path.Combine(path, "sampah.txt")).Contains("2.jpg"), "choices and trash lists");
                var dst = Directory.CreateDirectory(Path.Combine(root, "out")).FullName;
                var done = PhotoPad.ExportPhotos(book, path, dst, CancellationToken.None, (i, n) =>
                {
                });
                Check(File.Exists(Path.Combine(done, "Catatan", "sesi.xml")) && !File.Exists(Path.Combine(done, "2.jpg")) && book.live.SelectMany(j => j.parts).All(p => File.ReadAllBytes(Path.Combine(dir, p.name)).SequenceEqual(File.ReadAllBytes(Path.Combine(done, p.name)))), "verified export without trash");
                var cts = new CancellationTokenSource();
                try
                {
                    PhotoPad.ExportPhotos(book, path, dst, cts.Token, (i, n) => cts.Cancel());
                    throw new Exception("cancel failed");
                }
                catch (OperationCanceledException)
                {
                }

                Check(Directory.GetDirectories(dst, "*.partial").Length == 1 && Directory.Exists(done), "cancel leaves incomplete separate");
                var stage = Directory.GetDirectories(dst, "*.partial").Single();
                File.WriteAllText(Path.Combine(stage, "Catatan", Guid.NewGuid().ToString("N") + ".part"), "test");
                var held = Directory.GetFiles(stage, "*.jpg").Single();
                var original = File.ReadAllBytes(held);
                File.WriteAllBytes(held, new byte[original.Length]);
                try
                {
                    PhotoPad.ExportPhotos(book, path, stage, CancellationToken.None, (i, n) =>
                    {
                    });
                    throw new Exception("corrupt not caught");
                }
                catch (IOException)
                {
                }

                Check(File.ReadAllBytes(held).All(v => v == 0), "hash mismatch never overwritten");
                File.WriteAllBytes(held, original);
                var moved = Path.Combine(root, "reconnected");
                Directory.Move(dst, moved);
                dst = moved;
                stage = Directory.GetDirectories(dst, "*.partial").Single();
                Check((string)typeof(PhotoPad).GetMethod("FindJob", flags | BindingFlags.Static).Invoke(null, new object[] { dst, book }) == stage, "find compatible pending job");
                var resumed = PhotoPad.ExportPhotos(book, path, stage, CancellationToken.None, (i, n) =>
                {
                });
                Check(Directory.GetFiles(resumed, "*.jpg").Length == 2 && !Directory.Exists(stage), "resume after destination remount");
                Audit.Drain();
                string log = File.ReadAllText(Audit.Location);
                Check(log.Contains("resume_start") && log.Contains("export_error") && log.Contains("\t1\t1\t-") && !log.Contains("1.jpg") && !log.Contains(dir), "audit local, reuse count and privacy");
                Put("extra.jpg");
                try
                {
                    PhotoPad.ExportPhotos(book, path, dst, CancellationToken.None, (i, n) =>
                    {
                    });
                    throw new Exception("change not detected");
                }
                catch (IOException)
                {
                }

                Check(Directory.GetDirectories(dst).Length == 3, "changed source blocked");
                object[] different =
                {
                    xml,
                    true
                };
                Call(a, "Archive", different);
                Check(!(bool)different[1], "unexpected file produces warning");
                File.Move(Path.Combine(dir, "extra.jpg"), Path.Combine(root, "extra.jpg"));
                var timer = new System.Windows.Forms.Timer
                {
                    Interval = 100
                };
                int step = 0;
                bool passed = false;
                timer.Tick += (s, e) =>
                {
                    var d = Application.OpenForms.Cast<Form>().FirstOrDefault(f => f != a && f.Visible);
                    if (d == null)
                        return;
                    var b = d.Controls.OfType<Button>().FirstOrDefault(x => x.Text == "Kembali ke foto");
                    if (b == null || !b.Enabled)
                        return;
                    timer.Stop();
                    var exit = d.Controls.OfType<Button>().First(x => x.Text == "Tutup PhotoPad");
                    var title = d.Controls.OfType<Label>().First().Text;
                    Console.WriteLine(title);
                    passed = step == 0 ? !exit.Enabled : exit.Enabled && title == "Hasil kurasi tersimpan";
                    if (step == 0)
                        b.PerformClick();
                    else
                        exit.PerformClick();
                };
                using (var l = File.Open(book.db + ".new", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None))
                {
                    timer.Start();
                    Call(a, "FinishSession");
                    Check(passed && !a.IsDisposed, "locked save cannot finish");
                }

                step = 1;
                passed = false;
                timer.Start();
                Call(a, "FinishSession");
                timer.Dispose();
                Check(passed && a.IsDisposed, "finish and close");
            }

            using (var b = Start())
            {
                Pump(400);
                Check(Scanner(b).taste.Value == 6, "manual preference persisted");
                Check(Now(b).Name == "3.jpg", "resume");
                Call(b, "Apply", "undo");
                Check(File.Exists(Path.Combine(dir, "2.jpg")), "undo after finish");
                b.Close();
            }

            return 0;
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            return 1;
        }
    }
}
