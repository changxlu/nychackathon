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

  // Blocks ease in as they scroll into view (styles under ".js .reveal").
  var blocks = document.querySelectorAll('.film .clip, .film .context, .facts li, .how > h2, .how li, .trust > h2, .trust li, .faq details, .stitch, .note, .steps li, .need');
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

  // The top bar gets a backdrop once the page has moved.
  function onScroll() { root.classList.toggle('scrolled', window.scrollY > 24); }
  window.addEventListener('scroll', onScroll, { passive: true });
  onScroll();
})();
