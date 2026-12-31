/* Plays the working Burnish by itself, and hands it over the moment somebody touches it. */
(() => {
  const still = matchMedia('(prefers-reduced-motion: reduce)');
  window.pilot = (b, kind) => {
    const el = b.el, sleep = (ms) => new Promise((r) => setTimeout(r, ms));
    let turn = 0, on = false, seen = false, moved = 0, held = null;
    el.classList.add('fly');
    el.insertAdjacentHTML('beforeend', '<div class="air" aria-hidden="true"><div class="hand"><svg viewBox="0 0 24 24"><path d="M5 3v15.500l4.200-3.900 2.500 5.900 2.900-1.200-2.500-5.800 5.700-.400Z"/></svg></div></div><button class="play"></button>');
    const hand = el.querySelector('.hand'), btn = el.querySelector('.play');
    const face = () => { btn.innerHTML = on ? '<svg viewBox="0 0 24 24"><path d="M8.500 6v12M15.500 6v12"/></svg>' : '<svg viewBox="0 0 24 24"><path class="s" d="M8.500 5.500v13l10-6.500Z"/></svg>'; btn.setAttribute('aria-label', on ? 'Pause the demo' : 'Play the demo'); btn.title = on ? 'Pause' : 'Play'; el.classList.toggle('flying', on); b.sayEl.setAttribute('aria-live', on ? 'off' : 'polite'); };
    const waits = () => !seen || document.hidden || performance.now() - moved < 2500;
    const gate = async (t) => { for (;;) { if (t !== turn) throw 0; el.classList.toggle('yours', performance.now() - moved < 2500); if (!waits()) return; await sleep(120); } };
    const hold = async (t, ms) => { await sleep(ms); await gate(t); };
    const until = async (t, f) => { for (let i = 0; i < 200 && !f(); i++) { await sleep(100); if (t !== turn) throw 0; } await gate(t); };
    const find = (s) => (typeof s === 'function' ? s() : b.scene.querySelector(s));
    // Glides from where the pointer is, and only says it has arrived once it has: a press must never catch it moving.
    let at = null;
    const glide = async (x, y) => {
      const to = `translate(${x}px,${y}px)`, d = at ? Math.hypot(x - at[0], y - at[1]) : 0, from = hand.style.transform; at = [x, y]; hand.style.transform = to;
      if (d > 1) await hand.animate([{ transform: from }, { transform: to }], { duration: Math.min(1050, 420 + d * 1.2), easing: 'cubic-bezier(.4,0,.2,1)' }).finished.catch(() => {});
    };
    const tap = async (t, s, after = 900) => {
      await gate(t); let e = find(s); if (!e) return;
      const r = e.getBoundingClientRect(), o = b.scene.getBoundingClientRect();
      await glide(r.left - o.left + r.width * 0.55, r.top - o.top + r.height * 0.55); await hold(t, 140); e = find(s); if (!e || e.disabled) return;
      hand.classList.add('press'); e.classList.add('tapped'); await sleep(170); hand.classList.remove('press'); if (t !== turn) throw 0;
      find(s)?.click(); await sleep(after);
    };
    const fresh = () => { start(b.os); ready(); };
    const window_ = async (t) => {
      const id = b.mac ? 'adguard' : 'firefox', a = b.app(id), tab = (n) => () => b.scene.querySelectorAll('.dt button:not(.back)')[n];
      await hold(t, 1300); if (el.offsetWidth <= 700) await tap(t, `.side [data-a=pick][data-v=${id}]`, 1300); await tap(t, tab(1), 2100); await tap(t, tab(0), 700);
      await tap(t, `.d [data-a=one][data-v=${id}]`); await until(t, () => a.done); await hold(t, 1300);
      if (b.scene.querySelector('.back')?.offsetWidth) await tap(t, '.back', 600);
      await tap(t, '.bar [data-a=all]'); await until(t, () => b.cleared); await hold(t, 1800);
      await tap(t, '.tabs [data-a=go][data-v=ok]', 700); await tap(t, `.side [data-a=pick][data-v=${id}]`, 2900);
    };
    const popup = async (t) => {
      const id = b.mac ? 'discord' : 'gimp', a = b.app(id);
      await hold(t, 1300); await tap(t, `.pop [data-a=one][data-v=${id}]`); await until(t, () => a.done); await hold(t, 1000);
      await tap(t, '.pop [data-a=all]'); await until(t, () => b.cleared); await hold(t, 3000);
    };
    const play = async () => {
      const t = ++turn; on = true; moved = 0; face();
      try { for (;;) { await gate(t); if (t !== turn) throw 0; fresh(); b.say('Playing by itself. Click anything to take over.'); await glide(el.offsetWidth * 0.72, b.scene.offsetHeight * 0.86); await (kind === 'pop' ? popup : window_)(t); } } catch (e) { if (e) { console.error(e); if (t === turn) stop(); } }
    };
    const stop = () => { if (!on) return; turn++; on = false; el.classList.remove('yours'); face(); };
    const take = () => { if (!on) return; stop(); b.say("It's yours. Click anything."); };
    const ready = () => { if (kind === 'pop') { b.apps = b.apps.filter((a) => !a.store); b.open = false; b.pop = true; b.draw(); } };
    const start = b.start.bind(b);
    b.start = (os) => { const other = os && os !== b.os; start(os); ready(); if (other && !still.matches) play(); };
    btn.addEventListener('click', (e) => { e.stopPropagation(); if (on) { stop(); b.say('Paused. Click anything, or press play.'); } else play(); });
    el.addEventListener('pointermove', (e) => { if (e.isTrusted && e.pointerType === 'mouse' && on && !e.target.closest('.play')) moved = performance.now(); });
    el.addEventListener('pointerleave', () => { moved = 0; });
    el.addEventListener('pointerdown', (e) => { if (!e.isTrusted || e.target.closest('.play')) return; const k = e.target.closest('[data-a]'); held = k && b.scene.contains(k) ? k : null; if (e.pointerType === 'mouse') take(); }, true);
    // A redraw between press and release would swallow the click, so pass it on to the same button in the new drawing.
    el.addEventListener('pointerup', (e) => { const k = held; held = null; if (!k || k.isConnected) return; const n = [...b.scene.querySelectorAll('[data-a]')].find((x) => x.dataset.a === k.dataset.a && x.dataset.v === k.dataset.v), r = n?.getBoundingClientRect(); if (r && e.clientX >= r.left && e.clientX <= r.right && e.clientY >= r.top && e.clientY <= r.bottom) n.click(); });
    // A finger that only scrolls past must not stop it: on touch, a real click takes over.
    el.addEventListener('click', (e) => { if (e.isTrusted && !e.target.closest('.play')) take(); }, true);
    el.addEventListener('keydown', (e) => { if (e.isTrusted && !e.target.closest('.play')) take(); }, true);
    new IntersectionObserver((l) => { seen = l.at(-1).isIntersecting; }, { threshold: 0.3 }).observe(b.scene);
    b.pilot = { play, stop, take, get on() { return on; } };
    ready(); face(); if (!still.matches) play();
    return b;
  };
})();
