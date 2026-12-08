# Fondasi Role dan Data Akademik SIMS

Status: rancangan awal untuk divalidasi sebelum implementasi.
Sumber kebutuhan: `Blueprint_Sistem_Informasi_Sekolah_ASPNETCore.xlsx`.

## 1. Keputusan Dasar

1. Satu akun dapat memiliki beberapa penugasan role. Role adalah templat izin, bukan akun terpisah.
2. Otorisasi ditentukan oleh izin, sekolah, penugasan, periode berlaku, dan scope data. Pemilih role aktif di UI hanya mengubah konteks tampilan; bukan sumber otorisasi.
3. Setiap data operasional memiliki `SchoolId`. Query dan operasi harus memvalidasi sekolah serta scope pengguna di server.
4. Penugasan akademik terikat tahun ajaran. Riwayat yang sudah berjalan tidak ditimpa saat siswa, guru, kelas, atau jadwal berubah.
5. Role Operator berarti operator pada satu sekolah. Akses lintas sekolah, bila dibutuhkan untuk pengelola platform, adalah jenis akun terpisah dan tidak termasuk hak Operator sekolah.
6. Rancangan ini mengasumsikan aplikasi dapat melayani banyak sekolah. Sekolah yang memasang sendiri tetap memakai struktur `SchoolId` yang sama.

## 2. Kosakata Otorisasi

### Jenis scope

| Scope | Arti |
| --- | --- |
| `School` | Data sekolah yang ditugaskan kepada pengguna. |
| `AcademicYear` | Data satu sekolah pada tahun ajaran tertentu. |
| `Class` | Rombel tertentu pada tahun ajaran tertentu. |
| `TeachingAssignment` | Kombinasi guru, rombel, mapel, dan tahun ajaran yang ditugaskan. |
| `StudentSet` | Siswa yang secara eksplisit ditugaskan, misalnya siswa perwalian atau binaan BK. |
| `Unit` | Unit tertentu, misalnya perpustakaan, lab, atau kegiatan ekstrakurikuler. |
| `DutyShift` | Jadwal piket tertentu. |
| `Self` | Profil atau aktivitas milik pengguna sendiri. |

Scope harus diturunkan dari penugasan yang tersimpan di server. Jangan menerima daftar `SchoolId`, `ClassId`, atau `StudentId` dari browser sebagai bukti hak akses.

### Bentuk izin

Gunakan izin eksplisit dengan pola `modul.sumberdaya.aksi`, contohnya `jurnal.presensi.create`, `akademik.jadwal.update`, `keuangan.transaksi.approve`, dan `operator.user.assign-role`. Aksi minimum yang perlu dibedakan: `read`, `create`, `update`, `delete`, `submit`, `approve`, `export`, dan `manage-access`.

- Hak persetujuan tidak otomatis ikut hak membuat atau mengubah.
- Hak ekspor dicatat terpisah karena laporan dapat memuat banyak data pribadi.
- Role Operator tidak otomatis mendapat akses membaca catatan BK, nilai, atau rincian transaksi keuangan.
- Perubahan hak akses berisiko tinggi perlu persetujuan Kepala Sekolah atau administrator platform yang berwenang.
- Simpan audit untuk pemberian/pencabutan role, akses data sensitif, ekspor, persetujuan, koreksi nilai, dan perubahan transaksi.

## 3. Matriks Role

Scope pada tabel adalah batas maksimum yang disarankan. Penugasan role tetap perlu tanggal berlaku dan sekolah yang jelas. Hak aktual berasal dari daftar izin role ditambah scope penugasannya.

| Role template | Jenis | Scope default | Hak utama dan batasan |
| --- | --- | --- | --- |
| Kepala Sekolah | Struktural | Sekolah; tahun ajaran terpilih | Baca dashboard dan laporan sekolah, monitor, serta menyetujui proses yang ditetapkan. Rincian BK dan transaksi sensitif tidak terbuka otomatis; akses khusus harus eksplisit dan diaudit. |
| Operator Sekolah | Administrasi sistem | Sekolah | Kelola akun, konfigurasi sekolah, impor master data, mapping role, dan audit operasional. Tidak otomatis boleh mengubah nilai, membaca catatan BK, atau membuat transaksi keuangan. |
| Bendahara | Operasional | Keuangan sekolah | Kelola kas, tagihan, anggaran, dan laporan keuangan. Persetujuan transaksi mengikuti batas nominal dan pemisahan pembuat/pemeriksa yang dikonfigurasi. |
| Guru Mapel | Akademik | Teaching assignment | Input presensi sesi, jurnal, dan nilai hanya untuk kelas/mapel yang ditugaskan pada tahun ajaran terkait. |
| Wali Kelas | Tugas tambahan | Rombel yang ditugaskan | Lihat rekap kelas, kelola catatan wali, dan tindak lanjut kelas. Tidak memperoleh hak mengubah nilai mapel tanpa penugasan Guru Mapel. |
| Guru Wali | Tugas tambahan | StudentSet yang ditugaskan | Catat pendampingan siswa binaan dan lihat informasi minimum yang diperlukan. Tidak otomatis mendapat seluruh isi konseling BK. |
| Wakil Kepala Sekolah Kurikulum | Struktural | Sekolah dan tahun ajaran | Kelola struktur akademik, rombel, jadwal, dan penugasan mengajar; monitor kelengkapan jurnal. Perubahan akademik yang sudah dipublikasikan mengikuti alur koreksi. |
| Wakil Kepala Sekolah Kesiswaan | Struktural | Sekolah dan tahun ajaran | Kelola proses kesiswaan dan monitor rekap yang relevan. Tidak otomatis dapat membaca isi catatan konseling. |
| Wakil Kepala Sekolah Sarpras | Struktural | Unit sarpras sekolah | Kelola aset, pemeliharaan, peminjaman, serta laporan kerusakan. Persetujuan anggaran tetap hak Bendahara/Kepala Sekolah sesuai kebijakan. |
| Wakil Kepala Sekolah Humas | Struktural; tertunda | Belum ditetapkan | Belum ada modul Humas pada cakupan blueprint. Jangan aktifkan role ini sebelum proses, data, dan izinnya ditetapkan. |
| Guru BK | Layanan khusus | StudentSet/kasus yang ditugaskan | Kelola layanan dan catatan BK. Catatan rinci bersifat sangat terbatas; monitoring lintas peran sebaiknya berupa status tindak lanjut atau ringkasan yang diizinkan. |
| Pembina Ekstrakurikuler | Tugas tambahan | Unit ekskul dan peserta yang ditugaskan | Kelola kegiatan, daftar peserta, dan presensi ekskul dalam unitnya. |
| Guru Piket | Tugas tambahan | DutyShift | Catat observasi dan tindak lanjut piket pada jadwal yang ditugaskan; tidak mendapat akses permanen ke semua catatan siswa. |
| Kepala Lab | Tugas tambahan | Lab yang ditugaskan | Kelola aset, jadwal, peminjaman, dan persetujuan operasional lab sesuai delegasi. |
| Staf Lab | Operasional | Lab yang ditugaskan | Catat peminjaman, kondisi, dan pekerjaan operasional lab; tidak dapat mengubah inventaris atau menyetujui permintaan di luar delegasinya. |
| Kepala Perpustakaan | Tugas tambahan | Unit perpustakaan | Kelola katalog, sirkulasi, laporan, dan layanan bebas pustaka. |
| Staf Perpustakaan | Operasional | Unit perpustakaan | Catat kunjungan dan sirkulasi buku sesuai kewenangan; perubahan katalog dibatasi sesuai delegasi. |
| Staf Wakil Kepala Sekolah | Tugas tambahan | Bidang dan tahun ajaran yang ditugaskan | Membantu pekerjaan bidang tertentu. Izin harus diberikan per bidang dan tidak mewarisi semua hak Wakil Kepala Sekolah. |
| Tata Usaha | Operasional | Administrasi sekolah | Kelola persuratan, arsip pegawai, dan layanan administrasi. Akses data siswa dibatasi pada elemen yang diperlukan untuk layanan. |
| Caraka | Operasional | Tugas/unit yang ditugaskan | Melihat dan memperbarui tugas operasional yang ditugaskan; tidak mengakses data akademik atau personal siswa. |
| Driver | Operasional | Kendaraan/perjalanan yang ditugaskan | Melihat penugasan perjalanan dan data minimum yang diperlukan; tidak mengakses data akademik siswa. |

Blueprint menyebut 19 role, tetapi sub-peran yang tertulis menghasilkan **20 role template aktif** setelah Operator dimasukkan dan Humas ditunda. Jumlah ini menghitung jenis role, bukan jumlah akun atau jumlah role yang dapat dimiliki seseorang. Validasi nama jabatan dan apakah Staf Wakil Kepala Sekolah perlu satu role generik atau role per bidang sebelum migrasi data.

## 4. Model Penugasan Role

Pisahkan autentikasi dari penugasan organisasi:

- `UserAccount`: kredensial dan status login dari ASP.NET Core Identity.
- `Person`: profil orang; dapat dihubungkan ke profil pegawai atau siswa bila memang diperlukan untuk login.
- `SchoolMembership`: hubungan akun/person dengan sekolah.
- `RoleDefinition`: role template yang dapat diaktifkan.
- `PermissionDefinition` dan `RolePermission`: daftar izin per role.
- `UserRoleAssignment`: pengguna, sekolah, role, scope, referensi scope, `ValidFrom`, `ValidTo`, pemberi, dan status.
- `Delegation`: delegasi sementara dengan tanggal mulai/akhir, pemberi, penerima, dan izin terbatas bila sekolah memerlukannya.

Akun yang sama dapat mempunyai role Guru Mapel dan Wali Kelas pada sekolah yang sama, bahkan role berbeda pada sekolah berbeda. Penugasan harus dapat dicabut atau kedaluwarsa tanpa menghapus audit historis. Untuk tahun ajaran, scope penugasan harus merujuk ke tahun ajaran atau objek akademik terkait.

## 5. Aturan dan Entitas Data Akademik

| Entitas | Aturan fondasi |
| --- | --- |
| Sekolah | Semua data domain dimiliki satu `SchoolId`. Kode sekolah nasional seperti NPSN disimpan sebagai identifier eksternal tervalidasi, bukan sebagai pengganti primary key internal. |
| Tahun ajaran | Milik satu sekolah, memiliki tanggal mulai/akhir dan status `Draft`, `Active`, atau `Closed`. Maksimal satu tahun ajaran aktif per sekolah kecuali kebutuhan khusus telah disetujui. Periode semester berada di dalam rentang tahun ajaran dan tidak saling tumpang tindih. |
| Siswa | Profil identitas tidak menyimpan kelas berjalan sebagai satu-satunya sumber kebenaran. Nomor induk lokal unik dalam sekolah. NISN boleh belum tersedia saat impor; simpan status verifikasi dan jangan gunakan data yang belum tervalidasi untuk menggabungkan dua profil otomatis. |
| Keanggotaan siswa | `StudentEnrollment` menghubungkan siswa ke sekolah, tahun ajaran, rombel, dan status. Perpindahan rombel membuat riwayat/record efektif baru; jangan memindahkan atau menimpa presensi dan nilai tahun/kelas sebelumnya. Cegah lebih dari satu enrollment aktif yang bertentangan pada waktu yang sama. |
| Guru/pegawai | Profil pegawai terpisah dari akun login. Penugasan mengajar, wali kelas, Guru Wali, BK, piket, dan tugas struktural memiliki periode berlaku dan riwayat. Akun non-login tetap dapat menjadi sumber referensi penugasan. |
| Rombel | Rombel terikat sekolah dan tahun ajaran. Kode/nama rombel unik dalam konteks tahun ajaran. Rombel tahun ajaran lama tidak dipakai ulang untuk menampung siswa tahun berikutnya. |
| Mata pelajaran | Identitas mapel dipisahkan dari penawaran mapel pada sekolah/tahun/jenjang. Kode nasional atau kode eksternal disimpan sebagai pemetaan opsional dan berversi karena struktur kurikulum dapat berubah. |
| Penugasan mengajar | `TeachingAssignment` mengikat guru, rombel, mapel, tahun ajaran, dan bila perlu kelompok belajar. Sumber otorisasi Guru Mapel adalah penugasan aktif ini, bukan pilihan kelas dari browser. |
| Jadwal | Jadwal mengacu pada penugasan, rombel, slot waktu, dan ruang bila ada. Validasi benturan guru, rombel, dan ruang pada waktu yang sama. Perubahan jadwal berlaku mulai tanggal tertentu dan tidak mengubah jurnal yang sudah tercatat. Kalender sekolah menyimpan hari libur dan pengecualian. |
| Sesi pembelajaran | Kejadian jadwal pada tanggal tertentu menjadi konteks presensi dan jurnal. Gunakan zona waktu sekolah untuk tanggal/jam lokal; simpan timestamp dengan zona waktu yang jelas. Satu sesi tidak boleh memiliki duplikat untuk penugasan dan waktu yang sama. |
| Presensi sesi | Satu status per siswa per sesi, dengan constraint unik pada `(SchoolId, SessionId, StudentId)`. Status minimal `Present`, `Sick`, `Permission`, `Absent`, dan status lain hanya setelah disepakati. Simpan pencatat, waktu pencatatan, sumber, status submit, serta alasan koreksi. |
| Presensi harian | Jangan menyalin atau menimpa presensi harian secara otomatis dari presensi per sesi. Jika sekolah menggunakan absensi pagi, simpan sebagai record harian tersendiri. Jika rekap harian diturunkan dari sesi, definisikan dan tampilkan aturan agregasinya; rekap turunan tidak boleh diedit sebagai sumber data. |
| Jurnal mengajar | Terhubung ke sesi dan penugasan guru. Status minimum `Draft`, `Submitted`, `Approved`, dan `Returned` bila persetujuan digunakan. Simpan materi, topik, metode, catatan yang sesuai, pencatat, waktu, dan histori koreksi. Cegah lebih dari satu jurnal aktif untuk sesi yang sama. |
| Penilaian | Definisi kategori/komponen nilai dan bobot dikonfigurasi per sekolah/tahun/kelas/mapel. Jangan mengunci formula satu kurikulum. Nilai mentah berada dalam rentang yang disepakati; nilai kosong dibedakan dari nol. Perubahan setelah publikasi harus tercatat sebagai koreksi dengan alasan. |
| Catatan wali/BK | Catatan wali dan catatan BK adalah jenis data serta izin berbeda. Catatan BK memerlukan scope siswa/kasus, akses sangat terbatas, audit baca, dan aturan retensi. Jangan menampilkan isi catatan sensitif di dashboard umum. |

### Constraint umum

- Gunakan primary key internal yang stabil; kode/NIS/NISN adalah identifier bisnis yang dapat berubah atau belum tersedia.
- Foreign key dan unique key untuk data domain harus menyertakan konteks sekolah bila perlu untuk mencegah relasi lintas sekolah.
- Gunakan transaksi untuk operasi yang mengubah beberapa record sekaligus, misalnya submit presensi satu sesi.
- Data yang sudah dipakai dalam laporan resmi tidak dihapus permanen melalui UI. Gunakan status arsip/nonaktif dan proses koreksi yang diaudit.
- Validasi scope dilakukan pada setiap baca dan tulis, termasuk ekspor dan endpoint pencarian. Uji negatif lintas sekolah dan lintas kelas menjadi bagian tes wajib.
- Impor Excel harus memvalidasi template, tahun ajaran, kode referensi, duplikasi, dan hasil tiap baris sebelum commit. Simpan ringkasan impor dan pembuatnya.

## 6. Kriteria Siap untuk Fondasi

Fondasi dianggap lolos bila tes membuktikan bahwa:

1. Satu akun dapat berganti konteks role tanpa logout, tetapi server tetap menolak aksi yang tidak diizinkan.
2. Guru hanya membaca atau mengubah presensi, jurnal, dan nilai pada penugasan aktifnya.
3. Wali Kelas dan Guru Wali hanya melihat kelas atau siswa yang ditugaskan pada periode berlaku.
4. Data tahun ajaran lama tetap utuh setelah kenaikan kelas atau perubahan penugasan.
5. Duplikasi presensi per sesi ditolak dan koreksi meninggalkan audit.
6. Operator sekolah tidak dapat mengakses data sekolah lain atau catatan BK hanya karena berstatus Operator.
7. Status tahun ajaran tertutup membatasi perubahan, dengan jalur koreksi khusus yang diaudit.
8. Hak membuat dan menyetujui transaksi/ perubahan penting dapat dipisahkan.

## 7. Asumsi yang Perlu Disetujui Sebelum Migrasi

- Satu deployment melayani banyak sekolah atau setiap sekolah mempunyai deployment sendiri. Rancangan data siap untuk keduanya, tetapi pengelolaan tenant, onboarding, dan backup berbeda.
- Apakah Humas masuk cakupan rilis berikutnya; blueprint belum mendefinisikan modul atau izin Humas.
- Apakah presensi harian merupakan absensi pagi terpisah atau rekap dari presensi per sesi. Rekomendasi awal: simpan terpisah bila keduanya dipakai, dan jangan melakukan sinkronisasi yang menimpa sumber.
- Apakah Wali Kelas dapat menyetujui presensi/jurnal, atau hanya melihat rekap dan mengelola catatan wali.
- Formula nilai, jenis periode akademik, status publikasi, dan alur koreksinya harus dikonfigurasi sesuai kebijakan sekolah/jenjang.
- Konfirmasi kembali daftar jabatan aktual agar 20 role aktif dan satu role tertunda ini sesuai struktur sekolah sasaran.
