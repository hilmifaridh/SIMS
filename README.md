# SIMS

Fondasi Sistem Informasi Manajemen Sekolah berbasis ASP.NET Core MVC, ASP.NET Core Identity, EF Core, dan PostgreSQL.

## Prasyarat

- .NET SDK 10
- PostgreSQL 17 atau versi yang didukung provider Npgsql 10

## Konfigurasi lokal

Atur connection string melalui .NET User Secrets agar tidak disimpan di source control:

```powershell
dotnet user-secrets init --project src/SIMS.Web
dotnet user-secrets set "ConnectionStrings:SIMS" "Host=localhost;Port=54329;Database=sims;Username=sims;Password=<password>" --project src/SIMS.Web
```

Ganti `<password>` dengan kredensial database lokal. Untuk deployment, gunakan secret manager atau environment variable `ConnectionStrings__SIMS`.

## Database dan tes

```powershell
dotnet tool restore --tool-manifest dotnet-tools.json
dotnet tool run dotnet-ef -- migrations database update --project src/SIMS.Web --startup-project src/SIMS.Web
dotnet test tests/SIMS.Tests/SIMS.Tests.csproj
```

Tes saat ini menggunakan EF Core InMemory untuk menguji query filter, evaluator role, service presensi, dan audit. InMemory tidak menegakkan foreign key atau unique index; validasi constraint produksi harus dijalankan terhadap PostgreSQL.

## Batas keamanan yang harus dipertahankan

- `school_id` dan `membership_id` harus diterbitkan server setelah memvalidasi keanggotaan pengguna. Jangan mengambilnya sebagai klaim tepercaya langsung dari input browser.
- Query filter fail-closed pada konteks sekolah yang tidak tersedia. Flow login, pemilihan sekolah, dan penerbitan klaim tersebut belum dibuat.
- Setiap use case harus memanggil `IAccessControlService` dengan target scope yang sesuai. `AttendanceService` sudah menggunakannya; endpoint untuk modul lain belum dibuat.
- Role catalog dan permission awal belum di-seed. Tetapkan matriks izin final sebelum memberi assignment pada akun pertama.
- Presensi merupakan data append/correction-audited. Audit tidak boleh diubah atau dihapus melalui aplikasi.