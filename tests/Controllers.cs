using System;
using System.IO;
using System.Linq;
using System.Windows.Forms;
using Windows.Gaming.Input;

partial class PhotoPad
{
    static void Assert(bool pass, string test)
    {
        if (!pass)
            throw new Exception(test);
        Console.WriteLine("PASS " + test);
    }

    public static void NavTest()
    {
        SetProcessDPIAware();
        Application.EnableVisualStyles();
        string root = Samples.Root();
        store = Directory.CreateDirectory(Path.Combine(root, "state")).FullName;
        var folder = Directory.CreateDirectory(Path.Combine(root, "fixture")).FullName;
        Samples.Photos(folder);
        Samples.LegacyProfile(store);
        using (var p = new PhotoPad(folder))
        {
            p.CreateControl();
            p.Open(folder);
            p.pos = 3;
            var h = p.hub;
            var saved = h.prefs.maps.Keys.First(k => k.StartsWith("r9571-1397-"));
            Assert(h.prefs.selected == "auto", "legacy stuck Raw migrated to Auto");
            string raw = "r9571-1397-PS3 Controller-15-4";
            h.choices[raw] = "Raw";
            Assert(h.ResolveDevice("r9571-1397-different") == raw, "one same-model device fallback");
            h.choices[raw + "#2"] = "Raw2";
            Assert(h.ResolveDevice("r9571-1397-different") == "r9571-1397-different", "ambiguous device stays offline");
            h.choices.Clear();
            h.choices[saved] = "Saved";
            Assert(h.ResolveDevice(saved) == saved, "explicit selection retained");
            var m = h.prefs.maps[saved];
            Assert(PadMap.IsWgp12(saved, 15), "physical WGP12 ID");
            Assert(PadMap.DefaultFor("r1234-1234-test", 15).buttons.SequenceEqual(PadMap.Generic().buttons), "different device unchanged");
            Assert(PadMap.DefaultFor(saved, 12).buttons.SequenceEqual(PadMap.Generic().buttons), "different layout unchanged");
            Assert(h.ActiveMap(raw, 15, false).Same(m), "reconnect with new ID resolves to calibrated profile");
            int[] measured =
            {
                8,
                7,
                1,
                2,
                4,
                5,
                12,
                11,
                14,
                15,
                0,
                0,
                0,
                0,
                10,
                9
            };
            Assert(m.buttons.Select(x => x + 1).SequenceEqual(measured), "all measured WGP12 assignments");
            Assert(m.buttons.Where(v => v >= 0).Distinct().Count() == m.buttons.Count(v => v >= 0), "each button has one action");
            Assert(m.buttons[0] == 7 && m.buttons[1] == 6 && m.buttons[14] == 9 && m.buttons[15] == 8, "WGP12 LB7 RB8 LT9 RT10");
            Assert(h.prefs.layout.info == 109 && h.prefs.layout.ui == 92, "custom UI unchanged");
            h.Save();
            var savedAgain = new PadHub(store);
            Assert(savedAgain.prefs.maps[saved].buttons.SequenceEqual(m.buttons), "persist bindings on restart");
            int tick = 0;
            Action<PadState, int> step = (s, dt) =>
            {
                tick += dt;
                p.PadInput(p.HandlePad(s), tick);
            };
            Func<int, PadState> direct = b => new PadState
            {
                id = "x0",
                buttons = b
            };
            Func<GamepadButtons, PadState> standard = b =>
            {
                var state = PadHub.Standard(new GamepadReading { Buttons = b });
                state.id = "g0";
                return state;
            };
            Func<int, PadState> physical = i =>
            {
                var state = new PadState
                {
                    id = raw,
                    raw = new bool[15],
                    axes = new[]
                    {
                        .5,
                        .5,
                        .5,
                        .5
                    }
                };
                if (i >= 0)
                    state.raw[i] = true;
                h.Bind(raw, state);
                if (state.locked)
                    throw new Exception("mapped receiver locked");
                return state;
            };
            Assert(physical(0).buttons == 4096 && physical(1).buttons == 8192 && physical(3).buttons == 16384 && physical(4).buttons == 32768, "A B X Y");
            Assert(physical(11).buttons == 32 && physical(10).buttons == 16 && physical(13).buttons == 64 && physical(14).buttons == 128, "Back Start L3 R3");
            Assert(physical(6).buttons == 256 && physical(6).lt == 0 && physical(6).rt == 0, "LB isolated from zoom");
            Assert(physical(7).buttons == 512 && physical(7).lt == 0 && physical(7).rt == 0, "RB isolated from zoom");
            Assert(physical(8).buttons == 0 && physical(8).lt == 255 && physical(9).buttons == 0 && physical(9).rt == 255, "triggers isolated from Back / Start");
            step(physical(-1), 1);
            step(physical(9), 25);
            Assert(p.zoom == 1 && p.pos == 3 && !p.bin && !p.full, "RT zooms in only");
            step(physical(-1), 25);
            step(physical(8), 25);
            Assert(p.zoom == 0 && p.pos == 3 && !p.bin && !p.full, "LT zooms out only");
            step(direct(0), 1);
            step(direct(256), 25);
            Assert(p.pos == 2, "XInput LB prev");
            step(direct(0), 25);
            step(direct(512), 25);
            Assert(p.pos == 3, "XInput RB next");
            step(standard(0), 25);
            step(standard(GamepadButtons.LeftShoulder), 25);
            Assert(p.pos == 2, "Windows LB prev");
            step(standard(0), 25);
            step(standard(GamepadButtons.RightShoulder), 25);
            Assert(p.pos == 3, "Windows RB next");
            step(physical(-1), 25);
            step(physical(6), 25);
            Assert(p.pos == 2, "stored raw button 7 = LB prev");
            step(physical(6), 320);
            Assert(p.pos == 2, "no double step");
            step(physical(6), 60);
            Assert(p.pos == 1, "repeat after 380 ms");
            step(physical(6), 105);
            step(physical(6), 105);
            Assert(p.pos == 0, "stop at first");
            step(physical(-1), 25);
            step(physical(7), 25);
            Assert(p.pos == 1, "stored raw button 8 = RB next");
            step(null, 20);
            step(physical(7), 25);
            Assert(p.pos == 1, "held key blocked on reconnect");
            step(physical(-1), 25);
            step(physical(7), 25);
            Assert(p.pos == 2, "neutral and reconnect");
            step(physical(-1), 25);
            p.pin = p.items[3];
            step(physical(7), 25);
            Assert(p.pos == 4 && p.pin == p.items[3], "compare keeps reference");
            p.pin = null;
            p.pos = 6;
            step(physical(-1), 25);
            step(physical(7), 25);
            Assert(p.pos == 6, "stop at last");
            h.manualRaw = true;
            step(physical(-1), 25);
            step(physical(6), 25);
            Assert(p.pos == 5, "unmapped raw LB prev");
            Assert(p.album.deleted.Count == 0 && p.zoom == 0 && Directory.GetFiles(folder).Length == 7, "no changes to files or zoom");
            h.manualRaw = false;
            step(physical(-1), 25);
            Action wait = () =>
            {
                for (int j = 0; j < 160 && !p.Ready(); j++)
                {
                    Application.DoEvents();
                    System.Threading.Thread.Sleep(15);
                }
            };
            wait();
            step(physical(-1), 20);
            Assert(p.Ready(), "test photo ready");
            var path = Path.Combine(folder, p.current.Name);
            step(physical(1), 20);
            step(physical(1), 400);
            step(physical(-1), 20);
            Assert(File.Exists(path), "short B leaves photo untouched");
            step(physical(1), 25);
            step(physical(1), 699);
            Assert(File.Exists(path), "699 ms still safe");
            step(physical(1), 1);
            step(physical(1), 900);
            step(physical(-1), 20);
            Assert(!File.Exists(path) && p.album.deleted.Count == 1, "hold B on test photo only");
            wait();
            step(physical(-1), 20);
            step(physical(3), 25);
            step(physical(-1), 20);
            Assert(File.Exists(path), "X restores test photo");
            wait();
            step(physical(-1), 20);
            step(physical(4), 25);
            step(physical(-1), 20);
            Assert(!File.Exists(path), "Y redoes test action");
            wait();
            step(physical(-1), 20);
            step(physical(3), 25);
            step(physical(-1), 20);
            Assert(File.Exists(path), "undo leaves fixture intact");
            p.pool.Dispose();
            p.album.Dispose();
        }
    }
}

class Verify
{
    [STAThread]
    public static void Main()
    {
        try
        {
            PhotoPad.NavTest();
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex);
            Environment.ExitCode = 1;
        }
    }
}
