$ErrorActionPreference = "Stop"
Set-StrictMode -Version Latest

$repoRoot = Split-Path -Parent $PSScriptRoot
$trackedFiles = git -C $repoRoot ls-files

$blockedPatterns = @(
    '(^|/)publish/',
    '(^|/)bin/',
    '(^|/)obj/',
    '^native/TaskbarTap/generated/',
    '\.(exe|dll|pdb|obj|exp|lib|res|tlb)$'
)

$violations = @()
foreach ($file in $trackedFiles) {
    $normalized = $file -replace '\\', '/'
    foreach ($pattern in $blockedPatterns) {
        if ($normalized -match $pattern) {
            $violations += $file
            break
        }
    }
}

if ($violations.Count -gt 0) {
    Write-Host "Tracked build or publish artifacts found:"
    $violations | Sort-Object -Unique | ForEach-Object { Write-Host " - $_" }
    exit 1
}

Write-Host "Repository hygiene check passed."
