param([string]$WebViewPackage)
$ErrorActionPreference = 'Stop'
. "$PSScriptRoot/webview.ps1"
$browser = Get-WebViewResources $WebViewPackage
. "$PSScriptRoot/native.ps1"
$native=Get-NativeResources
$runtime = Join-Path $env:WINDIR 'Microsoft.NET\Framework\v4.0.30319'
$compiler = Join-Path $runtime 'csc.exe'
if (-not (Test-Path -LiteralPath $compiler -PathType Leaf)) {
    throw 'The Windows .NET Framework C# compiler was not found.'
}

$source = Join-Path $PSScriptRoot 'src'
$program = Get-Content -LiteralPath (Join-Path $source 'Program.cs') -Raw -Encoding UTF8
$version = [regex]::Match($program, 'const string Version = "([0-9]+\.[0-9]+\.[0-9]+)"').Groups[1].Value
$name = [regex]::Match($program, 'const string Title = "([^"]+)"').Groups[1].Value
if (-not $version -or -not $name) { throw 'Application name or version is missing.' }

$dist = Join-Path $PSScriptRoot 'dist'
New-Item -Path $dist -ItemType Directory -Force | Out-Null
$exe = Join-Path $dist "$name-v$version.exe"
$files = Get-ChildItem -LiteralPath $source -Filter '*.cs' -File | Sort-Object Name | ForEach-Object FullName
$manifest = Join-Path $source 'app.manifest'
$assets = Join-Path (Split-Path $PSScriptRoot -Parent) 'localization'
$catalog = Join-Path $assets 'strings.tsv'
$schema = Join-Path $assets 'mcb-schema.txt'
$options = @('/nologo', '/target:winexe', '/platform:anycpu', '/optimize+', '/codepage:65001',
    "/win32manifest:$manifest", "/out:$exe", "/resource:$assets/brarchive-Apache.txt,brarchive-Apache.txt", "/resource:$assets/flutter-Apache.txt,flutter-Apache.txt", "/resource:$assets/brarchive-extractor-MIT.txt,brarchive-extractor-MIT.txt", "/resource:$catalog,strings.tsv", "/resource:$assets/bds.tsv,bds.tsv",  "/resource:$schema,mcb-schema.txt",
    '/reference:System.IO.Compression.dll', '/reference:System.Web.Extensions.dll')
$rules = Get-ChildItem "$assets/rules/*.gz" | ForEach-Object { "/resource:$($_.FullName),rules.$($_.BaseName)" }
if ($rules.Count -ne 10) { throw 'Expected ten built-in schema packs' }
& $compiler @options @rules @browser @native @files
if ($LASTEXITCODE -ne 0) { throw "C# compilation failed ($LASTEXITCODE)." }
Get-Item -LiteralPath $exe | Select-Object FullName, Length
