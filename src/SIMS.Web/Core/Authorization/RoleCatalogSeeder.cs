using Microsoft.EntityFrameworkCore;
using SIMS.Web.Infrastructure.Persistence;

namespace SIMS.Web.Core.Authorization;

public static class RoleCatalogSeeder
{
    private sealed record PermissionSeed(string Code, string Description);
    private sealed record RoleSeed(string Code, string Name, string[] PermissionCodes);

    private static readonly PermissionSeed[] Permissions =
    [
        new("dashboard.read", "Read school dashboards and summaries."),
        new("school.profile.read", "Read the school profile."),
        new("school.profile.manage", "Manage the school profile."),
        new("operator.users.read", "Read school user accounts."),
        new("operator.users.manage", "Manage school user accounts."),
        new("operator.roles.assign", "Assign school roles and scopes."),
        new("operator.audit.read", "Read school audit records."),
        new("academic.year.read", "Read academic years."),
        new("academic.year.manage", "Manage academic years."),
        new("academic.class.read", "Read class groups."),
        new("academic.class.manage", "Manage class groups."),
        new("academic.subject.read", "Read subjects."),
        new("academic.subject.manage", "Manage subjects."),
        new("academic.student.read", "Read student records."),
        new("academic.student.manage", "Manage student records."),
        new("academic.assignment.read", "Read teaching assignments."),
        new("academic.assignment.manage", "Manage teaching assignments."),
        new("jurnal.presensi.read", "Read lesson attendance."),
        new("jurnal.presensi.create", "Record lesson attendance."),
        new("jurnal.presensi.update", "Correct lesson attendance."),
        new("jurnal.presensi.export", "Export lesson attendance."),
        new("jurnal.mengajar.read", "Read teaching journals."),
        new("jurnal.mengajar.create", "Create teaching journals."),
        new("jurnal.mengajar.update", "Update teaching journals."),
        new("jurnal.nilai.read", "Read assessment results."),
        new("jurnal.nilai.create", "Create assessment results."),
        new("jurnal.nilai.update", "Correct assessment results."),
        new("jurnal.nilai.export", "Export assessment results."),
        new("wali.catatan.read", "Read homeroom notes."),
        new("wali.catatan.create", "Create homeroom notes."),
        new("guru-wali.catatan.read", "Read assigned mentoring notes."),
        new("guru-wali.catatan.create", "Create assigned mentoring notes."),
        new("bk.kasus.read", "Read assigned counseling cases."),
        new("bk.kasus.create", "Create counseling case notes."),
        new("bk.kasus.update", "Update counseling case notes."),
        new("bk.presensi.read", "Read student attendance summaries for counseling."),
        new("kesiswaan.ekskul.manage", "Manage extracurricular activities."),
        new("kesiswaan.pelanggaran.manage", "Manage student violation records."),
        new("kesiswaan.prestasi.manage", "Manage student achievement records."),
        new("piket.laporan.read", "Read assigned duty reports."),
        new("piket.laporan.create", "Create assigned duty reports."),
        new("sarpras.aset.read", "Read assigned facility assets."),
        new("sarpras.aset.manage", "Manage facility assets."),
        new("sarpras.peminjaman.manage", "Manage facility loans."),
        new("perpus.katalog.read", "Read library catalog."),
        new("perpus.katalog.manage", "Manage library catalog."),
        new("perpus.sirkulasi.manage", "Manage library circulation."),
        new("tu.surat.read", "Read school correspondence."),
        new("tu.surat.manage", "Manage school correspondence."),
        new("tu.arsip-pegawai.read", "Read employee archive records."),
        new("tu.arsip-pegawai.manage", "Manage employee archive records."),
        new("keuangan.transaksi.read", "Read school financial transactions."),
        new("keuangan.transaksi.create", "Create school financial transactions."),
        new("keuangan.transaksi.update", "Update school financial transactions."),
        new("keuangan.transaksi.approve", "Approve school financial transactions."),
        new("keuangan.transaksi.export", "Export school financial reports."),
        new("lab.operasional.read", "Read assigned laboratory operations."),
        new("lab.operasional.manage", "Manage assigned laboratory operations."),
        new("unit.tugas.read", "Read assigned operational tasks."),
        new("unit.tugas.update", "Update assigned operational tasks."),
        new("transportasi.tugas.read", "Read assigned transport tasks.")
    ];

    private static readonly RoleSeed[] Roles =
    [
        new("kepala-sekolah", "Kepala Sekolah", ["dashboard.read", "school.profile.read", "operator.audit.read", "academic.year.read", "academic.class.read", "academic.subject.read", "academic.student.read", "academic.assignment.read", "jurnal.presensi.read", "jurnal.mengajar.read", "jurnal.nilai.read", "keuangan.transaksi.read", "keuangan.transaksi.approve"]),
        new("operator-sekolah", "Operator Sekolah", ["school.profile.read", "school.profile.manage", "operator.users.read", "operator.users.manage", "operator.roles.assign", "operator.audit.read", "academic.year.read", "academic.year.manage", "academic.class.read", "academic.class.manage", "academic.subject.read", "academic.subject.manage", "academic.student.read", "academic.student.manage", "academic.assignment.read", "academic.assignment.manage"]),
        new("bendahara", "Bendahara", ["keuangan.transaksi.read", "keuangan.transaksi.create", "keuangan.transaksi.update", "keuangan.transaksi.export", "sarpras.aset.read"]),
        new("guru-mapel", "Guru Mapel", ["academic.class.read", "academic.subject.read", "academic.assignment.read", "academic.student.read", "jurnal.presensi.read", "jurnal.presensi.create", "jurnal.presensi.update", "jurnal.mengajar.read", "jurnal.mengajar.create", "jurnal.mengajar.update", "jurnal.nilai.read", "jurnal.nilai.create", "jurnal.nilai.update"]),
        new("wali-kelas", "Wali Kelas", ["academic.class.read", "academic.student.read", "jurnal.presensi.read", "jurnal.presensi.export", "wali.catatan.read", "wali.catatan.create"]),
        new("guru-wali", "Guru Wali", ["academic.student.read", "guru-wali.catatan.read", "guru-wali.catatan.create"]),
        new("waka-kurikulum", "Wakil Kepala Sekolah Kurikulum", ["academic.year.read", "academic.year.manage", "academic.class.read", "academic.class.manage", "academic.subject.read", "academic.subject.manage", "academic.assignment.read", "academic.assignment.manage", "jurnal.presensi.read", "jurnal.mengajar.read", "jurnal.nilai.read"]),
        new("waka-kesiswaan", "Wakil Kepala Sekolah Kesiswaan", ["dashboard.read", "academic.student.read", "academic.student.manage", "kesiswaan.ekskul.manage", "kesiswaan.pelanggaran.manage", "kesiswaan.prestasi.manage", "jurnal.presensi.read"]),
        new("waka-sarpras", "Wakil Kepala Sekolah Sarpras", ["sarpras.aset.read", "sarpras.aset.manage", "sarpras.peminjaman.manage"]),
        new("guru-bk", "Guru BK", ["academic.student.read", "bk.kasus.read", "bk.kasus.create", "bk.kasus.update", "bk.presensi.read"]),
        new("pembina-ekskul", "Pembina Ekstrakurikuler", ["academic.student.read", "kesiswaan.ekskul.manage"]),
        new("guru-piket", "Guru Piket", ["academic.student.read", "jurnal.presensi.read", "piket.laporan.read", "piket.laporan.create"]),
        new("kepala-lab", "Kepala Lab", ["lab.operasional.read", "lab.operasional.manage", "sarpras.aset.read", "sarpras.peminjaman.manage"]),
        new("staf-lab", "Staf Lab", ["lab.operasional.read", "lab.operasional.manage", "sarpras.aset.read"]),
        new("kepala-perpustakaan", "Kepala Perpustakaan", ["perpus.katalog.read", "perpus.katalog.manage", "perpus.sirkulasi.manage"]),
        new("staf-perpustakaan", "Staf Perpustakaan", ["perpus.katalog.read", "perpus.sirkulasi.manage"]),
        new("staf-wakasek", "Staf Wakil Kepala Sekolah", ["dashboard.read"]),
        new("tata-usaha", "Tata Usaha", ["tu.surat.read", "tu.surat.manage", "tu.arsip-pegawai.read", "tu.arsip-pegawai.manage", "academic.student.read"]),
        new("caraka", "Caraka", ["unit.tugas.read", "unit.tugas.update"]),
        new("driver", "Driver", ["transportasi.tugas.read"])
    ];

    public static async Task SeedAsync(SimsDbContext dbContext, CancellationToken cancellationToken = default)
    {
        var permissionByCode = await dbContext.PermissionDefinitions
            .ToDictionaryAsync(x => x.Code, cancellationToken);
        foreach (var permission in Permissions)
        {
            if (!permissionByCode.ContainsKey(permission.Code))
            {
                var entity = new PermissionDefinition
                {
                    Code = permission.Code,
                    Description = permission.Description
                };
                dbContext.PermissionDefinitions.Add(entity);
                permissionByCode.Add(permission.Code, entity);
            }
        }

        var roleByCode = await dbContext.RoleDefinitions
            .ToDictionaryAsync(x => x.Code, cancellationToken);
        foreach (var role in Roles)
        {
            if (!roleByCode.ContainsKey(role.Code))
            {
                var entity = new RoleDefinition
                {
                    Code = role.Code,
                    Name = role.Name
                };
                dbContext.RoleDefinitions.Add(entity);
                roleByCode.Add(role.Code, entity);
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);

        var roleIds = Roles.Select(x => roleByCode[x.Code].Id).ToArray();
        var existingAssignments = await dbContext.RolePermissions
            .Where(x => roleIds.Contains(x.RoleDefinitionId))
            .Select(x => new { x.RoleDefinitionId, x.PermissionDefinitionId })
            .ToListAsync(cancellationToken);
        var assignmentKeys = existingAssignments
            .Select(x => (x.RoleDefinitionId, x.PermissionDefinitionId))
            .ToHashSet();

        foreach (var role in Roles)
        {
            var roleId = roleByCode[role.Code].Id;
            foreach (var permissionCode in role.PermissionCodes)
            {
                if (!permissionByCode.TryGetValue(permissionCode, out var permission))
                {
                    throw new InvalidOperationException($"Role '{role.Code}' references unknown permission '{permissionCode}'.");
                }

                if (assignmentKeys.Add((roleId, permission.Id)))
                {
                    dbContext.RolePermissions.Add(new RolePermission
                    {
                        RoleDefinitionId = roleId,
                        PermissionDefinitionId = permission.Id
                    });
                }
            }
        }

        await dbContext.SaveChangesAsync(cancellationToken);
    }
}