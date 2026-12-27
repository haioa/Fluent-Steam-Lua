param(
    [Parameter(Mandatory = $true)][string]$TargetDir
)

# Bundle the VC++ 2015-2022 x64 runtime DLLs required by cloud_redirect.dll (app-local),
# so end users never need to download/install vc_redist.x64.exe. Build-time only.
$ErrorActionPreference = 'Stop'

$required = @(
    'msvcp140.dll',
    'msvcp140_atomic_wait.dll',
    'vcruntime140.dll',
    'vcruntime140_1.dll'
)
$minVersion = [version]'14.52.0.0'   # keep in sync with VcRuntimeChecker.MinimumVersion

function Get-DllVersion([string]$Path) {
    $raw = (Get-Item $Path).VersionInfo.FileVersion
    if ($raw -match '^(\d+\.\d+\.\d+\.\d+)') { return [version]$Matches[1] }
    return [version]'0.0.0.0'
}

New-Item -ItemType Directory -Force -Path $TargetDir | Out-Null

# 1) Reuse the build machine's System32 DLLs when they are present and new enough
$winDir = if ($env:SystemRoot) { $env:SystemRoot } elseif ($env:WINDIR) { $env:WINDIR } else { 'C:\Windows' }
$system32 = Join-Path $winDir 'System32'
$systemOk = $true
foreach ($name in $required) {
    $candidate = Join-Path $system32 $name
    if (-not (Test-Path $candidate) -or (Get-DllVersion $candidate) -lt $minVersion) {
        $systemOk = $false
        break
    }
}
if ($systemOk) {
    foreach ($name in $required) {
        Copy-Item (Join-Path $system32 $name) (Join-Path $TargetDir $name) -Force
    }
}
else {
    # 2) Otherwise extract DLLs from the official vc_redist.x64.exe without installing it
    $tmp = Join-Path ([IO.Path]::GetTempPath()) ('vc_redist_extract_' + [guid]::NewGuid().ToString('N'))
    New-Item -ItemType Directory -Force -Path $tmp | Out-Null
    try {
        $redist = Join-Path $tmp 'vc_redist.x64.exe'
        Invoke-WebRequest -Uri 'https://aka.ms/vs/17/release/vc_redist.x64.exe' -OutFile $redist
        $payload = Join-Path $tmp 'payload'
        New-Item -ItemType Directory -Force -Path $payload | Out-Null
        & $redist "/extract:$payload"
        if ($LASTEXITCODE -ne 0) { throw "vc_redist.x64.exe /extract failed ($LASTEXITCODE)" }

        $msiRoot = Join-Path $tmp 'msi'
        New-Item -ItemType Directory -Force -Path $msiRoot | Out-Null
        Get-ChildItem $payload -Filter '*.msi' -Recurse | ForEach-Object {
            $out = Join-Path $msiRoot $_.BaseName
            $args = @('/a', "`"$($_.FullName)`"", '/qn', "TARGETDIR=`"$out`"")
            $proc = Start-Process 'msiexec.exe' -ArgumentList $args -Wait -PassThru -NoNewWindow
            if ($proc.ExitCode -ne 0) { throw "msiexec /a $($_.Name) failed ($($proc.ExitCode))" }
        }

        foreach ($name in $required) {
            $hit = Get-ChildItem $msiRoot -Filter $name -Recurse -File | Select-Object -First 1
            if (-not $hit) { throw "DLL $name not found in official redist package" }
            if ((Get-DllVersion $hit.FullName) -lt $minVersion) {
                throw "$name version is older than $minVersion"
            }
            Copy-Item $hit.FullName (Join-Path $TargetDir $name) -Force
        }
    }
    finally {
        Remove-Item $tmp -Recurse -Force -ErrorAction SilentlyContinue
    }
}

foreach ($name in $required) {
    $target = Join-Path $TargetDir $name
    if (-not (Test-Path $target)) { throw "Missing $name" }
    Write-Host "Ready: $name ($(Get-DllVersion $target))"
}
