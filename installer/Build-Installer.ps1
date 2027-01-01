param(
    [string] $Compiler = 'ISCC.exe'
)

$ErrorActionPreference = 'Stop'

$scriptPath = Join-Path $PSScriptRoot 'Arsivim.iss'
$versionLine = Select-String -LiteralPath $scriptPath -Pattern '^#define AppVersion "([\d.]+)"$'
$version = $versionLine.Matches[0].Groups[1].Value
$projectRoot = Split-Path -Parent $PSScriptRoot
$publishPath = Join-Path $projectRoot "publish/$version/win-x64"
$deps = Get-Content -Raw -LiteralPath (Join-Path $publishPath 'PersonalDAM.Desktop.deps.json') | ConvertFrom-Json
$assets = Get-Content -Raw -LiteralPath (Join-Path $projectRoot 'src/PersonalDAM.Desktop/obj/project.assets.json') | ConvertFrom-Json
$packageFolders = $assets.packageFolders.PSObject.Properties.Name
$packages = @($deps.libraries.PSObject.Properties | ForEach-Object {
    $library = $_
    switch ($library.Value.type) {
        'package' { $library.Value.path }
        'runtimepack' { $library.Name.Substring('runtimepack.'.Length).ToLowerInvariant() }
    }
})
# Windows App SDK also publishes native components that do not appear in the .NET runtime graph.
$packages += $assets.libraries.PSObject.Properties | Where-Object { $_.Name -match '^Microsoft\.WindowsAppSDK\.' } | ForEach-Object { $_.Value.path }

foreach ($package in ($packages | Sort-Object -Unique)) {
    $packagePath = $packageFolders | ForEach-Object { Join-Path $_ $package } | Where-Object { Test-Path -LiteralPath $_ -PathType Container } | Select-Object -First 1
    if (!$packagePath) {
        continue
    }
    $notices = Get-ChildItem -LiteralPath $packagePath -File | Where-Object {
        $_.Name -match '^(LICENSE|COPYING|NOTICE|THIRD-?PARTY-?NOTICES)(\.(txt|md))?$'
    }
    if ($notices) {
        $destination = Join-Path $publishPath "Licenses/$package"
        New-Item -ItemType Directory -Force -Path $destination | Out-Null
        foreach ($notice in $notices) {
            Copy-Item -LiteralPath $notice.FullName -Destination $destination -Force
        }
    }
}

& $Compiler /Qp $scriptPath
if ($LASTEXITCODE -ne 0) {
    throw "Inno Setup compilation failed with exit code $LASTEXITCODE."
}
