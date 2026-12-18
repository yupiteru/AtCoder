using System;

namespace LibraryWithAI
{
    ////start
    class LIB_FPSFreeMod
    {
        // Set MOD before constructing series. Use a field of characteristic > K
        // for operations requiring integration.
#pragma warning disable CS0649
        public static uint MOD;
#pragma warning restore CS0649
        uint[] ary;
        public int K { get; private set; }
        public delegate LIB_FPSFreeMod FPSBuilder(params long[] a);
        public static FPSBuilder MakeBuilder(long K) => a => new LIB_FPSFreeMod(K, a);
        public LIB_FPSFreeMod(long K)
        {
            if (K < 0) throw new ArgumentOutOfRangeException(nameof(K));
            this.K = checked((int)K);
            ary = new uint[K + 1];
        }
        public LIB_FPSFreeMod(long K, int[] a) : this(K)
        {
            for (int i = 0; i < Math.Min(a.Length, ary.Length); ++i) ary[i] = LIB_NTT.Norm(a[i], MOD);
        }
        public LIB_FPSFreeMod(long K, long[] a) : this(K)
        {
            LIB_NTT.Read(a.AsSpan(0, Math.Min(a.Length, ary.Length)), ary, MOD);
        }
        LIB_FPSFreeMod(uint[] a) { ary = a; K = a.Length - 1; }
        public LIB_FPSFreeMod Clone() => new LIB_FPSFreeMod((uint[])ary.Clone());
        public long this[long index] { get => ary[index]; set => ary[index] = LIB_NTT.Norm(value, MOD); }
        public string Join(string separator = "") => string.Join(separator, ary);

        static LIB_FPSFreeMod Sum(LIB_FPSFreeMod x, LIB_FPSFreeMod y, bool subtract)
        {
            var a = new uint[Math.Max(x.K, y.K) + 1];
            x.ary.CopyTo(a, 0);
            LIB_NTT.Combine(a, y.ary, subtract, MOD);
            return new LIB_FPSFreeMod(a);
        }
        public static LIB_FPSFreeMod operator +(LIB_FPSFreeMod x, LIB_FPSFreeMod y) => Sum(x, y, false);
        public static LIB_FPSFreeMod operator -(LIB_FPSFreeMod x, LIB_FPSFreeMod y) => Sum(x, y, true);
        public static LIB_FPSFreeMod operator +(LIB_FPSFreeMod x, long y)
        {
            var r = x.Clone(); r.ary[0] = LIB_Series.Add(r.ary[0], LIB_NTT.Norm(y, MOD), MOD); return r;
        }
        public static LIB_FPSFreeMod operator +(long x, LIB_FPSFreeMod y) => y + x;
        public static LIB_FPSFreeMod operator -(LIB_FPSFreeMod x, long y) => x + -(long)LIB_NTT.Norm(y, MOD);
        public static LIB_FPSFreeMod operator -(long x, LIB_FPSFreeMod y)
        {
            var r = y * -1L; r.ary[0] = LIB_Series.Add(r.ary[0], LIB_NTT.Norm(x, MOD), MOD); return r;
        }
        public static LIB_FPSFreeMod operator *(LIB_FPSFreeMod x, LIB_FPSFreeMod y)
        {
            var r = new LIB_FPSFreeMod(Math.Max(x.K, y.K));
            LIB_NTT.Convolve(x.ary, y.ary, r.ary, MOD);
            return r;
        }
        public static LIB_FPSFreeMod operator *(LIB_FPSFreeMod x, long y)
        {
            var a = new uint[x.ary.Length];
            uint p = MOD, s = LIB_NTT.Norm(y, p);
            LIB_NTT.Scale(a, x.ary, s, p);
            return new LIB_FPSFreeMod(a);
        }
        public static LIB_FPSFreeMod operator *(long x, LIB_FPSFreeMod y) => y * x;
        public static LIB_FPSFreeMod operator /(LIB_FPSFreeMod x, LIB_FPSFreeMod y) =>
            new LIB_FPSFreeMod(LIB_Series.Divide(x.ary, y.ary, Math.Max(x.K, y.K) + 1, MOD));
        public static LIB_FPSFreeMod operator /(LIB_FPSFreeMod x, long y) => x * LIB_NTT.Inv(LIB_NTT.Norm(y, MOD), MOD);
        public static LIB_FPSFreeMod operator /(long x, LIB_FPSFreeMod y) => y.Inverse() * x;
        public static long BostanMori(long N, LIB_FPSFreeMod nume, LIB_FPSFreeMod deno)
            => LIB_Series.BostanMori(N, nume.ary, deno.ary, MOD);
        public LIB_FPSFreeMod Pow(long M) => new LIB_FPSFreeMod(LIB_Series.Pow(ary, M, MOD));
        public void Pow_inplace(long M) { if (M != 1) ary = LIB_Series.Pow(ary, M, MOD); }
        public LIB_FPSFreeMod Exp() => new LIB_FPSFreeMod(LIB_Series.Exp(ary, MOD));
        public void Exp_inplace() => ary = LIB_Series.Exp(ary, MOD);
        public LIB_FPSFreeMod Log() => new LIB_FPSFreeMod(LIB_Series.Log(ary, MOD));
        public void Log_inplace() => ary = LIB_Series.Log(ary, MOD);
        public LIB_FPSFreeMod Differential() { var r = Clone(); r.Differential_inplace(); return r; }
        public void Differential_inplace() => LIB_Series.Differential(ary, MOD);
        public LIB_FPSFreeMod Integral() { var r = Clone(); r.Integral_inplace(); return r; }
        public void Integral_inplace() => LIB_Series.Integral(ary, MOD);
        public LIB_FPSFreeMod Inverse() => new LIB_FPSFreeMod(LIB_Series.Divide(default, ary, ary.Length, MOD));
        public void Inverse_inplace() => ary = LIB_Series.Divide(default, ary, ary.Length, MOD);
    }
    ////end
}
