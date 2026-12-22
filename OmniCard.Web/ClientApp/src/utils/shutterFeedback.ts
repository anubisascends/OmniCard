// Capture feedback for the live scanner: a short, quiet shutter click (Web Audio, no sound file to load)
// and a 40 ms buzz on phones that vibrate, so someone watching the cards, not the screen, knows a scan
// was taken. Both are best-effort: a browser that blocks audio or has no vibration just stays silent.

let audio: AudioContext | null = null;

/** Create (or wake) the audio context. Call from a user gesture (opening the scanner) so the browser's
 *  autoplay policy lets the later clicks through. */
export function primeShutter() {
  try {
    const Ctor =
      window.AudioContext ?? (window as unknown as { webkitAudioContext?: typeof AudioContext }).webkitAudioContext;
    if (!Ctor) return;
    audio ??= new Ctor();
    if (audio.state === 'suspended') void audio.resume().catch(() => undefined);
  } catch {
    audio = null;
  }
}

/** Play the click and buzz. */
export function shutterFeedback() {
  try {
    navigator.vibrate?.(40);
  } catch {
    // No vibration on this device.
  }
  try {
    primeShutter();
    const ctx = audio;
    if (!ctx || ctx.state !== 'running') return;
    // 45 ms of decaying noise through a band-pass: a soft mechanical "tk".
    const length = Math.floor(ctx.sampleRate * 0.045);
    const buffer = ctx.createBuffer(1, length, ctx.sampleRate);
    const data = buffer.getChannelData(0);
    for (let i = 0; i < length; i++) data[i] = (Math.random() * 2 - 1) * Math.pow(1 - i / length, 3);
    const src = ctx.createBufferSource();
    src.buffer = buffer;
    const band = ctx.createBiquadFilter();
    band.type = 'bandpass';
    band.frequency.value = 2400;
    band.Q.value = 0.8;
    const gain = ctx.createGain();
    gain.gain.value = 0.25;
    src.connect(band).connect(gain).connect(ctx.destination);
    src.start();
  } catch {
    // Audio unavailable.
  }
}
