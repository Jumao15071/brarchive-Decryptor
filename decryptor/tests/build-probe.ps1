param([Parameter(Mandatory=$true)][string]$Work)
$ErrorActionPreference = 'Stop'
$project = Split-Path $PSScriptRoot -Parent
$release = (& "$project/windows/build-exe.ps1").FullName
$bytes = [Text.Encoding]::UTF8.GetString([IO.File]::ReadAllBytes($release))
if (!$bytes.Contains('requestedExecutionLevel level="asInvoker" uiAccess="false"')) {
    throw 'Missing asInvoker manifest'
}
$compiler = Join-Path $env:WINDIR 'Microsoft.NET/Framework/v4.0.30319/csc.exe'
$test = Join-Path $Work 'VerifyStartup.exe'
& $compiler /nologo /target:exe /codepage:65001 "/out:$test" /reference:System.Windows.Forms.dll /reference:System.Drawing.dll "$PSScriptRoot\VerifyStartup.cs"
if ($LASTEXITCODE) { throw 'Startup test compiler failed' }
& $test $release
if ($LASTEXITCODE) { throw 'Startup tests failed' }
$files = Get-ChildItem "$project/windows/src/*.cs" -Exclude Program.cs,TaskWindow.cs,WebWindow.cs,AdvancedSave.cs,AdvancedWindow.cs,NativeEngine.cs | ForEach-Object FullName
$assets = "$project\localization"
$probe = Join-Path $Work 'VerifyWindows.exe'
$rules = Get-ChildItem "$assets/rules/*.gz" | ForEach-Object { "/resource:$($_.FullName),rules.$($_.BaseName)" }
if ($rules.Count -ne 10) { throw 'Expected ten built-in schema packs' }
& $compiler @rules /nologo /target:exe /codepage:65001 "/out:$probe" "/resource:$assets\strings.tsv,strings.tsv" "/resource:$assets\bds.tsv,bds.tsv" "/resource:$assets\mcb-schema.txt,mcb-schema.txt" /reference:System.IO.Compression.dll /reference:System.Web.Extensions.dll @files "$PSScriptRoot\VerifyWindows.cs"
if ($LASTEXITCODE) { throw 'Test compiler failed' }
$probe

