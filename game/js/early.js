// Comes before the game and asks for nothing new, so it also runs where the game cannot: in the browser of an old phone,
// or when something breaks before the first screen. Without it the player looks at the loading screen for ever.
(function () {
  function tell(event) {
    var piece = event.target;
    var boot = document.getElementById('boot');
    // Of all that a page loads, the game only needs its modules: a script of somebody else may well be refused.
    if (boot && (!piece.tagName || piece.type === 'module')) boot.firstElementChild.textContent = 'El juego no arrancó. Ciérralo y ábrelo otra vez. Si sigue igual, tu teléfono necesita una actualización.';
  }
  // A script that does not arrive says so only on its way down.
  window.addEventListener('error', tell, true);
  window.addEventListener('unhandledrejection', tell);
  // A browser that does not know what a module is skips the game without a word.
  if (!('noModule' in document.createElement('script'))) document.addEventListener('DOMContentLoaded', tell);
}());
