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

  // Mehrere Banner: Wechsel, sobald der Fortschrittsbalken voll ist. Eigene Auswahl oder Pause hält an (WCAG 2.2.2)
  var hero = document.querySelector(".hero--slides");
  if (hero) {
    var texte = hero.querySelectorAll("[data-slide]"), bilder = hero.querySelectorAll("[data-slide-bild]"), tabs = hero.querySelectorAll("[data-slide-tab]");
    var pauseBtn = hero.querySelector("[data-slide-pause]");
    var zeige = function (n) {
      tabs.forEach(function (t, i) {
        var an = i === n;
        t.classList.toggle("is-on", an); t.setAttribute("aria-pressed", String(an));
        texte[i].classList.toggle("is-on", an); texte[i].inert = !an;
        bilder[i].classList.toggle("is-on", an);
      });
    };
    var halte = function (an, fest) {
      hero.classList.toggle("is-pause", an); hero.classList.toggle("is-fest", !!fest);
      pauseBtn.querySelector("use").setAttribute("href", an ? "#i-play" : "#i-pause");
      pauseBtn.setAttribute("aria-label", pauseBtn.getAttribute(an ? "data-play" : "data-pause"));
      if (video && !reduce) { if (an && !fest) video.pause(); else video.play(); }
    };
    tabs.forEach(function (t, i) {
      t.addEventListener("click", function () { zeige(i); halte(true, true); });
      t.addEventListener("animationend", function (e) { if (e.animationName === "hero-fort") zeige((i + 1) % tabs.length); });
    });
    pauseBtn.addEventListener("click", function () { halte(!hero.classList.contains("is-pause")); });
    if (reduce) pauseBtn.hidden = true;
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

  // Dialoge im Kundenbereich (Anliegen, Freigabe auf dem Handy)
  document.querySelectorAll("[data-dialog]").forEach(function (b) {
    b.addEventListener("click", function () {
      var d = document.getElementById(b.getAttribute("data-dialog"));
      if (!d || !d.showModal) return;
      d.showModal();
      var f = d.querySelector("textarea, input:not([type=hidden])");
      if (f && b.getAttribute("data-dialog-focus") !== "no") f.focus();
    });
  });
  document.querySelectorAll("dialog").forEach(function (d) {
    d.addEventListener("click", function (e) { if (e.target === d) d.close(); });
    d.querySelectorAll("[data-dialog-close]").forEach(function (x) { x.addEventListener("click", function () { d.close(); }); });
  });

  // Auswahlfelder, die beim Ändern sofort filtern
  document.querySelectorAll("[data-autosubmit]").forEach(function (el) {
    el.addEventListener("change", function () { if (el.form) el.form.submit(); });
  });

  // Dateiname im Upload-Dialog anzeigen
  document.querySelectorAll("[data-file-name]").forEach(function (inp) {
    inp.addEventListener("change", function () {
      var t = document.getElementById(inp.getAttribute("data-file-name"));
      if (t && inp.files && inp.files[0]) t.textContent = inp.files[0].name;
    });
  });

  // Navigation-Zustand beim Scrollen + "Nach oben"
  var topBtn = document.querySelector("[data-top]");
  var onScroll = function () {
    var y = window.scrollY || window.pageYOffset;
    document.body.classList.toggle("is-scrolled", y > 40);
    if (topBtn) topBtn.hidden = y < 600;
  };
  window.addEventListener("scroll", onScroll, { passive: true });
  onScroll();
  if (topBtn) topBtn.addEventListener("click", function () {
    window.scrollTo({ top: 0, behavior: reduceMotion() ? "auto" : "smooth" });
    var skip = document.querySelector(".logo"); if (skip) skip.focus({ preventScroll: true });
  });
  function reduceMotion() { return window.matchMedia && window.matchMedia("(prefers-reduced-motion: reduce)").matches; }
})();

// Mandate (mobil): Segment zeigt das sichtbare Modell
(function () {
  var seg = document.querySelector("[data-mseg]");
  if (!seg || !("IntersectionObserver" in window)) return;
  var links = seg.querySelectorAll("a");
  var io = new IntersectionObserver(function (es) {
    es.forEach(function (e) {
      if (!e.isIntersecting) return;
      links.forEach(function (a) { a.classList.toggle("is-on", a.getAttribute("href") === "#" + e.target.id); });
    });
  }, { rootMargin: "-40% 0px -55% 0px" });
  links.forEach(function (a) { var t = document.querySelector(a.getAttribute("href")); if (t) io.observe(t); });
})();

// Ratgeber (mobil): Kategorie-Filter
(function () {
  var box = document.querySelector("[data-filter]");
  if (!box) return;
  var items = document.querySelectorAll(box.getAttribute("data-filter"));
  box.addEventListener("click", function (e) {
    var b = e.target.closest("button[data-kat]");
    if (!b) return;
    var k = b.getAttribute("data-kat");
    box.querySelectorAll("button").forEach(function (x) { x.classList.toggle("is-on", x === b); x.setAttribute("aria-pressed", x === b ? "true" : "false"); });
    items.forEach(function (a) { a.hidden = !!k && a.getAttribute("data-kat") !== k; });
  });
})();

// Formulare mit Rückfrage (z. B. Zugang entfernen)
document.addEventListener("submit", function (e) {
  var f = e.target.closest && e.target.closest("form[data-confirm]");
  if (f && !window.confirm(f.getAttribute("data-confirm"))) e.preventDefault();
});
