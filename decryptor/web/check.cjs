const fs=require('fs'),assert=require('node:assert/strict'),z=require('fflate'),{execute,config}=require('./test.cjs')
const [game,dir,assets]=process.argv.slice(2)
const read=f=>fs.readFileSync(f)
async function test(){
 const report={}
 for(let file of fs.readdirSync(assets+'/rules').sort()){
  const version=file.slice(0,-3),pack=read(assets+'/rules/'+file)
  const build=require('zlib').gunzipSync(pack).toString().split(/\r?\n/)[0]
  assert(build.startsWith(version.replace('-preview','')+'.'))
  const source=build==='1.27.0.22'?'docs/bedrock-server-'+build+'.zip':game+'/official-'+build+'.zip'
  let all=z.unzipSync(read(source),{filter:e=>e.name.endsWith('.brarchive')})
  const inputs=[],expected=[]
  for(let [n,b] of Object.entries(all)){
   const data=Buffer.from(b),count=data.readUInt32LE(8),base=16+count*256
   let any=false
   for(let i=0;i<count;i++){
    const p=16+i*256,start=base+data.readUInt32LE(p+248)
    if(data.subarray(start,start+4).toString('hex')==='7f4d4342'&&data.readUInt32LE(p+252)>=4){
     const key=n.slice(0,-10)+'/'+data.toString('utf8',p+1,p+1+data[p])
     expected.push([key,key.replace('/__brarchive/','/').replace('/__root__/','/')]); any=true
    }
   }
   if(any)inputs.push([n,b])
  }
  const stat=report[version]={build,archives:Object.keys(all).length,found:expected.length,compared:0}
  const out=dir+'/'+version
  if(!fs.existsSync(out+'/java.log')||!read(out+'/java.log').length)throw Error('Waiting '+version);const logs=read(out+'/java.log').toString()
  assert(logs.includes('Schema '+build+' ')&&logs.includes('Archives '+stat.archives+', MCB '+stat.found+', decoded '+stat.found+', skipped 0'))
  const win=read(out+'/windows.log').toString()
  assert(win.includes(' '+stat.archives+' / '+stat.archives))
  if(inputs.length){
   const result=await execute({pack,inputs,flags:'--mcb-only'})
   stat.advancedFailures=result.summary.failed
   const docs=z.unzipSync(result.zip)
   let names=new Set(expected.flatMap(([,n])=>[n,'_conflicts/'+n]))
   const get=f=>z.unzipSync(read(out+'/'+f+'.zip'),{filter:e=>names.has(e.name)})
   const java=get('java'),windows=get('windows'),latest=fs.existsSync(out+'/latest.zip')?get('latest'):null
   const norm=(_,v)=>typeof v==='number'&&!Number.isInteger(v)?Number(Math.fround(v).toPrecision(7)):v
   const parse=b=>JSON.parse(z.strFromU8(b),norm)
   let failures=[]
   for(let [k,n] of expected){
    try{
     if(java['_conflicts/'+n])n='_conflicts/'+n
     let a=parse(java[n]);assert.deepEqual(a,parse(windows[n]));if(latest)assert.deepEqual(a,parse(latest[n.replace(/^_conflicts\//,'')]));assert.deepEqual(a,parse(docs[k]));stat.compared++
    }catch(e){if(failures.length<2)failures.push([k,n,e.message.slice(0,200)])}
   }
   if(failures.length){console.log(failures);process.exitCode=1}
  }
  console.log(version,stat.archives,stat.found,stat.compared,stat.advancedFailures)
 }
 fs.writeFileSync(dir+'/report.json',JSON.stringify(report,null,2))
}
test().catch(e=>{console.error(e);process.exitCode=1})
