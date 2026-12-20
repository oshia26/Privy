# PRIVY

**Tugas Besar Sistem Multimedia (CBK2CAB3), Ganjil 2026/2027**  
Kelompok 1, Program Studi S-1 Teknologi Informasi, Telkom University Jakarta

## Mengapa kami membuat PRIVY?

Saat mengirim foto tugas ke grup kelas, kita bisa saja ikut membagikan alamat surel yang terlihat di layar laptop atau lokasi pengambilan foto yang tersimpan di metadata kamera. Menutup alamat surel dengan blur tidak menghapus koordinat GPS. Sebaliknya, menghapus GPS tidak menutupi tulisan pada foto.

Kami membuat PRIVY agar pengguna bisa memeriksa kedua jenis informasi tersebut di komputer sendiri sebelum membagikan gambar. Pengguna dapat melihat metadata sensitif, memilih bagian gambar yang perlu disensor, lalu menyimpan salinan dengan ukuran yang sesuai. Seluruh pemrosesan berlangsung secara lokal.

![PRIVY menampilkan hasil pemindaian GPS pada gambar uji sintetis](tampilan-privy.png)

## Menjalankan aplikasi

Gunakan Windows dan .NET 10 SDK. Unduh repositori melalui **Code > Download ZIP**, ekstrak, lalu buka PowerShell di dalam folder yang berisi `PrivyVB.vbproj`.

```powershell
dotnet build -c Release
.\Jalankan-Privy.cmd
```

Aplikasi menggunakan VB.NET, Windows Forms dan pustaka bawaan .NET tanpa paket NuGet tambahan.

## Cara menggunakan

1. Klik **Buka Gambar** atau seret satu berkas JPEG, PNG atau BMP ke jendela.
2. Periksa baris merah pada tabel metadata. Klik **Hapus Metadata & Perbaiki Orientasi** untuk membersihkan salinan gambar.
3. Pilih **Mosaik**, **Blur** atau **Blackout**, lalu tarik kotak pada area yang ingin disensor. Untuk teks identitas, pilih Blackout dan tutup semua karakter. Gunakan **Ctrl+Z** untuk membatalkan atau **Reset** untuk kembali ke gambar awal.
4. Pilih JPEG atau PNG. Bandingkan ukuran hasil dengan ukuran awal, klik **Simpan Hasil**, lalu gunakan nama baru.
5. Buka kembali salinan hasil ekspor. Periksa tabel dan isi gambar sebelum mengirim salinan itu kepada orang lain.

## Implementasi lima aspek multimedia

| Aspek | Implementasi | Kode |
|---|---|---|
| Akuisisi | Pemilih berkas dan drag-and-drop memanggil fungsi yang sama untuk membaca byte asli dan membuat bitmap kerja. | [MainForm](MainForm.vb) |
| Pengolahan | Koordinat seleksi disesuaikan dengan skala Zoom dan margin. Mosaik memakai rata-rata RGB per blok, blur memakai dua lintasan horizontal dan vertikal, dan blackout menimpa piksel dengan hitam. | [RedaksiEngine](RedaksiEngine.vb) |
| Kompresi | Encoder bawaan Windows melalui Bitmap.Save menghasilkan JPEG kualitas 10–100% atau PNG lossless. Program menghitung penghematan dari jumlah byte sebelum dan sesudah ekspor. | [KompresiEngine](KompresiEngine.vb) |
| Distribusi | Pengguna menyimpan salinan JPEG atau PNG di perangkat untuk dibagikan sendiri. Aplikasi tidak mengunggah gambar. | [OnSimpanHasil](MainForm.vb) |
| Keamanan | Parser buatan kelompok membaca EXIF JPEG, direktori TIFF dan GPS, serta blok PNG tEXt, iTXt, zTXt dan eXIf. Program memetakan orientasi 1–8 ke piksel dan memindai ulang byte keluaran sebelum menyimpan. | [MetadataEngine](MetadataEngine.vb) |

## Pengujian

Berkas berikut merupakan contoh buatan untuk pengujian. Koordinat dan identitas perangkat pada contoh bukan data dari foto pribadi.

| Berkas | Hasil awal | Hasil ekspor JPEG 82% dan PNG |
|---|---|---|
| [JPEG dengan GPS](fixture-dirty-gps.jpg) | 12 tag, termasuk Samsung dan GPS −6.973117, 107.630300 | 0 tag terdeteksi pada kedua format |
| [JPEG orientasi 6](fixture-rotated.jpg) | 4 tag, 1200 × 800 piksel | 800 × 1200 piksel, 0 tag pada kedua format |
| [PNG dengan teks](fixture-metadata.png) | 4 blok tEXt | 0 tag pada kedua format |
| [Dokumen contoh](fixture-document.jpg) | Alamat surel terlihat pada baris Contact | Uji manual dengan Blackout. Pastikan alamat tertutup dan baris di atasnya tetap terbaca. |

Pada JPEG dengan GPS tanpa sensor visual, ukuran awal 464.084 byte menjadi 205.707 byte saat diekspor sebagai JPEG kualitas 82%. Penghematan sebesar 55,7% berlaku untuk contoh ini. Hasil PNG dari gambar yang sama mencapai 1.420.470 byte.

## Batasan

- Nol tag berarti pemindai tidak menemukan tag yang didukung. BMP dapat dibuka dan disensor, tetapi tidak memiliki pemindai metadata khusus.
- Pengguna menentukan area sensor secara manual. Mosaik dan blur masih dapat menyisakan pola.
- Bitmap RGB 24-bit menggunakan latar putih untuk bagian transparan. PNG mempertahankan piksel hasil edit.
- Parser memakai ZLibStream bawaan .NET untuk membuka teks PNG terkompresi. Algoritma sensor mengakses piksel melalui LockBits dan Marshal.Copy.
