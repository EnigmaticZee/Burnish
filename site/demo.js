/* A working copy of Burnish: same lists, words, buttons and order of events as the app. Nothing here is real or leaves the page. */
(() => {
const P = {
  bell:'<path d="M3 18.5h18M5 15.5a7 7 0 0 1 14 0ZM12 8.5V6M10 6h4"/>', search:'<circle cx="11" cy="11" r="6.5"/><path d="m16 16 4.5 4.5"/>', sort:'<path d="M8 20V4M4 8l4-4 4 4M16 4v16M12 16l4 4 4-4"/>',
  again:'<path d="M19.5 12a7.5 7.5 0 1 1-2.4-5.5L20 9M20 4v5h-5"/>', set:'<path d="M4 7h9M19 7h1M4 17h1M11 17h9"/><circle cx="16" cy="7" r="2.6"/><circle cx="8" cy="17" r="2.6"/>', tick:'<path d="m5 12.5 4.5 4.5L19 7.5"/>',
  arrow:'<path d="M4 12h16M14 6l6 6-6 6"/>', dots:'<path d="M5 12h.01M12 12h.01M19 12h.01"/>', x:'<path d="m6 6 12 12M18 6 6 18"/>', min:'<path d="M6 12h12"/>', left:'<path d="m14.5 6-6 6 6 6"/>',
  shield:'<path d="M12 3 4.5 6v5.5c0 4.600 3 8 7.500 9.500 4.500-1.500 7.500-4.900 7.500-9.500V6Z"/><path d="M9.500 11.500V10a2.500 2.500 0 0 1 5 0v1.500M8.800 11.500h6.400v4H8.800Z"/>', plus:'<circle cx="12" cy="12" r="8.500"/><path d="M12 8v8M8 12h8"/>', bug:'<path d="M8 9.500h8v5a4 4 0 0 1-8 0ZM9.500 9.500a2.500 2.500 0 0 1 5 0M4 12.500h4M16 12.500h4M5 7l3 2.500M19 7l-3 2.500M5 19l3.300-2.600M19 19l-3.300-2.600"/>',
  way:'<path d="M9 5 4.500 9.500 9 14M4.500 9.500H15a4.500 4.500 0 0 1 0 9h-3"/>', no:'<circle cx="12" cy="12" r="8.500"/><path d="M8 12h8"/>', stop:'<path d="M8 3.500h8L20.500 8v8L16 20.500H8L3.500 16V8Z"/><path d="M12 8v5M12 16h.01"/>' };
const SEAL = 'M12 2.500l2.300 1.800 2.900-.200.900 2.800 2.400 1.600-.800 2.800.800 2.800-2.400 1.600-.900 2.800-2.900-.200L12 20.100l-2.300-1.800-2.900.200-.900-2.800-2.400-1.600.800-2.800-.800-2.800 2.400-1.600.900-2.800 2.900.200Z';
const svg = (n) => `<svg viewBox="0 0 24 24" aria-hidden="true">${P[n]}</svg>`;
const seal = (full) => `<svg viewBox="0 0 24 24" aria-hidden="true"><path ${full ? 'class="f"' : ''} d="${SEAL}"/><path d="m8.600 11.500 2.400 2.400 4.400-4.700"/></svg>`;
window.BurnishArt = { svg, seal };
const esc = (s) => String(s).replace(/[&<>"]/g, (c) => ({ '&':'&amp;','<':'&lt;','>':'&gt;','"':'&quot;' }[c]));
const FEED = 'Developer feed', BREW = 'Homebrew', MS = "Microsoft's catalogue";
const up = (id, name, h, from, to, day, src, host, notes, more = {}) => ({ id, name, h, from, to, day, src, host, notes, list: 'updates', on: true, hist: [], ...more });

const DATA = {
  mac: () => [
    up('adguard','Adguard',150,'2.20.1','2.20.2','December 28',FEED,'static.adtidy.org',[['shield','Security: updated the certificate store'],['plus','New per-network filtering rules'],['bug','Fixes a crash when reconnecting a display']], { all: ['Faster startup on Apple silicon','Fixed DNS settings resetting after sleep'], skipped: ['2.20.1.1','Fixed filters not updating on Wi-Fi changes'] }),
    up('discord','Discord',278,'0.0.416','0.0.419','December 29',BREW,'dl.discordapp.net',null,{ open: true, hist: [['Found 0.0.419 (Homebrew)','29 Dec at 09:12']] }),
    up('figma','Figma',30,'126.9.16','126.10.11','December 27',BREW,'desktop.figma.com'),
    up('firefox','Firefox',55,'157.0.2','158.0.1','December 28',BREW,'download-installer.cdn.mozilla.net'),
    up('chrome','Google Chrome',90,'155.0.8059.86','156.0.8078.48','December 30',BREW,'dl.google.com'),
    up('slack','Slack',20,'4.51.140','4.52.182','December 28','App Store','',null,{ store: true, on: false }),
    { id:'brave', name:'Brave Browser', h:40, from:'1.98.60', src:BREW, list:'ok', prev:'1.97.124', hist:[['Updated 1.97.124 → 1.98.60.','25 Dec at 01:21'],['Found 1.98.60 (Homebrew)','25 Dec at 00:21']] },
    { id:'stremio', name:'Stremio', h:290, from:'5.1.30', src:BREW, list:'ok', hist:[], note:"The installed version is newer than Homebrew's 5.1.26" },
    { id:'telegram', name:'Telegram', h:235, from:'13.1.0', src:'App Store', list:'ok', hist:[] },
    { id:'whatsapp', name:'WhatsApp', h:150, from:'26.41.74', src:'App Store', list:'ok', hist:[] },
    { id:'xcode', name:'Xcode', h:250, from:'27.1', src:'App Store', list:'ok', hist:[] },
    { id:'logi', name:'LogiPluginService', h:290, from:'6.4.2.3414', src:BREW, list:'ask', hist:[] },
    { id:'finalcut', name:'Final Cut Pro', h:120, from:'12.3', src:'', list:'cant', hist:[], why:'Updated by Apple through Software Update' } ],
  win: () => [
    up('bitwarden','Bitwarden',258,'2026.11.1','2026.11.2','22 December',MS,'github.com'),
    up('gimp','GIMP',60,'3.2.6','3.2.8.0','14 December',MS,'download.gimp.org'),
    up('chrome','Google Chrome',90,'159.0.8154.96','159.0.8154.113','29 December',MS,'dl.google.com'),
    up('firefox','Mozilla Firefox',55,'162.0','162.0.2','21 December',MS,'download-installer.cdn.mozilla.net',[['bug','Fixed incoming WebRTC calls failing to connect in some web-based phone systems'],['bug','Fixed Firefox crashing when deleting a large number of history entries'],['bug','Fixed some websites showing a blank page after a link was followed']]),
    up('notepad','Notepad++',125,'8.9.9','8.9.9.1','19 December',MS,'github.com'),
    up('obs','OBS Studio',0,'33.0.2','33.1.0','12 December',MS,'cdn-fastly.obsproject.com',null,{ open: true }),
    up('obsidian','Obsidian',295,'1.16.1','1.16.2','23 December','GitHub','github.com'),
    { id:'edge', name:'Microsoft Edge', h:215, from:'159.0.4402.70', src:MS, list:'ok', hist:[] },
    { id:'inkscape', name:'Inkscape (portable)', h:0, from:'1.4.4', src:MS, list:'ask', hist:[] } ],
};
const TABS = { mac: [['updates','Updates'],['ok','Up to date'],['ask','Needs confirmation'],['cant',"Can't check"],['ign','Ignored']], win: [['updates','Updates'],['ok','Installed'],['ask','Questions'],['ign','Skipped']] };
const EMPTY = { mac: { updates:["Everything's up to date",'Checked just now.'], ok:['Nothing here yet','Apps with no update waiting show here.'], ask:['Nothing to confirm',"When Burnish isn't sure which Homebrew entry is an app, it asks here."], cant:['Every app has a source',"Apps Burnish can't find an update source for show here, with the reason."], ign:['Nothing ignored','Apps and versions you ignore show here.'] },
  win: { updates:['Everything is up to date','Burnish will tell you when something new comes out.'], ok:['Nothing here yet',''], ask:['No questions',"When Burnish finds an app but isn't sure which one it is, it asks here instead of guessing."], ign:['Nothing skipped','Skip an update and it waits here, in case you change your mind.'] } };
const PHASES = { mac: ['Verifying','Unpacking','Replacing'], win: ['Checking','Installing'] };
const SETTINGS = {
  mac: { General: [null,[['Check for updates','',['Once a day','Every 6 hours','Once a week','Only when I ask']],['Notify me when updates are found','At most one notification a day.',true]],null,[['Open Burnish at login','',false],['Show Burnish in the Dock','While a window is open. Burnish stays in the menu bar either way.',true],['Tell me about new versions of Burnish','Burnish checks once a day. You choose whether to install.',true]]],
    Updates: ['Automatic updates',[['Install app updates automatically',"Only apps that aren't open, never major upgrades, and with every check. Security updates skip the wait, and each app can choose for itself in its rules.",false],['Wait after a release','',['3 days','1 day','7 days','No wait']]],'Homebrew',[['Apps installed with Homebrew','By default Burnish shows their status and leaves updating to brew upgrade, so the two never fight.',["Show, don't update",'Update them too']]],'A way back',[['Keep replaced versions for 30 days',"Each app's previous version waits in Burnish's own folder, so emptying the Trash doesn't take away Put Back.",false]]],
    Sources: ['Apps',[['Also check apps in ~/Applications','Burnish always checks /Applications.',true]],'Where Burnish asks',[['Look up App Store apps with Apple',"Sends the bundle IDs of your App Store apps to Apple's public lookup.",true],['Use community fixes and feeds',"Downloads match corrections and update feeds from Burnish's GitHub repository once a day.",true]]],
    Privacy: ['What leaves this Mac',["Homebrew's app list, once a day","Apple's App Store lookup, with your App Store apps' bundle IDs","Each app's own update feed, its release notes, and the download itself","GitHub, for apps whose downloads live there, and for community fixes and feeds","Burnish's own update feed, about once a day"].map((t) => [t]),null,[['No account, no analytics, no crash reports.','Logs stay on this Mac.']]] },
  win: { General: [null,[['Check for updates','',['Once a day','Every 6 hours','Once a week','Only when I ask']],['Tell me when there are updates','',true],['Start with Windows','',true],['Look for new versions of Burnish','Once a day. You choose when to install one.',true]]],
    Installing: [null,[['Update apps without asking','On the regular checks, when an app is closed. Never major upgrades, which may cost money.',false],['Wait after a release','Gives bad releases time to be caught',['3 days','1 day','7 days','No wait']],['Keep older versions for 30 days','So you can go back',true]]],
    'Where Burnish looks': [null,[["Microsoft's app catalogue",'Most updates are found here. Always on.'],["Each app's own update address","Asks the app's maker directly",true],['GitHub','New releases, before the catalogue has them',true]],'What leaves this PC',[['Only what it takes to ask for updates.','No account, no analytics, no crash reports.']]] } };

const reduced = matchMedia('(prefers-reduced-motion: reduce)');
const now = () => 'Today at ' + new Date().toLocaleTimeString('en-GB', { hour:'2-digit', minute:'2-digit' });

class Burnish {
  constructor(el, os) {
    this.el = el; el.classList.add('bd');
    el.innerHTML = '<div class="scene"></div><div class="say" aria-live="polite"></div>';
    this.scene = el.firstChild; this.sayEl = el.lastChild;
    el.addEventListener('click', (e) => { const b = e.target.closest('[data-a]'); if (!b) { if (this.menu) { this.menu = false; this.draw(); } return; } if (b.dataset.a !== 'menu' && this.menu) this.menu = false; this[b.dataset.a](b.dataset.v, b); });
    el.addEventListener('input', (e) => { if (e.target.matches('.find input')) { this.q = e.target.value; this.draw(); } });
    el.addEventListener('keydown', (e) => this.key(e));
    this.start(os);
  }
  start(os) {
    clearInterval(this.timer); this.run = (this.run || 0) + 1;
    this.os = os || this.os; this.el.dataset.os = this.os; this.apps = DATA[this.os]();
    Object.assign(this, { tab:'updates', dt:'over', open:true, pop:false, sheet:null, set:null, q:null, sort:'name', menu:false, batch:null, checking:null, deep:false, notes:false, missed:false, checked:'Checked 7 minutes ago', prefs:{}, ans:null, cleared:false });
    this.sel = 'adguard'; if (this.os === 'win') this.sel = 'firefox';
    this.say(this.os === 'mac' ? 'It works like the real one. Press Update, open an app, or click the bell in the menu bar.' : 'It works like the real one. Press Update, open an app, or click the bell by the clock.');
    this.draw();
  }
  say(t, again) { this.sayEl.innerHTML = `<span>${esc(t)}</span>${again ? '<button class="l" data-a="restart">Start again</button>' : ''}`; }
  restart() { this.start(); }
  get mac() { return this.os === 'mac'; }
  app(id) { return this.apps.find((a) => a.id === id); }
  img(a, c) { return `<img class="${c}" src="assets/apps/${this.mac ? 'mac' : 'win'}-${a.id}.png" alt="" width="42" height="42">`; }
  items(tab = this.tab) {
    let l = this.apps.filter((a) => a.list === tab);
    if (this.q) l = l.filter((a) => a.name.toLowerCase().includes(this.q.toLowerCase()));
    if (this.sort === 'date') l.sort((a, b) => parseInt((b.day || '0').replace(/\D/g, '')) - parseInt((a.day || '0').replace(/\D/g, '')));
    else l.sort((a, b) => a.name.localeCompare(b.name));
    return tab === 'updates' ? [...l.filter((a) => !a.store), ...l.filter((a) => a.store)] : l;
  }
  waiting() { return this.apps.filter((a) => a.list === 'updates' && !a.done); }
  ticked() { return this.waiting().filter((a) => a.on && !a.store && !a.busy); }

  /* ---- what the buttons do ---- */
  go(t) { this.forget(); this.tab = t; this.q = null; this.deep = false; this.dt = 'over'; this.notes = this.missed = false; this.sel = this.items()[0]?.id; this.draw(); }
  forget() { this.apps.forEach((a) => { if (a.done) { a.done = false; a.list = 'ok'; } }); }
  pick(id) { this.sel = id; this.deep = true; this.notes = this.missed = false; if (!this.dtabs(this.app(id)).some((t) => t[0] === this.dt)) this.dt = 'over'; this.draw(); }
  shallow() { this.deep = false; this.draw(); }
  detail(t) { this.dt = t; this.draw(); }
  tick(id) { const a = this.app(id); a.on = !a.on; this.draw(); }
  find() { this.q = this.q === null ? '' : null; this.draw(); this.el.querySelector('.find input')?.focus(); }
  order() { this.sort = this.sort === 'name' ? 'date' : 'name'; this.say(this.sort === 'name' ? 'Sorted by name.' : 'Sorted by date, newest first.'); this.draw(); }
  close() { this.open = false; this.set = this.sheet = null; this.say(this.mac ? 'The window is closed, but Burnish is still up there. Click the bell.' : 'The window is closed, but Burnish is still down there. Click the bell by the clock.'); this.draw(); }
  show() { this.open = true; this.pop = false; this.draw(); }
  bell(_, b) { this.pop = !this.pop; this.draw(); if (this.pop) this.el.querySelector('.bell').classList.add('ring'); }
  settings(t) { this.set = t || Object.keys(SETTINGS[this.os])[0]; this.open = true; this.pop = false; this.draw(); }
  shut() { this.set = this.sheet = null; this.draw(); }
  flip(k, b) { this.prefs[k] = b.getAttribute('aria-checked') !== 'true'; this.draw(); }
  full() { this.notes = !this.notes; this.draw(); }
  also() { this.missed = !this.missed; this.draw(); }
  finder(id) { this.say(`On your ${this.mac ? 'Mac' : 'PC'} this shows ${this.app(id).name} in ${this.mac ? 'Finder' : 'its folder'}.`); this.draw(); }
  store() { this.say('On your Mac this opens the App Store, which updates its own apps.'); }
  skip(id) { const a = this.app(id); const l = this.items(), i = l.indexOf(a); a.list = 'ign'; a.ver = true; this.sel = (l[i + 1] || l[i - 1])?.id; this.deep = false; this.say(this.mac ? `Burnish stays quiet about ${a.name} ${a.to}. It's under Ignored if you change your mind.` : `Burnish stays quiet about ${a.to}. It's under Skipped if you change your mind.`); this.draw(); }
  ignore(id) { const a = this.app(id); const l = this.items(), i = l.indexOf(a); a.was = a.list; a.list = 'ign'; a.ver = false; this.sel = (l[i + 1] || l[i - 1])?.id; this.deep = false; this.say(`Burnish stays quiet about ${a.name}. It's under ${this.mac ? 'Ignored' : 'Skipped'} if you change your mind.`); this.draw(); }
  unskip(id) { const a = this.app(id); const l = this.items(), i = l.indexOf(a); a.list = a.to ? 'updates' : (a.was || 'ok'); this.sel = (l[i + 1] || l[i - 1])?.id; this.deep = false; this.say(`${a.name} is back under ${a.to ? 'Updates' : this.mac ? 'Up to date' : 'Installed'}.`); this.draw(); }
  yes(id) { const a = this.app(id); a.list = 'ok'; a.src = this.mac ? BREW : MS; this.sel = null; this.deep = false; this.say(`Thanks. ${a.name} is up to date, and Burnish won't ask again.`); this.draw(); }
  nope(id) { const a = this.app(id); a.list = this.mac ? 'cant' : 'ok'; a.why = 'No update source found'; this.sel = null; this.deep = false; this.say(`Fine. Burnish leaves ${a.name} alone rather than guess.`); this.draw(); }
  answer(v) { this.ans = v; this.draw(); }
  save(id) { this.ans === 'y' ? this.yes(id) : this.nope(id); this.ans = null; }
  back(id) { this.sheet = { id, skip: false }; this.draw(); this.el.querySelector('.sh .p.m')?.focus({ preventScroll: true }); }
  skips() { this.sheet.skip = !this.sheet.skip; this.draw(); }
  restore() {
    const { id, skip } = this.sheet, a = this.app(id), left = a.from, old = a.prev; this.sheet = null;
    Object.assign(a, { to: left, from: old, prev: null, done: false, on: false, day: a.day || (this.mac ? 'December 24' : '24 December'), list: skip ? 'ign' : 'updates', ver: skip });
    a.hist.unshift([this.mac ? `Put back ${old}. ${left} went to the Trash.` : `Went back to ${old}`, now()]);
    this.tab = skip ? 'ign' : 'updates'; this.sel = id; this.dt = 'over'; this.cleared = false;
    this.say(skip ? `${a.name} ${old} is back, and ${left} waits under ${this.mac ? 'Ignored' : 'Skipped'}.` : `${a.name} ${old} is back. ${left} stays under Updates, unticked.`); this.draw();
  }
  async check() {
    if (this.checking || this.batch || this.apps.some((a) => a.busy)) return;
    const run = this.run, n = this.apps.length; this.forget(); this.sel = this.items().some((a) => a.id === this.sel) ? this.sel : this.items()[0]?.id;
    for (let i = 1; i <= n; i++) { this.checking = [i, n]; if (i === 1) this.draw(); else this.el.querySelectorAll('[data-chk]').forEach((e) => { e.textContent = `Checked ${i} of ${n} apps`; }); await this.wait(110); if (run !== this.run) return; }
    this.checking = null; this.checked = 'Checked just now'; const w = this.waiting().length;
    this.say(w ? `Checked every app. ${w} ${w === 1 ? 'update is' : 'updates are'} waiting.` : 'Checked every app. Nothing new.', !w); this.draw();
  }
  wait(ms) { return new Promise((r) => setTimeout(r, reduced.matches ? Math.min(ms, 60) : ms)); }
  async one(id) { if (this.app(id).busy) return; this.say(this.mac ? `Every check runs before ${this.app(id).name} is touched.` : `Every check runs before ${this.app(id).name} is changed.`); await this.install(this.app(id)); if (!this.batch) this.after(); }
  async all() {
    const l = this.ticked(); if (!l.length || this.batch) return; const run = this.run;
    this.batch = { n: l.length, done: 0 }; l.forEach((a) => { a.wait = true; }); this.say('One after another, with every check.'); this.draw();
    for (const a of l) { await this.install(a, 0.6); if (run !== this.run) return; this.batch.done++; this.draw(); }
    this.batch = null; this.after();
  }
  async install(a, speed = 1) {
    const run = this.run, step = (label, f) => { a.phase = label; a.f = f; this.el.querySelectorAll(`[data-pr="${a.id}"]`).forEach((e) => { e.firstChild.textContent = label; e.querySelector('i').style.width = f * 100 + '%'; }); };
    a.wait = false; a.busy = true; step('Downloading 0%', 0); this.draw();
    for (let i = 1; i <= 14; i++) { await this.wait(75 * speed); if (run !== this.run) return; step(`Downloading ${Math.round(i / 14 * 100)}%`, i / 14 * 0.7); }
    const ph = PHASES[this.os]; for (let i = 0; i < ph.length; i++) { step(ph[i], 0.75 + i * 0.1); await this.wait(420 * speed); if (run !== this.run) return; }
    if (a.open && this.mac) { step('Relaunching', 0.97); await this.wait(420 * speed); if (run !== this.run) return; }
    a.hist.unshift([this.mac ? `Updated ${a.from} → ${a.to}. Checked: ${a.src === FEED ? '' : 'checksum, '}same developer, Gatekeeper and built for this Mac.` : `Updated ${a.from} → ${a.to}`, now()]);
    Object.assign(a, { busy: false, done: true, prev: a.from, from: a.to, on: false }); this.checked = 'Checked just now'; this.draw();
    this.say(this.mac ? `${a.name} is up to date. The old version is in the Trash, and Put Back returns it.` : `${a.name} is up to date. Open it under Installed to go back.`);
  }
  async after() {
    const left = this.waiting().filter((a) => !a.store); if (left.length || this.apps.some((a) => a.busy)) { this.draw(); return; }
    const run = this.run; await this.wait(1500); if (run !== this.run || this.apps.some((a) => a.busy) || this.tab !== 'updates') return;
    this.forget(); this.deep = false; this.sel = this.items()[0]?.id; this.cleared = true; this.draw();
    this.say(this.waiting().length ? "Nice. Only the App Store's own update is left." : `All done. Look under ${this.mac ? 'Up to date' : 'Installed'} to put one back.`, true);
  }
  key(e) {
    if (e.key === 'Escape') { if (this.sheet || this.set) this.shut(); else if (this.menu) { this.menu = false; this.draw(); } else if (this.pop) { this.pop = false; this.draw(); } else if (this.q !== null) this.find(); return; }
    const row = e.target.closest('.side .pick'); if (!row || !/^Arrow(Up|Down)$/.test(e.key)) return;
    e.preventDefault(); const l = this.items(), i = l.findIndex((a) => a.id === this.sel) + (e.key === 'ArrowDown' ? 1 : -1); if (l[i]) { this.sel = l[i].id; this.draw(); this.el.querySelector(`.side .pick[data-v="${l[i].id}"]`)?.focus(); }
  }

  /* ---- what it looks like ---- */
  draw() {
    const f = document.activeElement, at = this.el.contains(f) ? (f.matches('.find input') ? '.find input' : f.dataset.a && `[data-a="${f.dataset.a}"][data-v="${f.dataset.v || ''}"]`) : null, inPop = f?.closest?.('.pop');
    const y = [...this.scene.querySelectorAll('.side .list,.pop .list,.dc')].map((e) => [e.className, e.closest('.pop') ? '.pop ' : '.w ', e.scrollTop, this._sel]);
    const first = !this.scene.querySelector('.w'), pops = !this.scene.querySelector('.pop');
    this.scene.innerHTML = this.bar_() + (this.open ? this.window_() : `<div class="gone"><span>${this.mac ? 'Burnish lives in the menu bar.' : 'Burnish lives by the clock.'}</span><button class="p m" data-a="show" data-v="">Open Burnish</button></div>`) + (this.pop ? this.popup() : '');
    if (!first) { const w = this.scene.querySelector('.w'); if (w) w.style.animation = 'none'; } if (!pops) { const p = this.scene.querySelector('.pop'); if (p) p.style.animation = 'none'; }
    for (const [c, p, t, s] of y) { const e = this.scene.querySelector(p + '.' + c.split(' ')[0]); if (e && (c !== 'dc' || s === this.sel + this.dt)) e.scrollTop = t; }
    this._sel = this.sel + this.dt;
    if (at) { const t = (inPop && this.scene.querySelector('.pop ' + at)) || this.scene.querySelector(at); if (t && t !== document.activeElement) { t.focus({ preventScroll: true }); if (t.matches('input')) t.setSelectionRange(99, 99); } }
  }
  bar_() {
    const n = this.waiting().length, bell = `<button class="bell" data-a="bell" data-v="" aria-label="Burnish, ${n} updates" aria-expanded="${this.pop}">${svg('bell')}${n ? '<i></i>' : ''}</button>`, d = new Date(), t = d.toLocaleTimeString('en-GB', { hour:'2-digit', minute:'2-digit' });
    return this.mac ? `<div class="mb"><b>Burnish</b><span class="x">File</span><span class="x">Edit</span><span class="x">Window</span><div class="r">${bell}<time>${t}</time></div></div>`
      : `<div class="mb"><div class="start" aria-hidden="true"><u></u><u></u><u></u><u></u></div><div class="r">${bell}<time>${t}<br>${d.toLocaleDateString('en-GB')}</time></div></div>`;
  }
  window_() {
    const tabs = TABS[this.os].map(([k, n]) => { const c = k === 'updates' ? this.waiting().length : this.apps.filter((a) => a.list === k).length; return `<button data-a="go" data-v="${k}" aria-pressed="${this.tab === k}">${n}${c && k !== 'ign' && !(k === 'ok' && !this.mac) ? `<em>${c}</em>` : ''}</button>`; }).join('');
    const rb = (a, i, l, c = '') => `<button class="rnd ${c}" data-a="${a}" data-v="" aria-label="${l}" title="${l}">${svg(i)}</button>`;
    const top = this.mac ? `<div class="lights"><button data-a="close" data-v="" aria-label="Close">×</button><i></i><i></i></div><div class="tabs">${tabs}</div><div class="rb">${rb('find','search','Search apps')}${rb('order','sort','Sort by name or by date')}${rb('check','again','Check Now', this.checking ? 'spin' : '')}${rb('settings','set','Settings')}</div>`
      : `<div class="brand">${svg('bell')}Burnish</div><div class="tabs">${tabs}</div><div class="rb">${rb('settings','set','Settings')}${rb('close','min','Minimise')}${rb('close','x','Close')}</div>`;
    const l = this.items(); if (!l.some((a) => a.id === this.sel)) this.sel = l[0]?.id; const a = this.app(this.sel);
    let main;
    if (!l.length && !this.q) { const [h, p] = this.checking ? ['Looking for updates', this.line()] : EMPTY[this.os][this.tab]; main = `<div class="empty ${this.tab === 'updates' && this.cleared ? 'ding' : ''}">${svg('bell')}<h3>${h}</h3><p ${this.checking ? 'data-chk' : ''}>${p}</p><button class="p" data-a="check" data-v="" ${this.checking ? 'disabled' : ''}>${this.mac ? 'Check Now' : 'Check again'}</button></div>`; }
    else main = `<div class="side">${this.q !== null ? `<div class="find">${svg('search')}<input placeholder="Search apps" aria-label="Search apps" value="${esc(this.q)}"><button data-a="find" data-v="" aria-label="Close search">${svg('x')}</button></div>` : ''}<div class="list">${this.rows(l)}</div>${this.tab === 'updates' ? this.dark() : `<div class="cb"><span data-chk>${this.line()}</span><button class="p sm" data-a="check" data-v="" ${this.checking ? 'disabled' : ''}>${this.mac ? 'Check Now' : 'Check again'}</button></div>`}</div>${a ? this.panel(a) : `<div class="empty"><h3>No results</h3><p>Nothing matches “${esc(this.q)}”.</p></div>`}`;
    return `<div class="w ${this.deep ? 'deep' : ''}" role="group" aria-label="Burnish"><div class="top">${top}</div><div class="main">${main}</div>${this.sheet ? this.ask() : ''}${this.set ? this.sets() : ''}</div>`;
  }
  line() { return this.checking ? `Checked ${this.checking[0]} of ${this.checking[1]} apps` : this.checked; }
  rows(l) {
    const row = (a) => `<div class="row ${a.id === this.sel ? 'on' : ''}"><button class="pick" data-a="pick" data-v="${a.id}" aria-pressed="${a.id === this.sel}">${this.img(a, 'ic')}<span class="nm"><b>${a.name}</b><span>${this.sub(a)}</span></span></button>${this.tab === 'updates' ? this.control(a, 'list') : ''}</div>`;
    if (this.tab !== 'updates' || !this.mac) return l.map(row).join('');
    const r = l.filter((a) => !a.store), s = l.filter((a) => a.store), g = (t, x) => x.length ? `<div class="gh">${t} <span>${x.length}</span></div>${x.map(row).join('')}` : '';
    return g('Ready to install', r) + g('Updated elsewhere', s);
  }
  sub(a) { return a.list === 'updates' ? (a.done ? a.from : a.to) : a.list === 'ign' ? (a.ver ? (this.mac ? `Ignoring version ${a.to}` : `Skipped ${a.to}`) : this.mac ? 'Ignored' : 'Skipped') : a.from; }
  control(a, where) {
    const k = where === 'big' ? '' : 'sm';
    if (a.busy) return `<div class="st" data-pr="${a.id}"><span>${a.phase}</span><div class="pr"><i style="width:${a.f * 100}%"></i></div></div>`;
    if (a.done) return `<div class="st done">${seal(false)}${a.open && this.mac ? 'Done, relaunched' : 'Done'}</div>`;
    if (a.wait) return '<div class="st">Waiting</div>';
    if (a.store) return `<button class="p s ${k}" data-a="store" data-v="${a.id}">App Store</button>`;
    if (where === 'list') return `<button class="tick" role="checkbox" data-a="tick" data-v="${a.id}" aria-checked="${a.on}" aria-label="Include ${a.name}" ${this.batch ? 'disabled' : ''}>${svg('tick')}</button>`;
    return `<button class="p s ${k}" data-a="one" data-v="${a.id}" aria-label="Update ${a.name}">Update</button>`;
  }
  dark() {
    const n = this.ticked().length, b = this.batch, any = this.waiting().some((a) => !a.store);
    return `<div class="bar"><div><b>${b ? 'Updating your apps' : !any ? 'Nothing to update together' : n ? `${n} selected` : 'Nothing selected'}</b><span ${b ? '' : 'data-chk'}>${b ? `${b.done} of ${b.n} done` : this.line()}</span></div>${b ? `<div class="pr"><i style="width:${b.done / b.n * 100}%"></i></div>` : any ? `<button class="p m" data-a="all" data-v="" ${n ? '' : 'disabled'}>Update${n ? ' ' + n : ''}</button>` : ''}</div>`;
  }
  dtabs(a) { const t = [['over','Overview']]; if (a.list === 'updates' && !a.done) t.push(['marks', this.mac ? 'Hallmarks' : 'Checks']); t.push(['facts','Details']); if (a.hist.length || (a.list === 'updates' && this.mac)) t.push(['hist','History']); return t; }
  marks(a) {
    const m = [], M = (g, full, t, p, short) => m.push({ g, full, t, p, short: short || t });
    if (this.mac) {
      const feed = a.src === FEED;
      if (a.store) { M('Confirmed now', 1, "Apple's App Store", 'Apple reviews and signs what it offers.'); M('Confirmed now', 1, `Newer than yours: ${a.from} → ${a.to}`, 'Burnish never installs an older version.', 'Newer than yours'); M('Checked by whoever installs it', 0, 'Signature and checksum', 'The App Store checks both itself.'); return m; }
      M('Confirmed now', 1, feed ? "The developer's own update feed" : "Homebrew's catalogue", `From ${a.host}, over HTTPS.`); M('Confirmed now', 1, `Newer than yours: ${a.from} → ${a.to}`, 'Burnish never installs an older version.', 'Newer than yours');
      if (feed) { M('Not offered by this source', -1, 'No update signing key', `${a.name} doesn't pin one, so the other checks carry the weight.`); M('Not offered by this source', -1, 'No checksum published', 'The new copy still has to be code-signed by the same developer.'); }
      else M('Checked before it goes in', 0, 'Matches the published checksum', 'The download must be the exact file Homebrew lists.');
      M('Checked before it goes in', 0, 'Same developer as your copy', `Signed by ${a.name}'s developer, with the same bundle ID.`); M('Checked before it goes in', 0, 'Accepted by Gatekeeper', 'macOS checks the new copy the way it checks anything you download.'); M('Checked before it goes in', 0, 'Built for this Mac', "The new copy must run on this Mac's chip and macOS version, and natively if yours does.");
      M('If you change your mind', -2, 'A way back', 'Your current version goes to the Trash, and Put Back returns it.');
    } else {
      M('Known now', 1, a.src, a.src === 'GitHub' ? 'Its newest release, at github.com.' : `Its download is at ${a.host}.`); M('Known now', 1, 'Newer than yours', `${a.from} → ${a.to}`);
      M('Before it goes in', 0, 'Matches the published checksum', 'So nobody changed the file on its way here.'); M('Before it goes in', 0, 'Signature compared with yours', 'If your copy is signed, the new one has to be signed by the same company.'); M('Before it goes in', 0, 'Scanned for viruses', 'By the virus protection on this PC.');
    }
    return m;
  }
  mark(x, long) { const i = x.full === 1 ? seal(true) : x.full === 0 ? seal(false) : svg(x.full === -1 ? 'no' : 'way'); return `<div class="hk ${x.full < 0 ? 'no' : ''}">${i}<div>${long ? x.t : x.short}${long ? `<p>${x.p}</p>` : ''}</div></div>`; }
  panel(a) {
    const T = this.dtabs(a), t = T.some((x) => x[0] === this.dt) ? this.dt : 'over', upd = a.list === 'updates' && !a.done, m = upd ? this.marks(a) : [];
    const head = t !== 'over' ? `<div class="dhs">${this.img(a, '')}<div><h3>${a.name}</h3><p>${upd ? `${a.from} → ${a.to}` : a.from}</p></div></div>` : '';
    let c = '', low = '';
    if (t === 'over') {
      const v = upd || (a.list === 'ign' && a.to) ? `<s>${a.from}</s>${svg('arrow')}${a.to}` : a.list === 'ok' || a.done ? `${seal(true).replace('<svg', '<svg style="width:19px;color:var(--mark)"').replace('class="f"', 'fill="currentColor"').replace(/<path d="m8/, '<path stroke="var(--t)" d="m8')}Up to date` : a.from;
      const s = upd || (a.list === 'ign' && a.to) ? `Released ${a.day} · ${a.src}` : a.list === 'ok' || a.done ? `${a.from} · ${a.src}` : a.list === 'ask' ? (this.mac ? 'Needs confirmation' : 'Burnish has a question about it.') : a.list === 'cant' ? `Can't check: ${a.why}` : 'Ignored';
      c = `<div class="dh"><h3>${a.name}</h3><div class="v">${v}</div><small>${s}</small></div>`;
      if (upd) {
        const none = this.mac ? (a.src === BREW ? "Homebrew doesn't carry release notes." : "The developer didn't publish notes for this version.") : 'There are no notes for this version.';
        c += `<h4>${this.mac ? "What's New" : "What's new"}</h4>${a.notes ? `<ul class="nt">${a.notes.map(([i, x]) => `<li>${svg(i)}<span>${x}</span></li>`).join('')}${this.notes && a.all ? a.all.map((x) => `<li>${svg('plus')}<span>${x}</span></li>`).join('') : ''}</ul>${a.all ? `<div class="lk"><button class="l" data-a="full" data-v="">${this.notes ? 'Fewer notes' : 'Full release notes'}</button><button class="l" data-a="also" data-v="">You also skipped 1 version</button></div>` : ''}${this.missed && a.skipped ? `<div class="more"><b>${a.skipped[0]}</b><p>${a.skipped[1]}</p></div>` : ''}` : `<p class="fine">${none}</p>`}`;
        low = `<div class="hm"><header><h4>${this.mac ? 'Hallmarks' : 'Checks'}</h4><button class="l" data-a="detail" data-v="marks">See all ${m.length}</button></header><div class="g2">${m.filter((x) => x.full >= 0).slice(0, 4).map((x) => this.mark(x)).join('')}</div></div>`;
      }
      if (a.note) c += `<p class="fine" style="margin-top:18px">${a.note}</p>`;
      if (a.list === 'ask') c += this.mac ? `<div class="more" style="margin-top:22px"><b>Is LogiPluginService the app Homebrew calls “logi-options+” (logi-options+)?</b><div class="lk" style="margin:13px 0"><button class="p s" data-a="yes" data-v="${a.id}">Yes, That's It</button><button class="p" data-a="nope" data-v="${a.id}">No</button></div><p class="fine">Burnish only alerts you about updates once it's sure which app this is.</p></div>`
        : `<h4>Is this Inkscape?</h4>${[['y','Inkscape'],['n','None of these']].map(([k, x]) => `<label class="ans"><input type="radio" name="ans" data-a="answer" data-v="${k}" ${this.ans === k ? 'checked' : ''}>${x}</label>`).join('')}`;
      if ((a.list === 'ok' || a.done) && a.prev) c += `<h4>Last update</h4><p>${a.hist[0][0]}</p><small class="fine">${a.hist[0][1]}</small><button class="p sm" style="margin-top:12px" data-a="back" data-v="${a.id}">${this.mac ? `Put Back ${a.prev}…` : `Go back to ${a.prev}…`}</button>`;
    } else if (t === 'marks') {
      const G = [...new Set(m.map((x) => x.g))], col = (g) => g.map((x) => `<div class="gt">${x}</div>${m.filter((y) => y.g === x).map((y) => this.mark(y, 1)).join('')}`).join(''), later = G.filter((g) => /before it goes|installs it/i.test(g));
      c = `<div class="g2" style="gap:15px 26px"><div class="col">${col(G.filter((g) => !later.includes(g)))}</div><div class="col">${col(later)}</div></div>`;
    } else if (t === 'facts') {
      const F = this.mac ? [['Installed',a.from],['Latest',upd ? a.to : a.from],['Released',a.day ? a.day + ', 2026' : 'Not listed'],['Status',upd ? 'Update available' : a.list === 'ok' || a.done ? 'Up to date' : a.list === 'ign' ? 'Ignored' : a.list === 'ask' ? 'Needs confirmation' : "Can't check"],['Source',a.src || 'None'],['Runs on',a.id === 'stremio' ? 'Intel only, through Rosetta' : 'Apple silicon and Intel'],['Location','/Applications']] : [['Installed',a.from],['Latest',upd ? a.to : a.from],['Released',a.day || 'Not listed'],['Source',a.src],['Installed for','Just you'],['Made for','64-bit']];
      const k = 'rule' + a.id;
      c = `<div class="facts">${F.map(([x, y]) => `<div><span>${x}</span><b>${y}</b></div>`).join('')}</div>${a.list === 'cant' ? '' : `<h4>${this.mac ? 'Rules for this app' : "When there's an update"}</h4><div class="rl"><select aria-label="Updates for this app">${(this.mac ? ['Updates: Follow Settings','Updates: Install automatically','Updates: Just tell me'] : ['Same as Windows settings','Install it for me','Ask me','Never tell me']).map((o) => `<option>${o}</option>`).join('').replace('Same as Windows settings', 'Same as Settings')}</select>${this.mac ? `<label ${+a.from.split('.')[0] > 0 && +a.from.split('.')[0] < 50 ? '' : 'hidden'}><button class="sw" role="switch" data-a="flip" data-v="${k}m" aria-checked="${!!this.prefs[k + 'm']}" aria-label="Stay on ${a.from.split('.')[0]}.x"></button>Stay on ${a.from.split('.')[0]}.x</label><label><button class="sw" role="switch" data-a="flip" data-v="${k}b" aria-checked="${!!this.prefs[k + 'b']}" aria-label="Include beta releases"></button>Include beta releases</label>` : ''}</div>`}`;
    } else c = `${a.hist.length ? `<ul class="hs">${a.hist.map(([x, d]) => `<li>${svg(/^(Put|Went)/.test(x) ? 'way' : /^Upd/.test(x) ? 'tick' : 'bell')}<span>${x}</span><time>${d}</time></li>`).join('')}</ul>` : '<p class="fine">Nothing here yet</p>'}${a.prev && (a.list === 'ok' || a.done) ? `<button class="p sm" style="margin-top:18px" data-a="back" data-v="${a.id}">${this.mac ? `Put Back ${a.prev}…` : `Go back to ${a.prev}…`}</button>` : ''}`;
    const B = (k, n, f = '') => `<button class="p ${f}" data-a="${k}" data-v="${a.id}">${n}</button>`;
    const acts = a.busy || a.wait || a.done ? this.control(a, 'big') : upd ? this.control(a, 'big') + B('skip', this.mac ? 'Ignore This Version' : 'Skip this version') : a.list === 'ign' ? B('unskip', this.mac ? 'Stop Ignoring' : 'Bring it back', 's') : a.list === 'ask' && !this.mac ? `<button class="p m" data-a="save" data-v="${a.id}" ${this.ans ? '' : 'disabled'}>Save answer</button>` : B('finder', this.mac ? 'Show in Finder' : 'Show its folder') + (this.mac ? B('ignore', 'Ignore App') : '');
    return `<section class="d ${a.h ? '' : 'grey'}" style="--h:${a.h}" aria-label="${a.name}"><div class="dt"><button class="back" data-a="shallow" data-v="" aria-label="Back to the list">${svg('left')}</button>${T.map(([k, n]) => `<button data-a="detail" data-v="${k}" aria-pressed="${t === k}">${n}</button>`).join('')}</div>${head}${t === 'over' ? this.img(a, 'big') : ''}<div class="dc">${c}</div>${low}<div class="ac">${acts}${this.mac ? `<button class="dots" data-a="more" data-v="" aria-label="More" aria-expanded="${this.menu}">${svg('dots')}</button>` : ''}</div>${this.menu ? `<div class="mn">${`<button data-a="finder" data-v="${a.id}">Show in Finder</button>`}${a.list === 'ign' ? '' : `<button data-a="ignore" data-v="${a.id}" ${a.busy ? 'disabled' : ''}>Ignore App</button>`}<button data-a="detail" data-v="facts">Rules for This App</button></div>` : ''}</section>`;
  }
  more() { this.menu = !this.menu; this.draw(); }
  ask() {
    const { id, skip } = this.sheet, a = this.app(id);
    return `<div class="ov"><div class="sh" role="dialog" aria-label="${this.mac ? 'Put back' : 'Go back'}">${this.img(a, '')}<div><h3>${this.mac ? `Put back ${a.name} ${a.prev}?` : `Go back to ${a.prev}?`}</h3><p>${this.mac ? `${a.from} goes to the Trash.` : 'Going back reinstalls the older version. Some apps lose settings.'}</p><div class="sk"><span>${this.mac ? `Ignore ${a.from} from now on?` : `Skip ${a.from} from now on?`}</span><button class="sw" role="switch" data-a="skips" data-v="" aria-checked="${skip}" aria-label="Ignore ${a.from} from now on"></button></div><p class="fine">${skip ? `${a.name} moves to ${this.mac ? 'Ignored' : 'Skipped'} until a newer version comes out.` : 'It stays under Updates, and Burnish installs it only if you choose to.'}</p><footer><button class="p" data-a="shut" data-v="">Cancel</button><button class="p m" data-a="restore" data-v="">${this.mac ? 'Put Back' : 'Go back'}</button></footer></div></div></div>`;
  }
  sets() {
    const S = SETTINGS[this.os], g = S[this.set]; let h = '';
    for (let i = 0; i < g.length; i += 2) h += `${g[i] ? `<h4>${g[i]}</h4>` : ''}<div class="gp">${g[i + 1].map(([t, p, v]) => { const k = this.set + t; return `<div><div><b>${t}</b>${p ? `<p>${p}</p>` : ''}</div>${Array.isArray(v) ? `<select aria-label="${t}">${v.map((o) => `<option>${o}</option>`).join('')}</select>` : v === undefined ? '' : `<button class="sw" role="switch" data-a="flip" data-v="${esc(k)}" aria-checked="${this.prefs[k] ?? v}" aria-label="${esc(t)}"></button>`}</div>`; }).join('')}</div>`;
    return `<div class="ov"><div class="set" role="dialog" aria-label="Settings"><div class="top"><div class="lights">${this.mac ? '<button data-a="shut" data-v="" aria-label="Close Settings">×</button><i></i><i></i>' : ''}</div><div class="tabs">${Object.keys(S).map((k) => `<button data-a="settings" data-v="${k}" aria-pressed="${k === this.set}">${k}</button>`).join('')}</div><div class="rb" style="min-width:44px">${this.mac ? '' : `<button class="rnd" data-a="shut" data-v="" aria-label="Close Settings">${svg('x')}</button>`}</div></div><div class="sb">${h}</div></div></div>`;
  }
  popup() {
    const l = this.items_('updates'), n = this.waiting().length, row = (a) => `<div class="row"><button class="pick" data-a="jump" data-v="${a.id}">${this.img(a, 'ic')}<span class="nm"><b>${a.name}</b><span>${a.done ? a.from : a.to}</span></span></button>${this.control(a, 'pop')}</div>`, r = l.filter((a) => !a.store), s = l.filter((a) => a.store), k = this.ticked().length;
    const g = (t, x) => x.length ? `${this.mac ? `<div class="gh">${t} <span>${x.length}</span></div>` : ''}${x.map(row).join('')}` : '';
    return `<div class="pop" role="dialog" aria-label="Burnish"><header><div><b>${n ? `${n} update${n === 1 ? '' : 's'}` : 'Burnish'}</b><span data-chk>${this.line()}</span></div><button class="rnd ${this.checking ? 'spin' : ''}" data-a="check" data-v="" aria-label="Check Now">${svg('again')}</button></header>${l.length ? `<div class="list">${g('Ready to install', r)}${g('Updated elsewhere', s)}</div>` : `<div class="ok">${svg('bell')}<b>${EMPTY[this.os].updates[0]}</b></div>`}<footer ${r.some((a) => !a.done) ? '' : 'style="grid-template-columns:1fr"'}><button class="p q" data-a="show" data-v="">Open Burnish</button>${r.some((a) => !a.done) ? `<button class="p m" data-a="all" data-v="" ${this.batch || !k ? 'disabled' : ''}>${this.mac ? 'Update All' : `Update ${k}`}</button>` : ''}</footer></div>`;
  }
  items_(t) { const q = this.q; this.q = null; const l = this.items(t); this.q = q; return l; }
  jump(id) { this.pop = false; this.open = true; this.tab = 'updates'; this.q = null; this.sel = id; this.deep = true; this.dt = 'over'; this.draw(); }
}
window.Burnish = Burnish;
})();
