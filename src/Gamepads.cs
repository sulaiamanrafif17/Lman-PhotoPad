using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Runtime.InteropServices;
using Windows.Gaming.Input;
using System.Windows.Forms;
using System.Drawing;
using System.Web.Script.Serialization;

class PadState
{
    public int buttons, x, y, lt, rt;
    public bool[] raw;
    public double[] axes;
    public int hat;
    public string id, label;
    public bool locked;
    public bool Neutral
    {
        get
        {
            return buttons == 0 && lt < 70 && rt < 70 && (raw == null || !raw.Any(z => z));
        }
    }
}

public class PadMap
{
    public static PadMap Standard()
    {
        return new PadMap
        {
            buttons = Enumerable.Range(0, 16).ToArray(),
            x = -1,
            y = -1
        };
    }

    public bool Same(PadMap m)
    {
        return m != null && buttons.SequenceEqual(m.buttons) && x == m.x && y == m.y && flip == m.flip;
    }

    public bool Valid(int count)
    {
        return buttons != null && buttons.Length == 16 && buttons.All(i => i >= -1 && i < count) && buttons.Where(i => i >= 0).Distinct().Count() == buttons.Count(i => i >= 0);
    }

    public int[] buttons = new int[]
    {
        5,
        4,
        0,
        1,
        2,
        3,
        8,
        9,
        10,
        11,
        12,
        13,
        14,
        15,
        7,
        6
    };
    public int x = 2, y = 3;
    public bool flip = false;
    public static PadMap Generic()
    {
        return new PadMap
        {
            buttons = new[]
            {
                5,
                4,
                1,
                2,
                0,
                3,
                8,
                9,
                10,
                11,
                -1,
                -1,
                -1,
                -1,
                7,
                6
            }
        };
    }

    // WGP12 in PS3 mode reports different button numbers from GetButtonLabel.
    // Indices are zero-based. The device dialog uses one-based button numbers.
    public static bool IsWgp12(string key, int count)
    {
        return count == 15 && key != null && key.StartsWith("r9571-1397-", StringComparison.Ordinal);
    }

    public static PadMap DefaultFor(string key, int count)
    {
        if (!IsWgp12(key, count))
            return Generic();
        return new PadMap
        {
            buttons = new[]
            {
                7,
                6,
                0,
                1,
                3,
                4,
                11,
                10,
                13,
                14,
                -1,
                -1,
                -1,
                -1,
                9,
                8
            }
        };
    }
}

public class PadPrefs
{
    public Dictionary<string, Dictionary<string, PadMap>> profiles = new Dictionary<string, Dictionary<string, PadMap>>();
    public Dictionary<string, string> activeNames = new Dictionary<string, string>();
    public bool upgradedWgp;
    public PadPrefs Copy()
    {
        var j = new JavaScriptSerializer();
        return j.Deserialize<PadPrefs>(j.Serialize(this));
    }

    public Dictionary<string, PadMap> Profiles(string group)
    {
        Dictionary<string, PadMap> result;
        if (!profiles.TryGetValue(group, out result) || result == null)
            profiles[group] = result = new Dictionary<string, PadMap>();
        return result;
    }

    public bool vibration = true;
    public ViewPrefs layout = new ViewPrefs();
    public string selected = "auto";
    public int scale = 0;
    public Dictionary<string, PadMap> maps = new Dictionary<string, PadMap>();
}

partial class PadHub
{
    [DllImport("xinput1_4.dll")]
    static extern int XInputGetState(int i, [Out] byte[] b);
    [DllImport("winmm.dll")]
    static extern int joyGetPosEx(int i, [In, Out] int[] b);
    [DllImport("winmm.dll")]
    static extern int joyGetNumDevs();
    public const int LB = 0x100, RB = 0x200;
    public static int[] action =
    {
        RB,
        LB,
        4096,
        8192,
        16384,
        32768,
        32,
        16,
        64,
        128,
        1,
        2,
        4,
        8,
        0,
        0
    };
    public static string[] names =
    {
        "RB / Berikutnya",
        "LB / Sebelumnya",
        "Review / A",
        "Trash / B",
        "Undo / X",
        "Redo / Y",
        "Back",
        "Start",
        "Compare / L3",
        "Fit / R3",
        "Up",
        "Down",
        "Left",
        "Right",
        "Zoom +",
        "Zoom −"
    };
    public PadPrefs prefs = new PadPrefs();
    public bool recoveredSettings;
    readonly string path;
    public Dictionary<string, string> choices = new Dictionary<string, string>();
    Dictionary<string, RawGameController> rawPads = new Dictionary<string, RawGameController>();
    Dictionary<string, Gamepad> gamepads = new Dictionary<string, Gamepad>();
    public string active = "";
    public bool manualRaw = false;
    DateTime refresh;
    public PadHub(string folder)
    {
        path = Path.Combine(folder, "controllers31.json");
        foreach (string source in new[]
        {
            path,
            path + ".bak"
        }

        )
        {
            if (!File.Exists(source))
                continue;
            try
            {
                var p = new JavaScriptSerializer().Deserialize<PadPrefs>(File.ReadAllText(source));
                if (p != null && p.maps != null && !String.IsNullOrEmpty(p.selected) && p.scale >= 0 && p.scale <= 4)
                {
                    prefs = p;
                    recoveredSettings = source != path;
                    break;
                }
            }
            catch (Exception ex)
            {
                Audit.Log("pad_settings_error", 0, 0, 0, ex);
            }
        }

        if (prefs.layout == null)
            prefs.layout = new ViewPrefs();
        prefs.layout.Normalize();
        if (prefs.scale < 4)
            prefs.layout.ui = ViewPrefs.Presets[prefs.scale];
        foreach (var k in prefs.maps.Where(v => v.Value == null || v.Value.buttons == null || v.Value.buttons.Length != 16).Select(v => v.Key).ToList())
            prefs.maps.Remove(k);
        if (prefs.profiles == null)
            prefs.profiles = new Dictionary<string, Dictionary<string, PadMap>>();
        if (prefs.activeNames == null)
            prefs.activeNames = new Dictionary<string, string>();
        // Migrate only the legacy generic layout on the previously selected receiver.
        PadMap prior;
        if (!prefs.upgradedWgp && prefs.selected.StartsWith("r9571-1397-", StringComparison.Ordinal) && prefs.maps.TryGetValue(prefs.selected, out prior) && prior.buttons.SequenceEqual(PadMap.Generic().buttons))
        {
            prior.buttons = PadMap.DefaultFor(prefs.selected, 15).buttons;
            prefs.maps[WgpKey] = prior;
            prefs.selected = "auto";
        }

        prefs.upgradedWgp = true;
    }

    public void Save()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path));
        string tmp = path + Guid.NewGuid().ToString("N") + ".tmp";
        var bytes = System.Text.Encoding.UTF8.GetBytes(new JavaScriptSerializer().Serialize(prefs));
        using (var f = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
        {
            f.Write(bytes, 0, bytes.Length);
            f.Flush(true);
        }

        if (File.Exists(path))
            File.Replace(tmp, path, recoveredSettings ? null : path + ".bak");
        else
            File.Move(tmp, path);
        recoveredSettings = false;
        refresh = DateTime.MinValue;
    }

    static PadState Xbox(int slot)
    {
        var b = new byte[16];
        if (XInputGetState(slot, b) != 0)
            return null;
        return new PadState
        {
            buttons = BitConverter.ToUInt16(b, 4),
            lt = b[6],
            rt = b[7],
            x = BitConverter.ToInt16(b, 12),
            y = BitConverter.ToInt16(b, 14)
        };
    }

    static PadState Legacy(int slot)
    {
        int[] j = new int[13];
        j[0] = 52;
        j[1] = 255;
        if (joyGetPosEx(slot, j) != 0)
            return null;
        var state = new PadState
        {
            raw = new bool[32],
            axes = new double[6],
            hat = j[10] == 65535 ? 0 : 1 + ((j[10] + 2250) / 4500) % 8
        };
        for (int n = 0; n < 32; n++)
            state.raw[n] = (j[8] & (1 << n)) != 0;
        for (int n = 0; n < 6; n++)
            state.axes[n] = j[n + 2] / 65535.0;
        return state;
    }

    static string Id(RawGameController d)
    {
        string product = d.HardwareVendorId + "-" + d.HardwareProductId + "-";
        try
        {
            var id = d.NonRoamableId;
            if (!String.IsNullOrEmpty(id))
                return product + id;
        }
        catch
        {
        }

        return product + d.DisplayName + "-" + d.ButtonCount + "-" + d.AxisCount;
    }

    static string DistinctKey(Dictionary<string, string> keys, string name)
    {
        int n = 1;
        string key = name;
        while (keys.ContainsKey(key))
            key = name + "#" + (++n);
        return key;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    struct Caps
    {
        public ushort vendor, model;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string name;
        [MarshalAs(UnmanagedType.ByValArray, SizeConst = 19)]
        public uint[] data;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string reg;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        public string driver;
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)]
    static extern int joyGetDevCaps(UIntPtr id, out Caps caps, int size);
    static string JoyKey(int slot)
    {
        Caps c;
        var key = "j" + slot;
        if (joyGetDevCaps((UIntPtr)(uint)slot, out c, Marshal.SizeOf(typeof(Caps))) == 0)
            key += ":" + c.vendor + "-" + c.model + "-" + c.name;
        return key;
    }

    public void Discover()
    {
        refresh = DateTime.UtcNow.AddMilliseconds(700);
        var devices = new Dictionary<string, string>();
        rawPads.Clear();
        gamepads.Clear();
        try
        {
            for (int i = 0; i < 4; i++)
                if (Xbox(i) != null)
                    devices["x" + i] = "XInput " + (i + 1);
        }
        catch
        {
        }

        try
        {
            int n = 0;
            foreach (var pad in Gamepad.Gamepads)
            {
                string key = "g" + n, desc = "Windows Gamepad " + (n + 1);
                n++;
                try
                {
                    var d = RawGameController.FromGameController(pad);
                    if (d != null)
                    {
                        key = "g" + Id(d);
                        if (!string.IsNullOrEmpty(d.DisplayName))
                            desc = d.DisplayName;
                    }
                }
                catch
                {
                }

                key = DistinctKey(devices, key);
                gamepads[key] = pad;
                devices[key] = desc;
            }
        }
        catch
        {
        }

        try
        {
            foreach (var d in RawGameController.RawGameControllers)
            {
                if (d.ButtonCount < 2)
                    continue;
                string k = DistinctKey(devices, "r" + Id(d));
                rawPads[k] = d;
                devices[k] = "Raw · " + d.DisplayName;
            }
        }
        catch
        {
        }

        try
        {
            for (int i = 0; i < Math.Min(16, joyGetNumDevs()); i++)
                if (Legacy(i) != null)
                    devices[JoyKey(i)] = "Joystick " + (i + 1);
        }
        catch
        {
        }

        choices = devices;
        active = ResolveDevice(prefs.selected);
    }

    // Some Windows sessions return a hardware-based ID in place of the per-device ID.
    // Unknown devices cannot use file actions without an explicit map.
    public string ResolveDevice(string requested)
    {
        if (requested == "auto")
            return AutoDevice;
        if (choices.ContainsKey(requested) || !requested.StartsWith("r", StringComparison.Ordinal))
            return requested;
        string[] parts = requested.Split('-');
        int vendor, product;
        if (parts.Length < 3 || !int.TryParse(parts[0].Substring(1), out vendor) || !int.TryParse(parts[1], out product))
            return requested;
        string prefix = "r" + vendor + "-" + product + "-";
        var candidates = choices.Keys.Where(k => k.StartsWith(prefix, StringComparison.Ordinal)).ToArray();
        return candidates.Length == 1 ? candidates[0] : requested;
    }

    public string AutoDevice
    {
        get
        {
            return choices.Keys.OrderBy(k => "xgrj".IndexOf(k[0])).FirstOrDefault() ?? "";
        }
    }

    public static PadState Standard(GamepadReading r)
    {
        var b = r.Buttons;
        int keys = 0;
        var bits = new[]
        {
            GamepadButtons.RightShoulder,
            GamepadButtons.LeftShoulder,
            GamepadButtons.A,
            GamepadButtons.B,
            GamepadButtons.X,
            GamepadButtons.Y,
            GamepadButtons.View,
            GamepadButtons.Menu,
            GamepadButtons.LeftThumbstick,
            GamepadButtons.RightThumbstick,
            GamepadButtons.DPadUp,
            GamepadButtons.DPadDown,
            GamepadButtons.DPadLeft,
            GamepadButtons.DPadRight
        };
        for (int i = 0; i < bits.Length; i++)
            if ((b & bits[i]) != 0)
                keys |= action[i];
        return new PadState
        {
            buttons = keys,
            x = (int)(r.RightThumbstickX * 32767),
            y = (int)(r.RightThumbstickY * 32767),
            lt = (int)(r.LeftTrigger * 255),
            rt = (int)(r.RightTrigger * 255)
        };
    }

    public static int Axis(double[] axes, int i)
    {
        return i < 0 || i >= axes.Length ? 0 : (int)((axes[i] * 2 - 1) * 32767);
    }

    public static void Map(PadState s, PadMap m)
    {
        if (s.hat >= 1 && s.hat <= 8)
            s.buttons |= new[]
            {
                0,
                1,
                9,
                8,
                10,
                2,
                6,
                4,
                5
            }[s.hat];
        for (int i = 0; i < 16; i++)
        {
            int n = m.buttons[i];
            if (n < 0 || n >= s.raw.Length || !s.raw[n])
                continue;
            if (i == 14)
                s.rt = 255;
            else if (i == 15)
                s.lt = 255;
            else
                s.buttons |= action[i];
        }

        s.x = Axis(s.axes, m.x);
        s.y = Axis(s.axes, m.y) * (m.flip ? 1 : -1);
    }

    public const string WgpKey = "Fantech.WGP12.Raw15";
    public static string MapKey(string key, int count)
    {
        return PadMap.IsWgp12(key, count) ? WgpKey : key;
    }

    public static string Group(string key, int count, bool standard)
    {
        if (standard)
            return "Standard";
        if (PadMap.IsWgp12(key, count))
            return WgpKey;
        return "Raw-" + count;
    }

    public PadMap ActiveMap(string key, int count, bool standard)
    {
        PadMap map;
        if (!prefs.maps.TryGetValue(standard ? key : MapKey(key, count), out map))
            prefs.maps.TryGetValue(key, out map);
        if (map == null || !map.Valid(count))
            return null;
        if (!standard && key.StartsWith("r9571-1397-") && count != 15)
            return null;
        return map;
    }

    public static int Value(PadState s, int i)
    {
        if (i < 0)
            return 0;
        if (s.raw != null)
            return i < s.raw.Length && s.raw[i] ? 255 : 0;
        return i == 14 ? s.rt : i == 15 ? s.lt : (s.buttons & action[i]) != 0 ? 255 : 0;
    }

    public void Bind(string key, PadState s)
    {
        bool standard = s.raw == null;
        int count = standard ? 16 : s.raw.Length;
        var m = ActiveMap(key, count, standard);
        if (standard)
        {
            if (m == null)
                return;
            int bits = 0;
            for (int i = 0; i < 14; i++)
                if (Value(s, m.buttons[i]) > 130)
                    bits |= action[i];
            int right = Value(s, m.buttons[14]), left = Value(s, m.buttons[15]);
            s.buttons = bits;
            s.rt = right;
            s.lt = left;
            if (m.flip)
                s.y = -s.y;
            return;
        }

        bool known = PadMap.IsWgp12(key, count);
        s.locked = m == null || (!known && prefs.selected != "auto" && key != prefs.selected);
        if (m == null)
        {
            m = PadMap.DefaultFor(key, count);
            m.x = m.y = -1;
        }

        Map(s, m);
    }

    public PadState ReadDevice(string key, bool mapped = true)
    {
        try
        {
            if (String.IsNullOrEmpty(key) || !choices.ContainsKey(key))
                return null;
            PadState s = null;
            if (key[0] == 'x')
                s = Xbox(int.Parse(key.Substring(1)));
            if (key[0] == 'g')
                s = Standard(gamepads[key].GetCurrentReading());
            if (key[0] == 'r')
            {
                var d = rawPads[key];
                var hats = new GameControllerSwitchPosition[d.SwitchCount];
                s = new PadState
                {
                    raw = new bool[d.ButtonCount],
                    axes = new double[d.AxisCount]
                };
                d.GetCurrentReading(s.raw, hats, s.axes);
                s.hat = hats.Length > 0 ? (int)hats[0] : 0;
            }

            if (key[0] == 'j')
                s = Legacy(int.Parse(key.Substring(1).Split(':')[0]));
            if (s == null)
                return null;
            if (mapped)
                Bind(key, s);
            s.id = key;
            s.label = choices[key];
            return s;
        }
        catch
        {
            return null;
        }
    }

    public PadState Poll()
    {
#if PHOTOPAD_TEST
        // An attached controller must not operate test windows on the build machine.
        return null;
#else
        if (DateTime.UtcNow >= refresh)
            Discover();
        var s = ReadDevice(active);
        manualRaw = s != null && s.locked;
        return s;
#endif
    }
}

partial class PhotoPad
{
    PadHub hub;
    string padId = "", padToast = "";
    DateTime padUntil;
    bool startedPad, seenPad;
    int ax, ay, lt, rt;
    void PadEvent(string text)
    {
        padToast = text;
        padUntil = DateTime.Now.AddSeconds(5);
        Invalidate();
    }

    void ResetPad()
    {
        armed = false;
        hold = old = trigger = repeat = ax = ay = lt = rt = 0;
        backUsed = false;
    }

    int Read()
    {
        if (padToast != "" && DateTime.Now > padUntil)
        {
            padToast = "";
            Invalidate();
        }

        return HandlePad(hub.Poll());
    }

    int HandlePad(PadState s)
    {
        string next = s == null ? "" : s.id;
        if (!startedPad || padId != next)
        {
            bool dropped = padId != "";
            if (dropped)
                Audit.Log("pad_drop");
            if (s != null)
                Audit.Log("pad_connected");
            hub.rumble.Stop();
            ResetPad();
            padId = next;
            pad = s == null ? "Stik offline" : s.raw != null && PadMap.IsWgp12(s.id, s.raw.Length) ? "WGP12" : s.label;
            if (dropped && s == null)
                PadEvent("Gamepad terputus. Menunggu koneksi kembali…");
            else if (dropped)
                PadEvent("Gamepad sebelumnya terputus atau diganti. Aktif   /   " + pad);
            else if (s != null && startedPad)
                PadEvent((seenPad ? "Gamepad tersambung kembali   ·   " : "Gamepad terhubung   ·   ") + pad);
            if (s != null && hub.manualRaw)
                PadEvent((dropped ? "Gamepad lama terputus atau diganti. " : seenPad ? "Gamepad tersambung kembali. " : "Gamepad terdeteksi. ") + "Atur tombol di F2 sebelum menghapus.");
            startedPad = true;
            seenPad |= s != null;
            Invalidate();
        }

        if (s == null)
        {
            ResetPad();
            return 0;
        }

        ax = s.x;
        ay = s.y;
        lt = s.lt;
        rt = s.rt;
        if (!armed && !s.Neutral)
        {
            lt = rt = 255;
            return 0;
        }

        // Unknown layouts must explicitly assign destructive actions before use.
        if (hub.manualRaw && (s.buttons & (8192 | 32768 | 16384 | 4096)) != 0 && padToast == "")
            PadEvent("Tombol terkunci. Buka F2 dan simpan profil stik.");
        return hub.manualRaw ? s.buttons & ~(8192 | 32768 | 16384 | 4096) : s.buttons;
    }

    void Settings()
    {
        if (confirm != null)
            return;
        ResetPad();
        using (var d = new InputSettings(hub))
        {
            if (d.ShowDialog(this) == DialogResult.OK)
            {
                hub.Discover();
                ResetPad();
                Invalidate();
            }
        }
    }
}
