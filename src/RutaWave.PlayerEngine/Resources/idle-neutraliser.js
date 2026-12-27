// Ported from ruta-wave commit d267d5cfb6a0cdecd87904efbd2851ae6d127832
(() => {
  // The hidden player gets no DOM input; without this YouTube sees an idle listener and pauses each new track.
  try { Object.defineProperty(window, '_lact', { get: () => Date.now(), set: () => {}, configurable: false }); } catch {}
})();
