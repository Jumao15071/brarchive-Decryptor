#requires -Version 7.3
param(
    [Parameter(Mandatory = $true)][string]$Sdk,
    [Parameter(Mandatory = $true)][string]$Jdk,
    [Parameter(Mandatory = $true)][string]$R8Jar,
    [string]$QuickJsDir
)

$ErrorActionPreference = 'Stop'
$PSNativeCommandUseErrorActionPreference = $true
$Sdk = (Resolve-Path $Sdk).Path
$Jdk = (Resolve-Path $Jdk).Path
$R8Jar = (Resolve-Path $R8Jar).Path
$releaseVersion = Get-Content (Join-Path $PSScriptRoot 'version.json') -Raw | ConvertFrom-Json
$tools = Join-Path $Sdk 'build-tools/34.0.0'
$androidJar = Join-Path $Sdk 'platforms/android-35/android.jar'
$java = Join-Path $Jdk 'bin/java.exe'
$work = New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot "build/offline-$([guid]::NewGuid())")
$classes = New-Item -ItemType Directory (Join-Path $work.FullName 'classes')
$source = Join-Path $PSScriptRoot 'src/main'
$output = New-Item -ItemType Directory -Force (Join-Path $PSScriptRoot 'dist')

# Pin both artifacts. Pass -QuickJsDir for an offline build.
if(!$QuickJsDir){$QuickJsDir=(New-Item -ItemType Directory -Force "$PSScriptRoot/build/quickjs-3.2.3").FullName}
$dependencies=@{
    'wrapper-android.aar'='B1D0C550818F07E411B6E6F0EB21B28D83ED2E227D6129395BE9E5A2167F4F0C'
    'wrapper-java.jar'='2F795C28787ECF77B7081FDC9764CE75DC7F9D39402C56B09161625D3CE97DE3'
}
foreach($entry in $dependencies.GetEnumerator()){
    $file=Join-Path $QuickJsDir $entry.Key
    $lib,$ext=$entry.Key.Split('.')
    if(!(Test-Path -LiteralPath $file)){
        Invoke-WebRequest "https://repo.maven.apache.org/maven2/wang/harlon/quickjs/$lib/3.2.3/$lib-3.2.3.$ext" -OutFile $file
    }
    if((Get-FileHash -LiteralPath $file).Hash -ne $entry.Value){throw "QuickJS checksum mismatch: $lib"}
}
[IO.Compression.ZipFile]::ExtractToDirectory((Resolve-Path "$QuickJsDir/wrapper-android.aar").Path,"$work/qjs")
$androidJs="$work/qjs/classes.jar"
$javaJs=(Resolve-Path "$QuickJsDir/wrapper-java.jar").Path
Copy-Item "$work/qjs/jni" "$work/lib" -Recurse

$sources = Get-ChildItem (Join-Path $source 'java') -Recurse -Filter '*.java' |
    Select-Object -ExpandProperty FullName
& (Join-Path $Jdk 'bin/javac.exe') --release 8 -encoding UTF-8 -cp "$androidJar;$androidJs;$javaJs" -d $classes.FullName $sources
$classJar = Join-Path $work.FullName 'classes.jar'
& (Join-Path $Jdk 'bin/jar.exe') --create --file $classJar -C $classes.FullName .
& $java -cp $R8Jar com.android.tools.r8.D8 --min-api 26 --lib $androidJar --output $work.FullName $classJar $androidJs $javaJs

$manifest = Join-Path $work.FullName 'AndroidManifest.xml'
[xml]$xml = Get-Content (Join-Path $source 'AndroidManifest.xml') -Raw
$xml.DocumentElement.SetAttribute('package', 'org.bedrockarchive.mobile')
$xml.Save($manifest)
$resources = Join-Path $work.FullName 'resources.zip'
$unsigned = Join-Path $work.FullName 'unsigned.apk'
$aligned = Join-Path $work.FullName 'aligned.apk'
$signed = Join-Path $work.FullName 'signed.apk'
$aapt2 = Join-Path $tools 'aapt2.exe'
& $aapt2 compile --dir (Join-Path $source 'res') -o $resources
$assets = Join-Path (Split-Path $PSScriptRoot -Parent) 'localization'
& $aapt2 link --manifest $manifest -I $androidJar --min-sdk-version 26 --target-sdk-version 34 --version-code $releaseVersion.versionCode --version-name $releaseVersion.versionName -o $unsigned $resources
# Windows aapt2 may emit a backslash for nested asset paths. Jar uses ZIP separators.
Copy-Item -Recurse -LiteralPath $assets -Destination (Join-Path $work.FullName 'assets')
& (Join-Path $Jdk 'bin/jar.exe') --update --file $unsigned -C $work.FullName classes.dex -C $work.FullName assets -C $work.FullName lib
$apk = [IO.Compression.ZipFile]::OpenRead($unsigned)
try {
    $packs = Get-ChildItem "$assets/rules/*.gz"
    if ($packs.Count -ne 10) { throw 'Expected ten built-in schema packs' }
    foreach ($pack in $packs) {
        $entry = $apk.GetEntry("assets/rules/$($pack.Name)")
        if (!$entry -or $entry.Length -ne $pack.Length) { throw "Missing or truncated rule pack $pack" }
    }
} finally { $apk.Dispose() }
& (Join-Path $tools 'zipalign.exe') -f 4 $unsigned $aligned

$key = Join-Path $PSScriptRoot 'build/debug.p12'
if (-not (Test-Path -LiteralPath $key)) {
    & (Join-Path $Jdk 'bin/keytool.exe') -genkeypair -keystore $key -storetype PKCS12 -storepass android -alias androiddebugkey -keyalg RSA -keysize 2048 -validity 10000 -dname 'CN=Android Debug,O=Android,C=US'
}
$signer = Join-Path $tools 'lib/apksigner.jar'
& $java -jar $signer sign --ks $key --ks-key-alias androiddebugkey --ks-pass pass:android --out $signed $aligned
& $java -jar $signer verify --verbose $signed
& (Join-Path $tools 'zipalign.exe') -c 4 $signed
$apkName = "brarchive解包器-v$($releaseVersion.versionName).apk"
Copy-Item -LiteralPath $signed -Destination (Join-Path $output.FullName $apkName)
