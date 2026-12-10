$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$fx = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$assetsDir = Join-Path $root 'assets'
New-Item -ItemType Directory -Force -Path $assetsDir | Out-Null
$icoPath = Join-Path $assetsDir 'app.ico'

$genCs = Join-Path $env:TEMP ("dls-icongen-" + [Guid]::NewGuid().ToString('N') + ".cs")
$genExe = Join-Path $env:TEMP ("dls-icongen-" + [Guid]::NewGuid().ToString('N') + ".exe")

@"
using DiscordLyricsStatus;
class IconGenProgram {
    static void Main(string[] args) {
        IconFactory.WriteMultiSizeIco(args[0]);
    }
}
"@ | Set-Content -LiteralPath $genCs -Encoding UTF8

try {
    & "$fx\csc.exe" /nologo /target:exe /platform:x64 "/out:$genExe" "/r:$fx\System.Drawing.dll" (Join-Path $root 'src\IconFactory.cs') $genCs
    if ($LASTEXITCODE -ne 0) { throw "Falha ao compilar gerador de icone." }
    & $genExe $icoPath
    if ($LASTEXITCODE -ne 0) { throw "Falha ao gerar app.ico." }
    Write-Host ("Icone gerado: {0} ({1} bytes)" -f $icoPath, (Get-Item $icoPath).Length)
}
finally {
    Remove-Item -LiteralPath $genCs, $genExe -ErrorAction SilentlyContinue
}
