# Compiles Assembly-CSharp and Assembly-CSharp-Editor with Unity's bundled Roslyn so C#
# errors surface without opening the editor. Output DLLs land in Temp and are throwaway.
#
# References and defines are lifted from the generated .csproj rather than guessed, so the
# reference set matches what Unity itself compiles against. Source files are globbed from
# Assets instead of read from the csproj, because the csproj goes stale as files move.
#
# Usage: powershell -ExecutionPolicy Bypass -File Tools\compile-check.ps1

$ErrorActionPreference = "Stop"
$root = Split-Path -Parent $PSScriptRoot
Set-Location $root

$editors = "C:\Program Files\Unity\Hub\Editor"
$install = Get-ChildItem $editors -Directory |
    Sort-Object Name -Descending |
    Where-Object { Test-Path (Join-Path $_.FullName "Editor\Data\DotNetSdkRoslyn\csc.dll") } |
    Select-Object -First 1
if (-not $install) { throw "No Unity install with a bundled Roslyn found under $editors" }

$unityData = Join-Path $install.FullName "Editor\Data"
$cscDll = Join-Path $unityData "DotNetSdkRoslyn\csc.dll"
$dotnet = Join-Path $unityData "NetCoreRuntime\dotnet.exe"
if (-not (Test-Path $dotnet)) { throw "dotnet host not found at $dotnet" }

$scriptAssemblies = Join-Path $root "Library\ScriptAssemblies"
$temp = Join-Path $root "Temp\compile-check"
New-Item -ItemType Directory -Force -Path $temp | Out-Null

function Get-CsprojRefs($csproj, $skipAssemblies) {
    $text = Get-Content $csproj -Raw
    $refs = New-Object System.Collections.Generic.List[string]
    $seen = New-Object System.Collections.Generic.HashSet[string]

    foreach ($m in [regex]::Matches($text, "<HintPath>(.*?)</HintPath>", "Singleline")) {
        $path = $m.Groups[1].Value.Trim()
        if (-not [System.IO.Path]::IsPathRooted($path)) { $path = Join-Path $root $path }
        if ((Test-Path $path) -and $seen.Add([System.IO.Path]::GetFileName($path))) { $refs.Add($path) }
    }

    # Package assemblies come in as ProjectReference, so resolve them to the DLLs Unity built.
    foreach ($m in [regex]::Matches($text, '<ProjectReference\s+Include="(.*?)"')) {
        $name = [System.IO.Path]::GetFileNameWithoutExtension($m.Groups[1].Value.Trim())
        if ($skipAssemblies -contains $name) { continue }
        $dll = Join-Path $scriptAssemblies "$name.dll"
        if ((Test-Path $dll) -and $seen.Add("$name.dll")) { $refs.Add($dll) }
    }

    return $refs
}

function Get-CsprojDefines($csproj) {
    $text = Get-Content $csproj -Raw
    $m = [regex]::Match($text, "<DefineConstants>(.*?)</DefineConstants>", "Singleline")
    if (-not $m.Success) { throw "No DefineConstants in $csproj" }
    return $m.Groups[1].Value.Trim()
}

function Get-Sources([bool]$editor) {
    Get-ChildItem (Join-Path $root "Assets") -Filter *.cs -Recurse -File |
        Where-Object {
            $isEditor = $_.FullName -match "\\Editor\\"
            if ($editor) { $isEditor } else { -not $isEditor }
        } |
        ForEach-Object { $_.FullName }
}

function Invoke-Csc($name, $csproj, $sources, $extraRefs, $skipAssemblies) {
    $out = Join-Path $temp "$name.dll"
    $rsp = Join-Path $temp "$name.rsp"
    $refs = Get-CsprojRefs $csproj $skipAssemblies

    $lines = New-Object System.Collections.Generic.List[string]
    $lines.Add("-target:library")
    $lines.Add("-nostdlib+")
    $lines.Add("-langversion:9.0")
    $lines.Add("-nowarn:0169,USG0001")
    $lines.Add("-define:$(Get-CsprojDefines $csproj)")
    $lines.Add("-out:`"$out`"")
    foreach ($r in $refs) { $lines.Add("-r:`"$r`"") }
    foreach ($r in $extraRefs) { $lines.Add("-r:`"$r`"") }
    foreach ($s in $sources) { $lines.Add("`"$s`"") }
    Set-Content -Path $rsp -Value $lines -Encoding UTF8

    Write-Host "=== $name ($($sources.Count) files, $($refs.Count) refs) ==="
    # Diagnostics go to the host, not the pipeline, or they end up in the return value.
    (& $dotnet $cscDll "@$rsp" 2>&1) | ForEach-Object { Write-Host $_ }
    $ok = $LASTEXITCODE -eq 0
    if ($ok) { Write-Host "$name OK" -ForegroundColor Green } else { Write-Host "$name FAILED" -ForegroundColor Red }
    return @{ Ok = $ok; Dll = $out }
}

$runtime = Invoke-Csc "Assembly-CSharp-check" "Assembly-CSharp.csproj" (Get-Sources $false) @() @()
$failed = -not $runtime.Ok

if ($runtime.Ok) {
    # Assembly-CSharp is supplied as the freshly built DLL, so drop Unity's stale copy to
    # avoid every runtime type resolving twice.
    $editorResult = Invoke-Csc `
        "Assembly-CSharp-Editor-check" `
        "Assembly-CSharp-Editor.csproj" `
        (Get-Sources $true) `
        @($runtime.Dll) `
        @("Assembly-CSharp")
    if (-not $editorResult.Ok) { $failed = $true }
}

if ($failed) { exit 1 }
