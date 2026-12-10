$ErrorActionPreference = 'Stop'
$repoRoot = Split-Path -Parent $PSScriptRoot
$projectPath = Join-Path $repoRoot 'src\SIMS.Web'
$environmentKeys = @(
    'ASPNETCORE_ENVIRONMENT',
    'Bootstrap__School__Name',
    'Bootstrap__School__Npsn',
    'Bootstrap__School__TimeZoneId',
    'Bootstrap__Admin__DisplayName',
    'Bootstrap__Admin__Email',
    'Bootstrap__Admin__Password'
)
$previousEnvironment = @{}
$passwordPointer = [IntPtr]::Zero
$confirmPointer = [IntPtr]::Zero
$plainPassword = $null
$confirmPassword = $null

try {
    $schoolName = (Read-Host 'Nama sekolah').Trim()
    if ([string]::IsNullOrWhiteSpace($schoolName)) {
        throw 'Nama sekolah wajib diisi.'
    }

    $npsn = (Read-Host 'NPSN (kosongkan jika belum ada)').Trim()
    $timeZoneId = (Read-Host 'Zona waktu (IANA/Windows ID atau WIB/WITA/WIT) [Asia/Jakarta]').Trim()
    if ([string]::IsNullOrWhiteSpace($timeZoneId)) {
        $timeZoneId = 'Asia/Jakarta'
    }

    $adminDisplayName = (Read-Host 'Nama administrator awal').Trim()
    $adminEmail = (Read-Host 'Email administrator awal').Trim()
    $securePassword = Read-Host 'Password administrator awal' -AsSecureString
    $secureConfirmation = Read-Host 'Ulangi password' -AsSecureString
    $passwordPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($securePassword)
    $confirmPointer = [Runtime.InteropServices.Marshal]::SecureStringToBSTR($secureConfirmation)
    $plainPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($passwordPointer)
    $confirmPassword = [Runtime.InteropServices.Marshal]::PtrToStringBSTR($confirmPointer)

    if ($plainPassword -cne $confirmPassword) {
        throw 'Password tidak sama.'
    }

    $environmentValues = @{
        ASPNETCORE_ENVIRONMENT = 'Development'
        Bootstrap__School__Name = $schoolName
        Bootstrap__School__Npsn = $npsn
        Bootstrap__School__TimeZoneId = $timeZoneId
        Bootstrap__Admin__DisplayName = $adminDisplayName
        Bootstrap__Admin__Email = $adminEmail
        Bootstrap__Admin__Password = $plainPassword
    }
    foreach ($key in $environmentKeys) {
        $previousEnvironment[$key] = [Environment]::GetEnvironmentVariable($key, 'Process')
        [Environment]::SetEnvironmentVariable($key, $environmentValues[$key], 'Process')
    }

    Push-Location $repoRoot
    try {
        & dotnet run --project $projectPath -- --bootstrap-school
        if ($LASTEXITCODE -ne 0) {
            throw 'Bootstrap gagal. Periksa koneksi database dan pesan error di atas.'
        }
    }
    finally {
        Pop-Location
    }
}
finally {
    foreach ($key in $environmentKeys) {
        [Environment]::SetEnvironmentVariable($key, $previousEnvironment[$key], 'Process')
    }
    if ($passwordPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($passwordPointer)
    }
    if ($confirmPointer -ne [IntPtr]::Zero) {
        [Runtime.InteropServices.Marshal]::ZeroFreeBSTR($confirmPointer)
    }
    $plainPassword = $null
    $confirmPassword = $null
    $securePassword = $null
    $secureConfirmation = $null
    $environmentValues = $null
}