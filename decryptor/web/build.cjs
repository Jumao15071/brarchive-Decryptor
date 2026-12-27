const esbuild=require('esbuild'),fs=require('fs'),p=require('path')
const root=p.resolve(process.argv[2]||'../localization')
const o={bundle:true,inject:['./globals.js'],platform:'browser',define:{'import.meta.url':'"file:///dist/src/config/storage.js"'},target:'chrome95',alias:{'node:process':'process',...Object.fromEntries(['fs/promises','path','os','crypto','url'].map(x=>['node:'+x,'./fs.js']))}}
esbuild.buildSync({...o,entryPoints:['engine.js'],format:'cjs',outfile:'test.cjs'})
const js=esbuild.buildSync({...o,entryPoints:['native.js'],minify:true,charset:'ascii',write:false}).outputFiles[0].text
fs.writeFileSync(root+'/brax.js',js)
fs.copyFileSync('node_modules/brarchive-extractor/dist/schema-config.json',root+'/schema-config.json')
  const notices=['brarchive-extractor','jsonpath-rfc9535','jsonc-parser','buffer','base64-js','ieee754','process','fflate','path-browserify'].map(name=>{
  const dir='node_modules/'+name+'/'
  return name+'\n'+fs.readFileSync(dir+fs.readdirSync(dir).find(n=>/^license/i.test(n)),'utf8')
 }).join('\n\n')
fs.writeFileSync(root+'/brax-LICENSE.txt',notices)
