// One room owner relays the other drivers. The host owns the pickup list.
export class Room {
  isHost=false
  peers=new Map()
  remote=new Map()
  onStatus=()=>{}
  onStart=()=>{}
  elapsed=0
  get count(){return this.peers.size+1}
  async open(id){
    const {Peer}=await import('peerjs')
    return new Promise((resolve,reject)=>{
      const peer=this.peer=new Peer(id,{debug:0})
      const timer=setTimeout(()=>{peer.destroy();reject(Error('Broker timeout'))},15000)
      peer.on('open',()=>{clearTimeout(timer);resolve()})
      peer.on('error',err=>{clearTimeout(timer);this.onStatus(err.message);reject(err)})
      peer.on('connection',link=>{
        if(!this.isHost||this.count>=7||this.started)link.close()
        else this.wire(link)
      })
    })
  }
  async host(){
    this.isHost=true
    const code=crypto.getRandomValues(new Uint32Array(1))[0].toString(36).padStart(7,'0')
    await this.open('ptx-'+code)
    return code
  }
  async join(code){
    code=code.toLowerCase()
    if(!/^[0-9a-z]{7}$/.test(code))throw Error('Check the seven-character code')
    await this.open()
    this.wire(this.peer.connect('ptx-'+code,{reliable:true}))
  }
  wire(link){
    const id=link.peer
    link.on('open',()=>{this.peers.set(id,link);this.onStatus(this.isHost?this.count+' drivers ready':'Connected. Waiting for the host.')})
    link.on('close',()=>{
      this.peers.delete(id);this.remote.delete(id)
      if(!this.isHost){this.onStatus('Host disconnected');this.disconnected=true}
      else this.send({left:id})
    })
    link.on('data',msg=>{
      if(!msg||typeof msg!=='object')return
      if(!this.isHost && Number.isSafeInteger(msg.start) && !this.started){
        this.started=true;this.onStart(msg.start)
      }
      if(!this.isHost&&msg.left)this.remote.delete(msg.left)
      if(!this.isHost && Array.isArray(msg.zones) && msg.zones.length<=5){
        this.zones=msg.zones.filter(o=>o&&o.pos&&Number.isFinite(o.pos.x)&&Number.isFinite(o.pos.z)&&Number.isSafeInteger(o.id)&&typeof o.distance==='string'&&typeof o.archetype==='string'&&Number.isFinite(o.baseFare))
      }
      if(this.isHost && Number.isSafeInteger(msg.claim) && this.game){
        const s=this.game._city
        const customer=s.pickups.find(c=>c.id===msg.claim)
        const car=this.remote.get(id)
        if(customer&&car&&Math.hypot(car.x-customer.pos.x,car.z-customer.pos.z)<7){
          s.pickups=s.pickups.filter(c=>c.id!==msg.claim)
          this.game.replacePickups()
        }
      }
      if(!Array.isArray(msg.car)||msg.car.length!==6||!msg.car.every(Number.isFinite))return
      const from=this.isHost?id:msg.id
      if(typeof from!=='string'||from===this.peer.id||(!this.remote.has(from)&&this.remote.size>=6))return
      const [x,z,yaw,speed,vehicle,score]=msg.car
      if(Math.abs(x)>160||Math.abs(z)>120||!Number.isInteger(vehicle)||vehicle<0||vehicle>=6)return
      const c=this.remote.get(from)||{kind:'remote',hp:100}
      Object.assign(c,{x,z,yaw,speed,vehicle,score})
      this.remote.set(from,c)
      if(this.isHost)this.send({id:from,car:msg.car},id)
    })
  }
  send(msg,except){for(const [id,link] of this.peers)if(id!==except&&link.open)link.send(msg)}
  start(seed){this.started=true;this.send({start:seed})}
  tick(g,dt){
    this.game=g
    if(this.disconnected){g.end('disconnected');return}
    if(!this.isHost&&this.zones){
      g._city.pickups=this.zones;this.zones=null
      if(g._city.boarding&&!g._city.pickups.some(p=>p.id===g._city.boarding.pickup.id))g._city.boarding=null
    }
    const claim=g._city.activeFare?.id
    if(!this.isHost&&claim&&this.claim!==claim){this.claim=claim;this.send({claim})}
    this.elapsed+=dt
    if(this.elapsed<.05)return
    this.elapsed=0
    const p=g.player
    g.cars=[p,...this.remote.values()]
    this.send({id:this.peer.id,car:[p.x,p.z,p.yaw,p.speed,p.vehicle,g.score],
      zones:this.isHost?g._city.pickups:undefined})
  }
  close(){this.peer?.destroy();this.peers.clear();this.remote.clear()}
}
