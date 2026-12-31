// Burnish's homepage: the Mac and Windows switch, scroll reveals, the copy buttons, and the scene in the hero.
// Without this script the page still reads top to bottom; with reduced motion, nothing moves.
(() => {
  const reduceMotion = matchMedia("(prefers-reduced-motion: reduce)").matches;
  document.documentElement.classList.add("js");

  // The switch. The page's head has already picked the visitor's own system.
  const page = document.documentElement;
  const buttons = document.querySelectorAll(".os-switch button");
  const show = (os) => {
    page.dataset.os = os;
    buttons.forEach((b) => b.setAttribute("aria-pressed", String(b.dataset.os === os)));
  };
  buttons.forEach((b) => b.addEventListener("click", () => {
    // Keep the pressed switch where it is while the page around it changes.
    const before = b.getBoundingClientRect().top;
    show(b.dataset.os);
    scrollBy({ top: b.getBoundingClientRect().top - before, behavior: "instant" });
  }));
  show(page.dataset.os);

  // Sections fade up as they arrive.
  const revealer = new IntersectionObserver((entries) => {
    for (const entry of entries) {
      if (entry.isIntersecting) {
        entry.target.classList.add("in");
        revealer.unobserve(entry.target);
      }
    }
  }, { threshold: 0.15, rootMargin: "0px 0px -40px 0px" });
  document.querySelectorAll(".reveal").forEach((el) => revealer.observe(el));

  // The marquee loops by showing its items twice.
  const track = document.querySelector(".marquee-track");
  if (track) {
    for (const item of [...track.children]) {
      const copy = item.cloneNode(true);
      copy.setAttribute("aria-hidden", "true");
      track.appendChild(copy);
    }
  }

  // Copy the Terminal command.
  document.querySelectorAll("[data-copy]").forEach((button) => {
    button.addEventListener("click", async () => {
      const text = document.querySelector(button.dataset.copy)?.textContent ?? "";
      try {
        await navigator.clipboard.writeText(text);
        button.textContent = "Copied";
        button.classList.add("copied");
      } catch {
        button.textContent = "Select and copy";
      }
      setTimeout(() => { button.textContent = "Copy"; button.classList.remove("copied"); }, 1800);
    });
  });

  if (reduceMotion) return;

  // The hero: the bell rings, Burnish checks, four updates arrive and Update All installs them, with
  // the words and the order each app uses. A scene that isn't shown waits.
  const sleep = (ms) => new Promise((resolve) => setTimeout(resolve, ms));
  const seal = '<svg viewBox="0 0 24 24"><path d="M12 1.6l2.7 2 3.3-.3 1.3 3.1 3 1.4-.4 3.3 1.9 2.8-2 2.7.3 3.3-3.1 1.3-1.4 3-3.3-.4L12 22.4l-2.3-1.9-3.3.4-1.4-3L2 16.6l.3-3.3L.4 10.6l1.9-2.8L2 4.500l3-1.400L6.300 0z" /><path d="M7.500 12.300l3 3 6-6.500" /></svg>';

  function perform(scene) {
    const windows = scene.dataset.scene === "win";
    const $ = (name) => scene.querySelector(name);
    const bell = $(".mb-bell"), count = $(".mb-count"), popover = $(".popover"), title = $(".pop-title"), sub = $(".pop-sub");
    const bar = $(".pop-progress"), group = $(".pop-group"), done = $(".pop-done"), updateAll = $(".pop-btn-main");
    const rows = [...scene.querySelectorAll(".pop-rows li")];

    let onScreen = false;
    new IntersectionObserver(([entry]) => { onScreen = entry.isIntersecting; }).observe(scene);
    const wait = async (ms) => {
      await sleep(ms);
      while (!onScreen || document.hidden) await sleep(300);
    };
    const ring = () => {
      bell.classList.remove("ringing");
      void bell.offsetWidth;
      bell.classList.add("ringing");
    };
    const waiting = (n) => {
      title.textContent = n === 0 ? (windows ? "Everything is up to date" : "Up to date") : n === 1 ? "1 update" : `${n} updates`;
      if (group) group.querySelector("span").textContent = String(n);
      if (count) { count.textContent = n ? String(n) : ""; count.classList.toggle("zero", n === 0); }
    };
    const working = (end, words, part) => {
      if (!end.querySelector(".bar")) end.innerHTML = '<span class="now"></span><span class="bar"><i></i></span>';
      end.querySelector(".now").textContent = words;
      void end.offsetWidth;
      end.querySelector("i").style.width = `${part}%`;
    };

    async function play() {
      popover.classList.add("closed");
      bell.classList.remove("open", "ringing");
      waiting(0);
      title.textContent = windows ? "Checking" : "Checking…";
      sub.textContent = windows ? "Checking now…" : "Checked 0 of 38 apps";
      bar.classList.remove("hidden");
      bar.firstElementChild.style.cssText = "transition: none; width: 0";
      done.classList.remove("show");
      group?.classList.add("hidden");
      updateAll.classList.add("off");
      for (const row of rows) {
        row.className = "hidden";
        row.querySelector(".row-end").innerHTML = '<span class="pill">Update</span>';
      }

      await wait(700);
      bell.classList.add("open");
      popover.classList.remove("closed");
      await wait(350);
      bar.firstElementChild.style.cssText = "width: 100%";
      for (let n = 1; n <= 38; n++) {
        if (!windows) sub.textContent = `Checked ${n} of 38 apps`;
        await sleep(40);
      }
      await wait(250);
      bar.classList.add("hidden");
      sub.textContent = "Checked just now";
      waiting(rows.length);
      updateAll.classList.remove("off");
      ring();
      group?.classList.remove("hidden");
      for (const row of rows) {
        row.classList.remove("hidden");
        await sleep(130);
      }

      await wait(2200);
      updateAll.classList.add("pressed");
      await sleep(180);
      updateAll.classList.remove("pressed");
      updateAll.classList.add("off");
      const ends = rows.map((row) => row.querySelector(".row-end"));
      for (const end of ends) end.textContent = "Waiting";
      let left = rows.length;
      for (const end of ends) {
        for (const part of [18, 57, 100]) {
          working(end, `Downloading ${part}%`, part * 0.6);
          await wait(260);
        }
        working(end, windows ? "Checking" : "Verifying", 75);
        await wait(420);
        working(end, windows ? "Installing" : "Replacing", 100);
        await wait(420);
        end.innerHTML = `<span class="ok">${seal}${windows ? "Updated" : "Done"}</span>`;
        left -= 1;
        waiting(left);
        await sleep(160);
      }

      await wait(900);
      group?.classList.add("hidden");
      for (const row of rows) row.classList.add("gone");
      done.classList.add("show");
      await wait(3000);
      popover.classList.add("closed");
      bell.classList.remove("open");
      await wait(1200);
    }

    (async () => {
      for (;;) await play();
    })();
  }
  document.querySelectorAll(".scene").forEach(perform);
})();
