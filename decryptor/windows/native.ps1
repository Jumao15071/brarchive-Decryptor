# Rebuild with Zig 0.14.1 (zig in PATH or set BRAX_ZIG to zig.exe).
function Get-NativeResources {
    $out=(New-Item -ItemType Directory -Force "$PSScriptRoot/build").FullName
    foreach($arch in 'x64','x86','arm64'){
        $cpu=@{x64='x86_64';x86='x86';arm64='aarch64'}[$arch]
        $dll="$out/brax-$arch.dll"
        if(!(Test-Path $dll) -or (Get-Item $dll).LastWriteTimeUtc -lt (Get-Item "$PSScriptRoot/engine.c").LastWriteTimeUtc){
            $zig=if($env:BRAX_ZIG){$env:BRAX_ZIG}else{(Get-Command zig -ErrorAction Stop).Source}
            $zip="$out/quickjs-0.19.0.zip"
            if(!(Test-Path $zip)){Invoke-WebRequest 'https://github.com/quickjs-ng/quickjs/releases/download/v0.19.0/quickjs-amalgam.zip' -OutFile $zip}
            if((Get-FileHash $zip).Hash -ne '755A7A2F1C432402E31D7B7E903BE09CE30D73A3BE6ED4C9F219E1C0621946C7'){throw 'QuickJS checksum mismatch'}
            $src="$out/quickjs-0.19.0"
            [IO.Compression.ZipFile]::ExtractToDirectory($zip,$src,$true)
            & $zig cc -target "$cpu-windows-gnu" -shared -Oz -s "-I$src" "$PSScriptRoot/engine.c" "$src/quickjs-amalgam.c" -o $dll
            if($LASTEXITCODE){throw "QuickJS build failed ($arch)"}
        }
        $gz=[IO.Compression.GZipStream]::new([IO.File]::Create("$dll.gz"),[IO.Compression.CompressionLevel]::Optimal)
        try{$gz.Write([IO.File]::ReadAllBytes($dll))}finally{$gz.Dispose()}
        "/resource:$dll.gz,brax-$arch.gz"
    }
    foreach($asset in 'brax.js','options.tsv','schema-config.json','brax-LICENSE.txt','QuickJS-LICENSE.txt'){
        "/resource:$PSScriptRoot/../localization/$asset,$asset"
    }
}
