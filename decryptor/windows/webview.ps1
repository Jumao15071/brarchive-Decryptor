# Pinned WebView2 SDK. Only managed controls and native loaders are embedded.
function Get-WebViewResources([string]$Package) {
    $version='1.0.2903.40'
    $expected='EF128016DD1E51C59178C827ED5B8AA3322C57AFA8675D930F8109505542AD74'
    $build=New-Item -ItemType Directory -Force "$PSScriptRoot/build"
    if(!$Package){
        $Package=Join-Path $build.FullName "webview2-$version.nupkg"
        if(!(Test-Path $Package)){
            Invoke-WebRequest "https://api.nuget.org/v3-flatcontainer/microsoft.web.webview2/$version/microsoft.web.webview2.$version.nupkg" -OutFile $Package
        }
    }
    if((Get-FileHash -LiteralPath $Package).Hash -ne $expected){throw 'Unexpected WebView2 SDK hash'}
    $zip=[IO.Compression.ZipFile]::OpenRead((Resolve-Path $Package).Path)
    try{
        $parts=@{
            'Microsoft.Web.WebView2.Core'='lib/net462/Microsoft.Web.WebView2.Core.dll'
            'Microsoft.Web.WebView2.WinForms'='lib/net462/Microsoft.Web.WebView2.WinForms.dll'
            'loader.x64'='runtimes/win-x64/native/WebView2Loader.dll'
            'loader.x86'='runtimes/win-x86/native/WebView2Loader.dll'
            'loader.arm64'='runtimes/win-arm64/native/WebView2Loader.dll'
        }
        foreach($key in ($parts.Keys | Sort-Object)){
            $target=Join-Path $build.FullName $key
            $entry=$zip.GetEntry($parts[$key])
            if($key.StartsWith('Microsoft.')){
                [IO.Compression.ZipFileExtensions]::ExtractToFile($entry,"$target.dll",$true)
                "/reference:$target.dll"
            }
            $raw=$entry.Open()
            $gz=[IO.Compression.GZipStream]::new([IO.File]::Create("$target.gz"),[IO.Compression.CompressionLevel]::Optimal)
            try{$raw.CopyTo($gz)}finally{$gz.Dispose();$raw.Dispose()}
            "/resource:$target.gz,$key.gz"
        }
    }finally{$zip.Dispose()}
    "/resource:$PSScriptRoot/WebView2-LICENSE.txt,WebView2-LICENSE.txt"
    "/resource:$PSScriptRoot/WebView2-NOTICE.txt,WebView2-NOTICE.txt"
}
