# SIMS

Fondasi Sistem Informasi Manajemen Sekolah berbasis ASP.NET Core MVC, ASP.NET Core Identity, EF Core, dan PostgreSQL.

Keputusan model layanan managed bersama dan dedicated deployment dijelaskan di [docs/model-deployment.md](docs/model-deployment.md).

## Prasyarat

- .NET SDK 10
- Docker Desktop dengan Docker Compose v2
- .NET User Secrets berisi `ConnectionStrings:SIMS` untuk menjaga password database lokal tidak masuk ke Git

## Menjalankan dengan Docker Compose

Jalankan dari root repo di PowerShell:

```powershell
.\scripts\compose-up.ps1
```

Script membaca password dari .NET User Secrets tanpa mencetaknya, menyiapkannya ke `.env`, lalu menjalankan Compose. Jika menemukan container database lama, script mempertahankan volume datanya saat mengganti container. File `.env` diabaikan Git; `.env.example` berisi nilai non-rahasia.

Setelah berjalan, buka `http://localhost:5276`. PostgreSQL tersedia untuk HeidiSQL di `127.0.0.1:54329`, database `sims`, user `sims`. Migration diterapkan otomatis saat web container mulai.

Perintah operasional:

```powershell
docker compose ps
docker compose logs -f web
docker compose up -d --build --force-recreate web
docker compose down
```

`docker compose down` mempertahankan volume database. Jangan tambahkan `-v` kecuali memang ingin menghapus data database.
Gunakan `up -d --build --force-recreate web` setelah perubahan kode supaya container web benar-benar memakai image terbaru.

## Bootstrap sekolah pertama

Pastikan PostgreSQL hidup dan `ConnectionStrings:SIMS` di User Secrets menunjuk ke database tersebut. Dari root repo, jalankan:

```powershell
.\scripts\bootstrap-school.ps1
```

Script meminta profil sekolah dan akun administrator awal; password dimasukkan tersembunyi dan hanya diberikan sementara ke proses bootstrap. Perintah ini hanya berlaku jika database belum memiliki sekolah, membuat akun melalui ASP.NET Identity, membership, serta assignment `Kepala Sekolah` dan `Operator Sekolah`. Perintah bootstrap bisa dijalankan ulang dengan aman dalam arti ia akan menolak membuat sekolah kedua.

## Login dan pemilihan sekolah

Setelah sekolah dan admin awal tersedia, buka halaman `/Auth/Login`. Password diverifikasi oleh ASP.NET Core Identity. Pengguna lalu memilih sekolah dari daftar membership aktif miliknya; `SchoolId` dan `MembershipId` pada cookie diterbitkan server berdasarkan membership yang divalidasi, bukan nilai form yang dipercaya.

Challenge pemilihan sekolah sekali-pakai disimpan dalam database dan kedaluwarsa setelah 5 menit. Membership dan status sekolah divalidasi kembali pada setiap request; jika dicabut atau nonaktif, sesi aplikasi dihentikan. Logout memakai POST dengan anti-forgery token.

Migration `SchoolLoginChallenges` sudah dibuat, tetapi belum diterapkan ke database lokal. Compose development mengaktifkan migration otomatis saat web mulai. Untuk deployment multi-instance, persist dan bagikan Data Protection key ring agar cookie tetap valid lintas instance.

Jika User Secrets belum berisi connection string, atur satu kali dengan password lokal pilihanmu, kemudian jalankan helper di atas:

```powershell
dotnet user-secrets init --project src/SIMS.Web
dotnet user-secrets set "ConnectionStrings:SIMS" "Host=localhost;Port=54329;Database=sims;Username=sims;Password=<password>" --project src/SIMS.Web
```

Ganti `<password>` dengan password lokal yang akan dipakai untuk koneksi PostgreSQL. Untuk deployment, gunakan secret manager, bukan file `.env` development.

## Database dan tes

```powershell
dotnet test tests/SIMS.Tests/SIMS.Tests.csproj
```

Tes saat ini menggunakan EF Core InMemory untuk menguji query filter, evaluator role, service presensi, dan audit. InMemory tidak menegakkan foreign key atau unique index; migration PostgreSQL diterapkan saat web container dimulai.

Saat web app mulai, katalog role dan permission default di-seed secara idempotent. Seeder membuat 20 role aktif dari blueprint; role Humas tetap ditunda karena proses dan izinnya belum dirancang. Sekolah dan akun admin pertama belum otomatis dibuat.

## Batas keamanan yang harus dipertahankan

- `school_id` dan `membership_id` harus diterbitkan server setelah memvalidasi keanggotaan pengguna. Jangan mengambilnya sebagai klaim tepercaya langsung dari input browser.
- Query filter fail-closed pada konteks sekolah yang tidak tersedia. School context login diterbitkan setelah membership divalidasi di server.
- Setiap use case harus memanggil `IAccessControlService` dengan target scope yang sesuai. `AttendanceService` sudah menggunakannya; endpoint untuk modul lain belum dibuat.
- Role catalog dan permission awal sudah tersedia. Validasi matriks izinnya sebelum memberi assignment pada akun pertama.
- Presensi merupakan data append/correction-audited. Audit tidak boleh diubah atau dihapus melalui aplikasi.
