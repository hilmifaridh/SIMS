# Model Deployment SIMS

Status: keputusan arsitektur yang diterima pada 2026-12-09.

## Keputusan

SIMS menyediakan dua model deployment dengan satu codebase, satu rangkaian migration, dan image aplikasi yang sama:

1. **Managed shared service** menjadi jalur utama untuk onboarding sekolah yang mudah. Satu layanan aplikasi melayani banyak sekolah, dengan data tenant dipisahkan berdasarkan `SchoolId`.
2. **Dedicated deployment** disediakan untuk sekolah yang membutuhkan isolasi infrastruktur, kontrol perubahan, atau kebijakan operasional tersendiri. Setiap sekolah mendapatkan deployment aplikasi dan database sendiri.

Kedua model bukan dua fork produk. Perbedaan deployment hanya pada konfigurasi, infrastruktur, dan operasi; fitur bisnis tetap berasal dari codebase yang sama.

## Model 1: Managed Shared Service

- Satu layanan aplikasi dan satu database terkelola digunakan oleh banyak sekolah.
- Setiap sekolah adalah tenant dengan `SchoolId` yang tervalidasi pada setiap operasi.
- Pengguna dapat memiliki membership di satu atau beberapa sekolah; konteks aktif ditentukan server setelah membership diverifikasi.
- Provisioning membuat sekolah, admin awal, membership, dan role catalog melalui satu alur yang dapat diulang.
- Backup, pemantauan, patch keamanan, kapasitas, dan upgrade dikelola terpusat.

**Cocok untuk:** sekolah yang ingin mulai cepat dan tidak memiliki tim infrastruktur sendiri.

**Risiko utama:** satu bug isolasi tenant dapat berdampak ke banyak sekolah. Query filter bukan satu-satunya kontrol; otorisasi server, composite foreign key, audit, serta tes akses lintas tenant tetap wajib.

## Model 2: Dedicated Deployment

- Satu sekolah memiliki deployment aplikasi, database, secret, domain, dan backup tersendiri.
- Gunakan image aplikasi dengan versi yang sama dengan layanan managed; jangan membuat branch/fork per sekolah.
- Database tidak diekspos langsung ke internet. Akses database dibatasi ke jaringan privat aplikasi dan jalur administrasi yang terkontrol.
- Setiap deployment memiliki jadwal backup, retensi, pemantauan kesehatan, upgrade, dan uji pemulihan.
- Login lintas deployment tidak tersedia otomatis. Pengguna yang mengelola beberapa sekolah memerlukan akun per instalasi sampai SSO lintas deployment dirancang.

**Cocok untuk:** sekolah atau organisasi yang memerlukan isolasi, kontrol infrastruktur, atau siklus perubahan khusus.

**Trade-off:** isolasi lebih kuat, tetapi biaya dan beban patching, backup, monitoring, serta support meningkat seiring jumlah deployment.

## Batas Implementasi Saat Ini

Skema domain sudah memiliki `SchoolId`, membership, role berscope, serta query filter tenant. Katalog 20 role aktif dan permission default kini di-seed secara idempotent saat web app mulai. Provisioning sekolah, login/pemilihan sekolah, dan onboarding admin belum dibuat.

`docker-compose.yml` saat ini adalah stack development lokal satu instance. Ia memakai `container_name` tetap, port host default 5276/54329, dan volume eksternal. Sebelum beberapa dedicated deployment ditempatkan pada satu Docker host, konfigurasi tersebut perlu diubah agar project/container name, port, volume, domain, dan secret unik per deployment. Untuk dedicated server terpisah, setiap server tetap memerlukan konfigurasi dan volume sendiri.

File `.env` adalah konfigurasi development lokal, bukan secret manager production. Jangan commit secret atau menggunakan satu password database lintas sekolah.

## Urutan Implementasi

1. Buat role/permission catalog dan provisioning tenant idempotent.
2. Implementasikan membership, login, pemilihan sekolah, dan konteks tenant yang diterbitkan server.
3. Uji isolasi tenant antar sekolah dan lifecycle assignment.
4. Stabilkan deployment terkelola bersama: environment terpisah, secret manager, migrasi terkontrol, backup, monitoring, dan restore test.
5. Jadikan Compose/packaging dapat dikonfigurasi untuk dedicated deployments dengan identitas dan resource unik.
6. Tambahkan otomasi fleet untuk upgrade dan health monitoring tanpa fork codebase.
