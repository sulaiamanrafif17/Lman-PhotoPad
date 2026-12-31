using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;
using System.Xml.Serialization;
using System.Security.Cryptography;
using System.Text;

public class Piece
{
    public string name, bin, digest;
    public static string Digest(Stream f)
    {
        using (var sha = SHA256.Create())
            return Convert.ToBase64String(sha.ComputeHash(f));
    }

    public long size, mtime;
    public static Piece Scan(string path)
    {
        var f = new FileInfo(path);
        return new Piece
        {
            name = f.Name,
            size = f.Length,
            mtime = f.LastWriteTimeUtc.Ticks
        };
    }

    public bool Matches(string p)
    {
        var f = new FileInfo(p);
        return f.Exists && f.Length == size && f.LastWriteTimeUtc.Ticks == mtime && (f.Attributes & FileAttributes.ReparsePoint) == 0;
    }

    public string Key
    {
        get
        {
            return name + "|" + size + "|" + mtime;
        }
    }
}

public class Shot
{
    public List<Piece> parts = new List<Piece>();
    public string Name
    {
        get
        {
            return parts[0].name;
        }
    }

    public string Key
    {
        get
        {
            return String.Join("/", parts.Select(p => p.Key));
        }
    }
}

public class LogBook
{
    public string folder, current;
    public List<Shot> undo = new List<Shot>(), redo = new List<Shot>();
    public List<string> viewed = new List<string>();
    public Shot pending;
    public bool restoring;
}

class Album : IDisposable
{
    [DllImport("shlwapi.dll", CharSet = CharSet.Unicode)]
    static extern int StrCmpLogicalW(string a, string b);
    public static int Sort(Shot a, Shot b)
    {
        int x = StrCmpLogicalW(a.Name, b.Name);
        return x != 0 ? x : StringComparer.OrdinalIgnoreCase.Compare(a.Name, b.Name);
    }

    public static bool Raw(string n)
    {
        return new[]
        {
            ".arw",
            ".cr3",
            ".nef",
            ".dng",
            ".cr2"
        }.Contains(Path.GetExtension(n).ToLowerInvariant());
    }

    static bool Jpg(string n)
    {
        return new[]
        {
            ".jpg",
            ".jpeg"
        }.Contains(Path.GetExtension(n).ToLowerInvariant());
    }

    public static bool Valid(string n)
    {
        return Raw(n) || Jpg(n) || new[]
        {
            ".png",
            ".bmp",
            ".tif",
            ".tiff",
            ".gif",
            ".heic",
            ".heif",
            ".webp"
        }.Contains(Path.GetExtension(n).ToLowerInvariant());
    }

    public string root, trash, db;
    FileStream gate;
    public bool recovered;
    public LogBook log;
    public List<Shot> live = new List<Shot>(), deleted = new List<Shot>();
    public HashSet<string> seen;
    static XmlSerializer xml = new XmlSerializer(typeof(LogBook));
    public Album(string folder, string store)
    {
        root = new DirectoryInfo(folder).FullName;
        if (root.Length > Path.GetPathRoot(root).Length)
            root = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
        if (String.Equals(new DirectoryInfo(root).Name, "_Trash", StringComparison.OrdinalIgnoreCase))
            throw new IOException("Buka folder induk, lalu pilih Sampah.");
        trash = Path.Combine(root, "_Trash");
        Directory.CreateDirectory(store);
        using (var h = SHA256.Create())
            db = Path.Combine(store, BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(root.ToUpperInvariant()))) + ".xml");
        try
        {
            gate = File.Open(db + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None);
            bool found = false;
            foreach (var source in new[]
            {
                db,
                db + ".good",
                db + ".bak"
            }

            )
            {
                if (!File.Exists(source))
                    continue;
                found = true;
                try
                {
                    LogBook test;
                    using (var fs = File.OpenRead(source))
                        test = (LogBook)xml.Deserialize(fs);
                    if (test == null || !String.Equals(test.folder, root, StringComparison.OrdinalIgnoreCase) || test.viewed == null || test.undo == null || test.redo == null)
                        continue;
                    if (source != db)
                    {
                        if (test.pending != null && test.pending.parts.All(p => !File.Exists(PathOf(p, test.restoring)) && p.Matches(PathOf(p, !test.restoring))))
                            continue;
                        var tmp = db + ".recovered";
                        File.Copy(source, tmp, true);
                        if (File.Exists(db))
                            File.Replace(tmp, db, db + ".damaged-" + Guid.NewGuid().ToString("N"));
                        else
                            File.Move(tmp, db);
                        recovered = true;
                    }

                    log = test;
                    break;
                }
                catch (InvalidOperationException)
                {
                }
                catch (IOException)
                {
                }
            }

            if (log == null)
            {
                if (found)
                    throw new IOException("Sesi rusak atau tidak cocok. Tidak ada cadangan yang aman.");
                log = new LogBook
                {
                    folder = root
                };
            }

            seen = new HashSet<string>(log.viewed);
            Recover();
            Scan();
        }
        catch
        {
            Dispose();
            throw;
        }
    }

    public void Dispose()
    {
        if (gate != null)
            gate.Dispose();
    }

    public void Save()
    {
        log.viewed = seen.ToList();
        string tmp = db + ".new";
        using (var f = File.Create(tmp))
        {
            xml.Serialize(f, log);
            f.Flush(true);
        }

        if (File.Exists(db))
            File.Replace(tmp, db, db + ".bak");
        else
            File.Move(tmp, db);
        if (log.pending == null)
            try
            {
                var good = db + ".good";
                File.Copy(db, good + ".tmp", true);
                if (File.Exists(good))
                    File.Replace(good + ".tmp", good, null);
                else
                    File.Move(good + ".tmp", good);
            }
            catch (IOException)
            {
            }
    }

    public string PathOf(Piece p, bool bin)
    {
        string n = bin ? p.bin : p.name;
        if (String.IsNullOrEmpty(n) || Path.GetFileName(n) != n || !Valid(n) || n.Contains(":"))
            throw new IOException("Nama file tidak valid.");
        return Path.Combine(bin ? trash : root, n);
    }

    void CheckDir()
    {
        if (Directory.Exists(trash) && (File.GetAttributes(trash) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("_Trash berupa tautan. Operasi dibatalkan.");
    }

    public void Scan()
    {
        CheckDir();
        var items = Directory.GetFiles(root).Where(Valid).Select(Piece.Scan).ToList();
        live.Clear();
        deleted.Clear();
        foreach (var g in items.GroupBy(p => Path.GetFileNameWithoutExtension(p.name), StringComparer.OrdinalIgnoreCase))
        {
            if (g.Count() == 2 && g.Any(p => Jpg(p.name)) && g.Any(p => Raw(p.name)))
                live.Add(new Shot { parts = g.OrderBy(p => Raw(p.name)).ToList() });
            else
                foreach (var p in g)
                    live.Add(new Shot { parts = { p } });
        }

        live.Sort(Sort);
        var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var s in log.undo.AsEnumerable().Reverse())
        {
            if (s.parts.All(p => File.Exists(PathOf(p, true))))
                deleted.Add(s);
            foreach (var p in s.parts)
                known.Add(p.bin);
        }

        if (Directory.Exists(trash))
            foreach (string f in Directory.GetFiles(trash).Where(Valid))
                if (!known.Contains(Path.GetFileName(f)))
                {
                    var p = Piece.Scan(f);
                    p.bin = p.name;
                    deleted.Add(new Shot { parts = { p } });
                }
    }

    void Recover()
    {
        var s = log.pending;
        if (s == null)
            return;
        CheckDir();
        foreach (var p in s.parts)
        {
            string src = PathOf(p, log.restoring), dst = PathOf(p, !log.restoring);
            bool moved = !File.Exists(src);
            string present = moved ? dst : src;
            if (!p.Matches(present) || (!moved && File.Exists(dst)))
                throw new IOException("Konflik pemulihan. Periksa file asli dan _Trash untuk " + p.name);
            if (!String.IsNullOrEmpty(p.digest))
                using (var f = File.OpenRead(present))
                {
                    if (Piece.Digest(f) != p.digest)
                        throw new IOException("Isi file berbeda. Pemulihan dibatalkan untuk " + p.name);
                }
        }

        // Validate the entire RAW/JPEG pair before reversing any move.
        foreach (var p in s.parts)
        {
            string src = PathOf(p, log.restoring);
            if (!File.Exists(src))
                File.Move(PathOf(p, !log.restoring), src);
        }

        log.pending = null;
        Save();
    }

    public void Apply(Shot s, string op)
    {
        if (op != "delete" && op != "undo" && op != "redo" && op != "restore")
            throw new ArgumentException("Aksi tidak dikenal.", "op");
        if (log.pending != null)
            throw new IOException("Buka ulang folder untuk memulihkan sesi.");
        bool back = op == "undo" || op == "restore";
        CheckDir();
        if (!back)
            Directory.CreateDirectory(trash);
        CheckDir();
        foreach (var p in s.parts)
        {
            if (op == "delete")
            {
                p.bin = p.name;
                if (File.Exists(PathOf(p, true)))
                    p.bin = Guid.NewGuid().ToString("N") + "_" + p.name;
            }

            if (!p.Matches(PathOf(p, back)))
                throw new IOException("Foto berubah atau hilang. Muat ulang folder.");
            if (File.Exists(PathOf(p, !back)))
                throw new IOException("Nama sudah ada. Tidak ada file yang ditimpa.");
        }

        var locked = new List<FileStream>();
        try
        {
            foreach (var p in s.parts)
            {
                var stream = new FileStream(PathOf(p, back), FileMode.Open, FileAccess.Read, FileShare.Read | FileShare.Delete, 131072, FileOptions.SequentialScan);
                locked.Add(stream);
                var hash = Piece.Digest(stream);
                if (p.digest != null && p.digest != hash)
                    throw new IOException("Isi file berubah. Pemindahan dibatalkan. " + p.name);
                p.digest = hash;
            }

            log.pending = s;
            log.restoring = back;
            Save();
            try
            {
                foreach (var p in s.parts)
                    File.Move(PathOf(p, back), PathOf(p, !back));
                // Commit the journal only after verifying every original and destination.
                foreach (var p in s.parts)
                {
                    if (File.Exists(PathOf(p, back)) || !p.Matches(PathOf(p, !back)))
                        throw new IOException("Pemindahan belum terverifikasi. Periksa folder asal dan _Trash untuk " + p.name);
                }
            }
            catch
            {
                Recover();
                throw;
            }
        }
        finally
        {
            foreach (var f in locked)
                f.Dispose();
        }

        var previousUndo = log.undo.ToList();
        var previousRedo = log.redo.ToList();
        if (back)
        {
            log.undo.Remove(s);
            if (op == "undo")
                log.redo.Add(s);
            else
                log.redo.Clear();
        }
        else
        {
            if (op == "redo")
                log.redo.Remove(s);
            else
                log.redo.Clear();
            log.undo.Add(s);
        }

        log.pending = null;
        try
        {
            Save();
        }
        catch
        {
            log.undo = previousUndo;
            log.redo = previousRedo;
            log.pending = s;
            Recover();
            throw;
        }

        if (back)
        {
            deleted.Remove(s);
            live.Add(s);
            live.Sort(Sort);
        }
        else
        {
            live.RemoveAll(t => t.Key == s.Key);
            deleted.Insert(0, s);
        }
    }
}
