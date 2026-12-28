/* =====================================================================
   STRANGE THEORY — a browser arcade game
   A glowing theory-particle drifts through a strange, shifting dimension.
   Collect energy cores, dodge null shards, and unleash theory bursts.
   All rendering, particles, and audio are procedural — no assets, no build.
   ===================================================================== */
'use strict';
(function () {

  // Global constant (hoisted to the top so init-time code like
  // resize() -> buildBackground() can use it before the Utils block runs).
  const TAU = Math.PI * 2;

  // ---------------- Canvas & sizing ----------------
  const canvas = document.getElementById('canvas');
  const ctx = canvas.getContext('2d');
  const overlay = document.getElementById('overlay');
  const ovTitle = document.getElementById('ovTitle');
  const ovSubtitle = document.getElementById('ovSubtitle');
  const ovControls = document.getElementById('ovControls');
  const ovBtn = document.getElementById('ovBtn');
  const ovHint = document.getElementById('ovHint');

  let W = 0, H = 0, DPR = 1;

  // Background arrays (declared up here so resize() -> buildBackground() can
  // access them during init; const in the TDZ would throw if declared later).
  const stars = [];
  const nebulas = [];

  function resize() {
    DPR = Math.min(window.devicePixelRatio || 1, 2);
    W = window.innerWidth;
    H = window.innerHeight;
    canvas.width = Math.floor(W * DPR);
    canvas.height = Math.floor(H * DPR);
    canvas.style.width = W + 'px';
    canvas.style.height = H + 'px';
    ctx.setTransform(DPR, 0, 0, DPR, 0, 0);
    buildBackground();
  }
  window.addEventListener('resize', resize);
  resize();

  // ---------------- Utils (function declarations -> hoisted, safe to use
  // from init code like resize()/buildBackground() before this block runs) ----------------
  function rand(a, b) { return a + Math.random() * (b - a); }
  function randInt(a, b) { return Math.floor(rand(a, b + 1)); }
  function clamp(v, a, b) { return v < a ? a : v > b ? b : v; }
  function lerp(a, b, t) { return a + (b - a) * t; }
  function dist2(ax, ay, bx, by) { const dx = ax - bx, dy = ay - by; return dx * dx + dy * dy; }

  // ---------------- Audio (procedural, Web Audio API) ----------------
  const Audio = {
    ctx: null, master: null, enabled: true,
    init() {
      try {
        const AC = window.AudioContext || window.webkitAudioContext;
        if (!AC) { this.enabled = false; return; }
        this.ctx = new AC();
        this.master = this.ctx.createGain();
        this.master.gain.value = 0.32;
        this.master.connect(this.ctx.destination);
      } catch (e) { this.enabled = false; }
    },
    resume() { if (this.ctx && this.ctx.state === 'suspended') this.ctx.resume(); },
    tone(freq, dur, type, vol, slideTo) {
      if (!this.enabled || !this.ctx) return;
      const t = this.ctx.currentTime;
      const osc = this.ctx.createOscillator();
      const g = this.ctx.createGain();
      osc.type = type || 'sine';
      osc.frequency.setValueAtTime(freq, t);
      if (slideTo) osc.frequency.exponentialRampToValueAtTime(Math.max(20, slideTo), t + dur);
      g.gain.setValueAtTime(0.0001, t);
      g.gain.linearRampToValueAtTime(vol || 0.5, t + 0.012);
      g.gain.exponentialRampToValueAtTime(0.0001, t + dur);
      osc.connect(g); g.connect(this.master);
      osc.start(t); osc.stop(t + dur + 0.03);
    },
    collect() { this.tone(680, 0.10, 'triangle', 0.42); this.tone(1040, 0.16, 'sine', 0.28); },
    hit()     { this.tone(190, 0.28, 'sawtooth', 0.5, 70); },
    burst()   { this.tone(380, 0.32, 'square', 0.36, 1400); this.tone(760, 0.22, 'sine', 0.22, 1600); },
    power()   { this.tone(523, 0.12, 'sine', 0.42); this.tone(784, 0.18, 'sine', 0.34); this.tone(1046, 0.2, 'sine', 0.26); },
    wave()    { this.tone(440, 0.16, 'triangle', 0.4, 660); this.tone(660, 0.2, 'triangle', 0.32, 880); },
    over()    { this.tone(330, 0.5, 'sawtooth', 0.5, 70); this.tone(220, 0.7, 'sine', 0.4, 55); },
    start()   { this.tone(523, 0.12, 'triangle', 0.4); this.tone(784, 0.16, 'triangle', 0.4); },
  };
  Audio.init();

  // ---------------- Input ----------------
  const input = { mx: 0, my: 0, hasPointer: false, keys: {} };
  function setPointer(x, y) { input.mx = x; input.my = y; input.hasPointer = true; }

  // Fire a theory burst. Called on click/tap; delegates to the player's
  // burst method, guarded so it's safe to call before the game has started.
  function burst() { if (state && player && state.phase === 'play') player.burst(); }

  canvas.addEventListener('mousemove', (e) => setPointer(e.clientX, e.clientY));
  canvas.addEventListener('touchmove', (e) => {
    if (e.touches[0]) { setPointer(e.touches[0].clientX, e.touches[0].clientY); e.preventDefault(); }
  }, { passive: false });
  canvas.addEventListener('touchstart', (e) => {
    if (e.touches[0]) setPointer(e.touches[0].clientX, e.touches[0].clientY);
  }, { passive: false });
  window.addEventListener('keydown', (e) => {
    const k = e.key.toLowerCase();
    input.keys[k] = true;
    if (k === 'p' || k === 'escape') { e.preventDefault(); togglePause(); }
  });
  window.addEventListener('keyup', (e) => { input.keys[e.key.toLowerCase()] = false; });
  canvas.addEventListener('mousedown', burst);
  canvas.addEventListener('touchstart', (e) => { e.preventDefault(); burst(); }, { passive: false });

  // ---------------- Particles ----------------
  const particles = [];
  class Particle {
    constructor(x, y, vx, vy, life, size, color, o) {
      o = o || {};
      this.x = x; this.y = y; this.vx = vx; this.vy = vy;
      this.life = life; this.maxLife = life;
      this.size = size; this.color = color;
      this.glow = !!o.glow;
      this.gravity = o.gravity || 0;
      this.drag = o.drag != null ? o.drag : 0.94;
      this.dead = false;
    }
    update(dt) {
      this.life -= dt;
      if (this.life <= 0) { this.dead = true; return; }
      this.vx *= Math.pow(this.drag, dt * 60);
      this.vy *= Math.pow(this.drag, dt * 60);
      this.vy += this.gravity * dt;
      this.x += this.vx * dt;
      this.y += this.vy * dt;
    }
    draw(c) {
      const a = clamp(this.life / this.maxLife, 0, 1);
      c.globalAlpha = a;
      if (this.glow) c.globalCompositeOperation = 'lighter';
      c.fillStyle = this.color;
      c.beginPath();
      c.arc(this.x, this.y, Math.max(0.1, this.size * a), 0, TAU);
      c.fill();
      if (this.glow) c.globalCompositeOperation = 'source-over';
      c.globalAlpha = 1;
    }
  }
  function burstParticles(x, y, color, n, spd, size, life) {
    for (let i = 0; i < n; i++) {
      const a = rand(0, TAU), s = rand(spd * 0.3, spd);
      particles.push(new Particle(x, y, Math.cos(a) * s, Math.sin(a) * s,
        rand(life * 0.5, life), rand(size * 0.5, size), color, { glow: true }));
    }
  }

  // ---------------- Entities ----------------
  class Player {
    constructor() {
      this.x = W / 2; this.y = H / 2;
      this.r = 14;
      this.vx = 0; this.vy = 0;
      this.speed = 540;
      this.follow = 16;
      this.invuln = 0;
      this.burstCd = 0; this.burstMax = 3.0;
      this.shield = 0; this.slow = 0; this.magnet = 0;
      this.trailT = 0; this.pulse = 0; this.flash = 0;
    }
    update(dt) {
      let tx = 0, ty = 0, kb = false;
      if (input.keys['w'] || input.keys['arrowup']) { ty -= 1; kb = true; }
      if (input.keys['s'] || input.keys['arrowdown']) { ty += 1; kb = true; }
      if (input.keys['a'] || input.keys['arrowleft']) { tx -= 1; kb = true; }
      if (input.keys['d'] || input.keys['arrowright']) { tx += 1; kb = true; }
      if (kb) {
        const len = Math.hypot(tx, ty) || 1;
        this.vx = lerp(this.vx, (tx / len) * this.speed, 0.2);
        this.vy = lerp(this.vy, (ty / len) * this.speed, 0.2);
      } else if (input.hasPointer) {
        const dx = input.mx - this.x, dy = input.my - this.y;
        const d = Math.hypot(dx, dy);
        if (d > 1) {
          const f = Math.min(1, dt * this.follow);
          this.vx = lerp(this.vx, (dx / d) * this.speed, f);
          this.vy = lerp(this.vy, (dy / d) * this.speed, f);
        } else { this.vx *= 0.8; this.vy *= 0.8; }
      } else { this.vx *= 0.9; this.vy *= 0.9; }
      this.x += this.vx * dt; this.y += this.vy * dt;
      this.x = clamp(this.x, this.r, W - this.r);
      this.y = clamp(this.y, this.r, H - this.r);

      this.invuln = Math.max(0, this.invuln - dt);
      this.burstCd = Math.max(0, this.burstCd - dt);
      this.shield = Math.max(0, this.shield - dt);
      this.slow = Math.max(0, this.slow - dt);
      this.magnet = Math.max(0, this.magnet - dt);
      this.flash = Math.max(0, this.flash - dt);
      this.pulse += dt * 4;

      // trailing particles
      this.trailT -= dt;
      if (this.trailT <= 0) {
        this.trailT = 0.018;
        particles.push(new Particle(this.x, this.y,
          -this.vx * 0.04 + rand(-20, 20), -this.vy * 0.04 + rand(-20, 20),
          rand(0.3, 0.55), rand(3, 6), '#7df9ff', { glow: true }));
      }
    }
    burst() {
      if (state.phase !== 'play' || this.burstCd > 0) return;
      this.burstCd = this.burstMax;
      Audio.burst();
      shockwaves.push(new Shockwave(this.x, this.y));
      shake = Math.max(shake, 9);
      burstParticles(this.x, this.y, '#7df9ff', 26, 340, 7, 0.8);
    }
    hit() {
      if (this.invuln > 0 || this.shield > 0) return false;
      state.health -= 25;
      this.invuln = 1.2; this.flash = 0.3;
      shake = Math.max(shake, 17);
      Audio.hit();
      state.combo = 0; state.comboTimer = 0;
      burstParticles(this.x, this.y, '#ff5577', 30, 260, 7, 0.9);
      if (state.health <= 0) { state.health = 0; gameOver(); }
      return true;
    }
    draw(c) {
      const blink = this.invuln > 0 && Math.floor(this.invuln * 16) % 2 === 0;
      if (blink) return;
      const r = this.r + Math.sin(this.pulse) * 1.5;

      // outer glow
      const g = c.createRadialGradient(this.x, this.y, 0, this.x, this.y, r * 3.2);
      g.addColorStop(0, 'rgba(125,249,255,0.55)');
      g.addColorStop(1, 'rgba(125,249,255,0)');
      c.fillStyle = g; c.beginPath(); c.arc(this.x, this.y, r * 3.2, 0, TAU); c.fill();

      // core
      const g2 = c.createRadialGradient(this.x, this.y, 0, this.x, this.y, r);
      g2.addColorStop(0, '#ffffff');
      g2.addColorStop(0.5, '#7df9ff');
      g2.addColorStop(1, '#3a8fff');
      c.fillStyle = g2; c.beginPath(); c.arc(this.x, this.y, r, 0, TAU); c.fill();

      // shield ring
      if (this.shield > 0) {
        c.strokeStyle = 'rgba(120,255,200,' + (0.5 + 0.3 * Math.sin(this.pulse * 2)) + ')';
        c.lineWidth = 3;
        c.beginPath(); c.arc(this.x, this.y, r + 9, 0, TAU); c.stroke();
      }

      // burst readiness ring
      const ready = this.burstCd <= 0;
      const prog = ready ? 1 : (1 - this.burstCd / this.burstMax);
      c.lineWidth = 3;
      c.beginPath();
      c.arc(this.x, this.y, r + 6, -Math.PI / 2, -Math.PI / 2 + TAU * prog);
      c.strokeStyle = ready ? 'rgba(125,249,255,' + (0.6 + 0.4 * Math.sin(this.pulse * 3)) + ')'
                            : 'rgba(125,249,255,0.30)';
      c.stroke();
    }
  }

  class Core {
    constructor() {
      const edge = 60; const side = randInt(0, 3);
      let x, y;
      if (side === 0) { x = rand(edge, W - edge); y = -20; }
      else if (side === 1) { x = W + 20; y = rand(edge, H - edge); }
      else if (side === 2) { x = rand(edge, W - edge); y = H + 20; }
      else { x = -20; y = rand(edge, H - edge); }
      this.x = x; this.y = y;
      const ang = Math.atan2(H / 2 - y, W / 2 - x);
      this.vx = Math.cos(ang) * rand(35, 85);
      this.vy = Math.sin(ang) * rand(35, 85);
      this.r = 11; this.pulse = rand(0, TAU); this.dead = false;
    }
    update(dt) {
      this.pulse += dt * 5;
      this.x += this.vx * dt; this.y += this.vy * dt;
      if (player.magnet > 0) {
        const dx = player.x - this.x, dy = player.y - this.y, d = Math.hypot(dx, dy) || 1;
        this.vx += (dx / d) * 620 * dt; this.vy += (dy / d) * 620 * dt;
      }
      const dx = player.x - this.x, dy = player.y - this.y, d2 = dx * dx + dy * dy;
      if (d2 < 150 * 150 && d2 > 1) {
        const d = Math.sqrt(d2), pull = (1 - d / 150) * 240;
        this.vx += (dx / d) * pull * dt; this.vy += (dy / d) * pull * dt;
      }
      this.vx *= 0.985; this.vy *= 0.985;
      if (this.x < -50 || this.x > W + 50 || this.y < -50 || this.y > H + 50) this.dead = true;
    }
    draw(c) {
      const pr = this.r + Math.sin(this.pulse) * 2;
      const g = c.createRadialGradient(this.x, this.y, 0, this.x, this.y, pr * 3);
      g.addColorStop(0, 'rgba(180,120,255,0.55)');
      g.addColorStop(1, 'rgba(180,120,255,0)');
      c.fillStyle = g; c.beginPath(); c.arc(this.x, this.y, pr * 3, 0, TAU); c.fill();
      const g2 = c.createRadialGradient(this.x, this.y, 0, this.x, this.y, pr);
      g2.addColorStop(0, '#ffffff');
      g2.addColorStop(0.5, '#c8a0ff');
      g2.addColorStop(1, '#7a3cff');
      c.fillStyle = g2; c.beginPath(); c.arc(this.x, this.y, pr, 0, TAU); c.fill();
      c.strokeStyle = 'rgba(255,255,255,' + (0.25 + 0.3 * Math.sin(this.pulse * 2)) + ')';
      c.lineWidth = 1.5; c.beginPath(); c.arc(this.x, this.y, pr + 4, 0, TAU); c.stroke();
    }
  }

  class Shard {
    constructor() {
      const edge = 50; const side = randInt(0, 3);
      let x, y, vx, vy;
      if (side === 0) { x = rand(0, W); y = -30; vx = rand(-30, 30); vy = rand(70, 150); }
      else if (side === 1) { x = W + 30; y = rand(0, H); vx = rand(-150, -70); vy = rand(-30, 30); }
      else if (side === 2) { x = rand(0, W); y = H + 30; vx = rand(-30, 30); vy = rand(-150, -70); }
      else { x = -30; y = rand(0, H); vx = rand(70, 150); vy = rand(-30, 30); }
      this.x = x; this.y = y; this.vx = vx; this.vy = vy;
      this.r = rand(16, 27); this.rot = rand(0, TAU); this.spin = rand(-2.6, 2.6);
      this.sides = randInt(5, 7); this.dead = false;
    }
    update(dt) {
      this.x += this.vx * dt; this.y += this.vy * dt; this.rot += this.spin * dt;
      if (this.x < -70 || this.x > W + 70 || this.y < -70 || this.y > H + 70) this.dead = true;
    }
    draw(c) {
      c.save();
      c.translate(this.x, this.y); c.rotate(this.rot);
      c.shadowColor = '#ff3355'; c.shadowBlur = 18;
      c.beginPath();
      for (let i = 0; i < this.sides; i++) {
        const a = (i / this.sides) * TAU;
        const rr = i % 2 === 0 ? this.r : this.r * 0.55;
        const px = Math.cos(a) * rr, py = Math.sin(a) * rr;
        if (i === 0) c.moveTo(px, py); else c.lineTo(px, py);
      }
      c.closePath();
      const g = c.createLinearGradient(-this.r, -this.r, this.r, this.r);
      g.addColorStop(0, '#3a0a14'); g.addColorStop(1, '#160004');
      c.fillStyle = g; c.fill();
      c.lineWidth = 2; c.strokeStyle = '#ff5577'; c.stroke();
      c.restore();
    }
  }

  class PowerUp {
    constructor() {
      this.x = rand(80, W - 80); this.y = rand(80, H - 200);
      this.r = 14; this.vy = rand(30, 60); this.life = 0; this.dead = false;
      this.pulse = rand(0, TAU);
      const types = ['shield', 'slow', 'magnet'];
      this.type = types[randInt(0, types.length - 1)];
    }
    update(dt) { this.life += dt; this.pulse += dt * 4; this.y += this.vy * dt;
      if (this.y > H + 30) this.dead = true; }
    apply() {
      if (this.type === 'shield') player.shield = 6;
      else if (this.type === 'slow') player.slow = 5;
      else player.magnet = 6;
    }
    color() { return this.type === 'shield' ? '#7dffc0' : (this.type === 'slow' ? '#ffd36a' : '#ff8fd0'); }
    draw(c) {
      const col = this.color();
      const pr = this.r + Math.sin(this.pulse) * 2;
      const g = c.createRadialGradient(this.x, this.y, 0, this.x, this.y, pr * 3);
      g.addColorStop(0, hexA(col, 0.5));
      g.addColorStop(1, hexA(col, 0));
      c.fillStyle = g; c.beginPath(); c.arc(this.x, this.y, pr * 3, 0, TAU); c.fill();
      c.fillStyle = col; c.beginPath(); c.arc(this.x, this.y, pr, 0, TAU); c.fill();
      c.fillStyle = 'rgba(10,6,20,0.9)';
      c.font = 'bold 14px system-ui, sans-serif'; c.textAlign = 'center'; c.textBaseline = 'middle';
      c.fillText(this.type[0].toUpperCase(), this.x, this.y + 1);
    }
  }

  class Shockwave {
    constructor(x, y) {
      this.x = x; this.y = y; this.r = 0;
      this.maxR = Math.min(W, H) * 0.42; this.life = 0; this.maxLife = 0.5; this.dead = false;
    }
    update(dt) {
      this.life += dt;
      this.r = lerp(0, this.maxR, clamp(this.life / this.maxLife, 0, 1));
      if (this.life >= this.maxLife) this.dead = true;
    }
    hits(s) { return dist2(this.x, this.y, s.x, s.y) < this.r * this.r; }
    draw(c) {
      const a = 1 - this.life / this.maxLife;
      c.strokeStyle = 'rgba(125,249,255,' + a + ')';
      c.lineWidth = 7 * a + 2;
      c.beginPath(); c.arc(this.x, this.y, this.r, 0, TAU); c.stroke();
    }
  }

  class Popup {
    constructor(x, y, text, color) {
      this.x = x; this.y = y; this.text = text;
      this.color = color || '#fff'; this.life = 0; this.maxLife = 1.0; this.dead = false;
    }
    update(dt) { this.life += dt; this.y -= 42 * dt;
      if (this.life >= this.maxLife) this.dead = true; }
    draw(c) {
      const a = 1 - this.life / this.maxLife;
      c.globalAlpha = a;
      c.fillStyle = this.color;
      c.font = 'bold 22px system-ui, sans-serif';
      c.textAlign = 'center'; c.textBaseline = 'middle';
      c.shadowColor = this.color; c.shadowBlur = 12;
      c.fillText(this.text, this.x, this.y);
      c.shadowBlur = 0; c.globalAlpha = 1;
    }
  }

  // hex -> rgba string
  function hexA(hex, a) {
    const h = hex.replace('#', '');
    const r = parseInt(h.substring(0, 2), 16);
    const g = parseInt(h.substring(2, 4), 16);
    const b = parseInt(h.substring(4, 6), 16);
    return 'rgba(' + r + ',' + g + ',' + b + ',' + a + ')';
  }

  // ---------------- Background ----------------
  function buildBackground() {
    stars.length = 0; nebulas.length = 0;
    const n = Math.floor((W * H) / 9000);
    for (let i = 0; i < n; i++) {
      stars.push({ x: rand(0, W), y: rand(0, H), z: rand(0.3, 1), r: rand(0.5, 1.8),
                   tw: rand(0, TAU), tws: rand(1, 3) });
    }
    for (let i = 0; i < 4; i++) {
      nebulas.push({ x: rand(0, W), y: rand(0, H), r: Math.max(W, H) * rand(0.3, 0.6),
                     hue: rand(260, 320), a: rand(0.05, 0.10),
                     dx: rand(-12, 12), dy: rand(-12, 12), ph: rand(0, TAU) });
    }
  }

  function drawBackground(c, t) {
    // base gradient
    const bg = c.createLinearGradient(0, 0, 0, H);
    bg.addColorStop(0, '#0a0420');
    bg.addColorStop(0.5, '#070318');
    bg.addColorStop(1, '#03010a');
    c.fillStyle = bg; c.fillRect(0, 0, W, H);

    // nebulas (additive)
    c.globalCompositeOperation = 'lighter';
    for (const n of nebulas) {
      n.x += n.dx * 0.016; n.y += n.dy * 0.016; n.ph += 0.01;
      if (n.x < -n.r) n.x = W + n.r; if (n.x > W + n.r) n.x = -n.r;
      if (n.y < -n.r) n.y = H + n.r; if (n.y > H + n.r) n.y = -n.r;
      const a = n.a * (0.7 + 0.3 * Math.sin(n.ph));
      const g = c.createRadialGradient(n.x, n.y, 0, n.x, n.y, n.r);
      g.addColorStop(0, 'hsla(' + n.hue + ',80%,60%,' + a + ')');
      g.addColorStop(1, 'hsla(' + n.hue + ',80%,60%,0)');
      c.fillStyle = g; c.beginPath(); c.arc(n.x, n.y, n.r, 0, TAU); c.fill();
    }
    // stars
    for (const s of stars) {
      const tw = 0.5 + 0.5 * Math.sin(t * s.tws + s.tw);
      c.globalAlpha = s.z * tw;
      c.fillStyle = s.z > 0.8 ? '#cfeaff' : '#8aa0d8';
      c.beginPath(); c.arc(s.x, s.y, s.r * s.z, 0, TAU); c.fill();
    }
    c.globalAlpha = 1;
    c.globalCompositeOperation = 'source-over';
  }

  // ---------------- Game state ----------------
  const state = {
    phase: 'menu',        // menu | play | pause | over
    score: 0, best: 0,
    combo: 0, comboTimer: 0,
    health: 100,
    wave: 1, waveTimer: 0,
    coreTimer: 0, shardTimer: 0, powerTimer: 0,
    elapsed: 0,
    popups: [],
  };

  let player, cores, shards, powerups, shockwaves;
  let shake = 0;
  let slowFactor = 1;

  function startGame() {
    state.phase = 'play';
    state.score = 0; state.combo = 0; state.comboTimer = 0;
    state.health = 100; state.wave = 1; state.waveTimer = 0; state.elapsed = 0;
    state.popups.length = 0;
    cores = []; shards = []; powerups = []; shockwaves = [];
    player = new Player();
    player.x = W / 2; player.y = H / 2;
    input.hasPointer = false;
    shake = 0;
    Audio.resume(); Audio.start();
    hideOverlay();
  }

  function gameOver() {
    state.phase = 'over';
    if (state.score > state.best) state.best = state.score;
    Audio.over();
    showOverlay('over');
  }

  function togglePause() {
    if (state.phase === 'play') { state.phase = 'pause'; showOverlay('pause'); }
    else if (state.phase === 'pause') { state.phase = 'play'; hideOverlay(); }
  }

  // ---------------- Overlay UI ----------------
  function hideOverlay() { overlay.classList.add('hidden'); }
  function showOverlay(kind) {
    overlay.classList.remove('hidden');
    ovControls.style.display = 'none';
    if (kind === 'menu') {
      ovTitle.textContent = 'STRANGE THEORY';
      ovTitle.style.display = '';
      ovSubtitle.textContent = 'A particle drifting through the unresolved.';
      ovSubtitle.style.display = '';
      ovBtn.textContent = 'PLAY';
      ovHint.textContent = 'Collect cores. Dodge shards. Survive the waves.';
    } else if (kind === 'pause') {
      ovTitle.textContent = 'PAUSED';
      ovTitle.style.display = '';
      ovSubtitle.textContent = 'The dimension holds its breath.';
      ovSubtitle.style.display = '';
      ovBtn.textContent = 'RESUME';
      ovHint.textContent = 'Press P or Esc to continue.';
    } else if (kind === 'over') {
      ovTitle.textContent = 'RESOLVED';
      ovTitle.style.display = '';
      ovSubtitle.style.display = 'none';
      ovBtn.textContent = 'PLAY AGAIN';
      ovHint.innerHTML =
        '<div class="scoreline">SCORE <span class="v">' + state.score + '</span></div>' +
        '<div class="bestline">BEST <span class="v">' + state.best + '</span> · WAVE ' + state.wave + '</div>';
    }
  }
  ovBtn.addEventListener('click', () => {
    Audio.resume();
    if (state.phase === 'over' || state.phase === 'menu' || state.phase === 'pause') startGame();
  });
  // init menu
  showOverlay('menu');

  // ---------------- Update ----------------
  function update(dt) {
    state.elapsed += dt;

    if (state.phase === 'play') {
      state.waveTimer += dt;
      state.coreTimer -= dt;
      state.shardTimer -= dt;
      state.powerTimer -= dt;
      state.comboTimer -= dt;
      if (state.comboTimer <= 0 && state.combo > 0) state.combo = Math.max(0, state.combo - 1);

      // waves
      if (state.waveTimer > 22) {
        state.wave++; state.waveTimer = 0;
        state.popups.push(new Popup(W / 2, H * 0.38, 'WAVE ' + state.wave, '#7df9ff'));
        Audio.wave();
      }

      // spawn cores
      const coreInterval = clamp(1.1 - state.wave * 0.08, 0.4, 1.1);
      if (state.coreTimer <= 0) { cores.push(new Core()); state.coreTimer = coreInterval * rand(0.7, 1.3); }

      // spawn shards
      const shardInterval = clamp(1.6 - state.wave * 0.12, 0.5, 1.6);
      if (state.shardTimer <= 0) {
        const count = 1 + Math.floor(state.wave / 3);
        for (let i = 0; i < count; i++) shards.push(new Shard());
        state.shardTimer = shardInterval * rand(0.8, 1.2);
      }

      // spawn powerups
      if (state.powerTimer <= 0) { powerups.push(new PowerUp()); state.powerTimer = rand(18, 32); }

      slowFactor = player.slow > 0 ? 0.45 : 1;
      player.update(dt);
      for (const c of cores) c.update(dt);
      for (const s of shards) s.update(dt);
      for (const p of powerups) p.update(dt);
      for (const w of shockwaves) w.update(dt);

      // collisions: cores
      for (const c of cores) {
        if (c.dead) continue;
        const rr = (player.r + c.r);
        if (dist2(player.x, player.y, c.x, c.y) < rr * rr) {
          c.dead = true;
          state.combo++; state.comboTimer = 3;
          const pts = 10 * (1 + Math.floor(state.combo / 5));
          state.score += pts;
          state.popups.push(new Popup(c.x, c.y, '+' + pts, '#c8a0ff'));
          Audio.collect();
          burstParticles(c.x, c.y, '#c8a0ff', 16, 220, 6, 0.6);
        }
      }
      // collisions: shards
      for (const s of shards) {
        if (s.dead) continue;
        const rr = player.r + s.r * 0.7;
        if (dist2(player.x, player.y, s.x, s.y) < rr * rr) {
          if (player.hit()) { s.dead = true; burstParticles(s.x, s.y, '#ff5577', 10, 180, 5, 0.5); }
        }
      }
      // collisions: powerups
      for (const p of powerups) {
        if (p.dead) continue;
        const rr = player.r + p.r;
        if (dist2(player.x, player.y, p.x, p.y) < rr * rr) {
          p.dead = true; p.apply();
          state.popups.push(new Popup(p.x, p.y, p.type.toUpperCase(), p.color()));
          Audio.power();
          burstParticles(p.x, p.y, p.color(), 22, 220, 6, 0.7);
        }
      }
      // shockwaves destroy shards
      for (const w of shockwaves) {
        if (w.dead) continue;
        for (const s of shards) {
          if (s.dead) continue;
          if (w.hits(s)) {
            s.dead = true;
            burstParticles(s.x, s.y, '#7df9ff', 8, 160, 4, 0.45);
          }
        }
      }

      cores = cores.filter((c) => !c.dead);
      shards = shards.filter((s) => !s.dead);
      powerups = powerups.filter((p) => !p.dead);
      shockwaves = shockwaves.filter((w) => !w.dead);
    }

    // ambient particles in menu / over (for life)
    if (state.phase !== 'play') {
      if (Math.random() < 0.35) {
        particles.push(new Particle(rand(0, W), H + 10, rand(-10, 10), rand(-40, -20),
          rand(1.5, 3), rand(2, 4), Math.random() < 0.5 ? '#7df9ff' : '#b78bff', { glow: true, drag: 0.99 }));
      }
    }

    // particles always update
    for (const p of particles) p.update(dt);
    for (let i = particles.length - 1; i >= 0; i--) if (particles[i].dead) particles.splice(i, 1);

    // popups
    for (const p of state.popups) p.update(dt);
    state.popups = state.popups.filter((p) => !p.dead);

    // shake decay
    shake *= Math.pow(0.0015, dt);
    if (shake < 0.1) shake = 0;
  }

  // ---------------- HUD ----------------
  function drawHUD(c) {
    c.textAlign = 'left'; c.textBaseline = 'top';

    // score
    c.fillStyle = 'rgba(200,200,255,0.55)';
    c.font = '11px system-ui, sans-serif'; c.letterSpacing = '2px';
    c.fillText('SCORE', 22, 18);
    c.fillStyle = '#fff';
    c.font = 'bold 26px system-ui, sans-serif';
    c.fillText(String(state.score).padStart(5, '0'), 22, 33);

    // wave (center)
    c.textAlign = 'center';
    c.fillStyle = 'rgba(200,200,255,0.55)';
    c.font = '11px system-ui, sans-serif';
    c.fillText('WAVE', W / 2, 18);
    c.fillStyle = '#7df9ff';
    c.font = 'bold 26px system-ui, sans-serif';
    c.fillText(String(state.wave), W / 2, 33);

    // health bar (right)
    const bw = 180, bh = 12, bx = W - bw - 22, by = 30;
    c.fillStyle = 'rgba(255,255,255,0.12)';
    c.fillRect(bx, by, bw, bh);
    const hp = clamp(state.health / 100, 0, 1);
    const hg = c.createLinearGradient(bx, 0, bx + bw, 0);
    hg.addColorStop(0, '#ff5577'); hg.addColorStop(1, '#ff8fd0');
    c.fillStyle = hg; c.fillRect(bx, by, bw * hp, bh);
    c.strokeStyle = 'rgba(255,255,255,0.25)'; c.lineWidth = 1;
    c.strokeRect(bx, by, bw, bh);
    c.fillStyle = 'rgba(200,200,255,0.55)';
    c.font = '11px system-ui, sans-serif'; c.textAlign = 'right';
    c.fillText('HULL', W - 22, 18);

    // combo (center, animated)
    if (state.combo >= 2) {
      const sc = 1 + Math.min(0.4, state.combo * 0.02);
      c.save();
      c.translate(W / 2, 92); c.scale(sc, sc);
      c.textAlign = 'center'; c.textBaseline = 'middle';
      c.fillStyle = '#b78bff';
      c.font = 'bold 22px system-ui, sans-serif';
      c.shadowColor = '#b78bff'; c.shadowBlur = 14;
      c.fillText('COMBO  x' + state.combo, 0, 0);
      c.shadowBlur = 0; c.restore();
    }

    // burst hint (bottom center) when ready
    if (player && player.burstCd <= 0 && state.phase === 'play') {
      const a = 0.5 + 0.4 * Math.sin(state.elapsed * 6);
      c.fillStyle = 'rgba(125,249,255,' + a + ')';
      c.textAlign = 'center'; c.textBaseline = 'bottom';
      c.font = '12px system-ui, sans-serif';
      c.fillText('CLICK / TAP — THEORY BURST', W / 2, H - 18);
    }
  }

  // ---------------- Render ----------------
  function render(t) {
    ctx.setTransform(DPR, 0, 0, DPR, 0, 0);
    drawBackground(ctx, t);

    ctx.save();
    if (shake > 0) ctx.translate(rand(-shake, shake), rand(-shake, shake));

    const active = state.phase === 'play' || state.phase === 'pause' || state.phase === 'over';
    if (active) {
      for (const p of powerups) p.draw(ctx);
      for (const c of cores) c.draw(ctx);
      for (const s of shards) s.draw(ctx);
      for (const w of shockwaves) w.draw(ctx);
      if (player) player.draw(ctx);
    }
    for (const p of particles) p.draw(ctx);
    for (const p of state.popups) p.draw(ctx);
    ctx.restore();

    if (state.phase === 'play' || state.phase === 'pause') drawHUD(ctx);

    // vignette
    const vg = ctx.createRadialGradient(W / 2, H / 2, Math.min(W, H) * 0.3, W / 2, H / 2, Math.max(W, H) * 0.75);
    vg.addColorStop(0, 'rgba(0,0,0,0)');
    vg.addColorStop(1, 'rgba(0,0,0,0.55)');
    ctx.fillStyle = vg; ctx.fillRect(0, 0, W, H);
  }

  // ---------------- Main loop ----------------
  let last = performance.now();
  function loop(ts) {
    let dt = (ts - last) / 1000;
    last = ts;
    if (dt > 0.05) dt = 0.05; // clamp big jumps (tab switches)
    update(dt);
    render(ts / 1000);
    requestAnimationFrame(loop);
  }
  requestAnimationFrame(loop);

  // keep menu pointer centered-ish so the player has an initial target
  setPointer(W / 2, H / 2);
})();
