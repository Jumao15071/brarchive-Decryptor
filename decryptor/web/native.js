import './runtime.js'
import {execute} from './engine.js'
import {zipSync,unzipSync} from 'fflate'

// Only packaged code is evaluated. Metadata and files enter as ArrayBuffers.
const get=i=>{
 const key='part'+i
 const data=globalThis[key]
 delete globalThis[key]
 return data?new Uint8Array(data):null
}
const logs=[]
globalThis.console.warn=(...v)=>{if(logs.length<20)logs.push(v.join(' '))}
const bytes=b=>b.buffer.slice(b.byteOffset,b.byteOffset+b.byteLength)
const report=text=>globalThis.report=bytes(Buffer.from(text))
async function main(){
 const meta=JSON.parse(Buffer.from(get(0)).toString())
 const {names,folder,versions,flags,conflict,custom}=meta
 if(!names.length)throw Error('请选择输入文件')
 if(/(^|\s)(-o|-s|--output|--schema)(\s|=|$)/.test(flags))throw Error('请通过文件选择器指定输入和规则')
 const inputs=names.map((name,i)=>[name,get(i+3)])
 inputs.folder=folder
 let schema=get(1),previous=get(2),key=meta.key,pack
 const builds=Object.fromEntries(versions.filter(v=>!v.startsWith('online:')).map(v=>[v,true]))
 const cached=new Set(versions.filter(v=>v.startsWith('online:')))
function group(v){const [major,minor,patch]=v.split('.');return major+'.'+minor+'.'+10*Math.floor(Number(patch)/10)}
function detect(inputs){
 const found=new Set(),roots=new Map()
 let preview=false,named=false,tree=false
 function inspect(path){
  if(!path.endsWith('/manifest.json'))return
  const m=path.toLowerCase().match(new RegExp("^(.*?)(?:(behavior_packs|resource_packs)/)?vanilla_(1\\.[0-9]{1,5}\\.[0-9]{1,5})/manifest\\.json$"))
  if(!m)return
  const root=m[1]+m[2]
  if(!roots.has(root))roots.set(root,new Set())
  roots.get(root).add(m[3])
 }
 for(const [name,b] of inputs){
  inspect(name)
  if(inputs.folder)continue
  preview ||= /preview|预览|預覽/i.test(name)
  for(const m of name.matchAll(/(?:^|[^0-9.])(1\.[0-9]{1,5}\.[0-9]{1,5})(?:\.([0-9]{1,5}))?(?![0-9]|\.[0-9])/g)){
   named=true
   found.add(group(m[1]))
   preview ||= m[1]==='1.27.0'&&m[2]==='22'
  }
  if(/\.(zip|mcpack)$/i.test(name))unzipSync(b,{filter:e=>{inspect(e.name);return false}})
 }
 const rank=v=>{const a=v.split('.');return +a[1]*100000 + +a[2]}
 for(const versions of roots.values()){
  tree ||= versions.size>=2
  found.add(group([...versions].sort((a,b)=>rank(b)-rank(a))[0]))
 }
 const key=[...found][0]+(preview?'-preview':'')
 if(!(tree||named)||found.size!==1)return null
 return builds[key]?key:cached.has('online:'+key)?'online:'+key:null
}

 if(!schema){
   if(key==='auto')key=detect(inputs)
   if(key==null)throw Error('无法确定游戏版本，请手动选择或导入规则。')
   if(key){
     const idx=versions.indexOf(key)
     if(idx<0)throw Error('缺少规则 '+key)
     const selected=get(3+names.length+idx)
     if(!selected)throw Error('无法读取规则 '+key)
     if(cached.has(key))schema=selected
     else pack=selected
   }
 }
 const r=await execute({inputs,schema,previous,pack,flags,conflict,custom:custom.trim()})
 const s=r.summary
 globalThis.archive=bytes(r.zip)
 if(!s.failed && !s.interrupted && r.changes && Object.keys(r.changes).length)
   globalThis.modified=bytes(zipSync(r.changes,{level:1}))
 report((s.schema?'Schema '+s.schema+'\n':'')+'已处理 '+s.archives+' 个归档，输出 '+s.files+' 项，失败 '+s.failed+'，冲突 '+s.conflicts+(s.interrupted?'，已中止':'')+'\n'+logs.join('\n')+'\n'+JSON.stringify(r.detail,null,2).slice(0,200000))
}
main().catch(e=>{globalThis.archive=null;globalThis.modified=null;report('处理失败　'+e.message)})
