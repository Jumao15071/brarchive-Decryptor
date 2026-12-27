import fs from 'node:fs'
import path from 'node:path'
import zlib from 'node:zlib'
import assert from 'node:assert/strict'
import {pathToFileURL} from 'node:url'
const [work,mode]=process.argv.slice(2)
const dist=path.resolve(work,'reference/node_modules/brarchive-extractor/dist')
const load=file=>import(pathToFileURL(path.join(dist,'src',file+'.js')))
const {SchemaRegistry}=await load('core/schema/registry')
const {McbDecoder}=await load('core/mcb/decoder')
const {normalizeId}=await load('core/schema/loading')
const {loadSchemaConfig}=await load('config/schema-config')
const config=await loadSchemaConfig({configPath:path.join(dist,'schema-config.json')})
const packs=path.resolve(import.meta.dirname,'../localization/rules')
for(const file of ["1.27.0-preview.gz"]){
 const [build,...lines]=zlib.gunzipSync(fs.readFileSync(packs+'/'+file)).toString().trim().split(/\r?\n/)
 const docs=lines.map(l=>{
  let i=l.indexOf('\t'),filePath=l.slice(0,i),schema=JSON.parse(l.slice(i+1))
  let domain=[...config.schemaDomains].find(([,dirs])=>dirs.includes(filePath.split('/')[1]))?.[0]??'*'
  return {filePath,displayPath:filePath,schema,domain,id:normalizeId(schema.$id),title:schema.title,version:schema['x-format-version']}
 })
 const reg=new SchemaRegistry('',build,docs,config),decoder=new McbDecoder(reg)
 const results={}
 fs.mkdirSync(work+'/synthetic',{recursive:true})
 for(const {payloadKey:key} of reg.documentTypes){
  const header=Buffer.concat([Buffer.from([127,77,67,66,1,0,27,0,0,0,0,0,key.length]),Buffer.from(key)])
  let b=Buffer.concat([header,Buffer.alloc(65536)])
  try{
   // Minimal binary fixtures. Supply valid enum values for mandatory non-empty fields.
   for(let pass=0;pass<8;pass++){
    try {decoder.decode(b);break} catch(e){
     if(e.kind==='trailing-data'){b=b.subarray(0,e.offset);break}
     const value={terrain_adaptation:'none',spread_type:'linear',category:'construction',step:'surface_structures',type:'minecraft:random_spread'}[e.schemaPath?.split('.').at(-1)]
     if(!value||!e.message.startsWith('Enum value'))throw e
     b=Buffer.concat([b.subarray(0,e.offset-1),Buffer.from([value.length]),Buffer.from(value),b.subarray(e.offset)])
    }
   }
   let value=decoder.decode(b).value
   let file=key.replace(':','_')+'.json'
   results[file]=value
   fs.writeFileSync(work+'/synthetic/'+file,b)
  }catch(e){console.log(key,e.message.slice(0,100))}
 }
 fs.writeFileSync(work+'/synthetic.json',JSON.stringify(results))
 console.log(Object.keys(results).length,reg.documentTypes.length)
}
