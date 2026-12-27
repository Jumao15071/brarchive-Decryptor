const fs=require('fs'),assert=require('node:assert/strict'),z=require('fflate')
const [original,windows,java]=process.argv.slice(2).map(p=>z.unzipSync(fs.readFileSync(p)))
const norm=(_,v)=>typeof v==='number'&&!Number.isInteger(v)?Math.fround(v):v
for(const k of Object.keys(original))assert.deepStrictEqual(JSON.parse(z.strFromU8(windows[k]),norm),JSON.parse(z.strFromU8(java[k]),norm))
const key='resource_packs/vanilla/cameras/death.json'
const {description,components}=JSON.parse(z.strFromU8(windows[key]))['minecraft:camera_entity']
const parts=[]
function u(n){const b=Buffer.alloc(4);b.writeUInt32LE(n);parts.push(b)}
function f(...values){for(let n of values){const b=Buffer.alloc(4);b.writeFloatLE(n);parts.push(b)}}
function str(s){const b=Buffer.from(s);assert(b.length<128);parts.push(Buffer.from([b.length]),b)}
parts.push(Buffer.from([127,77,67,66,0,0,0,0,0,0,0,0]));str('minecraft:camera_entity');str(description.identifier)
u(Object.keys(components).length)
for(let [name,v] of Object.entries(components)){
 let id=2166136261
 for(let c of Buffer.from(name))id=Math.imul(id^c,16777619)>>>0
 u(id)
 switch(name){
 case 'minecraft:camera':f(v.field_of_view,v.near_clipping_plane,v.far_clipping_plane);break
 case 'minecraft:camera_attach_to_player':str(v.locator);break
 case 'minecraft:camera_avoidance':f(v.relax_distance_smoothing_spring,v.distance_constraint_min);parts.push(Buffer.from([v.avoidance_rays_horizontal.length,v.avoidance_rays_vertical.length]));break
 case 'minecraft:camera_offset':f(...v.view,...v.entity);break
 case 'minecraft:camera_orbit':f(v.azimuth_smoothing_spring,v.polar_angle_smoothing_spring,v.distance_smoothing_spring,v.radius,v.polar_angle_min,v.polar_angle_max,v.yaw_angle_min,v.yaw_angle_max);parts.push(Buffer.from([+v.invert_x_input,+v.invert_y_input]));break
 case 'minecraft:update_player_from_camera':str(v.look_mode);break
 default:assert.deepStrictEqual(v,{})
 }
}
const encoded=Buffer.concat(parts),source=Buffer.from(original[key])
console.log('documents',Object.keys(original).length,'components',Object.keys(components).length,'bytes',encoded.length,source.length)
console.log('different offsets',Array.from(source.keys()).filter(i=>encoded[i]!==source[i]))
assert.deepEqual(encoded,source)
