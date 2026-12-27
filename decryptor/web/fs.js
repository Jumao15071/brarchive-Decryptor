import path from 'path-browserify'
path.win32={isAbsolute:s=>/^([a-z]:|[\\/])/i.test(s)}
path.posix=path
export default path
export const homedir=()=>'/home', randomUUID=()=>Math.random().toString(36).slice(2),fileURLToPath=()=>'/schema-config.json'
const files=new Map(),dirs=new Map()
export function reset(){files.clear();dirs.clear();dirs.set('/',new Set())}
const norm=p=>path.resolve('/',p)
function error(p,code='ENOENT'){throw Object.assign(new Error(code+' '+p),{code})}
export function mkdir(p){p=norm(p);if(files.has(p))error(p,'EEXIST');if(dirs.has(p))return;let parent=path.dirname(p);mkdir(parent);dirs.get(parent).add(path.basename(p));dirs.set(p,new Set())}
export function writeFile(p,b){p=norm(p);if(dirs.has(p))error(p,'EISDIR');let parent=path.dirname(p);mkdir(parent);dirs.get(parent).add(path.basename(p));files.set(p,Buffer.isBuffer(b)?b:Buffer.from(b))}
export async function readFile(p,encoding){p=norm(p);if(!files.has(p))error(p);return encoding?files.get(p).toString(encoding):files.get(p)}
export async function stat(p){p=norm(p);if(!files.has(p)&&!dirs.has(p))error(p);return {isDirectory:()=>dirs.has(p),isFile:()=>files.has(p),size:files.get(p)?.length}}
export async function readdir(p,o){p=norm(p);if(!dirs.has(p))error(p);return Array.from(dirs.get(p),name=>o?.withFileTypes?{name,isFile:()=>files.has(path.join(p,name)),isDirectory:()=>dirs.has(path.join(p,name))}:name)}
export async function rm(p){p=norm(p);if(p==='/')error(p,'EINVAL');for(let map of [files,dirs])for(let k of map.keys())if(k===p||k.startsWith(p+'/'))map.delete(k);dirs.get(path.dirname(p))?.delete(path.basename(p))}
export const unlink=rm,rmdir=rm,link=async(a,b)=>writeFile(b,await readFile(a))
export function output(p){let out=Object.create(null);for(let [n,b] of files)if(n.startsWith(p+'/'))out[n.slice(p.length+1)]=b;for(let n of dirs.keys())if(n.startsWith(p+'/')&&!dirs.get(n).size)out[n.slice(p.length+1)+'/']=new Uint8Array();return out}
