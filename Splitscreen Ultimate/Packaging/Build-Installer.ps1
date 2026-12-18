param(
    [Parameter(Mandatory)]
    [ValidatePattern('^\d+\.\d+\.\d+$')]
    [string]$Version,
    [string]$CompilerPath
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$project = Split-Path $PSScriptRoot -Parent
$repository = Split-Path $project -Parent
$output = Join-Path $repository 'out/installer'
$publish = Join-Path $output "publish/$Version-$([Guid]::NewGuid().ToString('N'))"
$releases = Join-Path $output "inno-releases/$Version"

if (-not $CompilerPath) {
    $compilerCommand = Get-Command ISCC.exe -ErrorAction SilentlyContinue
    $CompilerPath = @($compilerCommand.Source, (Join-Path $repository 'out/tools/inno/compiler/ISCC.exe'),
        'C:/Program Files (x86)/Inno Setup 6/ISCC.exe', 'C:/Program Files/Inno Setup 6/ISCC.exe',
        'C:/Program Files/Inno Setup 7/ISCC.exe') | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}
if (-not $CompilerPath -or -not (Test-Path -LiteralPath $CompilerPath)) { throw 'Install Inno Setup or specify -CompilerPath to ISCC.exe.' }
$CompilerPath = (Resolve-Path -LiteralPath $CompilerPath).Path

$env:SPARKLE_PUBLIC_KEY = (Get-Content -Raw -LiteralPath (Join-Path $PSScriptRoot 'UpdatePublicKey.txt')).Trim()
if (-not $env:SPARKLE_PRIVATE_KEY) {
    $keyPath = Join-Path $repository 'out/update-signing/NetSparkle_Ed25519.priv'
    if (-not (Test-Path -LiteralPath $keyPath)) { throw 'Set SPARKLE_PRIVATE_KEY to the release signing key.' }
    $env:SPARKLE_PRIVATE_KEY = (Get-Content -Raw -LiteralPath $keyPath).Trim()
}

function Invoke-InDirectory($Directory, [scriptblock]$Action) {
    Push-Location -LiteralPath $Directory
    try { & $Action } finally { Pop-Location }
}

Invoke-InDirectory (Join-Path $repository 'simple_controller_support') {
    .\gradlew.bat build publishToMavenLocal
    if ($LASTEXITCODE -ne 0) { throw 'Controller mod build failed.' }
}
Invoke-InDirectory (Join-Path $repository 'splitscreen_ultimate') {
    .\gradlew.bat build
    if ($LASTEXITCODE -ne 0) { throw 'Splitscreen mod build failed.' }
}
Invoke-InDirectory $project {
    dotnet run --project Tests/Prototype.Tests.csproj -c Release
    dotnet publish 'Splitscreen Ultimate.csproj' -c Release -r win-x64 --self-contained true -p:Version=$Version -o $publish
    if ($LASTEXITCODE -ne 0) { throw 'Launcher publish failed.' }
}

foreach ($mod in @('simple_controller_support', 'splitscreen_ultimate')) {
    $properties = Join-Path $repository "$mod/gradle.properties"
    $modVersion = [regex]::Match((Get-Content -Raw -LiteralPath $properties), '(?m)^mod_version\s*=\s*(\S+)').Groups[1].Value
    if (-not $modVersion) { throw "Missing mod_version in $properties" }
    foreach ($loader in @('fabric', 'neoforge')) {
        $source = Join-Path $repository "$mod/$loader/build/libs/$mod-$loader-$modVersion.jar"
        $destination = Join-Path $publish "bundled-mods/$loader"
        New-Item -ItemType Directory -Path $destination -Force | Out-Null
        Copy-Item -LiteralPath $source -Destination (Join-Path $destination "$mod.jar")
    }
}

New-Item -ItemType Directory -Path $releases -Force | Out-Null
& $CompilerPath "/DAppVersion=$Version" "/DPublishDir=$publish" "/DReleaseDir=$releases" (Join-Path $PSScriptRoot 'SplitscreenUltimate.iss')
if ($LASTEXITCODE -ne 0) { throw 'Inno Setup packaging failed.' }

Invoke-InDirectory $repository {
    dotnet tool restore
    $installer = Join-Path $releases "SplitscreenUltimate-$Version-Setup.exe"
    $baseUrl = "https://github.com/Tsapper/Splitscreen-Ultimate/releases/download/v$Version/"
    dotnet tool run netsparkle-generate-appcast --single-file $installer --file-version $Version --os windows `
        --base-url $baseUrl --product-name 'Splitscreen Ultimate' --appcast-output-directory $releases --human-readable
    if ($LASTEXITCODE -ne 0) { throw 'NetSparkle appcast generation failed.' }
    $appcast = Join-Path $releases 'appcast.xml'
    $signature = Join-Path $releases 'appcast.xml.signature'
    if (-not (Test-Path -LiteralPath $signature)) { throw 'Signed appcast missing.' }
    [xml]$feed = Get-Content -Raw -LiteralPath $appcast
    $enclosure = $feed.rss.channel.item.enclosure
    $installerSignature = $enclosure.GetAttribute('signature', 'http://www.andymatuschak.org/xml-namespaces/sparkle')
    if (-not $installerSignature) { throw 'Installer signature missing from appcast.' }
    $installerCheck = dotnet tool run netsparkle-generate-appcast --verify $installer --signature $installerSignature
    if ($LASTEXITCODE -ne 0 -or $installerCheck -notcontains 'Signature valid') { throw 'Installer signature verification failed.' }
    $appcastCheck = dotnet tool run netsparkle-generate-appcast --verify $appcast --signature (Get-Content -Raw -LiteralPath $signature).Trim()
    if ($LASTEXITCODE -ne 0 -or $appcastCheck -notcontains 'Signature valid') { throw 'Appcast signature verification failed.' }
    Write-Host 'Installer and appcast signatures verified.'
}

Write-Host "Installer and signed update feed: $releases"
