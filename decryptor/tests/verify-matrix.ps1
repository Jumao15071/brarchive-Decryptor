param([string]$Work,[string]$Jdk,[string]$Inputs,[switch]$Compact)
$ErrorActionPreference='Stop'
$project=Split-Path $PSScriptRoot -Parent
$src="$project/app/src/main/java/org/bedrockarchive/mobile"
$Work=(New-Item -ItemType Directory -Force $Work).FullName
& "$Jdk/bin/javac.exe" -encoding UTF-8 -d $Work "$PSScriptRoot/Strings.java" "$PSScriptRoot/VerifyMcb.java" "$PSScriptRoot/DetectTest.java" "$src/Batch.java" "$src/Archive.java" "$src/JsonLayout.java" "$src/Mcb.java" "$src/Schemas.java"
if ($LASTEXITCODE) {throw 'javac'}
& "$Jdk/bin/java.exe" -cp $Work org.bedrockarchive.mobile.DetectTest
if ($LASTEXITCODE) {throw 'Android detection tests'}
$exe=& "$PSScriptRoot/build-probe.ps1" -Work $Work
foreach($pack in Get-ChildItem "$project/localization/rules/*.gz"){
    $name=$pack.BaseName
    $reader=[io.streamreader]::new([IO.Compression.GZipStream]::new($pack.OpenRead(),[IO.Compression.CompressionMode]::Decompress))
    try{$build=$reader.ReadLine()}finally{$reader.Dispose()}
    $game=$build
    if (!$game.StartsWith(($name -replace "-preview$","") + ".")){throw "Mismatched rule $name $build"}
    $source="$Inputs/official-$game.zip"
    if(!(Test-Path $source)){$source="docs/bedrock-server-$build.zip"}
    if(!(Test-Path $source)){throw "No matching input $build"}
    $dir=New-Item -Type Directory -Force "$Work/$name"
    # Exercise automatic selection on both platforms.
    $mode=if($Compact -and $name -notin '1.21.130','1.26.0','1.26.10'){'--mcb-only'}else{'--full'}
    $target="$dir/windows.zip"
    $hash=(Get-FileHash $source).Hash
    "game=$game rules=$build $hash"
    & $exe --unpack $source $target $mode *> "$dir/windows.log"
    $winCode=$LASTEXITCODE
    & "$Jdk/bin/java.exe" -Xmx256m -cp $Work org.bedrockarchive.mobile.VerifyMcb $dir.FullName $source "$project/localization/mcb-schema.txt" auto $mode *> "$dir/java.log"
    $javaCode=$LASTEXITCODE
    if(!(Select-String -Path "$dir/windows.log","$dir/java.log" -SimpleMatch "Schema $build" | Group-Object Path | Measure-Object | Where-Object Count -eq 2)){throw "Wrong auto selection $build"}
    "Windows=$winCode Java=$javaCode"
    Get-Content "$dir/java.log" -First 4
    if ($winCode -or $javaCode){Add-Content "$Work/errors.txt" "$build Windows=$winCode Java=$javaCode"}
}
if(Test-Path "$Work/errors.txt"){throw 'See errors.txt'}
