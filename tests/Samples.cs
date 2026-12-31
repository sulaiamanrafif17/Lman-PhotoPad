using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Web.Script.Serialization;

internal static class Samples
{
    public static string Root()
    {
        return Directory.CreateDirectory(Path.Combine(Environment.CurrentDirectory, "QA Ü " + Guid.NewGuid().ToString("N"))).FullName;
    }

    public static void Photos(string folder)
    {
        for (int i = 0; i < 7; i++)
        {
            int w = i % 2 == 0 ? 420 : 640, h = i % 2 == 0 ? 640 : 420;
            using (var b = new Bitmap(w, h))
            using (var g = Graphics.FromImage(b))
            {
                g.Clear(Color.FromArgb(30 + i * 20, 56, 86));
                g.FillEllipse(Brushes.Tomato, 25 + 15 * i, 30, 260, 270);
                g.DrawString(i.ToString(), SystemFonts.DefaultFont, Brushes.White, 60, 130);
                b.Save(Path.Combine(folder, "Sample " + i + ".jpg"), ImageFormat.Jpeg);
            }
        }
    }

    public static void LegacyProfile(string dir)
    {
        string key = "r9571-1397-fixture";
        var p = new PadPrefs
        {
            selected = key,
            scale = 4
        };
        p.layout.ui = 92;
        p.layout.info = 109;
        p.maps.Add(key, PadMap.Generic());
        File.WriteAllText(Path.Combine(dir, "controllers31.json"), new JavaScriptSerializer().Serialize(p));
    }
}
