using System;
using System.Collections.Generic;
using System.Linq;
using System.Runtime.InteropServices;

namespace Aura
{
    // The equalizer: 10 bands from 31 Hz to 16 kHz, with presets. It's an audio effect that the
    // Windows player (Media Foundation's media engine) runs the sound through. When the equalizer is
    // off, no effect is added at all, so playback is exactly as it was before.
    static class Eq
    {
        public static readonly double[] Bands = { 31, 62, 125, 250, 500, 1000, 2000, 4000, 8000, 16000 };
        public static readonly string[] BandNames = { "31", "62", "125", "250", "500", "1K", "2K", "4K", "8K", "16K" };
        public const double Max = 12;   // dB either way

        public static readonly (string name, double[] gains)[] Presets =
        {
            ("Flat",         new double[] { 0, 0, 0, 0, 0, 0, 0, 0, 0, 0 }),
            ("Bass boost",   new double[] { 6, 5, 4, 2, 0, 0, 0, 0, 0, 0 }),
            ("Bass reducer", new double[] { -6, -5, -4, -2, 0, 0, 0, 0, 0, 0 }),
            ("Treble boost", new double[] { 0, 0, 0, 0, 0, 1, 2, 4, 5, 6 }),
            ("Vocal",        new double[] { -2, -2, -1, 0, 2, 3, 3, 2, 0, -1 }),
            ("Hip-hop",      new double[] { 5, 4, 2, 1, -1, -1, 1, 1, 2, 3 }),
            ("Rock",         new double[] { 4, 3, 2, 0, -1, -1, 1, 2, 3, 4 }),
            ("Pop",          new double[] { -1, 0, 1, 2, 3, 3, 2, 1, 0, -1 }),
            ("Electronic",   new double[] { 5, 4, 1, 0, -2, 1, 0, 1, 4, 5 }),
            ("Acoustic",     new double[] { 3, 3, 2, 1, 1, 1, 2, 2, 2, 1 }),
            ("Late night",   new double[] { 3, 2, 1, 0, 0, 0, 0, -1, -2, -3 }),
            ("Custom",       null),
        };
        public static int CustomIndex => Presets.Length - 1;

        // what the effect plays with right now; the effect picks up a change on its next block of sound
        static double[] gains = new double[10];
        static volatile bool on;
        static int version;
        public static bool On => on;
        public static int Version => version;
        public static double[] Gains => (double[])gains.Clone();
        // turned on at some point since AURA started: players made from now on get the effect
        public static bool EverOn;
        // the effect hit an error and turned the equalizer off (shown in the equalizer window)
        public static volatile bool Failed;
        public static event Action Changed;

        // preset: an index into Presets (-1 = off); custom: the Custom preset's bands
        public static void Set(int preset, IList<double> custom)
        {
            var g = preset >= 0 && preset < Presets.Length ? (Presets[preset].gains ?? Fill(custom)) : new double[10];
            gains = g.Select(x => Math.Max(-Max, Math.Min(Max, x))).ToArray();
            on = preset >= 0;
            if (on) EverOn = true;
            System.Threading.Interlocked.Increment(ref version);
            Changed?.Invoke();
        }

        static double[] Fill(IList<double> c)
        {
            var g = new double[10];
            for (int i = 0; i < 10 && c != null && i < c.Count; i++) g[i] = c[i];
            return g;
        }

        // the bass and treble ends are shelves; the rest are bells
        public static Biquad Filter(int band, double gainDb, double rate)
        {
            double f = Math.Min(Bands[band], rate * 0.45);
            if (band == 0) return Biquad.LowShelf(f * 2, gainDb, rate);      // a shelf a little above 31 Hz takes in the whole sub-bass
            if (band == Bands.Length - 1) return Biquad.HighShelf(f * 0.75, gainDb, rate);
            return Biquad.Peak(f, gainDb, 1.1, rate);
        }

        // the sound is turned down by most of the biggest boost first, so boosting doesn't clip
        public static double Preamp(double[] g) => Math.Pow(10, -Math.Max(0, g.Max()) * 0.8 / 20);
    }

    // One filter (Robert Bristow-Johnson's audio EQ cookbook), coefficients only
    struct Biquad
    {
        public double B0, B1, B2, A1, A2;

        static Biquad Norm(double b0, double b1, double b2, double a0, double a1, double a2) =>
            new Biquad { B0 = b0 / a0, B1 = b1 / a0, B2 = b2 / a0, A1 = a1 / a0, A2 = a2 / a0 };

        public static Biquad Peak(double f, double db, double q, double rate)
        {
            double A = Math.Pow(10, db / 40), w = 2 * Math.PI * f / rate, al = Math.Sin(w) / (2 * q), c = Math.Cos(w);
            return Norm(1 + al * A, -2 * c, 1 - al * A, 1 + al / A, -2 * c, 1 - al / A);
        }

        public static Biquad LowShelf(double f, double db, double rate)
        {
            double A = Math.Pow(10, db / 40), w = 2 * Math.PI * f / rate, c = Math.Cos(w), al = Math.Sin(w) / 2 * Math.Sqrt(2), sq = 2 * Math.Sqrt(A) * al;
            return Norm(A * ((A + 1) - (A - 1) * c + sq), 2 * A * ((A - 1) - (A + 1) * c), A * ((A + 1) - (A - 1) * c - sq),
                        (A + 1) + (A - 1) * c + sq, -2 * ((A - 1) + (A + 1) * c), (A + 1) + (A - 1) * c - sq);
        }

        public static Biquad HighShelf(double f, double db, double rate)
        {
            double A = Math.Pow(10, db / 40), w = 2 * Math.PI * f / rate, c = Math.Cos(w), al = Math.Sin(w) / 2 * Math.Sqrt(2), sq = 2 * Math.Sqrt(A) * al;
            return Norm(A * ((A + 1) + (A - 1) * c + sq), -2 * A * ((A - 1) + (A + 1) * c), A * ((A + 1) + (A - 1) * c - sq),
                        (A + 1) - (A - 1) * c + sq, 2 * ((A - 1) - (A + 1) * c), (A + 1) - (A - 1) * c - sq);
        }

        // how much it changes a steady tone at this frequency, in dB (for the tests and the picture)
        public double ResponseDb(double f, double rate)
        {
            double w = 2 * Math.PI * f / rate;
            double cr = Math.Cos(w), ci = -Math.Sin(w), c2r = Math.Cos(2 * w), c2i = -Math.Sin(2 * w);
            double nr = B0 + B1 * cr + B2 * c2r, ni = B1 * ci + B2 * c2i;
            double dr = 1 + A1 * cr + A2 * c2r, di = A1 * ci + A2 * c2i;
            return 10 * Math.Log10((nr * nr + ni * ni) / (dr * dr + di * di));
        }
    }

    // The equalizer's sound processing for one stream (any number of channels), with its memory
    // between blocks. Not tied to Windows, so it can be checked anywhere.
    sealed class EqDsp
    {
        int rate, channels, version = -1;
        Biquad[] f = new Biquad[0];
        double[,] z1, z2;           // per filter, per channel
        double pre = 1;
        bool flat = true;

        public void Format(int rate, int channels)
        {
            if (rate == this.rate && channels == this.channels) return;
            this.rate = rate; this.channels = channels; version = -1;
        }

        void Refresh()
        {
            if (version == Eq.Version) return;
            version = Eq.Version;
            var g = Eq.Gains;
            flat = !Eq.On || g.All(x => Math.Abs(x) < 0.01);
            f = new Biquad[Eq.Bands.Length];
            for (int i = 0; i < f.Length; i++) f[i] = Eq.Filter(i, g[i], Math.Max(8000, rate));
            pre = Eq.Preamp(g);
            if (z1 == null || z1.GetLength(1) != channels) { z1 = new double[f.Length, Math.Max(1, channels)]; z2 = new double[f.Length, Math.Max(1, channels)]; }
        }

        public void Reset() { if (z1 != null) { Array.Clear(z1, 0, z1.Length); Array.Clear(z2, 0, z2.Length); } }

        // samples interleaved (L R L R…), changed in place
        public void Process(float[] s, int count)
        {
            if (rate <= 0 || channels <= 0) return;
            Refresh();
            if (flat) return;
            int nf = f.Length;
            for (int i = 0; i < count; i++)
            {
                int ch = i % channels;
                double x = s[i] * pre;
                for (int k = 0; k < nf; k++)
                {
                    // transposed direct form II
                    double y = f[k].B0 * x + z1[k, ch];
                    z1[k, ch] = f[k].B1 * x - f[k].A1 * y + z2[k, ch];
                    z2[k, ch] = f[k].B2 * x - f[k].A2 * y;
                    x = y;
                }
                // a soft ceiling instead of hard clipping, just in case
                if (x > 0.95) x = 0.95 + 0.05 * Math.Tanh((x - 0.95) / 0.05);
                else if (x < -0.95) x = -0.95 + 0.05 * Math.Tanh((x + 0.95) / 0.05);
                s[i] = (float)x;
            }
        }
    }

    // What the effect agrees to take (and gives back the same): 32-bit float or 16-bit PCM sound,
    // any rate, any number of channels. The Windows side (EqEffect) asks this before saying yes.
    sealed class EqCore
    {
        public struct Fmt { public bool Float; public int Bits, Channels, Rate; public bool Valid => Rate > 0 && Channels > 0 && ((Float && Bits == 32) || (!Float && Bits == 16)); }
        public Fmt? In, Out;
        public readonly EqDsp Dsp = new EqDsp();
        float[] work = new float[0];

        public static bool Same(Fmt a, Fmt b) => a.Float == b.Float && a.Bits == b.Bits && a.Channels == b.Channels && a.Rate == b.Rate;

        public bool CanTakeIn(Fmt f) => f.Valid && (Out == null || Same(Out.Value, f));
        public bool CanGiveOut(Fmt f) => f.Valid && (In == null || Same(In.Value, f));

        public void SetIn(Fmt? f) { In = f; if (f != null) Dsp.Format(f.Value.Rate, f.Value.Channels); Dsp.Reset(); }
        public void SetOut(Fmt? f) { Out = f; }

        // the sound in a locked buffer, changed in place
        public void Process(IntPtr data, int bytes)
        {
            if (In == null || data == IntPtr.Zero || bytes <= 0) return;
            var f = In.Value;
            int n = f.Float ? bytes / 4 : bytes / 2;
            if (n <= 0) return;
            if (work.Length < n) work = new float[n];
            if (f.Float) Marshal.Copy(data, work, 0, n);
            else { var s = new short[n]; Marshal.Copy(data, s, 0, n); for (int i = 0; i < n; i++) work[i] = s[i] / 32768f; }
            Dsp.Process(work, n);
            if (f.Float) Marshal.Copy(work, 0, data, n);
            else
            {
                var s = new short[n];
                for (int i = 0; i < n; i++) s[i] = (short)Math.Max(-32768, Math.Min(32767, Math.Round(work[i] * 32768)));
                Marshal.Copy(s, 0, data, n);
            }
        }
    }
}
