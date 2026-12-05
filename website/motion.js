// Small progressive touches. The pages work without this file.
(function () {
  var root = document.documentElement;
  root.classList.add('js');
  var reduce = window.matchMedia ? window.matchMedia('(prefers-reduced-motion: reduce)') : null;

  // Clips: stop while the visitor prefers reduced motion (CSS swaps in the still),
  // and start again if the preference is turned off.
  function applyMotion() {
    document.querySelectorAll('.clip video').forEach(function (video) {
      if (reduce.matches) {
        video.pause();
      } else {
        var playing = video.play();
        if (playing && playing.catch) playing.catch(function () {});
      }
    });
  }
  if (reduce) {
    if (reduce.addEventListener) reduce.addEventListener('change', applyMotion);
    else if (reduce.addListener) reduce.addListener(applyMotion);
    if (reduce.matches) applyMotion();
  }

  // Keep the primary case usable without JS; the second view also exists below.
  var selector = document.querySelector('.plate-switch');
  if (selector) {
    var plate = selector.closest('figure');
    var player = plate.querySelector('video');
    var poster = plate.querySelector('.still');
    var views = { operate: 'Two graspers beside the gallbladder', anatomy: 'Liver, gallbladder, ducts and vessels of case 001' };
    selector.hidden = false;
    selector.addEventListener('click', function (event) {
      var button = event.target.closest('button[data-view]');
      if (!button || button.getAttribute('aria-pressed') === 'true') return;
      var view = button.dataset.view;
      var resume = !player.paused && !(reduce && reduce.matches);
      var base = 'media/' + view;
      poster.src = player.poster = base + '.jpg';
      poster.alt = views[view];
      player.setAttribute('aria-label', views[view]);
      player.autoplay = false; // Respect a visitor who paused the previous view.
      player.querySelector('source').src = base + '.mp4';
      player.load();
      if (resume) player.play().catch(function () {});
      selector.querySelectorAll('button').forEach(function (item) {
        item.setAttribute('aria-pressed', String(item === button));
      });
    });
  }

  // Blocks ease in as they scroll into view (styles under ".js .reveal").
  var blocks = document.querySelectorAll('.film .clip, .film .context, .guide > *, .facts li, .how > h2, .how li, .trust > h2, .trust li, .faq details, .stitch, .note, .steps li, .need');
  blocks.forEach(function (el) { el.classList.add('reveal'); });
  if ('IntersectionObserver' in window) {
    var seen = new IntersectionObserver(function (entries) {
      entries.forEach(function (entry) {
        if (!entry.isIntersecting) return;
        entry.target.classList.add('in');
        seen.unobserve(entry.target);
      });
    }, { rootMargin: '0px 0px -12% 0px', threshold: 0.1 });
    blocks.forEach(function (el) { seen.observe(el); });
  } else {
    blocks.forEach(function (el) { el.classList.add('in'); });
  }

  // The mascot's speech bubble moves on to its next line every few seconds.
  var lines = document.querySelectorAll('.bubble span');
  if (lines.length > 1) {
    // Hovering or focusing the bubble holds the current line; clicking it stops the rotation.
    var bubble = lines[0].parentNode;
    var held = false;
    var stopped = false;
    bubble.tabIndex = 0;
    bubble.title = 'Click to keep this line';
    ['mouseenter', 'focus'].forEach(function (name) { bubble.addEventListener(name, function () { held = true; }); });
    ['mouseleave', 'blur'].forEach(function (name) { bubble.addEventListener(name, function () { held = false; }); });
    bubble.addEventListener('click', function () { stopped = true; bubble.removeAttribute('title'); });
    bubble.addEventListener('keydown', function (event) { if (event.key === 'Enter' || event.key === ' ') { event.preventDefault(); bubble.click(); } });
    var current = 0;
    setInterval(function () {
      if (held || stopped || (reduce && reduce.matches)) return;
      lines[current].hidden = true;
      current = (current + 1) % lines.length;
      lines[current].hidden = false;
    }, 4500);
  }

  // The top bar gets a backdrop once the page has moved.
  function onScroll() { root.classList.toggle('scrolled', window.scrollY > 24); }
  window.addEventListener('scroll', onScroll, { passive: true });
  onScroll();
})();
