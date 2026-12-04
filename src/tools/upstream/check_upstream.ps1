<#
Checks a new HSPlugins release against GIN LifeHacks before anyone installs it.

  .\src\tools\upstream\check_upstream.ps1 -GamePath 'your Koikatsu game folder' -Zip 'KK_HSPlugins_<date>.zip'
  .\src\tools\upstream\check_upstream.ps1 -GamePath 'your Koikatsu game folder' -Release r2.26      (needs the gh CLI)

1. UpstreamDiff: for Timeline, KKPE and NodesConstraints, what the release removed or changed compared
   with the DLLs installed in -GamePath (members, and methods whose IL changed). Removed members are the
   ones that can switch a helper off; changed methods matter when a helper patches them.
2. ContractCheck: the Timeline and Advanced helpers' own start-up checks (CheckNativeContract,
   KkpeContract.Check), run outside the game against the new DLLs. PASS means the helper switches on.

Build the plugins first (src/build.ps1). Nothing is installed or changed in the game folder.
#>
param(
    [Parameter(Mandatory = $true)]
    [string] $GamePath,
    [string] $Zip,
    [string] $Release
)

$ErrorActionPreference = 'Stop'
$src = Split-Path (Split-Path $PSScriptRoot)
$work = Join-Path $PSScriptRoot 'obj'
$compiler = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319\csc.exe'
New-Item -ItemType Directory -Force -Path $work | Out-Null

if (!$Zip) {
    if (!$Release) {
        throw 'Give -Zip (the KK_HSPlugins zip of the release) or -Release (a tag, needs gh)'
    }

    & gh release download $Release -R IllusionMods/HSPlugins -p 'KK_HSPlugins_*.zip' -D $work --clobber
    if ($LASTEXITCODE -ne 0) {
        throw "Download of $Release failed"
    }

    $Zip = (Get-ChildItem -LiteralPath $work -Filter 'KK_HSPlugins_*.zip' | Sort-Object LastWriteTime | Select-Object -Last 1).FullName
}

# The release zip holds one zip per plugin; unpack them all into a fresh folder.
$unpacked = Join-Path $work 'release'
if (Test-Path -LiteralPath $unpacked) {
    Remove-Item -LiteralPath $unpacked -Recurse -Force
}

Expand-Archive -LiteralPath $Zip -DestinationPath $unpacked
Get-ChildItem -LiteralPath $unpacked -Filter '*.zip' | ForEach-Object {
    Expand-Archive -LiteralPath $_.FullName -DestinationPath (Join-Path $unpacked $_.BaseName)
}

function Find-Dll([string] $root, [string] $name) {
    $found = Get-ChildItem -LiteralPath $root -Filter $name -Recurse -File -ErrorAction SilentlyContinue | Select-Object -First 1
    if ($found) { return $found.FullName }
    return $null
}

& $compiler /nologo /target:exe ('/out:' + (Join-Path $work 'UpstreamDiff.exe')) ('/reference:' + (Join-Path $GamePath 'BepInEx\core\Mono.Cecil.dll')) /reference:System.Core.dll (Join-Path $PSScriptRoot 'UpstreamDiff.cs')
if ($LASTEXITCODE -ne 0) { throw 'UpstreamDiff compilation failed' }
& $compiler /nologo /target:exe ('/out:' + (Join-Path $work 'ContractCheck.exe')) (Join-Path $PSScriptRoot 'ContractCheck.cs')
if ($LASTEXITCODE -ne 0) { throw 'ContractCheck compilation failed' }
Copy-Item -LiteralPath (Join-Path $GamePath 'BepInEx\core\Mono.Cecil.dll') -Destination $work -Force

$new = @{}
foreach ($name in 'Timeline', 'KKPE', 'NodesConstraints') {
    $new[$name] = Find-Dll $unpacked "$name.dll"
    $old = Find-Dll (Join-Path $GamePath 'BepInEx\plugins') "$name.dll"
    if (!$new[$name]) {
        Write-Output "$name is not in this release"
    }
    elseif (!$old) {
        Write-Output "$name is not installed in $GamePath; nothing to compare with"
    }
    else {
        & (Join-Path $work 'UpstreamDiff.exe') $old $new[$name]
    }
}

$timeline = Join-Path $src 'Timeline\bin\public\GIN Timeline life hack.dll'
$advanced = Join-Path $src 'Advanced\bin\GIN Advance mode life hack.dll'
foreach ($dll in $timeline, $advanced) {
    if (!(Test-Path -LiteralPath $dll)) { throw "Build first: $dll" }
}

$t = if ($new['Timeline']) { $new['Timeline'] } else { '-' }
$k = if ($new['KKPE']) { $new['KKPE'] } else { '-' }
& (Join-Path $work 'ContractCheck.exe') $GamePath $timeline $advanced $t $k
if ($LASTEXITCODE -ne 0) {
    throw 'A helper would stay off with this release (see FAIL above)'
}
