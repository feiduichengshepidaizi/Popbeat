// Real-time onset detector. Input is an unsmoothed array of FFT magnitudes in dB.
// All timing comes from the caller's monotonic clock in milliseconds.
class BeatMeter {
  constructor(sampleRate, fftSize) {
    const bin = hz => Math.max(1, Math.min(fftSize / 2, Math.round(hz * fftSize / sampleRate)));
    // At high sample rates keep at least three bins to measure a sweeping kick.
    const lowEnd = Math.max(4, bin(146));
    this.edges = [bin(35), lowEnd, Math.max(lowEnd, bin(320)), bin(1550), bin(6200)];
    this.fast = new Float32Array(4);
    this.mean = new Float32Array(4);
    this.peak = new Float32Array(4);
    this.flux = new Float32Array(4);
    this.intervals = new Float64Array(9);
    this.sensitivity = .56;
    this.reset();
  }

  reset() {
    this.bpm = this.level = this.period = this.envelope = this.noise = this.prev = 0;
    this.last = this.hit = this.audible = -Infinity;
    this.fast.fill(0);
    this.mean.fill(0);
    this.peak.fill(0);
    this.intervals.fill(0);
  }

  // Vote among recent attacks, giving half credit to an interval containing
  // one missing beat. The period only changes thresholds and never fires beats.
  learn(now) {
    const gap = now - this.hit;
    if (gap > 2100) this.intervals.fill(0);
    this.intervals.copyWithin(1, 0, this.intervals.length - 1);
    this.intervals[0] = gap < 2100 ? gap : 0;
    let best = 0, estimate = 0;
    for (let i = 0; i < this.intervals.length; ++i) {
      const p = this.intervals[i];
      if (p < 238 || p > 1010) continue;
      const radius = Math.max(31, p * .09);
      let support = 0, time = 0, weight = 1, beats = 0;
      for (let k = 0; k < this.intervals.length; ++k) {
        const d = this.intervals[k];
        if (Math.abs(d - p) < radius) {
          support += weight;
          time += d; beats++;
        } else if (Math.abs(d - p * 2) < radius * 1.35) {
          support += .45 * weight;
          time += d; beats += 2;
        }
        weight *= .80;
      }
      if (support > best) {
        estimate = time / beats;
        best = support;
      }
    }
    const close = Math.abs(this.period - estimate) < 35;
    if (best >= 2.2 || (close && best >= 1.8)) {
      this.period = close ? .45 * this.period + .55 * estimate : estimate;
      this.bpm = this.period < 60000 / 260 ? 0 : Math.round(60000 / this.period);
    } else if (best < 1.8) {
      this.bpm = this.period = 0;
    }
  }

  step(spectrum, now) {
    if (!Number.isFinite(now)) return 0;
    if (now < this.last || now - this.last > 450) this.reset();
    const dt = Math.min(85, Math.max(1, now - this.last));
    this.last = now;
    const quick = 1 - Math.exp(-dt / 37);
    const steady = 1 - Math.exp(-dt / 450);
    const release = Math.exp(-dt / 1150);
    let total = 0, bassNow = 0;
    for (let j = 0; j < 4; ++j) {
      let power = 0;
      for (let k = this.edges[j]; k < this.edges[j + 1]; ++k) {
        const db = spectrum[k];
        if (db > -91) power += 10 ** (Math.min(db, 6) * .1);
      }
      const a = Math.sqrt(power);
      if (!j) bassNow = a;
      total += power;
      const rise = Math.max(0, a - this.fast[j]);
      this.fast[j] += quick * (a - this.fast[j]);
      this.mean[j] += steady * (a - this.mean[j]);
      this.peak[j] = Math.max(a, this.peak[j] * release);
      this.flux[j] = rise / (.00018 + .30 * this.peak[j] + .45 * this.mean[j] + .30 * a);
    }
    const rms = Math.sqrt(total);
    this.envelope = Math.max(.004, this.envelope * release, rms);
    this.level = Math.min(1, Math.max(rms / this.envelope, this.level * Math.exp(-dt / 94)));
    if (rms < .00032) {
      this.prev = 0;
      this.noise *= 1 - steady;
      if (now - this.audible > 1000 && this.audible !== -Infinity) this.reset();
      return 0;
    }
    this.audible = now;
    if (now - this.hit > 2100) this.bpm = this.period = 0;

    // Give the kick priority over bright off-beat hats and sustained singing.
    // With very little bass, let snare / mid-band transients drive the motion.
    const bass = Math.min(1, this.peak[0] / (.34 * this.envelope));
    const accent = Math.min(1, bassNow / (.00001 + .74 * this.peak[0]));
    const strength = (this.flux[0] * (.52 + .48 * bass)
      + this.flux[1] * (.48 - .27 * bass)
      + this.flux[2] * (.38 - .29 * bass)
      + this.flux[3] * (.24 - .18 * bass)) * (1 - .93 * bass * (1 - accent * accent));
    const s = Math.max(0, Math.min(1, this.sensitivity));
    const gate = Math.max(.34 - .25 * s, .085 + (2.45 - s) * this.noise);
    this.noise += (Math.min(strength, .88) - this.noise) * steady;
    const crossing = this.prev < gate || strength > 1.42 * this.prev;
    this.prev = strength;
    if (!crossing || strength < gate || now - this.hit < 220) return 0;
    const elapsed = now - this.hit;
    const p = this.period;
    let threshold = gate;
    if (p && elapsed < p * 1.85 && Math.abs(elapsed - p) > p * .17) threshold *= 1.78;
    if (elapsed < 289 && (!p || p > 310)) threshold *= 1.26;
    if (strength < threshold) return 0;
    this.learn(now);
    this.hit = now;
    return Math.min(1, .57 + .72 * (strength - gate));
  }
}
