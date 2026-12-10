$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$guiExe = Join-Path $root 'dist\EchoStatus.exe'
$guiDir = Split-Path -Parent $guiExe
$cmdExe = Join-Path $root 'dist\EchoStatusCMD.exe'
$cmdDir = Split-Path -Parent $cmdExe
$icoPath = Join-Path $root 'assets\app.ico'

if (-not (Test-Path -LiteralPath $guiExe)) {
    throw "Executavel Desktop nao encontrado: $guiExe"
}
if (-not (Test-Path -LiteralPath $cmdExe)) {
    throw "Executavel CMD nao encontrado: $cmdExe"
}

$desktopDir = [Environment]::GetFolderPath('Desktop')
if ([string]::IsNullOrWhiteSpace($desktopDir)) {
    $desktopDir = Join-Path $env:USERPROFILE 'Desktop'
}
$startMenuDir = [Environment]::GetFolderPath('Programs')
if ([string]::IsNullOrWhiteSpace($startMenuDir)) {
    $startMenuDir = Join-Path $env:APPDATA 'Microsoft\Windows\Start Menu\Programs'
}

$oldDistGuiLink = Join-Path $cmdDir 'EchoStatus Desktop.lnk'
if (Test-Path -LiteralPath $oldDistGuiLink) {
    Remove-Item -LiteralPath $oldDistGuiLink -ErrorAction SilentlyContinue
}

$wsh = New-Object -ComObject WScript.Shell

$targets = @(
    @{ Path = (Join-Path $desktopDir 'EchoStatus.lnk'); Exe = $guiExe; Dir = $guiDir; Desc = 'EchoStatus Desktop — Letras Sincronizadas no Discord' },
    @{ Path = (Join-Path $desktopDir 'EchoStatus CMD.lnk'); Exe = $cmdExe; Dir = $cmdDir; Desc = 'EchoStatus CMD — Versao Terminal Classica' },
    @{ Path = (Join-Path $startMenuDir 'EchoStatus.lnk'); Exe = $guiExe; Dir = $guiDir; Desc = 'EchoStatus Desktop — Letras Sincronizadas no Discord' },
    @{ Path = (Join-Path $startMenuDir 'EchoStatus CMD.lnk'); Exe = $cmdExe; Dir = $cmdDir; Desc = 'EchoStatus CMD — Versao Terminal Classica' },
    @{ Path = (Join-Path $cmdDir 'EchoStatus CMD.lnk'); Exe = $cmdExe; Dir = $cmdDir; Desc = 'EchoStatus CMD — Versao Terminal Classica' }
)

foreach ($t in $targets) {
    $sc = $wsh.CreateShortcut($t.Path)
    $sc.TargetPath = $t.Exe
    $sc.WorkingDirectory = $t.Dir
    $sc.IconLocation = "$icoPath,0"
    $sc.Description = $t.Desc
    $sc.Save()
    $fi = Get-Item -LiteralPath $t.Path
    Write-Host ("Atalho atualizado: {0} ({1} bytes) -> {2}" -f $fi.FullName, $fi.Length, $t.Exe)
}
