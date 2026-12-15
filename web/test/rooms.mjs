// Opt-in integration test using the public signaling service.
import {chromium} from 'playwright'
import {createServer} from 'vite'
import assert from 'node:assert/strict'
const server=await createServer({server:{host:'127.0.0.1',port:0}})
await server.listen()
const browser=await chromium.launch()
try{
 const page=await browser.newPage()
 page.on('console',m=>console.log(m.text()))
 await page.goto(server.resolvedUrls.local[0]+'release.json')
 const result=await page.evaluate(async()=>{
   const {Room}=await import('/src/network.js')
   const host=new Room(),guest=new Room()
   const wait=async fn=>{for(let i=0;i<250;i++){if(fn())return;await new Promise(r=>setTimeout(r,80))}throw Error('Peers failed to synchronize')}
   host.onStatus=guest.onStatus=console.log
   const code=await host.host()
   try{
     await guest.join(code)
     await wait(()=>host.count===2 && guest.count===2)
     let started
     guest.onStart=seed=>started=seed
     host.start(42)
     await wait(()=>started===42)
     const g=x=>({player:{x,z:12,yaw:0,speed:12,vehicle:0},score:10,_city:{pickups:[]}})
     const a=g(-4),b=g(3)
     host.tick(a,.1);guest.tick(b,.1)
     await wait(()=>host.remote.size===1 && guest.remote.size===1)
     host.tick(a,.1);guest.tick(b,.1)
     return [a.cars[1].x,b.cars[1].x]
   }finally{guest.close();host.close()}
 })
 assert.deepEqual(result,[3,-4])
 console.log('Room start and bidirectional driver sync passed')
}finally{await browser.close();await server.close()}
