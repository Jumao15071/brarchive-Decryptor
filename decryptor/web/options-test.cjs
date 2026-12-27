const fs=require('fs'),assert=require('node:assert/strict'),z=require('fflate')
const {execute,config}=require('./test.cjs')
async function main(){
 const input=fs.readFileSync(process.argv[2])
 const pack=fs.readFileSync(process.argv[3]+'/rules/1.27.0-preview.gz')
 const files=[['a.brarchive',input],['folders/b.brarchive',input],['notes.txt',Buffer.from('abc')]]
 const call=async(flags,opts={})=>{const r=await execute({inputs:files,pack,flags,...opts});return z.unzipSync(r.zip)}
 const a=await call('--report --no-recursive --mcb-only --json-format compact --list-all')
 assert(a['a/.brarchive-report.json']&&a['a/death.json']&&!a['folders/b/death.json']&&!a['notes.txt'])
 assert(!z.strFromU8(a['a/death.json']).includes('\n'))
 const b=await call('--in-place --format-all-json --indent-char tab --indent-size 1')
 assert(b['a.brarchive']&&b['a/death.json']&&z.strFromU8(b['a/death.json']).includes('\n\t"'))
 const prev=z.zipSync({'old.txt':Buffer.from('1')})
 assert((await call('--overwrite --split-archives',{previous:prev}))['old.txt'])
 assert(!(await call('--force --no-empty-dirs',{previous:prev}))['old.txt'])
 const broken=Buffer.from(input);broken[16+256*broken.readUInt32LE(8)+12]=127
 const bad=await call('--discard-failed --mcb-only',{inputs:[['bad.brarchive',broken]]})
 assert(!bad['bad/death.json'])
 const schema=z.zipSync({'client/fixture.json':Buffer.from(JSON.stringify({$id:'/fixture.json',title:'test:array',type:'object',properties:{list:{type:'array',minItems:2,maxItems:2,items:{type:'boolean'},'x-ordinal-index':0}},required:['list']}))})
 const key='test:array',mcb=Buffer.concat([Buffer.from([127,77,67,66,1,0,0,0,0,0,0,0,key.length]),Buffer.from(key),Buffer.from([1,1])])
 const custom=JSON.stringify({...config,parsingStrategies:{minecraft:{arraysWithLength:[{schemaId:'/fixture.json',arrays:[{path:"$['list']"}]}]}}})
 const x=await call('--mcb-only',{schema,custom,inputs:[['one.json',mcb],['empty.brarchive',Buffer.from([125,39,37,177,160,82,112,38,0,0,0,0,1,0,0,0])]]})
 assert.deepEqual(JSON.parse(z.strFromU8(x['one.json']))[key].list,[true])
 const old=JSON.stringify({schemaDomains:config.schemaDomains,documentTypes:config.parsingStrategies.minecraft.documentTypes})
 const y=await call('--mcb-only',{custom:old})
 assert(JSON.parse(z.strFromU8(y['a/death.json']))['minecraft:camera_entity'])
 console.log('PASS report, filters, recursion, compact, in-place, indentation, overwrite, force, discard, JSONPath, legacy config')
}
main().catch(e=>{console.error(e);process.exitCode=1})
