import {defineConfig} from 'vite'
import {unlinkSync,copyFileSync} from 'node:fs'

export default defineConfig({
  build:{target:'es2022',chunkSizeWarningLimit:750},
  plugins:[{name:'exclude-uncompressed-city',apply:'build',writeBundle(){unlinkSync('dist/game/world.glb');copyFileSync('deployment.json','dist/vercel.json')}}]
})
