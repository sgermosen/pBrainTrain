// Comes before the game and asks for nothing new, so it also runs where the game cannot: in the browser of an old phone,
// or when something breaks before the first screen. Without it the player looks at the loading screen for ever.
(function () {
  function tell() {
    var boot = document.getElementById('boot');
    if (boot) boot.firstElementChild.textContent = 'El juego no arrancó. Ciérralo y ábrelo otra vez. Si sigue igual, tu teléfono necesita una actualización.';
  }
  window.addEventListener('error', tell);
  window.addEventListener('unhandledrejection', tell);
}());
