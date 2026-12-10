param(
    [string]$Version,
    [string[]]$Added,
    [string[]]$Changed,
    [string[]]$Removed
)

$ErrorActionPreference = 'Stop'
$root = Split-Path -Parent $MyInvocation.MyCommand.Path
$changelogPath = Join-Path $root 'CHANGELOG.md'

if (-not $Version) {
    if (Test-Path -LiteralPath $changelogPath) {
        Get-Content -LiteralPath $changelogPath -Encoding UTF8
    } else {
        Write-Host 'CHANGELOG.md ainda nao existe.'
    }
    exit 0
}

$date = (Get-Date).ToString('yyyy-MM-dd')
$lines = New-Object System.Collections.Generic.List[string]
$lines.Add("## [$Version] - $date")
if ($Added -and $Added.Count -gt 0) {
    $lines.Add('### Adicionado')
    foreach ($a in $Added) { $lines.Add("- $a") }
}
if ($Changed -and $Changed.Count -gt 0) {
    $lines.Add('### Alterado')
    foreach ($c in $Changed) { $lines.Add("- $c") }
}
if ($Removed -and $Removed.Count -gt 0) {
    $lines.Add('### Removido')
    foreach ($r in $Removed) { $lines.Add("- $r") }
}
$lines.Add('')

$existing = if (Test-Path -LiteralPath $changelogPath) { Get-Content -Raw -LiteralPath $changelogPath -Encoding UTF8 } else { "# Changelog — EchoStatus`r`n`r`n" }
$marker = "`n## ["
$idx = $existing.IndexOf($marker)
$block = ($lines -join "`r`n") + "`r`n"

if ($idx -ge 0) {
    $updated = $existing.Substring(0, $idx + 1) + $block + $existing.Substring($idx + 1)
} else {
    $updated = $existing.TrimEnd() + "`r`n`r`n" + $block
}

Set-Content -LiteralPath $changelogPath -Value $updated -Encoding UTF8
Write-Host ("Entrada [$Version] adicionada ao CHANGELOG.md.")
