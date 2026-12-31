using System;
using System.IO;
using System.Linq;
using System.Drawing;
using System.Windows.Forms;
using System.Diagnostics;
using System.Threading;

partial class PhotoPad
{
    static void Expect(bool ok, string line)
    {
        if (!ok)
            throw new Exception(line);
        Console.WriteLine("PASS " + line);
    }

    static void Pump(int ms)
    {
        var timer = Stopwatch.StartNew();
        while (timer.ElapsedMilliseconds < ms)
        {
            Application.DoEvents();
            Thread.Sleep(5);
        }
    }

    Rectangle FindBox(string s)
    {
        return descriptions.First(pair => pair.Value.StartsWith(s)).Key;
    }

    void Mouse(string s, bool abort = false)
    {
        Refresh();
        var b = FindBox(s);
        int x = b.Left + b.Width / 2, y = b.Top + b.Height / 2;
        OnMouseMove(new MouseEventArgs(MouseButtons.None, 0, x, y, 0));
        OnMouseDown(new MouseEventArgs(MouseButtons.Left, 1, x, y, 0));
        if (pressed != b || hover != b)
            throw new Exception("pointer " + s);
        OnMouseUp(new MouseEventArgs(MouseButtons.Left, 1, abort ? 1 : x, y, 0));
        Refresh();
    }

    void Key(Keys k)
    {
        var m = new Message();
        ProcessCmdKey(ref m, k);
        Refresh();
    }

    void Checks()
    {
        for (int n = 0; n < 200 && (!Ready() || !scan.data.ContainsKey(current.Key)); n++)
            Pump(50);
        Refresh();
        Expect(current != null && Ready() && order.Count >= 25, "load UI");
        int i = pos;
        Mouse("RB", true);
        Expect(pos == i, "release outside cancels navigation");
        Mouse("RB");
        Expect(pos == i + 1, "RB click");
        Mouse("<  LB");
        Expect(pos == i, "LB click");
        Key(Keys.Tab);
        Expect(AccessibilityObject.GetChildCount() == order.Count && AccessibilityObject.GetFocused().Name == "Buka folder", "Tab and accessible names");
        Key(Keys.Tab);
        Key(Keys.Tab);
        Key(Keys.Space);
        Expect(pin != null, "Space opens Compare");
        Key(Keys.C);
        Expect(pin == null, "C closes Compare");
        Key(Keys.Right);
        Key(Keys.Left);
        Expect(pos == i, "key navigation");
        Mouse("Auto  J");
        Expect(manual, "switch to manual");
        Mouse("Manual  J");
        Expect(!manual, "switch to auto");
        SelectFilter(4);
        Expect(current == null, "empty manual filter");
        Jump(-1, false);
        Expect(pos == -1, "empty filter does not wrap to a negative index");
        SelectFilter(-1);
        Expect(current != null, "exit empty filter");
        for (int n = 0; n < 150 && !Ready(); n++)
            Pump(40);
        Expect(Ready(), "preview loaded again after empty filter");
        Key(Keys.K);
        Expect(scan.Choice(current) == 1, "manual choice");
        Mouse("Tahan B Hapus");
        Expect(confirm == "delete" && order.Count == 2 && seekRect.IsEmpty, "protected shot blocks background input");
        Mouse("B Batal");
        Expect(confirm == null && items.Count == 7, "cancel protected action");
        var p = new PadState
        {
            id = "simulation",
            label = "Sim",
            buttons = 8192
        };
        HandlePad(p);
        armed = true;
        hold = 50;
        HandlePad(null);
        Expect(!armed && hold == 0 && padToast.Contains("terputus"), "disconnect cancels hold");
        Expect(HandlePad(p) == 0 && padToast.Contains("kembali"), "held B blocked on reconnect");
        p.buttons = 0;
        HandlePad(p);
        armed = true;
        hub.manualRaw = false;
        p.buttons = 512;
        Expect(HandlePad(p) == 512, "known controller mapping");
        hub.manualRaw = true;
        p.buttons = 8192;
        Expect(HandlePad(p) == 0, "unknown controller blocks delete");
        HandlePad(null);
        hub.manualRaw = false;
        var a = scan.Get(current);
        a.state = 2;
        a.why = "Wajah utama kurang tajam. Bagian lain terlihat lebih tajam.";
        var rd = scan.data[current.Key];
        rd.Face = rd.Focus = 37;
        rd.Overall = 70;
        rd.FaceCount = 1;
        rd.FaceWidth = 100;
        rd.Refined = true;
        rd.Unclear = false;
        rd.Motion = 0;
        int states = 0;
        foreach (int w in new[]
        {
            968,
            1024,
            1280,
            1440,
            1920,
            2560,
            3840
        }

        )
        {
            int h = Math.Max(670, 9 * w / 16);
            using (var b = new Bitmap(w, h))
            using (var gr = Graphics.FromImage(b))
            {
                foreach (int n in new[]
                {
                    0,
                    1,
                    2
                }

                )
                {
                    var pref = hub.prefs.layout = new ViewPrefs();
                    if (n == 1)
                    {
                        pref.ui = 150;
                        pref.info = 180;
                        pref.chat = 170;
                        pref.column = 70;
                        pref.thumbW = 175;
                        pref.thumbH = 180;
                        pref.width = 20;
                        pref.height = 20;
                    }

                    if (n == 2)
                    {
                        pref.ui = 65;
                        pref.info = 70;
                        pref.chat = 70;
                        pref.column = 155;
                        pref.thumbH = 0;
                    }

                    foreach (bool compare in new[]
                    {
                        false,
                        true
                    }

                    )
                        foreach (bool expand in new[]
                        {
                            false,
                            true
                        }

                        )
                        {
                            pin = compare ? items[1] : null;
                            expandReview = expand;
                            Get(current, quality).meta = "Camera Test    1/50 s    f/6.3    45 mm    ISO 1600    01/01/2000 1:21:46 PM";
                            PaintSize(gr, w, h);
                            foreach (var r in order)
                            {
                                if (r.X < 0 || r.Y < 0 || r.Right > w || r.Bottom > h)
                                    throw new Exception("Clip " + w + " " + n + " " + descriptions[r]);
                                foreach (var q in order)
                                    if (q != r && q.IntersectsWith(r))
                                        throw new Exception("Overlap " + w + " " + n + " " + descriptions[r] + " " + descriptions[q]);
                            }

                            if (area.Height <= 0 || Math.Abs(area.Left + area.Right - w) > 1)
                                throw new Exception("offset");
                            states++;
                        }
                }
            }
        }

        Expect(states == 84, "84 layout states, no overlap or clipped control bounds");
    }

    public static int RunUI()
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        var tmp = Samples.Root();
        store = Path.Combine(tmp, "state");
        var photos = Directory.CreateDirectory(Path.Combine(tmp, "photos")).FullName;
        Samples.Photos(photos);
        using (var p = new PhotoPad(photos))
        {
            p.Show();
            try
            {
                p.Checks();
                return 0;
            }
            catch (Exception ex)
            {
                Console.WriteLine(ex);
                return 1;
            }
            finally
            {
                p.Close();
            }
        }
    }
}

class Verify
{
    [STAThread]
    public static int Main()
    {
        return PhotoPad.RunUI();
    }
}
