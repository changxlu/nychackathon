// Stops the clips while the visitor prefers reduced motion (CSS swaps in the still),
// and starts them again if the preference is turned off.
(function () {
  if (!window.matchMedia) return;
  var query = window.matchMedia('(prefers-reduced-motion: reduce)');
  function apply() {
    document.querySelectorAll('.clip video').forEach(function (video) {
      if (query.matches) {
        video.pause();
      } else {
        var playing = video.play();
        if (playing && playing.catch) playing.catch(function () {});
      }
    });
  }
  if (query.addEventListener) query.addEventListener('change', apply);
  else if (query.addListener) query.addListener(apply);
  if (query.matches) apply();
})();
