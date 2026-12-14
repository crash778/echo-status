param(
    [switch]$DevBuild,
    [string]$BundleDir = ''
)

$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$csc = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe'
$fx = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$winmd = 'C:\Windows\System32\WinMetadata'

$icoPath = Join-Path $root 'assets\app.ico'
if (-not (Test-Path -LiteralPath $icoPath)) {
    & (Join-Path $root 'generate-icon.ps1')
}

$distDir = Join-Path $root 'dist'
New-Item -ItemType Directory -Force -Path $distDir | Out-Null

$legacyExe = Join-Path $distDir 'discord-lyrics-status.exe'
if (Test-Path -LiteralPath $legacyExe) {
    Remove-Item -LiteralPath $legacyExe -ErrorAction SilentlyContinue
}

$outExe = if ($DevBuild) { Join-Path $distDir 'EchoStatusCMD-Dev.exe' } else { Join-Path $distDir 'EchoStatusCMD.exe' }

$sources = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' | ForEach-Object { $_.FullName }

$args = @(
    '/nologo',
    '/target:exe',
    '/optimize+',
    '/platform:x64',
    "/win32icon:$icoPath",
    "/out:$outExe",
    "/r:$fx\System.dll",
    "/r:$fx\System.Core.dll",
    "/r:$fx\System.Drawing.dll",
    "/r:$fx\System.Windows.Forms.dll",
    "/r:$fx\System.Net.Http.dll",
    "/r:$fx\System.Security.dll",
    "/r:$fx\System.Web.Extensions.dll",
    "/r:$fx\System.IO.Compression.dll",
    "/r:$fx\System.IO.Compression.FileSystem.dll",
    "/r:$fx\System.Runtime.dll",
    "/r:$fx\System.Threading.Tasks.dll",
    "/r:$winmd\Windows.Foundation.winmd",
    "/r:$winmd\Windows.Media.winmd"
)
if ($DevBuild) {
    $args += '/define:ECHO_DEV_BUILD'
}
$args += $sources

& $csc @args
if ($LASTEXITCODE -ne 0) {
    throw "Falha na compilacao (codigo $LASTEXITCODE)."
}

$fi = Get-Item -LiteralPath $outExe
$hash = (Get-FileHash -LiteralPath $outExe -Algorithm SHA256).Hash
Write-Host ("Compilado com sucesso: {0} ({1} bytes)" -f $fi.FullName, $fi.Length)
Write-Host ("SHA-256: {0}" -f $hash)

$bgSource = Join-Path $root 'bg\BgLauncher.cs'
if (Test-Path -LiteralPath $bgSource) {
    $outBgExe = Join-Path $distDir 'EchoStatusBg.exe'
    $bgArgs = @(
        '/nologo',
        '/target:winexe',
        '/optimize+',
        '/platform:x64',
        "/win32icon:$icoPath",
        "/out:$outBgExe",
        "/r:$fx\System.dll",
        $bgSource
    )
    & $csc @bgArgs
    if ($LASTEXITCODE -ne 0) {
        throw "Falha na compilacao do EchoStatusBg (codigo $LASTEXITCODE)."
    }
    $bgFi = Get-Item -LiteralPath $outBgExe
    $bgHash = (Get-FileHash -LiteralPath $outBgExe -Algorithm SHA256).Hash
    Write-Host ("Compilado com sucesso: {0} ({1} bytes)" -f $bgFi.FullName, $bgFi.Length)
    Write-Host ("SHA-256: {0}" -f $bgHash)
}

$desktopLauncherSource = Join-Path $root 'launcher\DesktopLauncher.cs'
if (Test-Path -LiteralPath $desktopLauncherSource) {
    $outLauncherExe = if ($DevBuild) { Join-Path $distDir 'EchoStatus-Dev.exe' } else { Join-Path $distDir 'EchoStatus.exe' }
    $desktopBundleDir = if (-not [string]::IsNullOrWhiteSpace($BundleDir)) { $BundleDir } elseif ($DevBuild) { Join-Path $distDir 'EchoStatusDevDesktop' } else { Join-Path $distDir 'EchoStatusDesktop' }
    $bundleZip = Join-Path $env:TEMP ("echostatus-bundle-" + [Guid]::NewGuid().ToString("N") + ".zip")
    $bundleVer = Join-Path $env:TEMP ("echostatus-bundle-" + [Guid]::NewGuid().ToString("N") + ".txt")
    $bundleAppVer = Join-Path $env:TEMP ("echostatus-appver-" + [Guid]::NewGuid().ToString("N") + ".txt")
    $distZipName = if ($DevBuild) { 'EchoStatusDevDesktop.zip' } else { 'EchoStatusDesktop.zip' }
    $distZipPath = Join-Path $distDir $distZipName
    $pkgJsonPath = Join-Path $root 'desktop\package.json'
    $appVerStr = '2.8.3'
    if (Test-Path -LiteralPath $pkgJsonPath) {
        try {
            $pkgObj = Get-Content -LiteralPath $pkgJsonPath -Raw | ConvertFrom-Json
            if ($pkgObj.version) { $appVerStr = [string]$pkgObj.version }
        } catch { }
    }

    $launcherArgs = @(
        '/nologo',
        '/target:winexe',
        '/optimize+',
        '/platform:x64',
        "/win32icon:$icoPath",
        "/out:$outLauncherExe",
        "/r:$fx\System.dll",
        "/r:$fx\System.Drawing.dll",
        "/r:$fx\System.Windows.Forms.dll",
        "/r:$fx\System.IO.Compression.dll",
        "/r:$fx\System.IO.Compression.FileSystem.dll"
    )
    if ($DevBuild) {
        $launcherArgs += '/define:ECHO_DEV_BUILD'
    }

    try {
        if (Test-Path -LiteralPath (Join-Path $desktopBundleDir 'EchoStatus.exe')) {
            Add-Type -AssemblyName System.IO.Compression.FileSystem
            [System.IO.Compression.ZipFile]::CreateFromDirectory($desktopBundleDir, $bundleZip, [System.IO.Compression.CompressionLevel]::Optimal, $false)
            Copy-Item -LiteralPath $bundleZip -Destination $distZipPath -Force
            $verHash = (Get-FileHash -LiteralPath $bundleZip -Algorithm SHA256).Hash.Substring(0, 16)
            $fullZipHash = (Get-FileHash -LiteralPath $distZipPath -Algorithm SHA256).Hash.ToLowerInvariant()
            Set-Content -LiteralPath ($distZipPath + '.sha256') -Value $fullZipHash -Encoding ASCII -NoNewline
            Set-Content -LiteralPath $bundleVer -Value $verHash -Encoding UTF8 -NoNewline
            Set-Content -LiteralPath $bundleAppVer -Value $appVerStr -Encoding UTF8 -NoNewline
            $launcherArgs += "/resource:$bundleZip,EchoStatusDesktop.zip"
            $launcherArgs += "/resource:$bundleVer,EchoStatusDesktop.version"
            $launcherArgs += "/resource:$bundleAppVer,EchoStatusDesktop.appversion"
        }
        $launcherArgs += $desktopLauncherSource
        & $csc @launcherArgs
        if ($LASTEXITCODE -eq 0) {
            $lFi = Get-Item -LiteralPath $outLauncherExe
            $exeHash = (Get-FileHash -LiteralPath $outLauncherExe -Algorithm SHA256).Hash.ToLowerInvariant()
            Set-Content -LiteralPath ($outLauncherExe + '.sha256') -Value $exeHash -Encoding ASCII -NoNewline
            Write-Host ("Compilado com sucesso: {0} ({1} bytes)" -f $lFi.FullName, $lFi.Length)
        }
    } catch {
        Write-Warning ("Nao foi possivel atualizar EchoStatus.exe em uso: {0}" -f $_.Exception.Message)
    } finally {
        Remove-Item -LiteralPath $bundleZip -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $bundleVer -Force -ErrorAction SilentlyContinue
        Remove-Item -LiteralPath $bundleAppVer -Force -ErrorAction SilentlyContinue
    }
}
