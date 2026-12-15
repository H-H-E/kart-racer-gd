/**
 * Browser WebAudio engine for PAIN TAXI web release.
 *
 * Mirrors the Godot AudioManager.cs + VehicleAudioController.cs behaviour using
 * the project's shipped (git-tracked) audio assets. No external modules.
 *
 * FILES NEEDED (parent must copy these to identical /assets/audio/... paths):
 *   UI:
 *     /assets/audio/ui/confirm.ogg
 *   Gameplay:
 *     /assets/audio/gameplay/pickup_enter.ogg
 *     /assets/audio/gameplay/cash.ogg
 *     /assets/audio/gameplay/countdown_tick.ogg
 *     /assets/audio/gameplay/countdown_go.ogg
 *     /assets/audio/gameplay/respawn.ogg
 *     /assets/audio/gameplay/match_lose.ogg
 *   Vehicles:
 *     /assets/audio/vehicles/collision_heavy_01.ogg
 *     /assets/audio/vehicles/collision_heavy_02.ogg
 *     /assets/audio/vehicles/collision_heavy_03.ogg
 *     /assets/audio/vehicles/tire_skid.wav
 *     /assets/audio/vehicles/engine_idle.wav
 *     /assets/audio/vehicles/engine_drive.wav
 *   Weapons:
 *     /assets/audio/weapons/assault_fire.ogg
 *   Ambience:
 *     /assets/audio/ambience/city_traffic.ogg
 *     /assets/audio/ambience/neon_city.ogg
 *     /assets/audio/ambience/industrial_machine.ogg
 *   Music:
 *     /assets/audio/music/game/PTX_01_MeterGlow_B.ogg
 *     /assets/audio/music/game/PTX_03_FlagfallFever_B.ogg
 *     /assets/audio/music/game/PTX_04_RushHourRiot_B.ogg
 *     /assets/audio/music/game/PTX_11_PaidInFull_A.ogg
 *
 * Avoids raw master audio (audio_masters/) and uses only git-tracked files.
 * All paths are root-relative (no absolute http(s) URLs).
 */

const clamp = (v, lo = 0, hi = 1) => Math.max(lo, Math.min(hi, v));
const clamp01 = (v) => clamp(Number.isFinite(v) ? v : 0, 0, 1);
const dbToGain = (db) => Math.pow(10, db / 20);
const smoothstep = (e0, e1, x) => {
  const t = clamp((x - e0) / (e1 - e0), 0, 1);
  return t * t * (3 - 2 * t);
};
const lerp = (a, b, t) => a + (b - a) * t;

const ONE_SHOTS = {
  click: ['/assets/audio/ui/confirm.ogg'],
  pickup: ['/assets/audio/gameplay/pickup_enter.ogg'],
  cash: ['/assets/audio/gameplay/cash.ogg'],
  crash: [
    '/assets/audio/vehicles/collision_heavy_01.ogg',
    '/assets/audio/vehicles/collision_heavy_02.ogg',
    '/assets/audio/vehicles/collision_heavy_03.ogg',
  ],
  boost: ['/assets/audio/gameplay/countdown_go.ogg'],
  end: ['/assets/audio/gameplay/match_lose.ogg'],
  countdown: ['/assets/audio/gameplay/countdown_tick.ogg'],
  go: ['/assets/audio/gameplay/countdown_go.ogg'],
  repair: ['/assets/audio/gameplay/respawn.ogg'],
  near: ['/assets/audio/gameplay/pickup_enter.ogg'],
  fire: ['/assets/audio/weapons/assault_fire.ogg'],
  drift: ['/assets/audio/vehicles/tire_skid.wav'],
};

export class AudioBus {
  constructor() {
    this.ctx = null;
    this.masterGain = null;
    this.musicGain = null;
    this.effectsGain = null;

    this.unlocked = false;
    this.disposed = false;

    this.volumes = { master: 1, music: 1, effects: 1 };

    // buffer cache
    this.buffers = new Map();
    this.loading = new Map();

    // loop sources
    this.engineReady = false;
    this.engineLoading = false;
    this.engineIdleSource = null;
    this.engineIdleGain = null;
    this.engineDriveSource = null;
    this.engineDriveGain = null;
    this.engineSkidSource = null;
    this.engineSkidGain = null;
    this.engineIdleGainCur = 0;
    this.engineDriveGainCur = 0;
    this.engineSkidGainCur = 0;

    this.ambienceReady = false;
    this.ambienceLoading = false;
    this.citySource = null;
    this.cityGain = null;
    this.neonSource = null;
    this.neonGain = null;
    this.industrialSource = null;
    this.industrialGain = null;
    this.cityGainCur = dbToGain(-34);
    this.neonGainCur = dbToGain(-24);
    this.industrialGainCur = dbToGain(-46);

    // music
    this.musicGroup = null;
    this.currentMusicUrl = null;
    this.currentMusicSource = null;
    this.currentMusicGain = null;
    this.musicSwitching = false;

    this.lastUpdate = 0;
    this.lastScreen = null;
  }

  async unlock() {
    if (this.disposed) return;
    if (!this.ctx) {
      const Ctx = window.AudioContext || window.webkitAudioContext;
      if (!Ctx) return;
      this.ctx = new Ctx();
      this.masterGain = this.ctx.createGain();
      this.musicGain = this.ctx.createGain();
      this.effectsGain = this.ctx.createGain();
      this.musicGain.connect(this.masterGain);
      this.effectsGain.connect(this.masterGain);
      this.masterGain.connect(this.ctx.destination);
      this.applyVolumes();
    }
    if (this.ctx.state === 'suspended') {
      try { await this.ctx.resume(); } catch (e) { /* ignore */ }
    }
    this.unlocked = true;
  }

  applyVolumes() {
    if (!this.ctx) return;
    this.masterGain.gain.value = clamp01(this.volumes.master);
    this.musicGain.gain.value = clamp01(this.volumes.music);
    this.effectsGain.gain.value = clamp01(this.volumes.effects);
  }

  volume(master, music, effects) {
    this.volumes.master = clamp01(master);
    this.volumes.music = clamp01(music);
    this.volumes.effects = clamp01(effects);
    this.applyVolumes();
  }

  async loadBuffer(url) {
    if (this.buffers.has(url)) return this.buffers.get(url);
    if (this.loading.has(url)) return this.loading.get(url);
    const p = (async () => {
      const res = await fetch(url);
      if (!res.ok) throw new Error('fetch failed ' + url);
      const arr = await res.arrayBuffer();
      const buf = await this.ctx.decodeAudioData(arr);
      this.buffers.set(url, buf);
      this.loading.delete(url);
      return buf;
    })();
    this.loading.set(url, p);
    p.catch(() => { this.loading.delete(url); });
    return p;
  }

  play(key) {
    if (!this.unlocked || !this.ctx || this.disposed) return;
    const variants = ONE_SHOTS[key];
    if (!variants || !variants.length) return;
    const url = variants[Math.floor(Math.random() * variants.length)];
    this.playUrl(url).catch(() => { /* ignore */ });
  }

  async playUrl(url) {
    const buf = await this.loadBuffer(url);
    if (!buf || !this.ctx || this.disposed) return;
    const src = this.ctx.createBufferSource();
    src.buffer = buf;
    const gain = this.ctx.createGain();
    gain.gain.value = 1.0;
    src.connect(gain);
    gain.connect(this.effectsGain);
    src.start();
    src.onended = () => {
      try { src.disconnect(); } catch (e) { /* ignore */ }
      try { gain.disconnect(); } catch (e) { /* ignore */ }
    };
  }

  update(speedMps, drifting, boosting, screen) {
    if (!this.unlocked || !this.ctx || this.disposed) return;
    const now = performance.now() / 1000;
    let dt = this.lastUpdate ? now - this.lastUpdate : 1 / 60;
    if (!Number.isFinite(dt) || dt <= 0 || dt > 0.25) dt = 1 / 60;
    this.lastUpdate = now;

    const gameplayMix = screen === 'city' || screen === 'road' || screen === 'paused';

    this.ensureEngine();
    this.ensureAmbience();
    this.ensureMusic(screen);

    // Engine gains
    if (this.engineReady) {
      const maxSpeed = 28;
      const speedRatio = clamp((Number.isFinite(speedMps) ? speedMps : 0) / maxSpeed, 0, 1.15);
      const driveBlend = smoothstep(0.08, 0.82, speedRatio);
      const skidIntensity = (drifting && speedMps > 4) ? 0.9 : 0;

      let idleTargetDb, driveTargetDb, skidTargetDb;
      if (gameplayMix) {
        idleTargetDb = lerp(-7, -24, speedRatio);
        driveTargetDb = lerp(-42, -7, driveBlend);
        skidTargetDb = lerp(-60, -6, skidIntensity);
        if (boosting) driveTargetDb += 3;
      } else {
        idleTargetDb = -60;
        driveTargetDb = -60;
        skidTargetDb = -60;
      }

      const idleTarget = dbToGain(idleTargetDb);
      const driveTarget = dbToGain(driveTargetDb);
      const skidTarget = dbToGain(skidTargetDb);

      const blend = 1 - Math.exp(-8 * dt);
      this.engineIdleGainCur += (idleTarget - this.engineIdleGainCur) * blend;
      this.engineDriveGainCur += (driveTarget - this.engineDriveGainCur) * blend;
      this.engineSkidGainCur += (skidTarget - this.engineSkidGainCur) * blend;

      if (this.engineIdleGain) this.engineIdleGain.gain.value = this.engineIdleGainCur;
      if (this.engineDriveGain) this.engineDriveGain.gain.value = this.engineDriveGainCur;
      if (this.engineSkidGain) this.engineSkidGain.gain.value = this.engineSkidGainCur;

      const idlePitch = 0.78 + speedRatio * 0.48;
      const drivePitch = 0.72 + speedRatio * 0.72 + (boosting ? 0.15 : 0);
      const skidPitch = lerp(0.88, 1.18, skidIntensity);
      if (this.engineIdleSource) this.engineIdleSource.playbackRate.value = idlePitch;
      if (this.engineDriveSource) this.engineDriveSource.playbackRate.value = drivePitch;
      if (this.engineSkidSource) this.engineSkidSource.playbackRate.value = skidPitch;
    }

    // Ambience gains
    if (this.ambienceReady) {
      const cityTarget = dbToGain(gameplayMix ? -24 : -34);
      const neonTarget = dbToGain(gameplayMix ? -31 : -24);
      const industrialTarget = dbToGain(gameplayMix ? -34 : -46);
      const blend = 1 - Math.exp(-4 * dt);
      this.cityGainCur += (cityTarget - this.cityGainCur) * blend;
      this.neonGainCur += (neonTarget - this.neonGainCur) * blend;
      this.industrialGainCur += (industrialTarget - this.industrialGainCur) * blend;
      if (this.cityGain) this.cityGain.gain.value = this.cityGainCur;
      if (this.neonGain) this.neonGain.gain.value = this.neonGainCur;
      if (this.industrialGain) this.industrialGain.gain.value = this.industrialGainCur;
    }
  }

  ensureEngine() {
    if (this.engineReady || this.engineLoading || this.disposed || !this.ctx) return;
    this.engineLoading = true;
    (async () => {
      try {
        const [idle, drive, skid] = await Promise.all([
          this.loadBuffer('/assets/audio/vehicles/engine_idle.wav'),
          this.loadBuffer('/assets/audio/vehicles/engine_drive.wav'),
          this.loadBuffer('/assets/audio/vehicles/tire_skid.wav'),
        ]);
        if (this.disposed || !this.ctx) return;
        // idle
        this.engineIdleSource = this.ctx.createBufferSource();
        this.engineIdleSource.buffer = idle;
        this.engineIdleSource.loop = true;
        this.engineIdleGain = this.ctx.createGain();
        this.engineIdleGain.gain.value = 0;
        this.engineIdleSource.connect(this.engineIdleGain);
        this.engineIdleGain.connect(this.effectsGain);
        this.engineIdleSource.start();
        // drive
        this.engineDriveSource = this.ctx.createBufferSource();
        this.engineDriveSource.buffer = drive;
        this.engineDriveSource.loop = true;
        this.engineDriveGain = this.ctx.createGain();
        this.engineDriveGain.gain.value = 0;
        this.engineDriveSource.connect(this.engineDriveGain);
        this.engineDriveGain.connect(this.effectsGain);
        this.engineDriveSource.start();
        // skid
        this.engineSkidSource = this.ctx.createBufferSource();
        this.engineSkidSource.buffer = skid;
        this.engineSkidSource.loop = true;
        this.engineSkidGain = this.ctx.createGain();
        this.engineSkidGain.gain.value = 0;
        this.engineSkidSource.connect(this.engineSkidGain);
        this.engineSkidGain.connect(this.effectsGain);
        this.engineSkidSource.start();
        this.engineReady = true;
      } catch (e) {
        // eslint-disable-next-line no-console
        console.warn('AudioBus engine load failed', e);
      } finally {
        this.engineLoading = false;
      }
    })();
  }

  ensureAmbience() {
    if (this.ambienceReady || this.ambienceLoading || this.disposed || !this.ctx) return;
    this.ambienceLoading = true;
    (async () => {
      try {
        const [city, neon, industrial] = await Promise.all([
          this.loadBuffer('/assets/audio/ambience/city_traffic.ogg'),
          this.loadBuffer('/assets/audio/ambience/neon_city.ogg'),
          this.loadBuffer('/assets/audio/ambience/industrial_machine.ogg'),
        ]);
        if (this.disposed || !this.ctx) return;
        this.citySource = this.ctx.createBufferSource();
        this.citySource.buffer = city;
        this.citySource.loop = true;
        this.cityGain = this.ctx.createGain();
        this.cityGain.gain.value = this.cityGainCur;
        this.citySource.connect(this.cityGain);
        this.cityGain.connect(this.effectsGain);
        this.citySource.start();

        this.neonSource = this.ctx.createBufferSource();
        this.neonSource.buffer = neon;
        this.neonSource.loop = true;
        this.neonGain = this.ctx.createGain();
        this.neonGain.gain.value = this.neonGainCur;
        this.neonSource.connect(this.neonGain);
        this.neonGain.connect(this.effectsGain);
        this.neonSource.start();

        this.industrialSource = this.ctx.createBufferSource();
        this.industrialSource.buffer = industrial;
        this.industrialSource.loop = true;
        this.industrialGain = this.ctx.createGain();
        this.industrialGain.gain.value = this.industrialGainCur;
        this.industrialSource.connect(this.industrialGain);
        this.industrialGain.connect(this.effectsGain);
        this.industrialSource.start();

        this.ambienceReady = true;
      } catch (e) {
        console.warn('AudioBus ambience load failed', e);
      } finally {
        this.ambienceLoading = false;
      }
    })();
  }

  ensureMusic(screen) {
    if (this.disposed || !this.ctx || this.musicSwitching) return;
    const group = screen === 'menu' ? 'menu' : (screen === 'end' ? 'end' : this.station || 'gameplay');
    if (group === this.musicGroup) return;
    this.musicGroup = group;

    if (group === 'Exact Change' || group === 'Don’t Close Yet') {
      const track=group==='Exact Change'?'15_ExactChange':'16_DontCloseYet'
      this.switchMusic('/assets/audio/music/game/PTX_RADIO_'+track+'_A.ogg',true)
    } else if (group === 'menu') {
      this.switchMusic('/assets/audio/music/game/PTX_01_MeterGlow_B.ogg', true);
    } else if (group === 'end') {
      this.switchMusic('/assets/audio/music/game/PTX_11_PaidInFull_A.ogg', true);
    } else {
      if (this.currentMusicUrl !== '/assets/audio/music/game/PTX_03_FlagfallFever_B.ogg' &&
          this.currentMusicUrl !== '/assets/audio/music/game/PTX_04_RushHourRiot_B.ogg') {
        this.switchMusic('/assets/audio/music/game/PTX_03_FlagfallFever_B.ogg', false,
          '/assets/audio/music/game/PTX_04_RushHourRiot_B.ogg', 1.2);
      }
    }
  }

  async switchMusic(url, loop, nextUrl = null, crossfade = 1.2) {
    if (this.disposed || !this.ctx || this.musicSwitching) return;
    if (this.currentMusicUrl === url && this.currentMusicSource) return;
    this.musicSwitching = true;
    try {
      const buf = await this.loadBuffer(url);
      if (this.disposed || !this.ctx) return;
      const incomingSource = this.ctx.createBufferSource();
      incomingSource.buffer = buf;
      incomingSource.loop = loop;
      const incomingGain = this.ctx.createGain();
      incomingGain.gain.value = 0;
      incomingSource.connect(incomingGain);
      incomingGain.connect(this.musicGain);
      incomingSource.start();

      if (!loop && nextUrl) {
        incomingSource.onended = () => {
          this.switchMusic(nextUrl, true, null, 0.45).catch(() => { /* ignore */ });
        };
      }

      const outgoingSource = this.currentMusicSource;
      const outgoingGain = this.currentMusicGain;
      const now = this.ctx.currentTime;
      incomingGain.gain.cancelScheduledValues(now);
      incomingGain.gain.setValueAtTime(0, now);
      incomingGain.gain.linearRampToValueAtTime(1, now + crossfade);
      if (outgoingGain) {
        outgoingGain.gain.cancelScheduledValues(now);
        outgoingGain.gain.setValueAtTime(outgoingGain.gain.value, now);
        outgoingGain.gain.linearRampToValueAtTime(0, now + crossfade);
      }
      if (outgoingSource) {
        const delay = (crossfade + 0.1) * 1000;
        setTimeout(() => {
          try { outgoingSource.stop(); } catch (e) { /* ignore */ }
          try { outgoingSource.disconnect(); } catch (e) { /* ignore */ }
          try { outgoingGain.disconnect(); } catch (e) { /* ignore */ }
        }, delay);
      }

      this.currentMusicSource = incomingSource;
      this.currentMusicGain = incomingGain;
      this.currentMusicUrl = url;
    } catch (e) {
      console.warn('AudioBus music load failed', e);
    } finally {
      this.musicSwitching = false;
    }
  }

  dispose() {
    if (this.disposed) return;
    this.disposed = true;
    this.unlocked = false;

    const stopSource = (s) => {
      if (!s) return;
      try { s.stop(); } catch (e) { /* ignore */ }
      try { s.disconnect(); } catch (e) { /* ignore */ }
    };

    stopSource(this.engineIdleSource);
    stopSource(this.engineDriveSource);
    stopSource(this.engineSkidSource);
    stopSource(this.citySource);
    stopSource(this.neonSource);
    stopSource(this.industrialSource);
    stopSource(this.currentMusicSource);

    if (this.ctx) {
      try { this.ctx.close(); } catch (e) { /* ignore */ }
    }
    this.ctx = null;
    this.buffers.clear();
    this.loading.clear();
  }
}