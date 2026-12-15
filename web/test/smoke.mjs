import { chromium } from 'playwright'
import { preview } from 'vite'
import {strict as assert} from 'node:assert'
const server=process.env.SITE?null:await preview({preview:{host:'127.0.0.1',port:0}})
const site=process.env.SITE||'http://127.0.0.1:'+server.httpServer.address().port
const browser=await chromium.launch({args:['--enable-unsafe-swiftshader','--use-angle=swiftshader']})
try{
 const page=await browser.newPage({viewport:{width:800,height:500}})
 const errors=[]
 page.on('pageerror',e=>{console.error(e);errors.push(e.message)})
 page.on('console',msg=>{if(msg.type()==='error'){console.error(msg.text().slice(0,1200));errors.push(msg.text())}})
 page.on('response',r=>{if(r.status()>=400)console.log(r.url(),r.status())})
 await page.goto(site,{waitUntil:'domcontentloaded'})
 const click=t=>page.getByRole('button',{name:t}).first().click({timeout:25000})
 async function capture(id){
   if(process.env.SHOTS)await page.screenshot({path:'../work/'+id+'.png',timeout:12000})
   console.log(id,await page.locator('body').innerText(),await page.evaluate(()=>window.probe?.stats.calls))
 }
 await page.getByText('Downtown Shift',{exact:false}).waitFor({timeout:30000})
 await page.waitForTimeout(600)
 await capture('home')
 await click('Downtown Shift')
 await page.keyboard.down('w')
 await page.waitForFunction(()=>document.querySelector('#speed').innerText.match(/[1-9]\d* KM/),null,{timeout:90000})
 await page.keyboard.up('w')
 await capture('city')
 await click('Pause');await click('Menu')
 await click('Garage');await click('Previous')
 await page.waitForTimeout(2200);await capture('garage')
 await click('Select cab')
 await click('Endless Road')
 await page.waitForFunction(()=>document.querySelector('#score').innerText.match(/[1-9]\d* m/),null,{timeout:90000})
 await capture('road')
 await click('Pause');await click('Menu')
 await click('Daily Road')
 await page.getByText(/DAILY  ?\//).waitFor({timeout:15000})
 await capture('daily')
 await page.close()
 const phone=await browser.newPage({viewport:{width:390,height:844},hasTouch:true,isMobile:true})
 phone.on('pageerror',e=>errors.push(e.message))
 await phone.goto(site,{waitUntil:'domcontentloaded'})
 await phone.getByText(/Downtown Shift/).tap({timeout:40000})
 for(const [width,height] of [[390,844],[844,390]]){
   await phone.setViewportSize({width,height})
   const blocked=await phone.locator('[data-key]').evaluateAll(buttons=>buttons.filter(button=>{
     const {x,y,width,height}=button.getBoundingClientRect()
     return document.elementFromPoint(x+width/2,y+height/2)!==button
   }).map(b=>b.dataset.key))
   assert.equal(await phone.locator('[data-key]').count(),6)
   assert.deepEqual(blocked,[])
 }
 assert.deepEqual(errors,[])
}finally{await browser.close();await server?.close()}
