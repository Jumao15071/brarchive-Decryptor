param([Parameter(Mandatory=$true)][string]$Docs)
$ErrorActionPreference='Stop'
$root=Join-Path $PSScriptRoot '../localization/rules'
New-Item -Type Directory -Force $root | Out-Null
function Set-BinaryFields($node,[string]$layout){
    $index=0
    foreach($part in $layout.Split(' ')){
        $key,$type=$part.Split('=')
        $field=$node.properties[$key]
        if(!$field){throw "Missing $key in $($node.title)"}
        $field['x-ordinal-index']=$index++
        if($type){$field['x-underlying-type']=$type}
    }
}
foreach($version in '1.21.130','1.26.0','1.26.10','1.26.20','1.26.30','1.26.40','1.26.50','1.26.60','1.26.70','1.27.0-preview'){
    $branch=if($version -like '*preview'){'preview'}elseif($version -eq "1.26.50"){"exact-1.26.50.5"}else{"stable-$version"}
    $z=[IO.Compression.ZipFile]::OpenRead((Resolve-Path "$Docs/bds-docs-$branch.zip"))
    try {
        $info=$z.Entries | Where-Object FullName -like '*/exist.json' | Select-Object -First 1
        $build=([IO.StreamReader]::new($info.Open()).ReadToEnd() | ConvertFrom-Json).'build-version'
        $out=[IO.StreamWriter]::new([IO.Compression.GZipStream]::new([IO.File]::Create("$root/$version.gz"),[IO.Compression.CompressionLevel]::Optimal))
        try {
            $out.WriteLine($build)
            $hasCamera=$false
            $count=0
            foreach($entry in $z.Entries){
                if($entry.FullName -notmatch '/metadata/json_schemas/(.+\.json)$'){continue}
                $file=$Matches[1]
                if($file -eq 'server/camera/1.21.100/CameraDefinitions.json'){$hasCamera=$true}
                $reader=[IO.StreamReader]::new($entry.Open())
                try {$json=$reader.ReadToEnd() -replace '[\r\n]+[ \t]*',' '}finally{$reader.Dispose()}
                if($version -in '1.26.20','1.26.30' -and $file -eq 'client_server/entity/1.21.30/Trade_Table.json'){
                    $trade=$json | ConvertFrom-Json -AsHashtable
                    if($trade.'$id' -ne '1951925152'){throw 'Trade layout changed'}
                    $defs=$trade.definitions
                    Set-BinaryFields $defs['2285820632'] 'groups total_exp_required=uint32'
                    Set-BinaryFields $defs['3616424151'] 'num_to_select=int32 trades'
                    Set-BinaryFields $defs['844882020'] 'wants gives trader_exp=uint32 max_uses=int32 reward_exp weight=int32'
                    Set-BinaryFields $defs['2635733915'] 'quantity item functions filters price_multiplier=float'
                    Set-BinaryFields $defs['3442806650'].oneOf[1] 'min=uint32 max=uint32'
                    Set-BinaryFields $defs['100089226'] 'all_of all AND any_of any OR none_of NOT'
                    $defs['2789112004'].oneOf[1]['x-ordinal-index']=1
                    $json=$trade | ConvertTo-Json -Depth 40 -Compress
                }
                if($version -eq '1.26.30' -and $file -eq 'server/item/1.26.30/ItemDocument.json'){
                    $item=$json | ConvertFrom-Json -AsHashtable
                    if($item.'$id' -ne '3651540247'){throw 'Item layout changed'}
                    Set-BinaryFields $item 'description components'
                    $defs=$item.definitions
                    Set-BinaryFields $defs['590136708'] 'identifier menu_category'
                    Set-BinaryFields $defs['3821849217'] 'category group is_hidden_in_commands'
                    $defs['957401460'].oneOf[0]['x-underlying-type']='int16'
                    Set-BinaryFields $defs['1788805030'] 'max_slots=uint32 allow_nested_storage_items banned_items allowed_items'
                    Set-BinaryFields $defs['1722961183'] 'max_weight_limit=uint32'
                    Set-BinaryFields $defs['2865317605'] 'weight_in_storage_item=uint32'
                    Set-BinaryFields $defs['3150009352'] 'num_viewable_slots=uint32'
                    Set-BinaryFields $defs['1992003962'] 'tags'
                    Set-BinaryFields $defs['1570893760'] 'value'
                    Set-BinaryFields $defs['1612372290'] 'category duration=float type'
                    Set-BinaryFields $defs['2473825852'] 'minimum_critical_power=float projectile_entity'
                    Set-BinaryFields $defs['3378607947'] 'do_swing_animation min_draw_duration=float max_draw_duration=float launch_power_scale=float max_launch_power=float scale_power_by_draw_duration'
                    Set-BinaryFields $defs['320508795'] 'composting_chance=uint8'
                    foreach($d in $defs.Values){if($d.title -eq 'minecraft:icon v1.21.80'){Set-BinaryFields $d.oneOf[1] 'textures'}}
                    $json=$item | ConvertTo-Json -Depth 40 -Compress
                }
                if($version -in '1.26.20','1.26.30' -and $file -eq 'client/particles/1.21.10/Particle_Effect_Data.json'){
                    $particle=$json | ConvertFrom-Json -AsHashtable
                    if($particle.'$id' -ne '308641019'){throw 'Particle layout changed'}
                    # Same 1.21.10 type metadata from its first ordinal-bearing stable export.
                    $fields=Get-Content "$PSScriptRoot/particle-1.21.10-layout.json" -Raw | ConvertFrom-Json -AsHashtable
                    foreach($pointer in $fields.Keys){
                        $parts=$pointer.TrimStart('/').Split('/')
                        $node=$particle
                        for($i=0;$i -lt $parts.Length-1;$i++){
                            $key=$parts[$i]
                            if($node -is [array]){$node=$node[[int]$key]}else{$node=$node[$key]}
                        }
                        $node[$parts[-1]]=$fields[$pointer]
                    }
                    # In 1.26.10 particle streams a Molang expression includes its uint16 version.
                    $molang=$particle.definitions['2529973620'].oneOf[1]
                    Set-BinaryFields $molang 'expression version=uint16'
                    $particle.definitions['2529973620']=$molang
                    $particle.definitions['3767689127']['type']='object'
                    $json=$particle | ConvertTo-Json -Depth 40 -Compress
                }
                # The two original exports lack binary order. Bind only the verified voxel layout.
                if($version -in '1.26.20','1.26.30' -and $file -eq 'server/voxel_shapes/1.21.110/VoxelShapeFile.json'){
                    $voxel=$json | ConvertFrom-Json -AsHashtable
                    if($voxel.'$id' -ne '3166127517'){throw "Unexpected voxel schema $version"}
                    $voxel.properties.description['x-ordinal-index']=0
                    $voxel.properties.shape['x-ordinal-index']=1
                    $voxel.definitions['2925706701'].properties.identifier['x-ordinal-index']=0
                    $voxel.definitions['3041582250'].properties.boxes['x-ordinal-index']=0
                    $voxel.definitions['3176301750'].properties.min['x-ordinal-index']=0
                    $voxel.definitions['3176301750'].properties.max['x-ordinal-index']=1
                    $voxel.definitions['725374594'].oneOf[0].items['x-underlying-type']='float'
                    $json=$voxel | ConvertTo-Json -Depth 40 -Compress
                }
                $out.WriteLine("/$file`t$json")
                $count++
            }
            if($hasCamera){
                # Local client wrapper. Component payloads come from this same export.
                $camera=Get-Content "$PSScriptRoot/CameraDocument.json" -Raw | ConvertFrom-Json -AsHashtable | ConvertTo-Json -Depth 20 -Compress
                $out.WriteLine("/client/camera/0.0.0/CameraDocument.json`t$camera")
                $count++
            }
            "$version $build $count"
        }finally{$out.Dispose()}
    }finally{$z.Dispose()}
}
