// BAUDORF PROPERTY CARE: Menü, Hero-Video, Film. Kein Tracking, keine Abhängigkeiten.
(function () {
  "use strict";

  // Mobiles Menü
  var toggle = document.querySelector("[data-menu-toggle]");
  var menu = document.querySelector("[data-menu]");
  if (toggle && menu) {
    var use = toggle.querySelector("use");
    var setOpen = function (open) {
      menu.hidden = !open;
      toggle.setAttribute("aria-expanded", String(open));
      document.body.classList.toggle("menu-open", open);
      if (use) use.setAttribute("href", open ? "#i-x" : "#i-menu");
    };
    toggle.addEventListener("click", function () { setOpen(menu.hidden); });
    document.addEventListener("keydown", function (e) { if (e.key === "Escape" && !menu.hidden) { setOpen(false); toggle.focus(); } });
    menu.addEventListener("click", function (e) { if (e.target.closest("a")) setOpen(false); });
  }

  // Hintergrundvideo: nur ohne "reduzierte Bewegung", mit Pause-Knopf (WCAG 2.2.2)
  var video = document.querySelector("[data-hero-video]");
  var ctrl = document.querySelector("[data-hero-toggle]");
  var bar = document.querySelector("[data-hero-bar]");
  var reduce = window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches;
  if (video) {
    if (reduce) { video.removeAttribute("autoplay"); video.pause(); }
    else { var p = video.play(); if (p && p.catch) p.catch(function () { }); }
    var sync = function () {
      if (!ctrl) return;
      var paused = video.paused;
      ctrl.querySelector("use").setAttribute("href", paused ? "#i-play" : "#i-pause");
      ctrl.setAttribute("aria-label", ctrl.getAttribute(paused ? "data-play" : "data-pause"));
    };
    if (ctrl) ctrl.addEventListener("click", function () { if (video.paused) video.play(); else video.pause(); sync(); });
    video.addEventListener("play", sync);
    video.addEventListener("pause", sync);
    if (bar) video.addEventListener("timeupdate", function () {
      if (video.duration) bar.style.width = (video.currentTime / video.duration * 100).toFixed(1) + "%";
    });
    sync();
  }

  // Film (Overlay)
  var film = document.querySelector("[data-film]");
  if (film) {
    var fv = film.querySelector("video");
    var opener = null;
    var close = function () { film.hidden = true; if (fv) fv.pause(); if (video && !reduce) video.play(); if (opener) opener.focus(); };
    document.querySelectorAll("[data-film-open]").forEach(function (b) {
      b.addEventListener("click", function () {
        opener = b; film.hidden = false;
        if (video) video.pause();
        if (fv) { fv.currentTime = 0; fv.play(); }
        film.querySelector("[data-film-close]").focus();
      });
    });
    film.querySelector("[data-film-close]").addEventListener("click", close);
    film.addEventListener("click", function (e) { if (e.target === film) close(); });
    document.addEventListener("keydown", function (e) { if (e.key === "Escape" && !film.hidden) close(); });
  }

  // Rückfrage-Feld im Kundenbereich einblenden
  document.querySelectorAll("[data-reveal]").forEach(function (b) {
    b.addEventListener("click", function () {
      var t = document.getElementById(b.getAttribute("data-reveal"));
      if (t) { t.hidden = false; var f = t.querySelector("textarea"); if (f) f.focus(); b.hidden = true; }
    });
  });
})();
