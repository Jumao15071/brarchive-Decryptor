#requires -Version 7.3
param(
    [Parameter(Mandatory = $true)][string]$Sdk,
    [Parameter(Mandatory = $true)][string]$Jdk,
    [Parameter(Mandatory = $true)][string]$R8Jar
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

$sources = Get-ChildItem (Join-Path $source 'java') -Recurse -Filter '*.java' |
    Select-Object -ExpandProperty FullName
& (Join-Path $Jdk 'bin/javac.exe') --release 8 -encoding UTF-8 -cp $androidJar -d $classes.FullName $sources
$classJar = Join-Path $work.FullName 'classes.jar'
& (Join-Path $Jdk 'bin/jar.exe') --create --file $classJar -C $classes.FullName .
& $java -cp $R8Jar com.android.tools.r8.D8 --min-api 26 --lib $androidJar --output $work.FullName $classJar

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
& $aapt2 link --manifest $manifest -I $androidJar -A $assets --min-sdk-version 26 --target-sdk-version 34 --version-code $releaseVersion.versionCode --version-name $releaseVersion.versionName -o $unsigned $resources
& (Join-Path $Jdk 'bin/jar.exe') --update --file $unsigned -C $work.FullName classes.dex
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
