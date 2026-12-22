param([string]$Minecraft)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$catalog = Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'minecraft-targets.json') | ConvertFrom-Json
$targets = @($catalog.targets | Where-Object { -not $Minecraft -or $_.minecraft -eq $Minecraft })
if ($targets.Count -eq 0) { throw "Unsupported Minecraft target: $Minecraft" }

foreach ($target in $targets) {
    $argument = "-PtargetMinecraft=$($target.minecraft)"
    Push-Location -LiteralPath (Join-Path $PSScriptRoot 'simple_controller_support')
    try {
        .\gradlew.bat $argument build publishToMavenLocal
        if ($LASTEXITCODE -ne 0) { throw "Controller build failed for $($target.minecraft)" }
    } finally { Pop-Location }
    Push-Location -LiteralPath (Join-Path $PSScriptRoot 'splitscreen_ultimate')
    try {
        .\gradlew.bat $argument build
        if ($LASTEXITCODE -ne 0) { throw "Splitscreen build failed for $($target.minecraft)" }
    } finally { Pop-Location }
}
