// Burnish's homepage: the Mac and Windows switch, light and dark, the copy buttons, and the two working copies of the app.
// Without this script the page still reads top to bottom; with reduced motion, nothing plays by itself.
(() => {
  const page = document.documentElement;
  const wide = new Burnish(document.querySelector(".demo"), page.dataset.os);
  const pop = new Burnish(document.querySelector(".demo-pop"), page.dataset.os);
  pilot(wide, "win");
  pilot(pop, "pop");
  // "Open Burnish" in the pop-up leads to the whole window further down.
  pop.show = () => document.querySelector("#try").scrollIntoView();

  // The switch. The page's head has already picked the visitor's own system.
  const picks = document.querySelectorAll("[data-os-pick]");
  const mark = () => picks.forEach((b) => { if (b.closest(".os")) b.setAttribute("aria-pressed", String(b.dataset.osPick === page.dataset.os)); });
  picks.forEach((b) => b.addEventListener("click", () => {
    const os = b.dataset.osPick;
    if (os === page.dataset.os) return;
    page.dataset.os = os;
    mark();
    wide.start(os);
    pop.start(os);
  }));
  mark();

  matchMedia("(prefers-color-scheme: dark)").addEventListener("change", (e) => { page.dataset.theme = e.matches ? "dark" : "light"; });

  // Copy the command beside the button.
  document.querySelectorAll("[data-copy]").forEach((button) => button.addEventListener("click", async () => {
    try {
      await navigator.clipboard.writeText(button.previousElementSibling.textContent);
      button.textContent = "Copied";
    } catch {
      button.textContent = "Select and copy";
    }
    setTimeout(() => { button.textContent = "Copy"; }, 1800);
  }));

  // The bad download is stopped as it comes into view.
  const arrive = new IntersectionObserver((entries) => {
    for (const entry of entries) {
      if (!entry.isIntersecting) continue;
      entry.target.classList.add("in");
      arrive.unobserve(entry.target);
    }
  }, { threshold: 0.35 });
  document.querySelectorAll(".path").forEach((el) => arrive.observe(el));
})();

// The moving row of update sources stops when asked.
document.querySelector(".hold")?.addEventListener("click", (event) => {
  const button = event.currentTarget;
  const held = button.closest(".from").classList.toggle("held");
  button.setAttribute("aria-pressed", held);
});
