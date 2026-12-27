#requires -Version 7.3
param([string]$ServerZip,[string]$SchemaZip)
$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$project = Split-Path $PSScriptRoot -Parent
$work = (New-Item -ItemType Directory (Join-Path ([IO.Path]::GetTempPath()) ("mcb-" + [guid]::NewGuid()))).FullName
Write-Host "Test outputs: $work"
if (!$ServerZip) {
    $metadata = Invoke-RestMethod 'https://net-secondary.web.minecraft-services.net/api/v1.0/download/links'
    $url = ($metadata.result.links | Where-Object downloadType -eq 'serverBedrockWindows').downloadUrl
    if ($url -notmatch '^https://www\.minecraft\.net/bedrockdedicatedserver/bin-win/bedrock-server-[0-9.]+\.zip$') { throw 'Unexpected server URL' }
    Write-Host $url
    $ServerZip = Join-Path $work 'server.zip'
    Invoke-WebRequest $url -OutFile $ServerZip
}
$ServerZip = (Resolve-Path -LiteralPath $ServerZip).Path
$exe = & "$PSScriptRoot/build-probe.ps1" -Work $work
$windows = Join-Path $work 'windows.zip'
$option = ''
$extra = @()
if ($SchemaZip) {
    $file = (Resolve-Path -LiteralPath $SchemaZip).Path
    $option = ' --schema "' + $file + '"'
    $extra = @($file)
}
$proc = Start-Process -FilePath $exe -WindowStyle Hidden -Wait -PassThru -ArgumentList "--unpack `"$ServerZip`" `"$windows`" --mcb-only$option" -RedirectStandardOutput "$work/results.txt" -RedirectStandardError "$work/errors.txt"
Get-Content "$work/results.txt","$work/errors.txt"
$src = "$project/app/src/main/java/org/bedrockarchive/mobile"
javac -encoding UTF-8 -d $work "$PSScriptRoot/Strings.java" "$PSScriptRoot/VerifyMcb.java" "$src/Batch.java" "$src/Archive.java" "$src/JsonLayout.java" "$src/Mcb.java" "$src/Schemas.java"
java -cp $work org.bedrockarchive.mobile.VerifyMcb $work $ServerZip "$project/localization/mcb-schema.txt" @extra
if ($proc.ExitCode -ne 0) { throw "Windows exit code $($proc.ExitCode)" }
$win = [IO.Compression.ZipFile]::OpenRead($windows)
$jvm = [IO.Compression.ZipFile]::OpenRead("$work/java.zip")
function Read-Document($entry) {
    if (!$entry) { throw 'Missing entry' }
    $reader = [IO.StreamReader]::new($entry.Open())
    try { return $reader.ReadToEnd() | ConvertFrom-Json -AsHashtable -ErrorAction Stop }
    finally { $reader.Dispose() }
}
try {
    if (!$win.Entries.Count -or $win.Entries.Count -ne $jvm.Entries.Count) { throw 'MCB count mismatch' }
    foreach ($entry in $win.Entries) {
        $a = Read-Document $entry
        $b = Read-Document ($jvm.GetEntry($entry.FullName))
        if (($a.Keys -join ',') -ne ($b.Keys -join ',') -or $a.format_version -ne $b.format_version) { throw $entry.FullName }
    }
    Write-Host "Validated paths, JSON, roots and versions for $($win.Entries.Count) documents."
} finally { $win.Dispose(); $jvm.Dispose() }
