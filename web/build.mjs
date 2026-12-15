import {execFileSync} from 'node:child_process'
import {fileURLToPath} from 'node:url'
import {mkdirSync} from 'node:fs'

const root=fileURLToPath(new URL('../',import.meta.url))
const godot=process.env.GODOT || 'godot'
function run(bin,...args){
  execFileSync(bin,args,{cwd:root,stdio:'inherit',shell:process.platform==='win32'&&bin==='godot'})
}
mkdirSync('public/game',{recursive:true})
run('dotnet','build','kart_racer.csproj','-warnaserror')
run(godot,'--headless','--import')
run(godot,'--headless','--script','res://tools/web_export.gd')
run('dotnet','publish','web/core','-c','Release')
await import('./pack.mjs')
const {build}=await import('vite')
await build()
