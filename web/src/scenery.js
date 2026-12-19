import * as T from 'three';

export function scenery(scene) {
  const root = new T.Group();
  root.name = 'scenery';
  scene.add(root);

  const mat = (p) => new T.MeshBasicMaterial(p);
  const lambert = (p) => new T.MeshLambertMaterial(p);

  // ---------- SKY DOME (Miami sunset) ----------
  const skyGeo = new T.SphereGeometry(520, 32, 16);
  const skyMat = new T.ShaderMaterial({
    side: T.BackSide,
    depthWrite: false,
    fog: false,
    uniforms: {
      top: { value: new T.Color(0x1a0b3d) },
      mid: { value: new T.Color(0xff4f8b) },
      hor: { value: new T.Color(0xffa24a) },
      glow: { value: new T.Color(0xffe08a) },
      sunDir: { value: new T.Vector3(-0.4, 0.18, 1.0).normalize() }
    },
    vertexShader: `
      varying vec3 vWorld;
      void main(){
        vec4 wp = modelMatrix * vec4(position,1.0);
        vWorld = wp.xyz;
        gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0);
      }
    `,
    fragmentShader: `
      uniform vec3 top; uniform vec3 mid; uniform vec3 hor; uniform vec3 glow; uniform vec3 sunDir;
      varying vec3 vWorld;
      void main(){
        vec3 dir = normalize(vWorld-cameraPosition);
        float y = clamp(dir.y * 0.5 + 0.02, 0.0, 1.0);
        vec3 col = mix(hor, mid, smoothstep(0.0, 0.35, y));
        col = mix(col, top, smoothstep(0.25, 0.95, y));
        col = mix(glow, col, smoothstep(0.0, 0.18, y));
        float sun = max(dot(dir, normalize(sunDir)), 0.0);
        col += vec3(1.0,0.55,0.25) * pow(sun, 8.0) * 0.55;
        col += vec3(1.0,0.85,0.6) * pow(sun, 64.0) * 0.8;
        float band = sin(y * 120.0) * 0.5 + 0.5;
        col += (band - 0.5) * 0.015 * (1.0 - smoothstep(0.0,0.25,y));
        gl_FragColor = vec4(col, 1.0);
      }
    `
  });
  const sky = new T.Mesh(skyGeo, skyMat);
  sky.frustumCulled = false;
  root.add(sky);

  // ---------- SUN (striped) ----------
  const sunGroup = new T.Group();
  const sunRadius = 26;
  const sunGeo = new T.CircleGeometry(sunRadius, 48);
  const sunMat = new T.ShaderMaterial({
    side: T.DoubleSide,
    fog: false,
    transparent: true,
    uniforms: {
      c1: { value: new T.Color(0xfff0a8) },
      c2: { value: new T.Color(0xff5aa5) }
    },
    vertexShader: `
      varying vec2 vUv;
      void main(){ vUv = uv; gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }
    `,
    fragmentShader: `
      uniform vec3 c1; uniform vec3 c2; varying vec2 vUv;
      void main(){
        vec2 p = vUv * 2.0 - 1.0;
        float d = length(p);
        if(d > 1.0) discard;
        float y = vUv.y;
        vec3 col = mix(c2, c1, smoothstep(0.15, 0.95, y));
        float stripe = 1.0;
        if(y < 0.55){
          float s = smoothstep(0.0, 0.55, y);
          float freq = mix(18.0, 6.0, s);
          float w = mix(0.18, 0.42, s);
          stripe = step(w, fract(y * freq));
        }
        float alpha = smoothstep(1.0, 0.92, d);
        alpha *= mix(0.15, 1.0, stripe);
        alpha *= smoothstep(0.0, 0.08, y);
        gl_FragColor = vec4(col, alpha);
      }
    `
  });
  const sun = new T.Mesh(sunGeo, sunMat);
  sunGroup.add(sun);
  const halo = new T.Mesh(
    new T.RingGeometry(sunRadius * 0.95, sunRadius * 1.6, 48),
    new T.MeshBasicMaterial({ color: 0xff7ab8, transparent: true, opacity: 0.18, side: T.DoubleSide, fog: false, depthWrite: false, blending: T.AdditiveBlending })
  );
  halo.position.z = -0.1;
  sunGroup.add(halo);
  root.add(sunGroup);

  function placeSun(camPos) {
    const dir = skyMat.uniforms.sunDir.value;
    const dist = 420;
    sunGroup.position.set(camPos.x + dir.x * dist, dir.y * dist, camPos.z + dir.z * dist);
    sunGroup.lookAt(camPos.x, sunGroup.position.y * 0.25, camPos.z);
  }

  // ---------- OCEAN / WATER (outside city edges) ----------
  const waterGeo = new T.PlaneGeometry(1200, 1200, 1, 1);
  const waterMat = new T.ShaderMaterial({
    fog: false,
    transparent: true,
    uniforms: {
      deep: { value: new T.Color(0x1a0f4a) },
      shallow: { value: new T.Color(0x6a3b8f) },
      sunDir: { value: skyMat.uniforms.sunDir.value },
      time: { value: 0 }
    },
    vertexShader: `
      varying vec3 vW; varying vec2 vUv;
      void main(){ vUv = uv; vec4 wp = modelMatrix * vec4(position,1.0); vW = wp.xyz; gl_Position = projectionMatrix * modelViewMatrix * vec4(position,1.0); }
    `,
    fragmentShader: `
      uniform vec3 deep; uniform vec3 shallow; uniform vec3 sunDir; uniform float time;
      varying vec3 vW; varying vec2 vUv;
      void main(){
        float ripple = sin(vW.x*0.18 + time*0.6)*0.5 + sin(vW.z*0.22 - time*0.5)*0.5;
        vec3 col = mix(deep, shallow, 0.35 + ripple*0.08);
        // sun reflection streak
        vec3 viewApprox = normalize(vec3(-sunDir.x, 0.6, -sunDir.z));
        float streak = exp(-abs(vW.x * 0.015)) * smoothstep(0.2, 1.0, 1.0 - abs(ripple)*0.3);
        col += vec3(1.0,0.55,0.35) * streak * 0.25;
        // distance fade toward horizon
        float alpha = 0.92;
        gl_FragColor = vec4(col, alpha);
      }
    `
  });
  const water = new T.Mesh(waterGeo, waterMat);
  water.rotation.x = -Math.PI / 2;
  water.position.y = -0.25;
  root.add(water);

  // ---------- DISTANT SKYLINE (instanced boxes with window shader) ----------
  const skylineGroup = new T.Group();
  root.add(skylineGroup);

  const facadeMat = new T.ShaderMaterial({
    fog: false,
    vertexShader: `
      attribute vec4 instData; // palette, style, windows, heightNorm helper
      varying vec2 vUv;
      varying vec3 vNormalW;
      varying vec4 vData;
      varying float vLocalY;
      void main(){
        vUv = uv;
        vData = instData;
        vNormalW = normalize(mat3(modelMatrix * instanceMatrix) * normal);
        vec4 lp = instanceMatrix * vec4(position,1.0);
        vLocalY = lp.y;
        gl_Position = projectionMatrix * modelViewMatrix * lp;
      }
    `,
    fragmentShader: `
      varying vec2 vUv;
      varying vec3 vNormalW;
      varying vec4 vData;
      varying float vLocalY;
      void main(){
        float palette = vData.x;
        float style = vData.y;
        float wnd = vData.z;
        vec3 base = mix(vec3(0.05,0.02,0.10), vec3(0.18,0.05,0.20), palette);
        // style tint
        base += vec3(0.06,0.02,0.08) * style;
        // fake sunset rim
        float rim = pow(1.0 - abs(normalize(vNormalW).y), 2.0) * 0.08;
        base += vec3(0.8,0.3,0.5) * rim;
        // windows on vertical faces
        float vertical = 1.0 - abs(normalize(vNormalW).y);
        float wx = fract(vUv.x * (6.0 + floor(wnd*6.0)));
        float wy = fract(vUv.y * (8.0 + floor(palette*10.0)));
        float win = step(0.28, wx) * step(0.25, wy);
        float lit = step(0.45, fract(sin(floor(vUv.x*20.0 + wnd*10.0) * 12.9898 + floor(vUv.y*30.0 + palette*10.0) * 78.233) * 43758.5453));
        vec3 emit = mix(vec3(1.0,0.75,0.35), vec3(0.4,0.85,1.0), step(0.7, wnd)) * (0.6 + 0.4*lit);
        vec3 col = base + emit * win * vertical * (0.35 + 0.35*lit);
        // roof/top fade
        col *= 0.85 + 0.15 * vertical;
        gl_FragColor = vec4(col, 1.0);
      }
    `
  });

  const towerBox = new T.BoxGeometry(1, 1, 1);
  // We need per-instance data; use InstancedMesh with custom attribute
  function makeTowerBand(count, radius, yBase, minH, maxH, seedOffset, scaleXZ) {
    const geo = towerBox.clone();
    const inst = new T.InstancedMesh(geo, facadeMat, count);
    inst.instanceMatrix.setUsage(T.StaticDrawUsage);
    const data = new Float32Array(count * 4);
    const dummy = new T.Object3D();
    let seeded = seedOffset;
    const rnd = () => { seeded = (seeded * 1664525 + 1013904223) >>> 0; return seeded / 4294967296; };
    for (let i = 0; i < count; i++) {
      const a = (i / count) * Math.PI * 2 + rnd() * 0.2;
      const r = radius + (rnd() - 0.5) * 30;
      const x = Math.cos(a) * r;
      const z = Math.sin(a) * r;
      // leave corridor near road axis at far distance
      if (Math.abs(x) < 40 && Math.abs(z) > radius * 0.6) { dummy.scale.set(0,0,0); dummy.updateMatrix(); inst.setMatrixAt(i, dummy.matrix); data[i*4+3]=0; continue; }
      const w = (0.6 + rnd() * 1.0) * scaleXZ;
      const d = (0.6 + rnd() * 1.0) * scaleXZ;
      const h = minH + rnd() * (maxH - minH);
      dummy.position.set(x, yBase + h / 2, z);
      dummy.scale.set(w, h, d);
      dummy.rotation.y = rnd() * Math.PI;
      dummy.updateMatrix();
      inst.setMatrixAt(i, dummy.matrix);
      data[i * 4 + 0] = rnd(); // palette
      data[i * 4 + 1] = Math.floor(rnd() * 4) / 3; // style
      data[i * 4 + 2] = rnd(); // windows
      data[i * 4 + 3] = h / maxH;
    }
    geo.setAttribute('instData', new T.InstancedBufferAttribute(data, 4));
    inst.frustumCulled = false;
    skylineGroup.add(inst);
    return inst;
  }

  // three bands
  const farBand = makeTowerBand(70, 260, -2, 18, 70, 11, 18);
  const midBand = makeTowerBand(55, 200, -2, 14, 52, 23, 14);
  const nearBand = makeTowerBand(40, 150, -2, 10, 38, 37, 11);
  void nearBand;
  void midBand;
  void farBand;

  // ---------- CROWN BEACONS ----------
  const beaconGeo = new T.BoxGeometry(1, 1, 1);
  const beaconMat = new T.MeshBasicMaterial({ color: 0xff6ad5, transparent: true, opacity: 0.85, fog: false, blending: T.AdditiveBlending });
  const beaconCount = 28;
  const beacons = new T.InstancedMesh(beaconGeo, beaconMat, beaconCount);
  const beaconBase = [];
  {
    const dummy = new T.Object3D();
    let s = 99;
    const rnd = () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 4294967296; };
    for (let i = 0; i < beaconCount; i++) {
      const a = rnd() * Math.PI * 2;
      const r = 150 + rnd() * 110;
      const x = Math.cos(a) * r;
      const z = Math.sin(a) * r;
      const y = 18 + rnd() * 45;
      dummy.position.set(x, y, z);
      dummy.scale.set(1.2, 0.6, 1.2);
      dummy.updateMatrix();
      beacons.setMatrixAt(i, dummy.matrix);
      beaconBase.push({ x, y, z, phase: rnd() * Math.PI * 2, speed: 0.8 + rnd() * 1.4 });
    }
  }
  beacons.frustumCulled = false;
  skylineGroup.add(beacons);

  // ---------- HOVER TRAFFIC RING ----------
  const hoverGeo = new T.BoxGeometry(2.2, 0.5, 0.8);
  const hoverMat = new T.MeshBasicMaterial({ color: 0x7ffcff, fog: false, transparent: true, opacity: 0.9, blending: T.AdditiveBlending });
  const hoverCount = 18;
  const hovers = new T.InstancedMesh(hoverGeo, hoverMat, hoverCount);
  const hoverData = [];
  {
    const dummy = new T.Object3D();
    let s = 777;
    const rnd = () => { s = (s * 1664525 + 1013904223) >>> 0; return s / 4294967296; };
    for (let i = 0; i < hoverCount; i++) {
      hoverData.push({
        angle: rnd() * Math.PI * 2,
        radius: 120 + rnd() * 70,
        y: 20 + rnd() * 35,
        speed: (i % 2 === 0 ? 1 : -1) * (0.015 + rnd() * 0.03),
        s: 0.8 + rnd() * 1.4
      });
      dummy.position.set(0, -999, 0);
      dummy.updateMatrix();
      hovers.setMatrixAt(i, dummy.matrix);
    }
  }
  hovers.frustumCulled = false;
  skylineGroup.add(hovers);

  // ---------- CITY BOUNDS AWARE WATER MASK ----------
  waterMat.uniforms.cityMin = { value: new T.Vector2(-9999, -9999) };
  waterMat.uniforms.cityMax = { value: new T.Vector2(9999, 9999) };
  waterMat.uniforms.cityMargin = { value: 14.0 };
  waterMat.uniforms.enabled = { value: 1.0 };
  waterMat.fragmentShader = `
      uniform vec3 deep; uniform vec3 shallow; uniform vec3 sunDir; uniform float time;
      uniform vec2 cityMin; uniform vec2 cityMax; uniform float cityMargin; uniform float enabled;
      varying vec3 vW; varying vec2 vUv;
      void main(){
        if(enabled > 0.5){
          vec2 cMin = cityMin - vec2(cityMargin);
          vec2 cMax = cityMax + vec2(cityMargin);
          if(vW.x > cMin.x && vW.x < cMax.x && vW.z > cMin.y && vW.z < cMax.y) discard;
        }
        float ripple = sin(vW.x*0.18 + time*0.6)*0.5 + sin(vW.z*0.22 - time*0.5)*0.5;
        vec3 col = mix(deep, shallow, 0.35 + ripple*0.08);
        float streak = exp(-abs(vW.x * 0.015)) * smoothstep(0.2, 1.0, 1.0 - abs(ripple)*0.3);
        col += vec3(1.0,0.55,0.35) * streak * 0.25;
        vec2 cMin2 = cityMin - vec2(cityMargin);
        vec2 cMax2 = cityMax + vec2(cityMargin);
        float bandX = step(cMin2.x-18.0,vW.x)*step(vW.x,cMax2.x+18.0);
        float bandZ = step(cMin2.y-18.0,vW.z)*step(vW.z,cMax2.y+18.0);
        float glowMask = max(bandX* (1.0-smoothstep(0.0,18.0, min(abs(vW.z-cMin2.y),abs(vW.z-cMax2.y)))),
                             bandZ* (1.0-smoothstep(0.0,18.0, min(abs(vW.x-cMin2.x),abs(vW.x-cMax2.x)))));
        col += vec3(0.25,0.45,1.0) * glowMask * 0.12;
        gl_FragColor = vec4(col, 0.92);
      }
    `;
  waterMat.needsUpdate = true;

  // ---------- HIGHWAY GROUP ----------
  const highway = new T.Group();
  highway.name = 'highway';
  root.add(highway);

  const roadGeo = new T.PlaneGeometry(1, 1);
  const roadMat = new T.MeshBasicMaterial({ color: 0x2a2233 });
  const roadMesh = new T.Mesh(roadGeo, roadMat);
  roadMesh.rotation.x = -Math.PI / 2;
  roadMesh.position.y = 0.01;
  highway.add(roadMesh);
  const floor = new T.Mesh(new T.PlaneGeometry(1100,1100),mat({color:0x343152}));
  floor.rotation.x=-Math.PI/2;
  highway.add(floor);
  let lastBase=NaN;

  const shoulderGeo = new T.PlaneGeometry(1, 1);
  const shoulderMat = new T.MeshBasicMaterial({ color: 0x3a2a4a });
  const shoulderL = new T.Mesh(shoulderGeo, shoulderMat);
  const shoulderR = new T.Mesh(shoulderGeo, shoulderMat);
  shoulderL.rotation.x = -Math.PI / 2; shoulderR.rotation.x = -Math.PI / 2;
  shoulderL.position.y = 0.005; shoulderR.position.y = 0.005;
  highway.add(shoulderL); highway.add(shoulderR);

  const markGeo = new T.PlaneGeometry(0.32, 4.2);
  const markMat = new T.MeshBasicMaterial({ color: 0xfff6d8, transparent: true, opacity: 0.85, side: T.DoubleSide });
  const MARK_COUNT = 220;
  const marks = new T.InstancedMesh(markGeo, markMat, MARK_COUNT);

  marks.frustumCulled = false;
  marks.instanceMatrix.setUsage(T.DynamicDrawUsage);
  highway.add(marks);

  const edgeGeo = new T.PlaneGeometry(0.22, 6.0);
  const edgeMat = new T.MeshBasicMaterial({ color: 0xff66aa, transparent: true, opacity: 0.9, side: T.DoubleSide });
  const EDGE_COUNT = 160;
  const edges = new T.InstancedMesh(edgeGeo, edgeMat, EDGE_COUNT);

  edges.frustumCulled = false;
  edges.instanceMatrix.setUsage(T.DynamicDrawUsage);
  highway.add(edges);

  const railGeo = new T.BoxGeometry(0.25, 0.9, 4.0);
  const railMat = lambert({ color: 0x8a7a9a });
  const RAIL_COUNT = 120;
  const rails = new T.InstancedMesh(railGeo, railMat, RAIL_COUNT);
  rails.frustumCulled = false;
  rails.instanceMatrix.setUsage(T.DynamicDrawUsage);
  highway.add(rails);

  function makeStreetlightGeo() {
    const geos = [];
    const pole = new T.CylinderGeometry(0.12, 0.16, 7.5, 6);
    pole.translate(0, 3.75, 0);
    geos.push(pole);
    const arm = new T.BoxGeometry(1.8, 0.12, 0.12);
    arm.translate(0.75, 7.3, 0);
    geos.push(arm);
    const lamp = new T.BoxGeometry(0.7, 0.18, 0.35);
    lamp.translate(1.5, 7.1, 0);
    geos.push(lamp);
    let totalVerts = 0; let totalIdx = 0;
    for (const g of geos) { totalVerts += g.attributes.position.count; totalIdx += (g.index ? g.index.count : g.attributes.position.count); }
    const pos = new Float32Array(totalVerts * 3);
    const norm = new Float32Array(totalVerts * 3);
    const idxArr = [];
    let vOff = 0;
    for (const g of geos) {
      const p = g.attributes.position.array;
      const n = g.attributes.normal.array;
      pos.set(p, vOff * 3);
      norm.set(n, vOff * 3);
      if (g.index) { for (let i = 0; i < g.index.count; i++) idxArr.push(g.index.array[i] + vOff); }
      else { for (let i = 0; i < g.attributes.position.count; i++) idxArr.push(i + vOff); }
      vOff += g.attributes.position.count;
    }
    const bg = new T.BufferGeometry();
    bg.setAttribute('position', new T.BufferAttribute(pos, 3));
    bg.setAttribute('normal', new T.BufferAttribute(norm, 3));
    bg.setIndex(idxArr);
    return bg;
  }
  const lightGeo = makeStreetlightGeo();
  const lightMat = lambert({ color: 0x4a3f5e });
  const LIGHT_COUNT = 40;
  const lights = new T.InstancedMesh(lightGeo, lightMat, LIGHT_COUNT);
  lights.frustumCulled = false;
  lights.instanceMatrix.setUsage(T.DynamicDrawUsage);
  highway.add(lights);
  const glowGeo = new T.PlaneGeometry(1.4, 0.6);
  const glowMat = new T.MeshBasicMaterial({ color: 0xffcc88, transparent: true, opacity: 0.55, blending: T.AdditiveBlending, side: T.DoubleSide, depthWrite: false });
  const GLOW_COUNT = 40;
  const glows = new T.InstancedMesh(glowGeo, glowMat, GLOW_COUNT);
  glows.frustumCulled = false;
  glows.instanceMatrix.setUsage(T.DynamicDrawUsage);
  highway.add(glows);

  function makePalmGeo() {
    const geos = [];
    const trunk = new T.CylinderGeometry(0.18, 0.28, 6.5, 5);
    trunk.translate(0, 3.25, 0);
    geos.push(trunk);
    for (let i = 0; i < 7; i++) {
      const a = (i / 7) * Math.PI * 2;
      const frond = new T.ConeGeometry(0.35, 3.2, 4);
      frond.rotateZ(Math.PI / 2.4);
      frond.translate(1.6, 6.4 - (i % 2) * 0.2, 0);
      frond.rotateY(a);
      geos.push(frond);
    }
    let totalVerts = 0;
    for (const g of geos) totalVerts += g.attributes.position.count;
    const pos = new Float32Array(totalVerts * 3);
    const norm = new Float32Array(totalVerts * 3);
    const idxArr = [];
    let vOff = 0;
    for (const g of geos) {
      const pArr = g.attributes.position.array;
      const nArr = g.attributes.normal.array;
      pos.set(pArr, vOff * 3);
      norm.set(nArr, vOff * 3);
      if (g.index) { for (let i = 0; i < g.index.count; i++) idxArr.push(g.index.array[i] + vOff); }
      else { for (let i = 0; i < g.attributes.position.count; i++) idxArr.push(i + vOff); }
      vOff += g.attributes.position.count;
    }
    const bg = new T.BufferGeometry();
    bg.setAttribute('position', new T.BufferAttribute(pos, 3));
    bg.setAttribute('normal', new T.BufferAttribute(norm, 3));
    bg.setIndex(idxArr);
    return bg;
  }
  const palmGeo = makePalmGeo();
  const palmMat = lambert({ color: 0x1f6a3a });
  const PALM_COUNT = 60;
  const palms = new T.InstancedMesh(palmGeo, palmMat, PALM_COUNT);
  palms.frustumCulled = false;
  palms.instanceMatrix.setUsage(T.DynamicDrawUsage);
  highway.add(palms);

  function makeSignGeo() {
    const geos = [];
    const legL = new T.BoxGeometry(0.6, 8.5, 0.6); legL.translate(-8, 4.25, 0); geos.push(legL);
    const legR = new T.BoxGeometry(0.6, 8.5, 0.6); legR.translate(8, 4.25, 0); geos.push(legR);
    const beam = new T.BoxGeometry(18, 0.7, 0.8); beam.translate(0, 8.2, 0); geos.push(beam);
    const board = new T.BoxGeometry(7, 2.4, 0.3); board.translate(0, 6.6, 0.2); geos.push(board);
    let totalVerts = 0;
    for (const g of geos) totalVerts += g.attributes.position.count;
    const pos = new Float32Array(totalVerts * 3);
    const norm = new Float32Array(totalVerts * 3);
    const idxArr = [];
    let vOff = 0;
    for (const g of geos) {
      pos.set(g.attributes.position.array, vOff * 3);
      norm.set(g.attributes.normal.array, vOff * 3);
      if (g.index) { for (let i = 0; i < g.index.count; i++) idxArr.push(g.index.array[i] + vOff); }
      else { for (let i = 0; i < g.attributes.position.count; i++) idxArr.push(i + vOff); }
      vOff += g.attributes.position.count;
    }
    const bg = new T.BufferGeometry();
    bg.setAttribute('position', new T.BufferAttribute(pos, 3));
    bg.setAttribute('normal', new T.BufferAttribute(norm, 3));
    bg.setIndex(idxArr);
    return bg;
  }
  const signGeo = makeSignGeo();
  const signMat = lambert({ color: 0x5a4a72 });
  const SIGN_COUNT = 6;
  const signs = new T.InstancedMesh(signGeo, signMat, SIGN_COUNT);
  signs.frustumCulled = false;
  signs.instanceMatrix.setUsage(T.DynamicDrawUsage);
  highway.add(signs);
  const signFaceGeo = new T.PlaneGeometry(6.4, 1.8);
  const signFaceMat = new T.MeshBasicMaterial({ color: 0x3af2ff, transparent: true, opacity: 0.35, blending: T.AdditiveBlending, side: T.DoubleSide, depthWrite: false });
  const signFaces = new T.InstancedMesh(signFaceGeo, signFaceMat, SIGN_COUNT);
  signFaces.frustumCulled = false;
  signFaces.instanceMatrix.setUsage(T.DynamicDrawUsage);
  highway.add(signFaces);

  const hwyTowerGeo = new T.BoxGeometry(1, 1, 1);
  const hwyTowerMat = new T.ShaderMaterial({
    fog: false,
    vertexShader: `
      attribute vec4 instData;
      varying vec2 vUv; varying vec3 vNormalW; varying vec4 vData;
      void main(){
        vUv = uv; vData = instData;
        vNormalW = normalize(mat3(modelMatrix * instanceMatrix) * normal);
        vec4 lp = instanceMatrix * vec4(position,1.0);
        gl_Position = projectionMatrix * modelViewMatrix * lp;
      }
    `,
    fragmentShader: `
      varying vec2 vUv; varying vec3 vNormalW; varying vec4 vData;
      void main(){
        float palette = vData.x; float wnd = vData.z;
        vec3 base = mix(vec3(0.07,0.02,0.12), vec3(0.22,0.07,0.24), palette);
        float vertical = 1.0 - abs(normalize(vNormalW).y);
        float wx = fract(vUv.x * (5.0 + floor(wnd*5.0)));
        float wy = fract(vUv.y * (6.0 + floor(palette*8.0)));
        float win = step(0.30, wx) * step(0.28, wy);
        float lit = step(0.5, fract(sin(floor(vUv.x*18.0 + wnd*10.0) * 12.9898 + floor(vUv.y*24.0) * 78.233) * 43758.5453));
        vec3 emit = mix(vec3(1.0,0.7,0.35), vec3(0.4,0.9,1.0), step(0.65,wnd));
        vec3 col = base + emit * win * vertical * (0.25 + 0.45*lit);
        gl_FragColor = vec4(col, 1.0);
      }
    `
  });
  const HWY_TOWER_COUNT = 36;
  const hwyTowers = new T.InstancedMesh(hwyTowerGeo, hwyTowerMat, HWY_TOWER_COUNT);
  hwyTowers.instanceMatrix.setUsage(T.DynamicDrawUsage);
  hwyTowers.frustumCulled = false;
  const hwyTowerData = new Float32Array(HWY_TOWER_COUNT * 4);
  hwyTowerGeo.setAttribute('instData', new T.InstancedBufferAttribute(hwyTowerData, 4));
  highway.add(hwyTowers);

  // ---------- UPDATE / RECYCLING ----------
  const dummy = new T.Object3D();
  const up = new T.Vector3(0, 1, 0);
  const zAxis = new T.Vector3(0, 0, 1);
  const _cam = new T.Vector3();
  let lastMode = '';
  let lastSeed = -1;

  function fract(x) { return x - Math.floor(x); }
  function hash1(n) { return fract(Math.sin(n) * 43758.5453123); }

  function setCityBounds(g) {
    // city bounds from roads (grid lines). Fallback if missing.
    const xs = g && g.roads && Array.isArray(g.roads.xs) ? g.roads.xs : null;
    const zs = g && g.roads && Array.isArray(g.roads.zs) ? g.roads.zs : null;
    let minX = -120, maxX = 120, minZ = -120, maxZ = 120;
    if (xs && xs.length) { minX = Math.min(...xs); maxX = Math.max(...xs); }
    if (zs && zs.length) { minZ = Math.min(...zs); maxZ = Math.max(...zs); }
    // expand slightly to cover blocks (roads are edges; buildings sit between)
    // heuristically include margin of one block if possible
    if (xs && xs.length > 1) {
      let step = 40;
      for (let i = 1; i < xs.length; i++) { const d = Math.abs(xs[i]-xs[i-1]); if (d > 1) { step = d; break; } }
      minX -= step * 0.5; maxX += step * 0.5;
    }
    if (zs && zs.length > 1) {
      let step = 40;
      for (let i = 1; i < zs.length; i++) { const d = Math.abs(zs[i]-zs[i-1]); if (d > 1) { step = d; break; } }
      minZ -= step * 0.5; maxZ += step * 0.5;
    }
    waterMat.uniforms.cityMin.value.set(minX, minZ);
    waterMat.uniforms.cityMax.value.set(maxX, maxZ);
    return { minX, maxX, minZ, maxZ };
  }

  function recycleHighway(g, bounds) {
    const camZ = g.player ? g.player.z : 0;
    const cfg = (g.config && g.config.road) ? g.config.road : {};
    const laneWidth = Number(cfg.LaneWidth ?? 3.2);
    const laneCount = Number(cfg.LaneCount ?? 5);
    const roadWidth = laneWidth * laneCount;
    const roadLen = 520;
    const baseZ = Math.floor(camZ / 40) * 40;

    if (baseZ===lastBase) return;
    lastBase=baseZ;
    floor.position.set(0,-.55,baseZ);
    roadMesh.scale.set(roadWidth + 2.0, roadLen, 1);
    roadMesh.position.set(0, 0.01, baseZ);

    shoulderL.scale.set(2.2, roadLen, 1);
    shoulderR.scale.set(2.2, roadLen, 1);
    shoulderL.position.set(-roadWidth / 2 - 1.1, 0.005, baseZ);
    shoulderR.position.set(roadWidth / 2 + 1.1, 0.005, baseZ);

    // Lane dashes: only interior lane separators
    const dashSpacing = 10;
    const dashCountZ = Math.ceil(roadLen / dashSpacing) + 2;
    const separators = Math.max(0, laneCount - 1);
    let mi = 0;
    for (let s = 0; s < separators; s++) {
      const x = -roadWidth / 2 + laneWidth * (s + 1);
      for (let i = 0; i < dashCountZ && mi < MARK_COUNT; i++) {
        const z = baseZ - roadLen / 2 + i * dashSpacing + ((Math.floor(baseZ / dashSpacing) % 2) * 0);
        dummy.position.set(x, 0.02, z);
        dummy.rotation.set(-Math.PI / 2, 0, 0);
        dummy.scale.set(1, 1, 1);
        dummy.updateMatrix();
        marks.setMatrixAt(mi++, dummy.matrix);
      }
    }
    // hide unused
    for (let i = mi; i < MARK_COUNT; i++) {
      dummy.position.set(0, -999, 0); dummy.rotation.set(0,0,0); dummy.scale.set(1,1,1); dummy.updateMatrix(); marks.setMatrixAt(i, dummy.matrix);
    }
    marks.instanceMatrix.needsUpdate = true;

    // Edge lines (solid-ish segments)
    let ei = 0;
    const edgeSpacing = 6;
    const edgeCountZ = Math.ceil(roadLen / edgeSpacing) + 2;
    for (const side of [-1, 1]) {
      const x = side * (roadWidth / 2 - 0.15);
      for (let i = 0; i < edgeCountZ && ei < EDGE_COUNT; i++) {
        const z = Math.floor((baseZ-roadLen/2)/edgeSpacing)*edgeSpacing + i * edgeSpacing;
        dummy.position.set(x, 0.022, z);
        dummy.rotation.set(-Math.PI / 2, 0, 0);
        dummy.scale.set(1, 1, 1);
        dummy.updateMatrix();
        edges.setMatrixAt(ei++, dummy.matrix);
      }
    }
    for (let i = ei; i < EDGE_COUNT; i++) {
      dummy.position.set(0, -999, 0); dummy.rotation.set(0,0,0); dummy.scale.set(1,1,1); dummy.updateMatrix(); edges.setMatrixAt(i, dummy.matrix);
    }
    edges.instanceMatrix.needsUpdate = true;

    // Guardrails
    let ri = 0;
    const railSpacing = 8.5;
    const railCountZ = Math.ceil(roadLen / railSpacing) + 2;
    for (const side of [-1, 1]) {
      const x = side * (roadWidth / 2 + 1.8);
      for (let i = 0; i < railCountZ && ri < RAIL_COUNT; i++) {
        const z = Math.floor((baseZ-roadLen/2)/railSpacing)*railSpacing + i * railSpacing;
        dummy.position.set(x, 0.45, z);
        dummy.rotation.set(0, 0, 0);
        dummy.scale.set(1, 1, 1);
        dummy.updateMatrix();
        rails.setMatrixAt(ri++, dummy.matrix);
      }
    }
    for (let i = ri; i < RAIL_COUNT; i++) {
      dummy.position.set(0, -999, 0); dummy.scale.set(1,1,1); dummy.rotation.set(0,0,0); dummy.updateMatrix(); rails.setMatrixAt(i, dummy.matrix);
    }
    rails.instanceMatrix.needsUpdate = true;

    // Streetlights
    const lightSpacing = 36;
    const lightSlots = Math.ceil(roadLen / lightSpacing) + 2;
    let li = 0;
    for (const side of [-1, 1]) {
      const x = side * (roadWidth / 2 + 4.2);
      for (let i = 0; i < lightSlots && li < LIGHT_COUNT; i++) {
        const z = Math.floor((baseZ-roadLen/2)/lightSpacing)*lightSpacing + i * lightSpacing;
        dummy.position.set(x, 0, z);
        dummy.rotation.set(0, side < 0 ? 0 : Math.PI, 0);
        dummy.scale.set(1, 1, 1);
        dummy.updateMatrix();
        lights.setMatrixAt(li, dummy.matrix);
        // glow plane near lamp head
        const gx = x + (side < 0 ? 1.5 : -1.5);
        dummy.position.set(gx, 7.0, z);
        dummy.rotation.set(0, 0, 0);
        dummy.scale.set(1, 1, 1);
        dummy.updateMatrix();
        glows.setMatrixAt(li, dummy.matrix);
        li++;
      }
    }
    for (let i = li; i < LIGHT_COUNT; i++) {
      dummy.position.set(0, -999, 0); dummy.rotation.set(0,0,0); dummy.scale.set(1,1,1); dummy.updateMatrix(); lights.setMatrixAt(i, dummy.matrix); glows.setMatrixAt(i, dummy.matrix);
    }
    lights.instanceMatrix.needsUpdate = true;
    glows.instanceMatrix.needsUpdate = true;

    // Palms along both sides
    const palmSpacing = 18;
    const palmSlots = Math.ceil(roadLen / palmSpacing) + 2;
    let pi = 0;
    for (const side of [-1, 1]) {
      const xBase = side * (roadWidth / 2 + 5.6);
      for (let i = 0; i < palmSlots && pi < PALM_COUNT; i++) {
        const z = Math.floor((baseZ-roadLen/2)/palmSpacing)*palmSpacing + i * palmSpacing;
        const jitter = (hash1(Math.floor(z * 0.5) + side * 13.7) - 0.5) * 2.2;
        const lean = (hash1(Math.floor(z * 0.3) + side * 7.1) - 0.5) * 0.18;
        const scale = 0.85 + hash1(Math.floor(z * 0.7) + side * 3.3) * 0.5;
        dummy.position.set(xBase + jitter * 0.4, -0.1, z + jitter);
        dummy.rotation.set(lean, side < 0 ? 0.4 : -0.4 + Math.PI, 0);
        dummy.scale.set(scale, scale, scale);
        dummy.updateMatrix();
        palms.setMatrixAt(pi++, dummy.matrix);
      }
    }
    for (let i = pi; i < PALM_COUNT; i++) {
      dummy.position.set(0, -999, 0); dummy.rotation.set(0,0,0); dummy.scale.set(1,1,1); dummy.updateMatrix(); palms.setMatrixAt(i, dummy.matrix);
    }
    palms.instanceMatrix.needsUpdate = true;

    // Overpass signs
    const signSpacing = 180;
    let si = 0;
    for (let i = -1; i < 5 && si < SIGN_COUNT; i++) {
      const z = Math.floor(baseZ / signSpacing) * signSpacing + i * signSpacing;
      if (z < baseZ - roadLen / 2 - 20 || z > baseZ + roadLen / 2 + 20) continue;
      dummy.position.set(0, 0, z);
      dummy.rotation.set(0, 0, 0);
      dummy.scale.set(1, 1, 1);
      dummy.updateMatrix();
      signs.setMatrixAt(si, dummy.matrix);
      dummy.position.set(0, 6.6, z + 0.38);
      dummy.rotation.set(0, 0, 0);
      dummy.scale.set(1, 1, 1);
      dummy.updateMatrix();
      signFaces.setMatrixAt(si, dummy.matrix);
      si++;
    }
    for (let i = si; i < SIGN_COUNT; i++) {
      dummy.position.set(0, -999, 0); dummy.rotation.set(0,0,0); dummy.scale.set(1,1,1); dummy.updateMatrix(); signs.setMatrixAt(i, dummy.matrix); signFaces.setMatrixAt(i, dummy.matrix);
    }
    signs.instanceMatrix.needsUpdate = true;
    signFaces.instanceMatrix.needsUpdate = true;

    // Distant towers along highway
    let ti = 0;
    const towerSpacing = 34;
    const towerSlots = Math.ceil(roadLen / towerSpacing) + 2;
    for (const side of [-1, 1]) {
      for (let i = 0; i < towerSlots && ti < HWY_TOWER_COUNT; i++) {
        const z = Math.floor((baseZ-roadLen/2)/towerSpacing)*towerSpacing + i * towerSpacing;
        const n = hash1(Math.floor(z * 0.13) + side * 99.1);
        const x = side * (28 + n * 55);
        const h = 12 + hash1(Math.floor(z * 0.17) + side * 51.7) * 45;
        const w = 6 + hash1(Math.floor(z * 0.19) + side * 21.3) * 10;
        const d = 6 + hash1(Math.floor(z * 0.23) + side * 11.9) * 10;
        dummy.position.set(x, h / 2 - 1.5, z);
        dummy.rotation.set(0, hash1(Math.floor(z * 0.11) + side * 5.5) * Math.PI, 0);
        dummy.scale.set(w, h, d);
        dummy.updateMatrix();
        hwyTowers.setMatrixAt(ti, dummy.matrix);
        hwyTowerData[ti * 4 + 0] = hash1(Math.floor(z * 0.31) + side * 2.2);
        hwyTowerData[ti * 4 + 1] = 0;
        hwyTowerData[ti * 4 + 2] = hash1(Math.floor(z * 0.27) + side * 8.4);
        hwyTowerData[ti * 4 + 3] = h / 60;
        ti++;
      }
    }
    for (let i = ti; i < HWY_TOWER_COUNT; i++) {
      dummy.position.set(0, -999, 0); dummy.rotation.set(0,0,0); dummy.scale.set(1,1,1); dummy.updateMatrix(); hwyTowers.setMatrixAt(i, dummy.matrix);
      hwyTowerData[i * 4 + 3] = 0;
    }
    hwyTowers.instanceMatrix.needsUpdate = true;
    hwyTowerGeo.attributes.instData.needsUpdate = true;
    hwyTowerGeo.attributes.instData.needsUpdate = true;
  }

  function updateCity(g, dt) {
    const t = (g && g.time) ? g.time : 0;
    waterMat.uniforms.time.value = t;
    const dummy2 = dummy;
    for (let i = 0; i < hoverCount; i++) {
      const h = hoverData[i];
      h.angle += h.speed * dt;
      const x = Math.cos(h.angle) * h.radius;
      const z = Math.sin(h.angle) * h.radius;
      const bob = Math.sin(t * 0.7 + i * 1.7) * 1.5;
      dummy2.position.set(x, h.y + bob, z);
      dummy2.rotation.set(0, -h.angle + Math.PI / 2, 0);
      dummy2.scale.set(h.s, h.s, h.s);
      dummy2.updateMatrix();
      hovers.setMatrixAt(i, dummy2.matrix);
    }
    hovers.instanceMatrix.needsUpdate = true;

    for (let i = 0; i < beaconCount; i++) {
      const b = beaconBase[i];
      const pulse = 0.7 + 0.3 * (0.5 + 0.5 * Math.sin(t * b.speed + b.phase));
      dummy2.position.set(b.x, b.y, b.z);
      dummy2.rotation.set(0, 0, 0);
      dummy2.scale.set(1.2 * pulse, 0.6 * pulse, 1.2 * pulse);
      dummy2.updateMatrix();
      beacons.setMatrixAt(i, dummy2.matrix);
    }
    beacons.instanceMatrix.needsUpdate = true;
  }

  return function update(g, dt, settings) {
    const mode = g && g.mode ? g.mode : 'city';
    const isHighway = mode === 'road' || mode === 'daily';
    const camPos = (g && g.player) ? g.player : { x: 0, y: 0, z: 0 };
    _cam.set(camPos.x || 0, camPos.y || 0, camPos.z || 0);

    sky.position.copy(_cam);
    placeSun(_cam);
    water.position.set(_cam.x, -0.25, _cam.z);

    const bounds = setCityBounds(g || {});

    if (isHighway) {
      highway.visible = true;
      skylineGroup.visible = false;
      water.visible = false;
      const sector = Math.max(0, Math.min(3, (g && g.sector) | 0));
      const edgeColors = [0xff4fd8, 0x35e7f2, 0xffb703, 0xa855f7];
      const railColors = [0x3af2ff, 0x60a5fa, 0xfb7185, 0xc084fc];
      if (typeof edgeMat !== 'undefined' && edgeMat?.color) edgeMat.color.setHex(edgeColors[sector]);
      if (typeof railMat !== 'undefined' && railMat?.color) railMat.color.setHex(railColors[sector]);
      recycleHighway(g || {}, bounds);
    } else {
      highway.visible = false;
      skylineGroup.visible = true;
      water.visible = true;
      waterMat.uniforms.enabled.value = 1.0;
      skylineGroup.position.set(_cam.x * 0.06, 0, _cam.z * 0.06);
      updateCity(g || {}, dt || 0);
    }

    lastMode = mode;
    lastSeed = (g && typeof g.seed === 'number') ? g.seed : lastSeed;
  };
}
