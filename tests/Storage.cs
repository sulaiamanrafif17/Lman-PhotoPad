using System;
using System.IO;
using System.Linq;
using System.Text;

internal static class Verify
{
    static void Check(bool value, string label)
    {
        if (!value)
            throw new Exception(label);
        Console.WriteLine("PASS " + label);
    }

    static void MustFail(Action action, string label)
    {
        try
        {
            action();
        }
        catch (IOException)
        {
            Check(true, label);
            return;
        }

        throw new Exception(label);
    }

    [STAThread]
    public static int Main()
    {
        try
        {
            var dir = Samples.Root();
            var folder = Directory.CreateDirectory(Path.Combine(dir, "photos")).FullName;
            var state = Directory.CreateDirectory(Path.Combine(dir, "settings")).FullName;
            var jpg = Path.Combine(folder, "Photo 1.JPG");
            var raw = Path.Combine(folder, "Photo 1.CR3");
            File.WriteAllText(jpg, "sample");
            File.WriteAllText(raw, "raw");
            string db;
            using (var album = new Album(folder + Path.DirectorySeparatorChar, state))
            {
                db = album.db;
                MustFail(() =>
                {
                    using (var second = new Album(folder, state))
                    {
                    }
                }, "a second window cannot edit the same session");
                var shot = album.live.Single();
                Check(shot.parts.Count == 2, "JPEG and RAW grouped");
                album.Apply(shot, "delete");
                Check(!File.Exists(jpg) && !File.Exists(raw) && album.deleted.Count == 1, "move pair to trash");
                File.WriteAllText(jpg, "collision");
                MustFail(() => album.Apply(shot, "undo"), "undo cannot overwrite an existing file");
                File.Move(jpg, Path.Combine(dir, "collision"));
                album.Apply(shot, "undo");
                Check(File.ReadAllText(jpg) == "sample" && File.ReadAllText(raw) == "raw", "restore both originals");
                album.log.pending = shot;
                album.log.restoring = false;
                album.Save();
                foreach (var p in shot.parts)
                    File.Move(album.PathOf(p, false), album.PathOf(p, true));
                string changed = album.PathOf(shot.parts[1], true);
                File.WriteAllText(changed, "bad");
                File.SetLastWriteTimeUtc(changed, new DateTime(shot.parts[1].mtime, DateTimeKind.Utc));
            }

            MustFail(() =>
            {
                using (var next = new Album(folder, state))
                {
                }
            }, "same-size tamper stops recovery");
            Check(!File.Exists(jpg) && !File.Exists(raw), "failed recovery leaves the whole pair untouched");
            string bin = Path.Combine(folder, "_Trash");
            var held = Path.Combine(bin, Path.GetFileName(raw));
            var stamp = File.GetLastWriteTimeUtc(held);
            File.WriteAllText(held, "raw");
            File.SetLastWriteTimeUtc(held, stamp);
            using (var next = new Album(folder, state))
            {
                Check(next.log.pending == null && File.Exists(jpg) && File.Exists(raw), "interrupted move rolls back");
                next.log.current = "Photo 1.JPG";
                next.Save();
            }

            File.WriteAllText(db, "invalid");
            using (var next = new Album(folder, state))
                Check(next.recovered && next.log.current == "Photo 1.JPG", "session fallback");
            var hub = new PadHub(state);
            hub.prefs.Profiles("Standard")["First"] = PadMap.Standard();
            hub.Save();
            hub.Save();
            File.WriteAllText(Path.Combine(state, "controllers31.json"), "{invalid");
            var restored = new PadHub(state);
            Check(restored.recoveredSettings && restored.prefs.Profiles("Standard").ContainsKey("First"), "custom profile backup");
            Check(Frame.FindFfmpeg(null, ".;ffmpeg;") == null, "do not search the working directory");
            var fake = Path.Combine(dir, "ffmpeg.exe");
            File.WriteAllText(fake, "placeholder");
            Check(Frame.FindFfmpeg(null, dir) == fake && Frame.FindFfmpeg(fake, null) == fake, "optional decoder discovery");
            string large = Directory.CreateDirectory(Path.Combine(dir, "large")).FullName;
            for (int n = 1; n <= 2039; n++)
                File.WriteAllText(Path.Combine(large, n + ".jpg"), "x");
            using (var many = new Album(large, state))
            {
                Check(many.live.Count == 2039 && many.live[9].Name == "10.jpg", "2,039 entries in natural order");
                many.log.current = many.live.Last().Name;
                many.Save();
            }

            using (var many = new Album(large, state))
                Check(many.log.current == "2039.jpg", "large session reopened");
            return 0;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine(ex);
            return 1;
        }
    }
}
