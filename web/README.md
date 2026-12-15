# PAIN TAXI in the browser

The GitHub Actions workflow in `.github/workflows/web.yml` runs on each branch push. It builds the .NET game, imports the tracked assets, generates the city using the real TrackBuilder and scene settings, bakes a mesh library and collision/instance data, compiles shared driving and payout rules to WebAssembly, and packs the browser release. The game runs locally in the browser.

## Local build

Use Git LFS, the .NET SDK in global.json, Godot 4.6.3 Mono, and Node 22.22 or newer. Set GODOT to the Godot executable if it isn't on PATH. From web/ run

```sh
git lfs pull
dotnet workload install wasm-tools --skip-manifest-update
npm ci
npx playwright install chromium --only-shell
npm run build
npm test
npm run smoke
npm run dev
```

The smoke test launches Chromium and drives the built site. Set SITE to a URL to test a deployment. The optional `node test/rooms.mjs` test uses the public PeerJS broker to connect two WebRTC participants and checks the exchange of car state. It requires network connectivity. Web rooms are separate from native ENet sessions. A restrictive network may require a TURN service.

## Release

The publish step uses the PAIN_TAXI_WEB_KEY Actions secret, a write deploy key restricted to H-H-E/pain-taxi-web-builds. Only built static output goes into that private repository. Its main branch is the production source for the pain-taxi Vercel project. Other branches are previews. A newer push can supersede a queued build. Master deployments wait for the public release.json revision to match. Check Vercel deployment status for previews. Do not put an account token into the source repo or the web app.

## Keeping both editions aligned

Edit DriveForces.cs and FareRules.cs for shared calculations. Vehicle tuning, unlocks, street geometry, shops, collision bounds and exported road settings come from the Godot bake. Web rendering, collision integration, menus, networking, effects and gameplay state machines have their own implementations in src/. Update them alongside corresponding Godot behavior changes. The game tests cover the roster, shared functions, an entire fare and shift, rivals and seeded highway streaming. This is not an automatic translator of new C# systems.

The build copies source licenses and the audio manifest. Music and alternate vehicles load on demand. The source assets and generated content in public/ and dist/ should not be committed to the source branch.
