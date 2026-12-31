using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using System.Linq;

partial class PhotoPad
{
    bool technical, refining;
    DateTime subjectAfter;
    void Technical()
    {
        if (current == null || bin || confirm != null)
            return;
        technical = !technical;
        showPanel = true;
        expandReview = true;
        reviewPage = 0;
        Invalidate();
    }

    static string Composition(Reading r)
    {
        if (r == null)
            return "Menunggu analisis";
        if (r.Error == null && !r.DetectorOff && !r.Refined && r.FaceWidth > 0 && r.FaceWidth < 86)
            return "Memeriksa komposisi...";
        if (r.Error != null || r.DetectorOff || r.Visible < 1)
            return "Komposisi belum pasti";
        int n = r.Subjects > 0 ? r.Subjects : r.Visible;
        string type = n == 1 ? "Solo" : n == 2 ? "Duo" : n == 3 ? "Trio" : n == 4 ? "Kuartet" : "Grup";
        return "Perkiraan   \u00B7   " + type + (n >= 5 ? "" : " (" + n + ")");
    }

    // The original cache has face totals but no relative face sizes.
    // Only refine the active multi-face frame after navigation settles.
    async void RefineSubjects()
    {
        subjectAfter = DateTime.UtcNow.AddSeconds(1);
        var owner = scan;
        var shot = current;
        Reading r;
        if (owner == null || !owner.data.TryGetValue(shot.Key, out r) || r.Refined || r.Error != null || r.DetectorOff)
            return;
        if (r.FaceWidth >= 86 && r.FaceCount == 1)
        {
            r.Refined = true;
            return;
        }

        refining = true;
        subjectAfter = DateTime.MaxValue;
        try
        {
            string path = album.PathOf(shot.parts[0], false);
            var counts = await Task.Run(() => Inspect.CountTiles(path, shot));
            if (IsDisposed || owner != scan)
                return;
            r.Refined = true;
            if (counts != null && counts[0] >= r.FaceCount && counts[1] > 0)
            {
                r.DetailCount = counts[0];
                r.Subjects = counts[1];
            }

            if (current == shot)
                Invalidate();
        }
        catch
        {
            r.Refined = true;
            if (!IsDisposed)
                Invalidate();
        }
        finally
        {
            refining = false;
        }
    }

    static List<string> Comments(Advice a, Reading r, bool detail)
    {
        var lines = new List<string>();
        if (!detail && r != null && r.Error == null && a.state == 2 && r.Face >= 32 && r.Focus < Taste.Floor(r) && !r.Unclear && !a.duplicate && r.Motion == 0 && !r.Shake)
        {
            lines.Add("Detail wajah agak lunak.");
            lines.Add(r.Visible > 1 ? "Cek juga wajah lain pada 100%." : "Periksa fokus wajah pada 100%.");
            return lines;
        }

        if (!detail || r == null || r.Error != null)
        {
            foreach (string text in a.why.Split(new[] { ". " }, StringSplitOptions.RemoveEmptyEntries))
                lines.Add(text.EndsWith(".") ? text : text + ".");
            if (r != null && r.Error == null)
            {
                if (a.duplicate)
                    lines.Add("Periksa pasangannya sebelum memilih.");
                else if (a.state == 2 && r.Visible > 1)
                    lines.Add("Cek wajah lain pada zoom 100%.");
                else if (a.state == 2 && r.Face >= 0 && r.Overall > r.Focus + 18 && r.Motion == 0)
                    lines.Add("Fokus mungkin jatuh di luar wajah.");
                else if (a.state == 2 && r.Visible > 0 && r.Face >= 0 && r.Motion == 0)
                    lines.Add("Cek wajah pada zoom 100%.");
                else if (a.state == 1 && r.Visible > 1)
                    lines.Add("Wajah lain belum dinilai.");
            }

            return lines.Take(3).ToList();
        }

        if (r.DetectorOff)
            lines.Add("Deteksi wajah tidak tersedia.");
        else if (r.Visible == 0)
            lines.Add("Tidak ada wajah yang terbaca. Jumlah orang belum bisa dipastikan.");
        else
        {
            lines.Add(r.Visible + " wajah terdeteksi." + (r.Subjects > 0 && r.Subjects < r.Visible ? " Wajah kecil di latar mungkin tidak ikut dihitung." : ""));
            lines.Add("Wajah yang tertutup bisa terlewat.");
        }

        if (!r.Unclear)
        {
            int floor = r.Face < 0 ? 55 : r.FaceWidth < 110 ? 42 : 47;
            lines.Add((r.Face >= 0 ? "Fokus wajah utama" : "Fokus tengah foto") + "   \u00B7   " + (r.Focus >= floor ? "Tajam" : r.Focus >= 32 ? "Agak lunak" : "Kurang tajam"));
            lines.Add(r.Shake ? "Ada indikasi kamera bergoyang." : r.Motion > 0 ? "Ada indikasi gerakan subjek." : "Tidak ada jejak gerak yang jelas.");
        }
        else
            lines.Add("Detail belum cukup untuk menilai fokus.");
        if (a.group > 1)
            lines.Add("Rangkaian berisi " + a.group + " foto serupa.");
        if (a.preference != null)
            lines.Add(a.preference.Contains("Keep") ? "Pilihanmu: Simpan." : "Pilihanmu: Lewati.");
        return lines;
    }
}
