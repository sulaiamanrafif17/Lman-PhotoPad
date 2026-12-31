# PhotoPad

Kurasi foto di Windows dengan gamepad, keyboard, atau mouse. Buka satu folder, bandingkan dua foto, pulihkan salah hapus, dan ekspor foto yang tersisa ke drive pilihan. Analisis ketajaman dan gerakan berjalan lokal tanpa unggahan atau kunci API.

## Mulai

1. Gunakan Windows 10 atau 11 x64 dengan .NET Framework 4.8 dan komponen media Windows. Untuk mencoba pertama kali, gunakan salinan beberapa foto.
2. Ekstrak seluruh isi paket `PhotoPad-3.9.4-win-x64.zip`. Simpan `PhotoPad.exe.config` di sebelah `PhotoPad.exe`, lalu jalankan aplikasinya. Jika mengunduh kode sumber, ikuti bagian build di bawah.
3. Seret folder ke jendela. PhotoPad membaca file di tingkat teratas saja. Foto terakhir dan progres disimpan per folder di `%LOCALAPPDATA%\PhotoPad2\Sessions`.
4. Tekan **F10 → Ekspor / Lanjut** untuk menyalin semua foto yang masih ada di folder. Pilih drive tujuan dan tunggu verifikasi selesai.

**Hapus memindahkan file asli ke subfolder `_Trash`.** Bila JPEG dan RAW memiliki nama dasar yang sama dan hanya ada dua file dalam kelompok, PhotoPad meminta konfirmasi untuk memindahkan keduanya. Gunakan salinan kerja dan simpan cadangan terpisah. Simpan sesi hanya mencadangkan catatan kurasi. Ekspor menyalin semua foto tersisa, termasuk yang belum dilihat.

## Kontrol

| Tindakan | Gamepad standar | Keyboard |
| --- | --- | --- |
| Sebelumnya / berikutnya | LB / RB | ← / → |
| Perkecil / perbesar | LT / RT | − / + |
| Bandingkan / kembali | L3 | C |
| Tampilkan ulasan | A | I |
| Pindahkan ke Sampah | Tahan B selama 0,7 detik | Delete, lalu konfirmasi |
| Pulihkan / ulangi penghapusan | X / Y | Ctrl+Z / Ctrl+Y |
| Awal / tengah / akhir | Back + kiri / L3 / kanan | Home / M / End |

**F2** mengatur stik dan profil kustom. Pilih Otomatis untuk berpindah antara XInput, Windows Gamepad, Raw dan Joystick. Fantech WGP12 memakai tata letak standar dalam mode XInput dan preset terkalibrasi dalam mode Raw PS3 15 tombol. Periksa tombol di F2 sebelum menyimpan profil Raw. Getaran bergantung pada driver dan perangkat.

**F3** mengatur ukuran antarmuka. **F4** mengatur toleransi fokus. **G** melompat ke nomor foto. **Ctrl+S** menyimpan dan memeriksa progres. Lihat [panduan lengkap](docs/Panduan.txt).

## Membangun dari kode sumber

Jalankan dari Command Prompt di folder repo. Skrip menggunakan compiler .NET Framework 64-bit dan metadata Windows lokal. Build tidak mengunduh paket.

```bat
build.cmd -Test -Package
```

Hasil berada di `dist\`. Untuk kompilasi saja gunakan `build.cmd`. Untuk pengujian gunakan sesi desktop Windows. Beberapa jendela uji akan terbuka dan tertutup otomatis. Pengujian menggunakan gambar buatan di folder sementara, tanpa album atau profil pengguna.

## Batasan dan privasi

- JPEG, PNG, BMP, GIF, dan TIFF dibaca melalui Windows. RAW bergantung pada codec Windows atau JPEG pratinjau tertanam. HEIC, HEIF dan WebP dapat memakai FFmpeg opsional melalui `PHOTOPAD_FFMPEG` atau `PATH`. FFmpeg tidak disertakan.
- Border biru, kuning, merah, dan abu-abu adalah rekomendasi teknis. Pemindaian tidak pernah menghapus foto. Deteksi wajah dapat tidak tersedia di beberapa edisi Windows.
- Bila ekspor terputus, pilih kembali folder tujuan atau folder `.partial`. PhotoPad memeriksa SHA-256 salinan yang ada. File berbeda tidak ditimpa. Hindari mengubah sumber selama ekspor.
- Folder ekspor `Catatan` memuat jalur sumber, daftar nama file dan keputusan. Periksa sebelum membagikan hasil. Jangan mengunggah album, log, atau sesi ke repositori.
- Target rilis adalah Windows desktop x64. macOS, Linux dan Windows ARM belum diuji.

## Isi repositori

| Folder | Isi |
| --- | --- |
| `src` | Aplikasi C# WinForms, pemindaian, kurasi, ekspor dan input |
| `assets` | Ikon, manifest Windows dan konfigurasi runtime |
| `scripts` | Skrip build, uji dan pembuatan paket |
| `tests` | Uji penyimpanan, kontrol, antarmuka dan sesi |
| `docs` | [Desain](docs/DESIGN.md) dan [catatan pengujian](docs/TESTING.md) |
