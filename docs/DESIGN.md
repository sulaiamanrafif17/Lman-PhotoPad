# PhotoPad 3.9 · Kurasi desktop

Pertahankan foto di pusat monitor seperti foto yang sedang diperiksa pada meja cahaya. Perlakukan filmstrip sebagai lembar kontak. Ulasan memberi petunjuk saat subjek perlu dicek dan tidak mengubah keputusan fotografer.

## Arah desain

Gunakan tata letak foto terpusat dari PhotoPad 3.1, tombol ABXY dan merah solid dari kontrol 2.2, serta fungsi pemilihan dan penyimpanan 3.8. Hindari panel samping permanen yang menggeser foto seperti di 3.0. Dalam opsi pembanding, gunakan garis tepi dan nama foto supaya posisi aktif jelas. Utamakan ruang gambar, keterbacaan informasi, dan kejelasan tindakan. Hindari membingkai semua tombol, mengulang alasan teknis, atau memakai warna sebagai satu-satunya penanda pilihan.

## Ukuran dasar

- WinForms dan GDI+, unit lama mengikuti LayoutScale. Segoe UI 14 untuk tombol, 15 untuk info dan ulasan, Semibold 16 untuk nama foto, 18 untuk merek dan status. Segoe MDL2 Assets untuk ikon Windows.
- Latar gambar #101113. Permukaan #1B1D21. Bilah kedua #16181B. Teks #F3F5F8, sekunder #B5BDC8. Biru aktif #68B3FF, tombol utama #185FBD, hapus #C92335. Pertahankan empat warna rekomendasi serta ABXY dari 3.8.
- Bilah atas 48, kontrol 32, sudut 6, sela 6–8, margin 16. Aksi utama di kanan. Judul dan kontrol memiliki garis tengah bersama. Aksi sekunder cukup ikon dan teks.
- Filter 36. Strip 60 dan ruang tepi 12. Metadata 30 jika satu baris, bertambah saat teks panjang. Kontrol bawah 44. Foto tetap dipusatkan pada lebar jendela tanpa mengurangi ruang di kanan ketika ulasan tampil. Garis luar foto 2 piksel logis. Thumbnail aktif memiliki garis luar putih ganda dengan status berwarna di dalam.
- Satu pesan per gelembung. Tampilkan status dengan teks dan warna, ringkas komposisi, prioritaskan saran yang bisa dilakukan. Mode banding meringkas ulasan. Hindari animasi terus-menerus saat kurasi.

## Cakupan

Antarmuka utama WinForms. Semua tombol yang digambar sendiri berbagi koordinat dengan area klik, fokus keyboard, dan nama aksesibilitas. Gunakan Tab dan Shift+Tab untuk memindahkan fokus. Aksi berlangsung ketika klik dilepas di dalam kontrol yang sama. Pembatalan, perpindahan foto, dan konfirmasi hapus tidak boleh mengaktifkan tombol di belakang dialog.
Uji tampilan potret, lanskap, dan mode Banding pada 1280 × 720, 1920 × 1080, dan 3840 × 2160. Uji juga jendela sempit, layar penuh, ukuran teks kustom, klik yang dibatalkan, pencabutan stik, dan jalur simpan yang gagal.
