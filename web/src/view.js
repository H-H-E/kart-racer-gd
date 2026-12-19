import * as T from 'three'
import {GLTFLoader} from 'three/addons/loaders/GLTFLoader.js'
import {MeshoptDecoder} from 'three/addons/libs/meshopt_decoder.module.js'
import {scenery} from './scenery.js'

const loader = new GLTFLoader().setMeshoptDecoder(MeshoptDecoder)
const light = (color) => new T.MeshBasicMaterial({color})
const cube = new T.BoxGeometry()
const shadow = new T.Mesh(new T.CircleGeometry(1,18),new T.MeshBasicMaterial({color:0x211633,transparent:true,opacity:.56,depthWrite:false}))
shadow.rotation.x=-Math.PI/2
shadow.scale.set(.96,1.64,1)
shadow.position.y=.028
const paints = new Map()
function paint(color){
  if(!paints.has(color)){
    const t=new T.TextureLoader().load('/assets/crown-victoria/taxi_basecolor_'+color+'.png')
    t.flipY=false
    t.colorSpace=T.SRGBColorSpace
    paints.set(color,t)
  }
  return paints.get(color)
}

function marker(kind) {
  const pickup=kind==='pickup_marker', drop=kind==='dropoff_marker', repair=kind==='repair_shop'
  const color=drop?0x61ffab:pickup?0xffda32:repair?0x59e7ff:kind==='crate'?0xff6924:kind==='bounty'?0xffd63c:kind==='emp_shunt'?0x19eaff:0x45ffff
  const root=new T.Group(),mat=light(color)
  const add=(geo,m,y)=>{const o=new T.Mesh(geo,m); o.position.y=y;root.add(o);return o}
  if(pickup || drop || repair){
    const radius=repair?2.6:3.3
    add(new T.RingGeometry(radius-.19,radius,40),mat,.065).rotation.x=-Math.PI/2
    add(new T.CylinderGeometry(radius,radius,.85,40,1,true),new T.MeshBasicMaterial({color,side:T.DoubleSide,transparent:true,opacity:.24,depthWrite:false}),.48)
    add(new T.ConeGeometry(.48,.75,4),mat,3.25).rotation.x=Math.PI
    if(pickup){
      add(new T.CapsuleGeometry(.24,.53,3,6),light(0xca2853),.94)
      add(new T.SphereGeometry(.235,8,6),light(0xffc191),1.65)
      for (const x of [-.13,.13])add(cube,light(0x362555),.34).position.x=x
      root.children.slice(-2).forEach(o=>o.scale.set(.19,.64,.24))
    }
  } else if(kind==='crate' || kind==='emp_shunt') {
    add(cube,mat,.6).scale.setScalar(1.2)
    add(cube,light(kind==='emp_shunt'?0x112a44:0x5b3147),.6).scale.set(.25,1.24,1.24)
  } else if(kind==='bounty') {
    add(new T.OctahedronGeometry(.72),mat,1.25)
    add(new T.TorusGeometry(.95,.07,6,24),light(0x35e7f2),.32).rotation.x=-Math.PI/2
  } else {
    add(new T.OctahedronGeometry(.62),mat,1.12)
    add(new T.TorusGeometry(.79,.055,5,20),light(0xffffff),1.12)
  }
  return root
}

export async function makeView(canvas,config,initialCar){
  const renderer=new T.WebGLRenderer({canvas,antialias:false,powerPreference:'high-performance',alpha:false})
  const scene=new T.Scene(), city=new T.Group()
  const camera=new T.PerspectiveCamera(62,1,.08,740)
  scene.background=new T.Color(0xffac80)
  scene.fog=new T.Fog(0xf699ac,60,290)
  const sun=new T.DirectionalLight(0xffdfac,2.25)
  sun.position.set(-40,55,-24)
  scene.add(city,sun,new T.HemisphereLight(0xfff4ff,0xbc89d6,1.8))
  const ground=new T.Mesh(new T.BoxGeometry(278,.25,193),new T.MeshLambertMaterial({color:0x907781}))
  ground.position.y=-.143
  city.add(ground)
  const updateSky=scenery(scene), fleet={}, cars=new Map(), items=new Map()
  const models=new Map()
  function loadCar(i){
    if(!models.has(i))models.set(i,loader.loadAsync('/game/'+i+'.glb').then(({scene:model})=>{
      const root=new T.Group()
      model.rotation.y=i===0?-Math.PI/2:i===5?Math.PI:0
      const box=new T.Box3().setFromObject(model,true)
      const scale=2.94/(box.max.z-box.min.z)
      model.scale.multiplyScalar(scale)
      model.position.set(-(box.min.x+box.max.x)*scale/2,-box.min.y*scale,-(box.min.z+box.max.z)*scale/2)
      model.traverse(o=>{if(o.isMesh && o.material.metalness>.25)o.material.metalness=.24})
      root.add(model)
      return root
    }))
    return models.get(i)
  }
  const [world]=await Promise.all([loader.loadAsync('/game/map.glb'),loadCar(initialCar)])
  for(const {id,name,matrices} of config.groups){
    const obj=world.scene.getObjectByName(id)
    if(!obj)throw Error('Missing scene mesh '+id)
    obj.updateWorldMatrix(true,true)
    if(name.startsWith('fleet-')){
      const prototype=new T.Group()
      obj.traverse(m=>{
        if(!m.isMesh)return
        const mesh=new T.Mesh(m.geometry,new T.MeshLambertMaterial({vertexColors:!!m.geometry.attributes.color}))
        mesh.applyMatrix4(m.matrixWorld)
        prototype.add(mesh)
      })
      fleet[name.slice(6)]=prototype
      continue
    }
    obj.traverse(m=>{
      if(!m.isMesh)return
      let material=m.material
      if(name==='RoadSurfaceBatch'||name==='CityIntersectionBatch')material=new T.MeshLambertMaterial({color:0x433956})
      if(name.startsWith('TrackLightHead'))material=light(0xffeeab)
      const batch=new T.InstancedMesh(m.geometry,material,matrices.length)
      matrices.forEach(([a,b,c,d,e,f,h,i,j,x,y,z],n)=>{
        const t=new T.Matrix4().set(a,d,h,x,b,e,i,y,c,f,j,z,0,0,0,1).multiply(m.matrixWorld)
        batch.setMatrixAt(n,t)
      })
      city.add(batch)
    })
  }

  function vehicle(c,settings){
    const root=new T.Group()
    const player=c.kind==='player'
    const id=player||c.kind==='remote'?c.vehicle:-1
    if(id>=0){
      loadCar(id).then(template=>{
        const body=template.clone()
        body.traverse(m=>{
          if(!m.isMesh || id!==5)return
          if(/sign|rooflight/i.test(m.name))m.visible=settings.sign
          if(settings.paint && m.material.map){
            m.material=m.material.clone()
            m.material.map=paint(settings.paint)
            m.userData.owned=true
          }
        })
        root.add(body)
      })
    }else{
      const type=c.kind==='rival'?'pursuit':(c.model||c.type||'fastback').toString().toLowerCase()
      const body=(fleet[type]||fleet.fastback).clone()
      body.traverse(o=>{
        if(!o.isMesh)return
        const base=o.geometry
        const geom=base.clone()
        const uv=geom.attributes.uv, col=geom.attributes.color
        const tint=new T.Color(c.kind==='rival'?(c.color??0xf02446):c.color??0x57b5ef)
        if(uv && col)for(let i=0;i<uv.count;i++)if(uv.getX(i)>.5)col.setXYZ(i,tint.r,tint.g,tint.b)
        o.geometry=geom
        o.userData.ownedGeometry=true
      })
      root.add(body)
      if(c.isInterceptor){
        const bar=new T.Group()
        const red=new T.Mesh(new T.BoxGeometry(.45,.18,.28),new T.MeshBasicMaterial({color:0xff2244}))
        red.position.set(-.26,1.35,0);red.userData.owned=true
        const blue=new T.Mesh(new T.BoxGeometry(.45,.18,.28),new T.MeshBasicMaterial({color:0x2288ff}))
        blue.position.set(.26,1.35,0);blue.userData.owned=true
        bar.add(red,blue);root.add(bar)
      }
    }
    root.add(shadow.clone())
    scene.add(root)
    return root
  }
  function release(root){
    root.removeFromParent()
    root.traverse(o=>{if(o.userData.owned)o.material.dispose();if(o.userData.ownedGeometry)o.geometry.dispose()})
  }
  const templates=new Map()
  let lastVehicle='', lastW=0,lastH=0, heading=0, previewTime=0
  const look=new T.Vector3()
  function render(g,dt,menu,settings){
    const p=g.player, road=g.mode==='road'||g.mode==='daily'
    const w=Math.ceil(innerWidth/settings.pixel),h=Math.ceil(innerHeight/settings.pixel)
    if(lastW!==w || lastH!==h){
      lastW=w;lastH=h
      renderer.setSize(w,h,false)
      camera.aspect=w/h
    }
    city.visible=!road
    updateSky(g,dt,settings)
    const key=[p.vehicle,settings.paint,settings.sign].join('-')
    if(lastVehicle!==key && cars.has(p)){release(cars.get(p));cars.delete(p)}
    lastVehicle=key
    for(const [c,o] of cars)if(!g.cars.includes(c)){release(o);cars.delete(c)}
    for(const c of g.cars){
      if(!cars.has(c))cars.set(c,vehicle(c,settings))
      const obj=cars.get(c)
      obj.visible=c.active!==false
      obj.position.set(c.x,road?.035:.061,c.z)
      obj.rotation.order='YXZ'
      obj.rotation.y=c.yaw||0
      if(c===p){
        obj.rotation.z=settings.reduced?0:(p.turn||0)*.022
        if(c.vehicle===5)obj.traverse(m=>{
          if(m.morphTargetInfluences)for(const [k,v] of Object.entries(m.morphTargetDictionary))
            if(/Dent/.test(k))m.morphTargetInfluences[v]=Math.max(0,1-c.hp/100)
        })
      }
    }
    let n=0
    for(const item of g.items){
      if(item.active===false||Math.abs(item.z-p.z)>115)continue
      let obj=items.get(n)
      const kind=item.kind
      if(obj?.name!==kind){
        obj?.removeFromParent()
        if(!templates.has(kind))templates.set(kind,fleet[kind]||marker(kind))
        obj=templates.get(kind).clone()
        obj.name=kind
        items.set(n,obj)
        scene.add(obj)
      }
      obj.visible=true
      obj.position.set(item.x,.03,item.z)
      obj.rotation.y=g.time*(kind==='crate'||fleet[kind]?0:1.65)
      obj.scale.setScalar(item.rescued?1.18+Math.sin(g.time*6)*.08:1)
      n++
    }
    for(const [i,o] of items)if(i>=n)o.visible=false
    if(menu){
      previewTime+=settings.reduced?0:dt
      const a=.78+Math.sin(previewTime*.27)*.22
      const dist=camera.aspect<1?Math.max(6.5,4.4/camera.aspect):5.45
      const center=p.x-(camera.aspect<1?0:1.72)
      camera.position.set(center+Math.sin(a)*dist,1.85,p.z+Math.cos(a)*dist)
      look.set(center,camera.aspect<1?-.6:.61,p.z)
      camera.fov=39
      heading=p.yaw
    }else{
      heading+=Math.atan2(Math.sin(p.yaw-heading),Math.cos(p.yaw-heading))*(1-Math.exp(-dt*10))
      const dist=(settings.camera?8.7:5.9+Math.min(1.6,p.speed*.045))+(camera.aspect<1?3:0)
      camera.position.set(p.x-Math.sin(heading)*dist,settings.camera?6.2:camera.aspect<1?4.2:2.55,p.z-Math.cos(heading)*dist)
      look.set(p.x+Math.sin(heading)*5,.76,p.z+Math.cos(heading)*5)
      camera.fov=58+Math.max(0,p.speed)*.30
    }
    camera.updateProjectionMatrix()
    camera.lookAt(look)
    renderer.render(scene,camera)
    return renderer.info.render
  }
  return {render,loadCar}
}
