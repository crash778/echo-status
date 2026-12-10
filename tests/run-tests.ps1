$ErrorActionPreference = 'Stop'

$root = Split-Path -Parent (Split-Path -Parent $MyInvocation.MyCommand.Path)
$fx = 'C:\Windows\Microsoft.NET\Framework64\v4.0.30319'
$winmd = 'C:\Windows\System32\WinMetadata'
$srcs = Get-ChildItem -Path (Join-Path $root 'src') -Filter '*.cs' |
    Where-Object { $_.Name -ne 'Program.cs' } |
    ForEach-Object { $_.FullName }

$testExe = Join-Path $env:TEMP ("dls-selftest-" + [Guid]::NewGuid().ToString('N') + ".exe")
$args = @(
    '/nologo',
    '/target:exe',
    '/platform:x64',
    "/out:$testExe",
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
) + $srcs + @((Join-Path $root 'tests\SelfTest.cs'))

try {
    & "$fx\csc.exe" @args
    if ($LASTEXITCODE -eq 0) {
        & $testExe
        exit $LASTEXITCODE
    }
    exit $LASTEXITCODE
}
finally {
    Remove-Item -LiteralPath $testExe -ErrorAction SilentlyContinue
}
