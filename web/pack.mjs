import {cpSync,copyFileSync,mkdirSync,readFileSync,writeFileSync,statSync} from 'node:fs'
import {execFileSync} from 'node:child_process'
import {NodeIO} from '@gltf-transform/core'
import {ALL_EXTENSIONS} from '@gltf-transform/extensions'
import {dedup,flatten,join,meshopt,weld} from '@gltf-transform/functions'
import {MeshoptEncoder} from 'meshoptimizer'

const output='public/game/'
const config=JSON.parse(readFileSync(output+'config.json'))
const models=['neon-cab/neon_cab','kenny_car-kit/taxi','kenny_car-kit/sedan-sports','kenny_car-kit/race-future','kenny_car-kit/suv-luxury','crown-victoria/taxi_lod0']
if(config.cars.length!==models.length)throw Error('Update vehicle mapping')
await MeshoptEncoder.ready
const io=new NodeIO().registerExtensions(ALL_EXTENSIONS).registerDependencies({'meshopt.encoder':MeshoptEncoder})
for(const [i,model] of [...models,'world'].entries()){
  const doc=await io.read(model==='world'?output+'world.glb':'../assets/'+model+'.glb')
  if(!i)await doc.transform(flatten(),join(),weld())
  await doc.transform(meshopt({encoder:MeshoptEncoder,level:'medium'}))
  const dest=output+(model==='world'?'map':i)+'.glb'
  await io.write(dest,doc)
  console.log(dest,statSync(dest).size)
}
for(const path of execFileSync('git',['ls-files','--','assets/audio','assets/fonts','assets/crown-victoria','assets/kenny_car-kit','assets/kenney_industrial'],{cwd:'..',encoding:'utf8'}).trim().split('\n')){
  if(!/\.(ogg|wav|ttf|csv|txt|html|md)$|taxi_basecolor_(midnight|ivory)\.png$/i.test(path)) continue
  const data=readFileSync('../'+path)
  if(data.subarray(0,30).toString().startsWith('version https://git-lfs'))throw Error('Missing Git LFS object: '+path)
  mkdirSync('public/'+path.slice(0,path.lastIndexOf('/')),{recursive:true})
  writeFileSync('public/'+path,data)
}
cpSync('core/bin/Release/net8.0/publish/wwwroot/_framework','public/core/_framework',{recursive:true,filter:p=>!p.endsWith('.gz')&&!p.endsWith('.br')})
copyFileSync('core/main.js','public/core/main.js')
writeFileSync('public/release.json',JSON.stringify({commit:execFileSync('git',['rev-parse','HEAD'],{encoding:'utf8'}).trim(),vehicles:models.length,groups:config.groups.length}))
