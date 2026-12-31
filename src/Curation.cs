using System;
using System.Linq;
using System.Threading.Tasks;
using System.Drawing;

partial class PhotoPad
{
    bool manual;
    bool MatchesFilter(Shot s, int n)
    {
        if (n < 0)
            return true;
        if (n < 4)
            return scan.Get(s).state == n;
        if (n == 7)
            return !album.seen.Contains(s.Key);
        return scan.Choice(s) == (n == 4 ? 1 : n == 5 ? -1 : 0);
    }

    void Align()
    {
        if (bin || filter < 0 || pin != null || items.Count == 0)
            return;
        if (current != null && MatchesFilter(current, filter))
            return;
        int start = Math.Max(0, pos);
        for (int d = 0; d < items.Count; d++)
        {
            int i = (start + d) % items.Count;
            if (MatchesFilter(items[i], filter))
            {
                pos = i;
                return;
            }
        }

        pos = -1;
    }

    void SwitchList()
    {
        manual = !manual;
        SelectFilter(-1);
    }

    void CheckContent(Shot s)
    {
        var f = Get(current, quality);
        Reading reading;
        if (f == null || f.hashes == null || f.hashes.Length != s.parts.Count)
            throw new System.IO.IOException("Tunggu verifikasi foto.");
        if (scan.data.TryGetValue(s.Key, out reading) && reading.Hash != null && reading.Hash != f.hashes[0])
            throw new System.IO.IOException("Isi berbeda dari hasil scan. Periksa file asli.");
        for (int i = 0; i < s.parts.Count; i++)
        {
            var part = s.parts[i];
            if (part.digest != null && part.digest != f.hashes[i])
                throw new System.IO.IOException("File berbeda dari versi sebelumnya.");
            part.digest = f.hashes[i];
        }
    }

    int faceRequest;
    async void FaceZoom()
    {
        if (bin || current == null || confirm != null)
            return;
        if (zoom > 0)
        {
            Zoom(0);
            return;
        }

        var s = current;
        var origin = scan;
        var ticket = ++faceRequest;
        try
        {
            Reading r;
            if (!scan.data.TryGetValue(s.Key, out r) || r.FaceX == 0 && r.FaceCount > 0)
            {
                Notice("Mencari wajah...");
                var path = album.PathOf(s.parts[0], false);
                var fresh = await Task.Run(() => Inspect.Run(path, s));
                if (IsDisposed || ticket != faceRequest || origin != scan || current != s || confirm != null || bin)
                    return;
                if (r != null && fresh.Hash == r.Hash)
                {
                    r.FaceX = fresh.FaceX;
                    r.FaceY = fresh.FaceY;
                }

                r = fresh;
            }

            if (r.FaceX <= 0 || r.FaceY <= 0)
            {
                Notice("Wajah tidak ditemukan. Tekan R3 untuk zoom tengah.");
                return;
            }

            cx = r.FaceX;
            cy = r.FaceY;
            Zoom(1);
            Notice("Wajah   /   100%");
        }
        catch
        {
            if (!IsDisposed)
                Notice("Zoom wajah tidak tersedia.");
        }
    }
}
