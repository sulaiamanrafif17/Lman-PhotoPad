# Verifikasi PhotoPad 3.9.4

Jalankan `build.cmd -Test -Package` dari salinan Git yang bersih di Windows x64. Skrip berhenti bila kompilasi atau satu pengujian gagal. Keluaran paket ada di `dist`, bersama checksum SHA-256. Jalankan dari desktop interaktif agar dialog WinForms dapat muncul.

## Perubahan yang perlu diuji ulang

| Area | Perubahan | Pengujian |
| --- | --- | --- |
| Kompatibilitas | Lokasi Windows dan compiler mengikuti sistem. Konfigurasi .NET 4.8 dan manifest mendukung jalur panjang. | Bangun dari direktori lain dengan spasi dan karakter Unicode. |
| Codec | FFmpeg opsional dicari lewat PHOTOPAD_FFMPEG, lalu PATH. | Coba JPEG tanpa FFmpeg dan format tambahan dengan codec yang tersedia. |
| Pemulihan | Semua komponen pasangan RAW dan JPEG diperiksa sebelum membatalkan pemindahan yang terputus. | Ubah isi file uji tanpa mengubah panjang atau waktunya. Kedua komponen harus tetap di tempatnya saat pemeriksaan gagal. |
| Input | Cadangan profil stik dan label preset yang membedakan tata letak standar dari mode Raw. | Tutup, buka, pilih kembali profil dan coba sambung ulang stik. |
| Antarmuka | Petunjuk keyboard tanpa stik, filter kosong dan umpan balik saat foto belum siap dihapus. | Pindah dari filter kosong ke Semua. Pastikan foto aktif siap sebelum tindakan file. |

## Cakupan otomatis

- **Storage** menguji kunci sesi, pasangan RAW dan JPEG, konflik nama, pemulihan setelah gangguan, cadangan pengaturan, penemuan decoder dan pengurutan 2.039 berkas kecil. Uji jumlah file tidak mengukur durasi analisis 2.039 foto kamera.
- **Controllers** menyuntikkan masukan sintetis XInput, Windows Gamepad dan Raw WGP12. Tombol B dilepas sebelum 700 ms, ditahan hingga 700 ms dan tetap ditekan. Hanya satu foto boleh berpindah. X memulihkan dan Y mengulangi penghapusan.
- **Interface** menguji keyboard, klik, dialog konfirmasi, filter, serta batas dan tumpang tindih kontrol pada 84 kombinasi ukuran, mode Banding dan ulasan. Pemeriksaan ini tidak mengukur keterbacaan fisik layar.
- **Session** menguji simpan, buka ulang, pemulihan, arsip, pembatalan ekspor, salinan rusak, folder tujuan yang berpindah, dan proses tutup ketika penyimpanan gagal.

Folder pengujian dibuat di direktori sementara. Aplikasi uji mengabaikan stik fisik. Pengujian tidak memakai foto, profil, atau riwayat pengguna.

## Pemeriksaan perangkat fisik sebelum rilis luas

- Jalankan paket yang diekstrak pada komputer Windows lain dengan akun standar, tanpa developer tools. Periksa skala layar 100%, 125%, 150% dan 200%.
- Uji stik di mode yang didukung, termasuk ketika tombol masih ditekan saat receiver dipasang kembali. Cek getaran dan penamaan tombol di F2.
- Gunakan salinan foto dengan JPEG, RAW, foto rusak dan nama Unicode. Cocokkan isi sumber, Sampah dan hasil ekspor. Periksa metadata orientasi dan dukungan codec.
- Uji ekspor ke drive eksternal cadangan. Batalkan dari aplikasi, lepas dengan aman lalu hubungkan ulang. Pastikan kelanjutan hanya menerima sesi yang sesuai.
- Buka paket tanpa jaringan, jalankan pemindaian, lalu pastikan file di album tidak berubah kecuali ada tindakan manual.

Pengujian otomatis melengkapi pemeriksaan di perangkat nyata. Ketersediaan codec, kecepatan penyimpanan dan dukungan getaran bergantung pada perangkat.
