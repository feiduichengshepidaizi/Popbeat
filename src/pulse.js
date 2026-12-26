// The host prepends meter.js when serving this AudioWorklet module.
// Only beat strength, level, tempo and the audio-clock time leave this thread.
class PopbeatProcessor extends AudioWorkletProcessor {
  constructor() {
    super();
    const n = 2048;
    this.ring = new Float32Array(n);
    this.hann = new Float32Array(n);
    this.reverse = new Uint16Array(n);
    this.real = new Float32Array(n);
    this.imag = new Float32Array(n);
    this.cos = new Float32Array(n / 2);
    this.sin = new Float32Array(n / 2);
    this.db = new Float32Array(n / 2);
    this.db.fill(-Infinity);
    for (let i = 0; i < n; i++) {
      const theta = (2 * Math.PI / n) * i;
      this.hann[i] = 0.5 - 0.5 * Math.cos(theta);
      this.reverse[i] = (this.reverse[i >> 1] >> 1) | ((i & 1) * (n >> 1));
      if (i < n / 2) {
        this.cos[i] = Math.cos(theta);
        this.sin[i] = -Math.sin(theta);
      }
    }
    this.pos = 0;
    this.live = 0;
    this.hop = Math.min(1024, Math.max(256, Math.round(sampleRate / 93.75)));
    this.remaining = this.hop;
    this.lastSent = -Infinity;
    this.meter = new BeatMeter(sampleRate, n);
    this.meter.sensitivity = 0.56;
    this.port.onmessage = ({data}) => {
      if (data && Number.isFinite(data.sensitivity)) {
        this.meter.sensitivity = Math.max(0, Math.min(1, data.sensitivity));
      }
    };
  }

  // Window the most recent 2048 samples directly into bit-reversed FFT order.
  spectrum() {
    const n = this.ring.length;
    const re = this.real, im = this.imag;
    if (this.live === 0) {
      this.db.fill(-Infinity);
      return;
    }
    for (let i = 0; i < n; i++) {
      re[this.reverse[i]] = this.ring[(this.pos + i) & (n - 1)] * this.hann[i];
    }
    im.fill(0);
    for (let half = 1; half < n; half <<= 1) {
      const size = half << 1, step = n / size;
      for (let start = 0; start < n; start += size) {
        for (let a = start, k = 0; a < start + half; a++, k += step) {
          const b = a + half, c = this.cos[k], s = this.sin[k];
          const x = re[b] * c - im[b] * s;
          const y = re[b] * s + im[b] * c;
          re[b] = re[a] - x;
          im[b] = im[a] - y;
          re[a] += x;
          im[a] += y;
        }
      }
    }
    // Account for the Hann window's coherent gain relative to the analyser
    // used by the extension so sensitivity stays consistent across modes.
    const scale = (0.84 / n) ** 2;
    for (let i = 0; i < this.db.length; i++) {
      const power = (re[i] ** 2 + im[i] ** 2) * scale;
      this.db[i] = power > 0 ? 10 * Math.log10(power) : -Infinity;
    }
  }

  sample(t) {
    this.spectrum();
    let force = 0;
    try {
      force = this.meter.step(this.db, t);
    } catch {
      // An exception escaping process() permanently silences a worklet node.
      const old = this.meter;
      this.meter = new BeatMeter(sampleRate, this.ring.length);
      this.meter.sensitivity = old.sensitivity;
    }
    if (!Number.isFinite(force) || force < 0) force = 0;
    if (force > 0 || t - this.lastSent >= 95) {
      const {level, bpm} = this.meter;
      this.port.postMessage({
        force: Math.min(1, force),
        level: Number.isFinite(level) ? Math.max(0, Math.min(1, level)) : 0,
        bpm: Number.isFinite(bpm) && bpm > 0 && bpm <= 260 ? bpm : 0,
        t
      });
      this.lastSent = t;
    }
  }

  process(inputs, outputs) {
    // Tab audio remains on the normal playback path. This branch never echoes it.
    for (let n = 0; n < outputs.length; n++) {
      for (let c = 0; c < outputs[n].length; c++) outputs[n][c].fill(0);
    }
    const input = inputs[0];
    const channels = input ? input.length : 0;
    const frames = channels ? input[0].length : (outputs[0]?.[0]?.length || 128);
    const ring = this.ring;
    for (let i = 0; i < frames; i++) {
      let value = 0;
      for (let c = 0; c < channels; c++) value += input[c][i];
      value = channels && Number.isFinite(value) ? value / channels : 0;
      ring[this.pos] = value;
      this.pos = (this.pos + 1) & (ring.length - 1);
      if (value !== 0) this.live = ring.length;
      else if (this.live > 0) this.live--;
      if (--this.remaining === 0) {
        this.remaining = this.hop;
        this.sample(1000 * (currentTime + (i + 1) / sampleRate));
      }
    }
    return true;
  }
}

registerProcessor("popbeat", PopbeatProcessor);
