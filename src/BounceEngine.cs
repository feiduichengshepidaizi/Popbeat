using System;

namespace Popbeat
{
    // The UI calls Step once per frame. The input is a scalar peak, never PCM.
    public sealed class BounceEngine
    {
        const double DefaultPeriod = 0.393;
        double mean, variance, low, high, quiet, history;
        double age, period, height, start, velocity, initialVelocity;
        double demoClock;
        bool primed, armed, wasDemo;

        public double Pulse { get; private set; }
        public double Motion { get; private set; }
        internal double Velocity { get { return velocity; } }
        internal bool Animating { get { return age < 1.97 * period; } }
        public double Level { get; private set; }

        public BounceEngine() { Reset(); }

        public void Reset()
        {
            Pulse = Motion = Level = 0;
            age = 10;
            period = DefaultPeriod;
            velocity = initialVelocity = height = start = 0;
            wasDemo = false;
            demoClock = 0;
            ResetMeter();
        }

        void ResetMeter()
        {
            mean = variance = low = high = quiet = history = 0;
            primed = false;
            armed = true;
        }

        static double Clamp(double value, double min, double max)
        {
            return Math.Min(max, Math.Max(min, value));
        }

        public void Kick()
        {
            Strike(DefaultPeriod, 1.0);
        }

        // The audio thread in Edge has already identified this onset.
        // Don't run a second detector or let the demo clock generate extra hits.
        public void TabHit(double force, double bpm, double transport)
        {
            double cycle = bpm >= 60 && bpm <= 255 ? 60 / bpm :
                (age > 0.24 && age < 0.71 ? age : DefaultPeriod);
            Strike(cycle, Clamp(.5 + .5 * force, .52, 1));
            // Account for the FFT window and the trip across the loopback link.
            age = Clamp(.046 + transport, .03, .102);
            Animate();
        }

        public void Step(double dt, double peak, double sensitivity, bool demo, int demoBpm)
        {
            if (!(dt > 0)) return;
            if (dt > 0.5) { Reset(); dt = 0.016; }
            age += dt;
            Pulse *= Math.Exp(-dt / 0.082);
            Animate();

            if (demo != wasDemo)
            {
                ResetMeter();
                demoClock = 0;
                wasDemo = demo;
            }
            if (demo)
            {
                double cycle = 60.0 / Clamp(demoBpm, 40, 240);
                // Track fractional beats, so changing BPM does not restart the loop.
                if (demoClock <= 0)
                {
                    Strike(cycle, 1);
                    demoClock += 1;
                }
                demoClock -= dt / cycle;
                Level = Math.Exp(-age / 0.125);
                return;
            }
            Detect(dt, peak >= 0 ? Math.Min(1, peak) : 0, Clamp(sensitivity, 0, 1));
        }

        void Detect(double dt, double peak, double sensitivity)
        {
            // Normalize the level meter separately. A quiet, compressed track should
            // still bounce, but raising its volume must not pin the animation open.
            high = Math.Max(peak, high * Math.Exp(-dt / 1.4));
            double target = Math.Sqrt(peak / Math.Max(0.055, high));
            Level += (target - Level) * (1 - Math.Exp(-dt / (target > Level ? 0.011 : 0.106)));

            double s = 1 - sensitivity;
            double gate = 0.00035 + 0.007 * s * s;
            quiet = peak < gate ? quiet + dt : 0;
            if (quiet > 0.155) { primed = false; armed = true; }
            if (!primed)
            {
                if (peak < gate) return;
                primed = true;
                mean = low = peak;
                variance = 0;
                history = 0.047;
                armed = false;
                if (age >= 0.236) Strike(DefaultPeriod, 1);
                return;
            }

            // Compare the current peak with both the long-term mean and a recent
            // valley. The latter catches short dips in heavily limited audio.
            double delta = peak - mean;
            double rise = 0.62 * delta + 0.38 * (peak - low);
            double threshold = Math.Max((0.004 + 0.042 * s * s) * Math.Max(mean, peak),
                (0.58 + 0.88 * s + 0.55 * s * s) * Math.Sqrt(variance) + 0.08 * gate);
            if (rise < 0.42 * threshold || peak < gate) armed = true;
            else if (armed && rise > threshold)
            {
                // Crossings inside the refractory interval are consumed, never
                // queued. A held note can therefore only trigger one impulse.
                armed = false;
                if (age >= 0.236)
                {
                    double next = age < 0.70 ? 0.65 * age + 0.35 * period : DefaultPeriod;
                    double power = 0.76 + 0.24 * Clamp((rise / threshold - 1) * 0.65, 0, 1);
                    Strike(next, power);
                }
            }
            // Correct for the short history on startup, so a loud first transient
            // doesn't suppress subsequent beats for the next few hundred ms.
            double a = 1 - Math.Exp(-dt / 0.32);
            history += a * (1 - history);
            a /= history;
            mean += a * delta;
            variance = (1 - a) * (variance + a * delta * delta);
            low = Math.Min(peak, low + (peak - low) * (1 - Math.Exp(-dt / 0.109)));
        }

        void Strike(double cycle, double power)
        {
            start = Motion;
            initialVelocity = Clamp(velocity, -17, 17);
            period = Clamp(cycle, 0.30, 0.53);
            age = 0;
            Pulse = height = power;
        }

        void Animate()
        {
            // A quick squash, a longer stretch and a pair of damped rebounds.
            // Carry position and velocity across retriggers to avoid a snapped pose.
            double squash = 0.216 * period + 0.042 * Math.Max(0, start);
            double stretch = 0.679 * period + 0.019 * Math.Max(0, start);
            if (age < squash)
                Arc(0, squash, start, -height, initialVelocity);
            else if (age < stretch)
                Arc(squash, stretch, -height, 0.98 * height, 0);
            else if (age < 1.16 * period)
                Arc(stretch, 1.16 * period, 0.98 * height, -0.215 * height, 0);
            else if (age < 1.57 * period)
                Arc(1.16 * period, 1.57 * period, -0.215 * height, 0.055 * height, 0);
            else if (age < 1.97 * period)
                Arc(1.57 * period, 1.97 * period, 0.055 * height, 0, 0);
            else Motion = velocity = 0;
        }

        // Cubic Hermite interpolation ending at a turning point (zero velocity).
        void Arc(double from, double to, double x0, double x1, double v0)
        {
            double duration = to - from;
            double t = (age - from) / duration;
            double u = 1 - t;
            Motion = Clamp(x0 + (x1 - x0) * t * t * (3 - 2 * t)
                + v0 * duration * t * u * u, -1, 1);
            velocity = 6 * t * u * (x1 - x0) / duration + v0 * u * (1 - 3 * t);
        }
    }
}
