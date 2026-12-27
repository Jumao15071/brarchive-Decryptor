import {run} from 'brarchive-extractor/dist/src/runner.js'
import {parseArguments} from 'brarchive-extractor/dist/src/cli/arguments.js'
import {reset,mkdir,writeFile,output} from './fs.js'
import config from 'brarchive-extractor/dist/schema-config.json'
import {unzipSync,zipSync,gunzipSync,strFromU8} from 'fflate'
export {config}
const safe=n=>{if(!n||/[\\:\0]/.test(n)||n.split('/').some(s=>!s||s==='..'||s==='.'||s==='__proto__'))throw Error('无效路径 '+n);return n}
function unpack(dir,data){
 let size=0,count=0,seen=new Set()
 const all=unzipSync(data,{filter:e=>{
  if(e.name.endsWith('/'))return false
  safe(e.name)
  if(seen.has(e.name)||++count>40000||(size+=e.originalSize)>268435456)throw Error('重复路径或超出内存模式限制')
  seen.add(e.name);return true
 }})
 let names=Object.keys(all),prefix=dir==='/schema'&&names.length&&names.every(k=>k.includes('/')&&k.split('/')[0]===names[0].split('/')[0])&&names.some(k=>k.includes('/metadata/json_schemas/'))?names[0].split('/')[0].length+1:0
 for(let [n,b] of Object.entries(all))writeFile(dir+'/'+n.slice(prefix),b)
}
export async function execute({inputs,schema,custom,previous,flags,conflict='coexist',pack}){
 reset();mkdir('/input');writeFile('/schema-config.json',JSON.stringify(config))
 if(custom){JSON.parse(custom);writeFile('/home/.brax/schema-config.json',custom)}
 if(previous)unpack('/output',previous)
 let folder=inputs.some(([n])=>n.includes('/'))||inputs.folder;for(let [n,b] of inputs)if(!folder&&/\.(zip|mcpack)$/i.test(n))unpack('/input',b);else writeFile('/input/'+safe(n),b)
 let actualBuild
 if(schema){
  unpack('/schema',schema)
  const info=output('/schema')['exist.json']
  if(info)try{actualBuild=JSON.parse(strFromU8(info))['build-version']}catch{}
 }
 else if(pack){
  const [build,...lines]=strFromU8(gunzipSync(pack)).trim().split(/\r?\n/)
  writeFile('/schema/exist.json',JSON.stringify({'build-version':build,version:build}))
  for(let l of lines){let i=l.indexOf('\t');writeFile('/schema/metadata/json_schemas'+l.slice(0,i),l.slice(i+1))}
 }
 // The reference CLI expects an archive even for a directory of loose documents.
 // A zero-entry archive lets its normal loose-file code run for standalone inputs.
 const loose=!Object.keys(output('/input')).some(n=>/\.brarchive$/i.test(n))
 if(loose)writeFile('/input/.brax-empty.brarchive',Buffer.from([125,39,37,177,160,82,112,38,0,0,0,0,1,0,0,0]))
 let opts=parseArguments(['/input',...flags.trim().split(/\s+/).filter(Boolean)])
 if(!opts)throw Error('请使用解包参数')
 opts.inputPath='/input'
 if(!opts.inPlace)opts.outputPath='/output'
 if(schema||pack)opts.schemaPath='/schema'
 opts.resolveConflict=async()=>({action:conflict,applyToAll:true})
 let r=await run(opts)
 let data=output(r.outputRoot)
 if(loose){
  for(const name of ['.brax-empty.brarchive','.brax-empty/','.brax-empty/.brarchive-report.json','.brax-empty.brarchive/','.brax-empty.brarchive/.brarchive-report.json'])delete data[name]
  r.archives=r.archives.filter(a=>a.archive!=='/input/.brax-empty.brarchive');r.totalArchives--
 }
 const summary={schema:actualBuild||r.schemaExportVersion,archives:r.totalArchives,files:Object.keys(data).length,conflicts:r.conflictsDetected,failed:r.archiveErrors+r.failures.length,interrupted:r.interrupted}
 const detail=opts.listAllResults?r:opts.listResults?{failures:r.failures,archives:r.archives.filter(a=>a.archiveError)}:summary
 let changes
 if(opts.inPlace && folder){
  const before=new Map(inputs)
  changes=Object.create(null)
  for(const [name,b] of Object.entries(data)){
   if(name.endsWith('/')||name.toLowerCase().endsWith('.brarchive'))continue
   safe(name)
   const prev=before.get(name)
   if(!prev||!Buffer.from(prev).equals(Buffer.from(b)))changes[name]=b
  }
 }
 return {summary,detail,changes,zip:zipSync(data,{level:1})}
}
