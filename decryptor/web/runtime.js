// Minimal UTF-8 and configuration-path helpers for a JS runtime without a DOM.
globalThis.URL=class {constructor(path){this.path=path}}
globalThis.TextDecoder=class {
 constructor(_,options){this.strict=!!options?.fatal}
 decode(value){
   const b=Buffer.from(value||[])
   const s=b.toString('utf8')
   if(this.strict&&!Buffer.from(s).equals(b))throw Error('Invalid UTF-8')
   return s
 }
}
globalThis.console={log(){},warn(){},info(){},error(){},debug(){}}
