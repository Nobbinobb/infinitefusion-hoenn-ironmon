"use strict";

(() => {
  const header = document.querySelector(".masthead");
  const links = header.querySelectorAll(".site-nav a");
  const sections = ["updates", "controls", "releases"].map(id => document.getElementById(id));
  const hero = document.querySelector(".hero");
  const intro = document.querySelector("#intro");
  const handoff = document.querySelector("#handoff");
  const installer = document.querySelector("#setup-download");
  const warning = document.querySelector("#windows-warning");
  const guides = document.querySelectorAll(".methods input, .choice-picker input");
  let pending = false;

  function showCurrentSection() {
    const line = header.getBoundingClientRect().bottom + Math.min(window.innerHeight * .23, 185);
    const atBottom = window.scrollY + window.innerHeight >= document.documentElement.scrollHeight - 4;
    const current = sections.filter(section => section.getBoundingClientRect().top <= line).at(-1);
    header.classList.toggle("scrolled", window.scrollY > 5);
    header.classList.toggle("show-download", hero.getBoundingClientRect().bottom < line);
    for (const link of links) {
      if (link.hash === "#" + (atBottom ? "releases" : current?.id))
        link.setAttribute("aria-current", "location");
      else
        link.removeAttribute("aria-current");
    }
  }

  function scheduleNavigationUpdate() {
    if (pending) return;
    pending = true;
    requestAnimationFrame(() => {
      pending = false;
      showCurrentSection();
    });
  }

  function showInstallerSteps(visible) {
    intro.hidden = visible;
    handoff.hidden = !visible;
    const target = visible ? document.querySelector("#handoff-title") : installer;
    target.focus({ preventScroll: true });
    if (hero.getBoundingClientRect().top < header.offsetHeight) window.scrollTo(0, 0);
  }

  function followSection(hash) {
    if (["#setup-title", "#get-started", "#install-new-guide"].includes(hash)) {
      intro.hidden = false;
      handoff.hidden = true;
      if (hash !== "#install-new-guide") window.scrollTo(0, 0);
    }

    const target = document.getElementById(hash.slice(1));
    if (target instanceof HTMLDetailsElement) {
      target.open = true;
      target.scrollIntoView();
      if (hash === "#install-zip-guide") {
        document.querySelector("#zip-game-version").focus({ preventScroll: true });
      }
    }

    for (const option of guides) {
      if (option.getAttribute("aria-controls") !== hash.slice(1)) continue;
      option.checked = true;
      option.dispatchEvent(new Event("change", { bubbles: true }));
      option.closest("#updates, #controls").scrollIntoView();
      option.focus({ preventScroll: true });
      break;
    }
  }

  function isPrimaryClick(event) {
    return event.button === 0 && !event.defaultPrevented &&
      !event.ctrlKey && !event.metaKey && !event.shiftKey && !event.altKey;
  }

  installer.addEventListener("click", event => {
    // Let the browser follow the release asset URL before switching the instructions.
    if (isPrimaryClick(event)) requestAnimationFrame(() => showInstallerSteps(true));
  });
  document.querySelector("#back").addEventListener("click", () => showInstallerSteps(false));
  document.querySelector("#windows-warning-button").addEventListener("click", () => warning.showModal());
  document.addEventListener("keydown", event => {
    if (event.key === "Escape" && !handoff.hidden && !warning.open) showInstallerSteps(false);
  });

  document.querySelector(".updater-explainer .small-link").addEventListener("click", () => {
    document.querySelector("#method-tracker").checked = true;
  });
  for (const link of document.querySelectorAll('a[href^="#"]')) {
    link.addEventListener("click", event => {
      if (isPrimaryClick(event) && link.hash === location.hash) followSection(link.hash);
    });
  }

  window.addEventListener("resize", scheduleNavigationUpdate);
  window.addEventListener("scroll", scheduleNavigationUpdate, { passive: true });
  window.addEventListener("hashchange", () => {
    followSection(location.hash);
    scheduleNavigationUpdate();
  });
  new ResizeObserver(scheduleNavigationUpdate).observe(document.querySelector("main"));
  if (location.hash) followSection(location.hash);
  showCurrentSection();
})();
