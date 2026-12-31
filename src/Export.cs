using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Text;
using System.Security.Cryptography;
using System.Diagnostics;
using System.Collections.Generic;

partial class PhotoPad
{
    const string Marker = @"Catatan\photopad.resume";
    static string JobId(Album a)
    {
        string names = Path.GetFileName(a.db) + "\n" + String.Join("\n", a.live.Select(s => s.Key).OrderBy(k => k, StringComparer.Ordinal));
        // Preserve the resume marker format used by existing 3.8 exports.
        using (var h = SHA256.Create())
            return "PhotoPad 3.8\n" + Convert.ToBase64String(h.ComputeHash(Encoding.UTF8.GetBytes(names)));
    }

    static bool IsPartial(string path)
    {
        return path.EndsWith(".partial", StringComparison.OrdinalIgnoreCase);
    }

    static void NoLinks(string path)
    {
        if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Pilih folder biasa tanpa tautan.");
    }

    static bool Compatible(string path, string id)
    {
        NoLinks(path);
        if (!Directory.Exists(Path.Combine(path, "Catatan")))
            return false;
        NoLinks(Path.Combine(path, "Catatan"));
        string mark = Path.Combine(path, Marker);
        if (!File.Exists(mark))
            return false;
        NoLinks(mark);
        return new FileInfo(mark).Length < 256 && File.ReadAllText(mark) == id;
    }

    static string FindJob(string parent, Album a)
    {
        if (IsPartial(parent))
            return parent;
        string id = JobId(a);
        foreach (var d in new DirectoryInfo(parent).GetDirectories("PhotoPad-*.partial").OrderByDescending(d => d.LastWriteTimeUtc))
        {
            try
            {
                if (Compatible(d.FullName, id))
                    return d.FullName;
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return null;
    }

    static byte[] Transfer(Stream input, Stream output, CancellationToken token, byte[] buf)
    {
        using (var h = SHA256.Create())
        {
            int n;
            while ((n = input.Read(buf, 0, buf.Length)) > 0)
            {
                token.ThrowIfCancellationRequested();
                h.TransformBlock(buf, 0, n, null, 0);
                if (output != null)
                    output.Write(buf, 0, n);
            }

            h.TransformFinalBlock(buf, 0, 0);
            return h.Hash;
        }
    }

    static void FreeSpace(string path, long bytes)
    {
        var root = Path.GetPathRoot(path);
        if (root.Length == 3 && new DriveInfo(root).AvailableFreeSpace < bytes + 16777216L)
            throw new IOException("Ruang kosong tidak cukup untuk sisa ekspor.");
    }

    internal static string ExportPhotos(Album a, string archive, string parent, CancellationToken token, Action<int, int> progress)
    {
        var clock = Stopwatch.StartNew();
        int copied = 0, reused = 0;
        string target = new DirectoryInfo(parent).FullName;
        bool resume = IsPartial(target);
        Audit.Log(resume ? "resume_start" : "export_start");
        try
        {
            if (!Directory.Exists(target))
                throw new IOException("Folder tujuan tidak tersedia.");
            for (var d = new DirectoryInfo(target); d != null; d = d.Parent)
            {
                if (d.Name.Equals("_Trash", StringComparison.OrdinalIgnoreCase))
                    throw new IOException("Pilih folder di luar Sampah.");
                if (d.Parent != null)
                    NoLinks(d.FullName);
            }

            var items = a.live.SelectMany(s => s.parts).ToArray();
            if (items.Length == 0 || !FolderMatches(a.root, a.live, false))
                throw new IOException("Isi sumber berubah. Buka ulang folder sumber.");
            token.ThrowIfCancellationRequested();
            string id = JobId(a);
            string dest = resume ? target.Substring(0, target.Length - 8) : Path.Combine(target, "PhotoPad-" + DateTime.Now.ToString("yyyyMMdd-HHmmss") + "-" + Guid.NewGuid().ToString("N").Substring(0, 8));
            string stage = resume ? target : dest + ".partial";
            if (Directory.Exists(dest) || File.Exists(dest) || (!resume && Directory.Exists(stage)))
                throw new IOException("Nama tujuan sudah digunakan.");
            if (resume)
            {
                if (!Path.GetFileName(stage).StartsWith("PhotoPad-") || !Compatible(stage, id))
                    throw new IOException("Sesi atau daftar foto berbeda. Pilih ekspor baru atau kembalikan pilihan awal.");
            }
            else
            {
                FreeSpace(target, items.Sum(p => p.size));
                Directory.CreateDirectory(Path.Combine(stage, "Catatan"));
                Durable(Path.Combine(stage, Marker), Encoding.UTF8.GetBytes(id));
            }

            var names = new HashSet<string>(items.Select(x => x.name), StringComparer.OrdinalIgnoreCase);
            foreach (var entry in new DirectoryInfo(stage).GetFileSystemInfos())
            {
                NoLinks(entry.FullName);
                if (entry.Name != "Catatan" && !names.Contains(entry.Name))
                    throw new IOException("Ada file asing dalam folder ekspor.");
            }

            var notes = Directory.CreateDirectory(Path.Combine(stage, "Catatan")).FullName;
            NoLinks(notes);
            FreeSpace(stage, items.Where(p => !File.Exists(Path.Combine(stage, p.name))).Sum(p => p.size));
            var buf = new byte[1024 * 1024];
            using (var guard = File.Open(Path.Combine(stage, Marker), FileMode.Open, FileAccess.Read, FileShare.None))
            {
                foreach (var p in items)
                {
                    token.ThrowIfCancellationRequested();
                    string src = a.PathOf(p, false), output = Path.Combine(stage, p.name);
                    if (!p.Matches(src))
                        throw new IOException("Sumber berubah: " + p.name);
                    using (var input = File.OpenRead(src))
                    {
                        bool exists = File.Exists(output);
                        byte[] digest = null;
                        if (exists)
                        {
                            NoLinks(output);
                            digest = Transfer(input, null, token, buf);
                            if (p.digest != null && Convert.ToBase64String(digest) != p.digest)
                                throw new IOException("Isi sumber berubah: " + p.name);
                            using (var check = File.OpenRead(output))
                            {
                                if (check.Length != p.size || !Transfer(check, null, token, buf).SequenceEqual(digest))
                                    throw new IOException("Salinan berbeda. Pindahkan " + p.name + " keluar dari .partial lalu lanjutkan.");
                            }

                            reused++;
                        }
                        else
                        {
                            string tmp = Path.Combine(notes, Guid.NewGuid().ToString("N") + ".part");
                            using (var w = new FileStream(tmp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                            {
                                digest = Transfer(input, w, token, buf);
                                w.Flush(true);
                            }

                            if (p.digest != null && Convert.ToBase64String(digest) != p.digest)
                                throw new IOException("Isi sumber berubah: " + p.name);
                            using (var check = File.OpenRead(tmp))
                                if (check.Length != p.size || !Transfer(check, null, token, buf).SequenceEqual(digest))
                                    throw new IOException("Salinan tidak cocok: " + p.name);
                            token.ThrowIfCancellationRequested();
                            File.SetLastWriteTimeUtc(tmp, new DateTime(p.mtime, DateTimeKind.Utc));
                            File.Move(tmp, output);
                            copied++;
                        }
                    }

                    if (!p.Matches(src))
                        throw new IOException("Sumber berubah saat ekspor: " + p.name);
                    progress(copied + reused, items.Length);
                }

                token.ThrowIfCancellationRequested();
                var report = notes;
                // Isolate interrupted temporary writes from the deliverable, never delete user files.
                var interrupted = Directory.GetFiles(notes, "*.part").Where(p => System.Text.RegularExpressions.Regex.IsMatch(Path.GetFileName(p), "^[0-9a-f]{32}[.]part$")).ToArray();
                if (interrupted.Length > 0)
                {
                    string recovery = Directory.CreateDirectory(stage + "-interrupted-" + Guid.NewGuid().ToString("N").Substring(0, 8)).FullName;
                    foreach (var tmp in interrupted)
                    {
                        NoLinks(tmp);
                        File.Move(tmp, Path.Combine(recovery, Path.GetFileName(tmp)));
                    }

                    Audit.Log("export_fragments", 0, interrupted.Length);
                }

                if (Directory.GetFiles(notes, "*.txt").Length != 0 || File.Exists(Path.Combine(notes, "sesi.xml")))
                    report = Directory.CreateDirectory(Path.Combine(notes, "Sesi-" + Guid.NewGuid().ToString("N").Substring(0, 8))).FullName;
                foreach (string name in new[]
                {
                    "sesi.xml",
                    "pilihan.json",
                    "ringkasan.txt",
                    "tersisa.txt",
                    "sampah.txt"
                }

                )
                    Durable(Path.Combine(report, name), File.ReadAllBytes(Path.Combine(archive, name)));
                if (!FolderMatches(a.root, a.live, false))
                    throw new IOException("Sumber berubah saat ekspor.");
                if (Directory.GetFiles(stage).Length != items.Length || items.Any(p => new FileInfo(Path.Combine(stage, p.name)).Length != p.size))
                    throw new IOException("Periksa kembali folder hasil.");
                token.ThrowIfCancellationRequested();
            }

            if (!Compatible(stage, id))
                throw new IOException("Drive tujuan berubah.");
            Directory.Move(stage, dest);
            Audit.Log("export_ok", clock.ElapsedMilliseconds, copied, reused);
            return dest;
        }
        catch (Exception ex)
        {
            Audit.Log(ex is OperationCanceledException ? "export_cancel" : "export_error", clock.ElapsedMilliseconds, copied, reused, ex);
            throw;
        }
    }
}
