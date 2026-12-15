/**
 * Browser input aggregator for the PAIN TAXI web release.
 *
 * Combines keyboard, gamepad and (on touch devices) an injected on-screen
 * control overlay into the shared `g.input` shape:
 *   { gas, steer, drift, boost, fire, repair }
 *
 * Discrete UI actions are delivered through the constructor callback as
 * 'pause' | 'reset' | 'camera' | 'mute' | 'start'.
 */
export class Input {
  constructor(onAction) {
    this.onAction = typeof onAction === 'function' ? onAction : () => {};

    this.keys = new Set();
    this._gpPrev = new Set();
    this.gamepadIndex = null;

    // remappable keyboard bindings (overrides persisted in localStorage)
    this._storageKey = 'pain_taxi_input_bindings';
    this.overrides = this._loadOverrides();

    this._defaultPrimary = {
      move_forward: 'KeyW',
      move_backward: 'KeyS',
      move_left: 'KeyA',
      move_right: 'KeyD',
      drift: 'Space',
      boost: 'ShiftLeft',
      fire: 'KeyF',
      repair: 'KeyE',
      pause: 'Escape',
      reset: 'KeyR',
      camera: 'KeyC',
      mute: 'KeyM',
      start: 'Enter',
    };
    this._alternates = {
      move_forward: ['ArrowUp'],
      move_backward: ['ArrowDown'],
      move_left: ['ArrowLeft'],
      move_right: ['ArrowRight'],
      boost: ['ShiftRight'],
      start: ['NumpadEnter'],
    };

    this._touchPressed = { gas: false, brake: false, drift: false, boost: false, fire: false, repair: false };
    this._stickSteer = 0;
    this._stickPointer = null;

    this.isTouch = this._detectTouch();
    this.touchRoot = null;
    this._styleEl = null;

    this._listeners = [];
    this._buildTouchControls();
    this._attachListeners();

    // cached per-source snapshots from last read()
    this._last = {
      keyboard: this._emptyState(),
      gamepad: this._emptyState(),
      touch: this._emptyState(),
    };
  }

  _emptyState() {
    return { gas: 0, steer: 0, drift: false, boost: false, fire: false, repair: false };
  }

  _detectTouch() {
    try {
      return (typeof window !== 'undefined') &&
        navigator.maxTouchPoints > 0 && matchMedia('(pointer:coarse)').matches;
    } catch (e) {
      return false;
    }
  }

  _loadOverrides() {
    try {
      const raw = window.localStorage.getItem('pain_taxi_input_bindings');
      if (!raw) return {};
      const parsed = JSON.parse(raw);
      return (parsed && typeof parsed === 'object') ? parsed : {};
    } catch (e) {
      return {};
    }
  }

  _saveOverrides() {
    try {
      window.localStorage.setItem('pain_taxi_input_bindings', JSON.stringify(this.overrides));
    } catch (e) { /* ignore */ }
  }

  get bindings() {
    const out = {};
    for (const action of Object.keys(this._defaultPrimary)) {
      out[action] = this.overrides[action] || this._defaultPrimary[action];
    }
    return out;
  }

  remap(action, code) {
    if (!action || !code || !Object.prototype.hasOwnProperty.call(this._defaultPrimary, action)) {
      return false;
    }
    this.overrides[action] = code;
    this._saveOverrides();
    return true;
  }

  _codesFor(action) {
    const primary = this.overrides[action] || this._defaultPrimary[action];
    const list = [primary];
    const alt = this._alternates[action];
    if (alt) for (const c of alt) list.push(c);
    return list;
  }

  _actionPressed(action) {
    const codes = this._codesFor(action);
    for (const c of codes) if (this.keys.has(c)) return true;
    return false;
  }

  _codeToAction(code) {
    for (const action of Object.keys(this._defaultPrimary)) {
      if (this._codesFor(action).indexOf(code) !== -1) return action;
    }
    return null;
  }

  _isFormField(target) {
    if (!target) return false;
    const tag = (target.tagName || '').toLowerCase();
    return tag === 'input' || tag === 'textarea' || tag === 'select' ||
      tag === 'button' || tag === 'a' || target.isContentEditable;
  }

  _attachListeners() {
    if (typeof window === 'undefined') return;
    const kd = (e) => {
      if (this._isFormField(e.target)) return;
      const code = e.code;
      if (!code) return;
      // only handle known bindings (avoid hijacking menu controls for unknown keys)
      const action = this._codeToAction(code);
      if (!action) return;
      // prevent default for game keys
      try { e.preventDefault(); } catch (err) { /* ignore */ }
      this.keys.add(code);
      if (action === 'pause' || action === 'reset' || action === 'camera' || action === 'mute' || action === 'start') {
        if (!e.repeat) this.onAction(action);
      }
    };
    const ku = (e) => {
      if (this._isFormField(e.target)) return;
      const code = e.code;
      if (!code) return;
      this.keys.delete(code);
    };
    const blur = () => { this.keys.clear(); this._resetTouch(); };
    const vis = () => { if (document.hidden) { this.keys.clear(); this._resetTouch(); } };

    window.addEventListener('keydown', kd, { passive: false });
    window.addEventListener('keyup', ku, { passive: true });
    window.addEventListener('blur', blur);
    document.addEventListener('visibilitychange', vis);

    this._listeners.push(['window', 'keydown', kd]);
    this._listeners.push(['window', 'keyup', ku]);
    this._listeners.push(['window', 'blur', blur]);
    this._listeners.push(['document', 'visibilitychange', vis]);
  }

  _buildTouchControls() {
    if (!this.isTouch || typeof document === 'undefined') return;
    // style
    const style = document.createElement('style');
    style.textContent = `
      #pain-touch-controls { position:fixed; inset:0; pointer-events:none; z-index:9998; font-family:system-ui,sans-serif; }
      #pain-touch-controls.hidden { display:none; }
      #pain-touch-controls .tc-pause { position:absolute; top:12px; right:12px; width:44px; height:44px; border-radius:12px; border:1px solid rgba(255,255,255,.35); background:rgba(8,10,24,.55); color:#fff; font-weight:700; pointer-events:auto; touch-action:none; backdrop-filter:blur(6px); }
      #pain-touch-controls .tc-stick { position:absolute; left:18px; bottom:18px; width:132px; height:132px; border-radius:50%; border:1px solid rgba(120,200,255,.45); background:radial-gradient(circle at 30% 30%, rgba(60,120,200,.35), rgba(8,10,24,.45)); pointer-events:auto; touch-action:none; box-shadow:0 0 18px rgba(80,160,255,.35); }
      #pain-touch-controls .tc-knob { position:absolute; left:50%; top:50%; width:52px; height:52px; margin:0; border-radius:50%; background:radial-gradient(circle at 30% 30%, #9fd6ff, #1b6fb3); box-shadow:0 0 12px rgba(120,200,255,.8); transform:translate(-50%,-50%); }
      #pain-touch-controls .tc-pad { position:absolute; right:18px; bottom:18px; display:grid; grid-template-columns:repeat(3,74px); grid-auto-rows:62px; gap:8px; pointer-events:auto; }
      #pain-touch-controls .tc-btn { border:none; border-radius:14px; color:#fff; font-weight:800; font-size:12px; letter-spacing:.04em; touch-action:none; background:linear-gradient(180deg, rgba(40,60,120,.85), rgba(8,10,24,.85)); box-shadow:0 4px 12px rgba(0,0,0,.45), inset 0 1px 0 rgba(255,255,255,.15); user-select:none; -webkit-user-select:none; }
      #pain-touch-controls .tc-btn:active, #pain-touch-controls .tc-btn.pressed { background:linear-gradient(180deg, rgba(120,60,200,.95), rgba(40,20,80,.95)); box-shadow:0 2px 8px rgba(120,60,200,.6); }
      #pain-touch-controls .tc-gas { grid-column:3; grid-row:1 / span 2; background:linear-gradient(180deg,#2dd4bf,#0f766e); }
      #pain-touch-controls .tc-brake { grid-column:2; grid-row:1 / span 2; background:linear-gradient(180deg,#fb7185,#9f1239); }
      #pain-touch-controls .tc-drift { grid-column:1; grid-row:1; }
      #pain-touch-controls .tc-boost { grid-column:1; grid-row:2; }
      #pain-touch-controls .tc-fire { grid-column:1; grid-row:3; }
      #pain-touch-controls .tc-repair { grid-column:2; grid-row:3; }
      @media (orientation: portrait) {
        #pain-touch-controls .tc-pad { grid-template-columns:repeat(2,min(19vw,78px));grid-auto-rows:min(7vh,60px); }
        #pain-touch-controls .tc-btn { margin:0; padding:3px; text-align:center; font-size:clamp(10px,3vw,12px) }
        #pain-touch-controls .tc-stick { left:3vw; width:min(37vw,130px);height:min(37vw,130px) }
        #pain-touch-controls .tc-drift { grid-column:1; grid-row:1; }
        #pain-touch-controls .tc-boost { grid-column:2; grid-row:1; }
        #pain-touch-controls .tc-gas { grid-column:2; grid-row:2 / span 2; }
        #pain-touch-controls .tc-fire { grid-column:1; grid-row:4; }
        #pain-touch-controls .tc-repair { grid-column:2; grid-row:4; }
        #pain-touch-controls .tc-brake { grid-column:1; grid-row:2 / span 2; }
      }
      @media (orientation: landscape) and (max-height: 600px) {
        #pain-touch-controls .tc-pad { grid-auto-rows:12vh; gap:5px; bottom:10px; right:10px; grid-template-columns:repeat(3,min(9vw,72px)) }
        #pain-touch-controls .tc-btn { margin:0; padding:2px; text-align:center; font-size:11px }
      }
    `;
    document.head.appendChild(style);
    this._styleEl = style;

    const root = document.createElement('div');
    root.id = 'pain-touch-controls';
    root.className = 'pain-touch hidden';
    root.innerHTML = `
      <button hidden class="tc-pause" type="button" aria-label="Pause">II</button>
      <div class="tc-stick"><div class="tc-knob"></div></div>
      <div class="tc-pad">
        <button class="tc-btn tc-drift" data-key="drift" type="button">DRIFT</button>
        <button class="tc-btn tc-boost" data-key="boost" type="button">BOOST</button>
        <button class="tc-btn tc-fire" data-key="fire" type="button">FIRE</button>
        <button class="tc-btn tc-repair" data-key="repair" type="button">REPAIR</button>
        <button class="tc-btn tc-brake" data-key="brake" type="button">BRAKE</button>
        <button class="tc-btn tc-gas" data-key="gas" type="button">GAS</button>
      </div>
    `;
    document.body.appendChild(root);
    this.touchRoot = root;

    const stick = root.querySelector('.tc-stick');
    const knob = root.querySelector('.tc-knob');
    const pauseBtn = root.querySelector('.tc-pause');

    const updateStick = (e) => {
      const rect = stick.getBoundingClientRect();
      const cx = rect.left + rect.width / 2;
      const cy = rect.top + rect.height / 2;
      const max = rect.width / 2 - 12;
      let dx = e.clientX - cx;
      let dy = e.clientY - cy;
      const dist = Math.hypot(dx, dy);
      if (dist > max && dist > 0) { const s = max / dist; dx *= s; dy *= s; }
      knob.style.transform = `translate(calc(-50% + ${dx}px), calc(-50% + ${dy}px))`;
      this._stickSteer = max > 0 ? Math.max(-1, Math.min(1, dx / max)) : 0;
    };
    const releaseStick = () => {
      this._stickPointer = null;
      this._stickSteer = 0;
      knob.style.transform = 'translate(-50%,-50%)';
    };

    stick.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      this._stickPointer = e.pointerId;
      try { stick.setPointerCapture(e.pointerId); } catch (err) { /* ignore */ }
      updateStick(e);
    }, { passive: false });
    stick.addEventListener('pointermove', (e) => {
      if (e.pointerId !== this._stickPointer) return;
      e.preventDefault();
      updateStick(e);
    }, { passive: false });
    stick.addEventListener('pointerup', (e) => {
      if (e.pointerId !== this._stickPointer) return;
      releaseStick();
    });
    stick.addEventListener('pointercancel', (e) => {
      if (e.pointerId !== this._stickPointer) return;
      releaseStick();
    });

    pauseBtn.addEventListener('pointerdown', (e) => {
      e.preventDefault();
      try { pauseBtn.setPointerCapture(e.pointerId); } catch (err) { /* ignore */ }
      this.onAction('pause');
    }, { passive: false });

    root.querySelectorAll('[data-key]').forEach((btn) => {
      const key = btn.dataset.key;
      const down = (e) => {
        e.preventDefault();
        try { btn.setPointerCapture(e.pointerId); } catch (err) { /* ignore */ }
        btn.classList.add('pressed');
        if (key === 'gas') this._touchPressed.gas = true;
        else if (key === 'brake') this._touchPressed.brake = true;
        else this._touchPressed[key] = true;
      };
      const up = (e) => {
        btn.classList.remove('pressed');
        if (key === 'gas') this._touchPressed.gas = false;
        else if (key === 'brake') this._touchPressed.brake = false;
        else this._touchPressed[key] = false;
      };
      btn.addEventListener('pointerdown', down, { passive: false });
      btn.addEventListener('pointerup', up);
      btn.addEventListener('pointercancel', up);
      btn.addEventListener('pointerleave', (e) => { if (e.pointerType === 'touch') up(e); });
    });
  }

  _resetTouch() {
    this._touchPressed = { gas: false, brake: false, drift: false, boost: false, fire: false, repair: false };
    this._stickSteer = 0;
    this._stickPointer = null;
    if (this.touchRoot) {
      const knob = this.touchRoot.querySelector('.tc-knob');
      if (knob) knob.style.transform = 'translate(-50%,-50%)';
      this.touchRoot.querySelectorAll('.pressed').forEach((el) => el.classList.remove('pressed'));
    }
  }

  show(playing) {
    if (!this.touchRoot) return;
    if (playing && this.isTouch) {
      this.touchRoot.classList.remove('hidden');
    } else {
      this.touchRoot.classList.add('hidden');
      this._resetTouch();
    }
  }

  clear() { this.keys.clear(); this._resetTouch() }

  dispose() {
    // remove listeners
    try {
      for (const [scope, evt, fn] of this._listeners) {
        const target = scope === 'window' ? window : document;
        target.removeEventListener(evt, fn);
      }
    } catch (e) { /* ignore */ }
    this._listeners = [];
    // remove touch DOM
    try {
      if (this.touchRoot && this.touchRoot.parentNode) this.touchRoot.parentNode.removeChild(this.touchRoot);
    } catch (e) { /* ignore */ }
    this.touchRoot = null;
    try {
      if (this._styleEl && this._styleEl.parentNode) this._styleEl.parentNode.removeChild(this._styleEl);
    } catch (e) { /* ignore */ }
    this._styleEl = null;
    this.keys.clear();
    this._resetTouch();
  }

  _readKeyboard() {
    const st = this._emptyState();
    if (this._actionPressed('move_forward')) st.gas += 1;
    if (this._actionPressed('move_backward')) st.gas -= 1;
    if (this._actionPressed('move_right')) st.steer += 1;
    if (this._actionPressed('move_left')) st.steer -= 1;
    st.drift = this._actionPressed('drift');
    st.boost = this._actionPressed('boost');
    st.fire = this._actionPressed('fire');
    st.repair = this._actionPressed('repair');
    st.gas = Math.max(-1, Math.min(1, st.gas));
    st.steer = Math.max(-1, Math.min(1, st.steer));
    return st;
  }

  _readGamepad() {
    const st = this._emptyState();
    if (typeof navigator === 'undefined' || !navigator.getGamepads) return st;
    let gps;
    try { gps = navigator.getGamepads(); } catch (e) { return st; }
    if (!gps) return st;
    let gp = null;
    if (this.gamepadIndex != null && gps[this.gamepadIndex]) {
      gp = gps[this.gamepadIndex];
    } else {
      for (let i = 0; i < gps.length; i++) {
        if (gps[i]) { this.gamepadIndex = i; gp = gps[i]; break; }
      }
    }
    if (!gp) { this.gamepadIndex = null; this._gpPrev = new Set(); return st; }

    const dz = 0.15;
    const ax0 = (gp.axes && gp.axes[0]) || 0;
    st.steer = Math.abs(ax0) > dz ? ax0 : 0;

    let gas = 0, brake = 0;
    if (gp.buttons && gp.buttons[7]) gas = gp.buttons[7].value || (gp.buttons[7].pressed ? 1 : 0);
    if (gp.buttons && gp.buttons[6]) brake = gp.buttons[6].value || (gp.buttons[6].pressed ? 1 : 0);
    // fallback axes for triggers on some controllers
    if (gp.axes && gp.axes.length >= 3 && !gp.buttons[7]) gas = Math.max(0, (gp.axes[2] || 0));
    if (gp.axes && gp.axes.length >= 4 && !gp.buttons[6]) brake = Math.max(0, -(gp.axes[3] || 0)) || Math.max(0, (gp.axes[3] || 0));
    st.gas = Math.max(-1, Math.min(1, gas - brake));

    const btn = (i) => !!(gp.buttons && gp.buttons[i] && gp.buttons[i].pressed);
    st.drift = btn(0);
    st.boost = btn(1);
    st.fire = btn(2);
    st.repair = btn(3);

    // discrete just-pressed
    const now = new Set();
    if (gp.buttons) gp.buttons.forEach((b, i) => { if (b && b.pressed) now.add(i); });
    const just = (i) => now.has(i) && !this._gpPrev.has(i);
    if (just(9)) this.onAction('start');
    if (just(8)) this.onAction('pause');
    if (just(4)) this.onAction('camera');
    if (just(5)) this.onAction('mute');
    this._gpPrev = now;

    return st;
  }

  _readTouch() {
    const st = this._emptyState();
    if (!this.isTouch) return st;
    const p = this._touchPressed;
    let gas = 0;
    if (p.gas) gas += 1;
    if (p.brake) gas -= 1;
    st.gas = Math.max(-1, Math.min(1, gas));
    st.steer = Math.max(-1, Math.min(1, this._stickSteer));
    st.drift = !!p.drift;
    st.boost = !!p.boost;
    st.fire = !!p.fire;
    st.repair = !!p.repair;
    return st;
  }

  read() {
    const kb = this._readKeyboard();
    const gp = this._readGamepad();
    const tc = this._readTouch();

    const mergeBool = (a, b, c) => !!(a || b || c);
    const out = {
      gas: Math.max(-1, Math.min(1, kb.gas + gp.gas + tc.gas)),
      steer: Math.max(-1, Math.min(1, kb.steer + gp.steer + tc.steer)),
      drift: mergeBool(kb.drift, gp.drift, tc.drift),
      boost: mergeBool(kb.boost, gp.boost, tc.boost),
      fire: mergeBool(kb.fire, gp.fire, tc.fire),
      repair: mergeBool(kb.repair, gp.repair, tc.repair),
      keyboard: kb,
      gamepad: gp,
      touch: tc,
    };

    this._last.keyboard = kb;
    this._last.gamepad = gp;
    this._last.touch = tc;
    return out;
  }
}