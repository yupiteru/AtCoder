using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LibraryWithAI
{
    ////start
    class LIB_FPS
    {
        const uint MOD = LIB_NTT.Mod;
        // Exactly one representation is live. A large truncation bound alone
        // never forces a dense allocation for a sparse polynomial.
        uint[] ary;
        Dictionary<long, uint> dict;
        public long K { get; private set; }
        public long Count => ary == null ? dict.Count : K + 1;
        int Length => checked((int)K + 1);
        public delegate LIB_FPS FPSBuilder(params long[] a);
        public static FPSBuilder MakeBuilder(long K) => a => new LIB_FPS(K, a.AsSpan());

        public LIB_FPS(long K)
        {
            if (K < 0) throw new ArgumentOutOfRangeException(nameof(K));
            this.K = K;
            dict = new Dictionary<long, uint>();
        }

        public LIB_FPS(long K, int[] a) : this(K)
        {
            int n = (int)Math.Min(K, a.Length - 1L) + 1;
            if (n > K / 10)
            {
                int nz = 0;
                for (int i = 0; i < n; ++i)
                    if (a[i] != 0 && ++nz > K / 10) { Promote(); break; }
            }
            if (ary != null)
                for (int i = 0; i < n; ++i) ary[i] = LIB_NTT.Norm(a[i]);
            else
                for (int i = 0; i < n; ++i) if (a[i] != 0) Set(i, LIB_NTT.Norm(a[i]));
        }

        public LIB_FPS(long K, Span<long> a) : this(K)
        {
            int n = (int)Math.Min(K, a.Length - 1L) + 1;
            if (n > K / 10)
            {
                int nz = 0;
                for (int i = 0; i < n; ++i)
                    if (a[i] != 0 && ++nz > K / 10) { Promote(); break; }
            }
            if (ary != null)
                LIB_NTT.Read(a[..n], ary);
            else
                for (int i = 0; i < n; ++i) if (a[i] != 0) Set(i, LIB_NTT.Norm(a[i]));
        }

        public LIB_FPS(long K, LIB_FPS a) : this(K)
        {
            if (a.ary == null)
            {
                foreach (var e in a.dict) if (e.Key <= K) Set(e.Key, e.Value);
            }
            else if (a.ary.Length <= K / 10)
            {
                for (int i = 0; i < a.ary.Length; ++i) if (a.ary[i] != 0) dict[i] = a.ary[i];
            }
            else
            {
                Promote();
                Array.Copy(a.ary, ary, Math.Min(a.ary.Length, ary.Length));
            }
        }

        LIB_FPS(uint[] a) { K = a.Length - 1; ary = a; }
        LIB_FPS Replace(uint[] a)
        {
            ary = a; dict = null; K = a.Length - 1;
            return this;
        }
        public LIB_FPS Clone() => ary == null ? new LIB_FPS(K, this) : new LIB_FPS((uint[])ary.Clone());

        void Promote()
        {
            if (ary != null) return;
            Replace(Dense());
        }
        uint[] Dense()
        {
            if (ary != null) return ary;
            var a = new uint[Length];
            foreach (var e in dict) a[e.Key] = e.Value;
            return a;
        }
        ReadOnlySpan<uint> Coefficients()
        {
            if (ary != null) return LIB_NTT.Trim(ary);
            long last = -1;
            foreach (var k in dict.Keys) last = Math.Max(k, last);
            var a = new uint[last + 1];
            foreach (var e in dict) a[e.Key] = e.Value;
            return a;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        uint Get(long index) => ary != null ? ary[index] : (dict.TryGetValue(index, out uint v) ? v : 0);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Set(long index, uint v)
        {
            if (ary != null) { ary[index] = v; return; }
            if (v == 0) dict.Remove(index);
            else
            {
                dict[index] = v;
                if (dict.Count > K / 10) Promote();
            }
        }

        public long this[long index]
        {
            get => Get(index);
            set
            {
                if (index < 0 || index > K) throw new ArgumentOutOfRangeException(nameof(index));
                Set(index, LIB_NTT.Norm(value));
            }
        }

        public string Join(string separator = "") => string.Join(separator, Dense());

        static LIB_FPS Sum(LIB_FPS x, LIB_FPS y, bool subtract)
        {
            long k = Math.Max(x.K, y.K);
            var r = x.K == k ? x.Clone() : new LIB_FPS(k, x);
            if (y.ary == null)
            {
                foreach (var e in y.dict)
                {
                    uint v = r.Get(e.Key);
                    r.Set(e.Key, subtract ? LIB_Series.Sub(v, e.Value) : LIB_Series.Add(v, e.Value));
                }
            }
            else if (r.ary == null && y.ary.Length <= k / 10)
            {
                for (int i = 0; i < y.ary.Length; ++i)
                    r.Set(i, subtract ? LIB_Series.Sub(r.Get(i), y.ary[i]) : LIB_Series.Add(r.Get(i), y.ary[i]));
            }
            else
            {
                r.Promote();
                LIB_NTT.Combine(r.ary, y.ary, subtract);
            }
            return r;
        }

        public static LIB_FPS operator +(LIB_FPS x, LIB_FPS y) => Sum(x, y, false);
        public static LIB_FPS operator -(LIB_FPS x, LIB_FPS y) => Sum(x, y, true);
        public static LIB_FPS operator +(LIB_FPS x, long y)
        {
            var r = x.Clone(); r.Set(0, LIB_Series.Add(r.Get(0), LIB_NTT.Norm(y))); return r;
        }
        public static LIB_FPS operator +(long x, LIB_FPS y) => y + x;
        public static LIB_FPS operator -(LIB_FPS x, long y) => x + -(long)LIB_NTT.Norm(y);
        public static LIB_FPS operator -(long x, LIB_FPS y)
        {
            var r = y * -1L; r.Set(0, LIB_Series.Add(r.Get(0), LIB_NTT.Norm(x))); return r;
        }

        public static LIB_FPS operator *(LIB_FPS x, long y)
        {
            uint s = LIB_NTT.Norm(y);
            if (s == 0) return new LIB_FPS(x.K);
            if (s == 1) return x.Clone();
            if (x.ary == null)
            {
                var r = new LIB_FPS(x.K);
                foreach (var e in x.dict) r.dict[e.Key] = LIB_Series.Mul(e.Value, s);
                return r;
            }
            var a = GC.AllocateUninitializedArray<uint>(x.Length);
            LIB_NTT.Scale(a, x.ary, s);
            return new LIB_FPS(a);
        }
        public static LIB_FPS operator *(long x, LIB_FPS y) => y * x;

        public static LIB_FPS operator *(LIB_FPS x, LIB_FPS y)
        {
            long k = Math.Max(x.K, y.K);
            if (x.Count == 0 || y.Count == 0) return new LIB_FPS(k);
            if (x.ary == null && y.ary == null && x.Count * y.Count <= Math.Max(32L, k))
            {
                var r = new LIB_FPS(k);
                foreach (var a in x.dict)
                    foreach (var b in y.dict)
                    {
                        if (a.Key > k - b.Key) continue;
                        long i = a.Key + b.Key;
                        r.Set(i, LIB_Series.Add(r.Get(i), LIB_Series.Mul(a.Value, b.Value)));
                    }
                return r;
            }
            if (y.ary == null && x.ary != null) (x, y) = (y, x);
            if (x.ary == null && y.ary != null && x.Count <= 12)
            {
                var r = new uint[checked((int)k + 1)];
                foreach (var a in x.dict)
                {
                    int j = (int)a.Key, end = Math.Min(y.ary.Length, r.Length - j);
                    LIB_NTT.Scale(r.AsSpan(j, end), y.ary.AsSpan(0, end), a.Value, add: true);
                }
                return new LIB_FPS(r);
            }
            var u = x.Coefficients();
            var v = ReferenceEquals(x, y) ? u : y.Coefficients();
            var c = new uint[checked((int)k + 1)];
            LIB_NTT.Convolve(u, v, c);
            return new LIB_FPS(c);
        }

        public static LIB_FPS operator /(LIB_FPS x, LIB_FPS y)
        {
            var b = y.Coefficients();
            if (b.IsEmpty) throw new DivideByZeroException();
            return new LIB_FPS(LIB_Series.Divide(x.Dense(), b, Math.Max(x.Length, y.Length)));
        }
        public static LIB_FPS operator /(LIB_FPS x, long y) => x * LIB_NTT.Inv(LIB_NTT.Norm(y));
        public static LIB_FPS operator /(long x, LIB_FPS y)
        {
            var r = y.Inverse();
            uint v = LIB_NTT.Norm(x);
            if (v != 1) LIB_NTT.Scale(r.ary, r.ary, v);
            return r;
        }

        public static long BostanMori(long N, LIB_FPS nume, LIB_FPS deno)
            => LIB_Series.BostanMori(N, nume.Coefficients(), deno.Coefficients());
        public static long BostanMori(long N, long[] nume, long[] deno)
        {
            var a = new uint[nume.Length]; var b = new uint[deno.Length];
            LIB_NTT.Read(nume, a);
            LIB_NTT.Read(deno, b);
            return LIB_Series.BostanMori(N, a, b);
        }
        public static long BostanMori(long N, Span<uint> nume, Span<uint> deno)
            => LIB_Series.BostanMori(N, nume, deno);

        public LIB_FPS Pow(long M)
        {
            if (M == 1) return Clone();
            if (M == 0) return new LIB_FPS(K) { [0] = 1 };
            if (M == 2) return this * this;
            if (ary == null && dict.Count <= 1 && M > 0)
            {
                var r = new LIB_FPS(K);
                foreach (var e in dict)
                    if (e.Key <= K / M) r.Set(e.Key * M, LIB_Series.Power(e.Value, M));
                return r;
            }
            return new LIB_FPS(LIB_Series.Pow(Dense(), M));
        }
        public void Pow_inplace(long M)
        {
            if (M == 1) return;
            var r = Pow(M); ary = r.ary; dict = r.dict;
        }

        public LIB_FPS Exp() => new LIB_FPS(LIB_Series.Exp(Dense()));
        public void Exp_inplace() => Replace(LIB_Series.Exp(Dense()));
        public void Exp_inplace_dense() => Replace(LIB_Series.Exp(Dense(), MOD, true));
        public LIB_FPS Log() => new LIB_FPS(LIB_Series.Log(Dense()));
        public void Log_inplace() => Replace(LIB_Series.Log(Dense()));
        public void Log_inplace_dense() => Replace(LIB_Series.Log(Dense(), MOD, true));
        public LIB_FPS Inverse() => new LIB_FPS(LIB_Series.Divide(default, Dense(), Length));
        public void Inverse_inplace() => Replace(LIB_Series.Divide(default, Dense(), Length));
        public void Inverse_inplace_dense() => Replace(LIB_Series.Divide(default, Dense(), Length, MOD, true));
        public LIB_FPS Sqrt()
        {
            var r = LIB_Series.Sqrt(Dense());
            return r == null ? null : new LIB_FPS(r);
        }
        public bool Sqrt_inplace()
        {
            var r = LIB_Series.Sqrt(Dense());
            if (r == null) return false;
            Replace(r);
            return true;
        }

        public LIB_FPS Differential() { var r = Clone(); r.Differential_inplace(); return r; }
        public void Differential_inplace()
        {
            if (ary != null) { LIB_Series.Differential(ary); return; }
            var d = new Dictionary<long, uint>(dict.Count);
            foreach (var e in dict)
            {
                uint v = LIB_Series.Mul(LIB_NTT.Norm(e.Key), e.Value);
                if (v != 0) d[e.Key - 1] = v;
            }
            dict = d;
        }
        public LIB_FPS Integral() { var r = Clone(); r.Integral_inplace(); return r; }
        public void Integral_inplace()
        {
            if (ary != null) { LIB_Series.Integral(ary); return; }
            var d = new Dictionary<long, uint>(dict.Count);
            var inv = K <= 8L * dict.Count || (K <= 1 << 20 && dict.Count > 64) ? LIB_Series.Inverses(Length) : null;
            foreach (var e in dict)
                if (e.Key < K)
                    d[e.Key + 1] = LIB_Series.Mul(e.Value, inv == null ?
                        LIB_NTT.Inv(LIB_NTT.Norm(e.Key + 1)) : inv[e.Key + 1]);
            dict = d;
        }
        public LIB_FPS TaylorShift(long c) => new LIB_FPS(LIB_Series.Taylor(Dense(), LIB_NTT.Norm(c)));
        public void TaylorShift_inplace(long c) => Replace(LIB_Series.Taylor(Dense(), LIB_NTT.Norm(c)));

        // For h*k = H, encode [x^i y^j] at 2*h*j+i. One Bostan-Mori step
        // halves the x dimension and doubles y. Q(0,y)=1 since g(0)=0.
        // Projection starts with x^(H-1-K) and computes [x^K]g^j. Running
        // the transposed numerator steps backwards gives f(g) in reverse order.
        static uint[] Project(uint[] inner, uint[] outer, int n)
        {
            int H = LIB_NTT.Size(n), size = checked(H * 4);
            if (size > 1 << 23) throw new ArgumentOutOfRangeException(nameof(n));
            bool transpose = outer != null;
            bool compact = H > (1 << 16);
            int levels = System.Numerics.BitOperations.Log2((uint)H);
            var pool = System.Buffers.ArrayPool<uint>.Shared;
            var memory = pool.Rent(3 * size + 2 * H);
            var history = transpose ? new uint[levels][] : null;
            var r = new uint[H];
            if (transpose)
            {
                outer.AsSpan(0, Math.Min(n, outer.Length)).CopyTo(r);
                Array.Reverse(r);
            }
            else r[H - n] = 1;
            try
            {
                var q = memory.AsSpan(0, size);
                var b = memory.AsSpan(size, size);
                var tmp = memory.AsSpan(2 * size, size);
                var weights = memory.AsSpan(3 * size, 2 * H);
                if (!transpose) LIB_Series.OddWeights(weights);
                q.Clear();
                q[0] = 1;
                for (int i = 1; i < inner.Length; ++i) q[2 * H + i] = LIB_Series.Sub(0, inner[i]);
                int h = H;
                for (int level = 0; h > 1; ++level, h /= 2)
                {
                    int k = H / h;
                    if (transpose && compact)
                    {
                        history[level] = pool.Rent(H);
                        for (int j = 1; j <= k; ++j)
                            q.Slice(2 * h * j, h).CopyTo(history[level].AsSpan((j - 1) * h));
                        if (h == 2) break;
                    }
                    LIB_NTT.ntt4(ref q, ref tmp);
                    if (transpose)
                    {
                        if (!compact)
                        {
                            history[level] = pool.Rent(size);
                            q.CopyTo(history[level]);
                        }
                        if (h == 2) break;
                    }
                    else
                    {
                        b.Clear();
                        for (int j = 0; j < k; ++j) r.AsSpan(j * h, h).CopyTo(b.Slice(2 * j * h));
                        LIB_NTT.ForwardHalf(ref b, ref tmp);
                        LIB_NTT.Fold(b, q, weights, false);
                        var odd = b[..(2 * H)]; var work = tmp[..(2 * H)];
                        LIB_NTT.ntt4(ref odd, ref work, true);
                        for (int j = 0; j < 2 * k; ++j)
                            odd.Slice(j * h, h / 2).CopyTo(r.AsSpan(j * (h / 2)));
                        if (h == 2) break;
                    }
                    var next = b[..(2 * H)]; var scratch = tmp[..(2 * H)];
                    LIB_NTT.Pointwise(next, q[..(2 * H)], q[(2 * H)..]);
                    LIB_NTT.ntt4(ref next, ref scratch, true);
                    q.Clear(); q[0] = 1;
                    // y^(2k) wraps onto y^0 in the cyclic product. Its constant is zero.
                    for (int j = 1; j < 2 * k; ++j)
                        next.Slice(j * h, h / 2).CopyTo(q.Slice(j * h));
                    next.Slice(1, h / 2 - 1).CopyTo(q.Slice(2 * H + 1));
                }
                if (!transpose) return r;
                for (int level = levels - 1; level >= 0; --level)
                {
                    h = H >> level;
                    int k = H / h;
                    if (compact)
                    {
                        q.Clear(); q[0] = 1;
                        for (int j = 1; j <= k; ++j)
                            history[level].AsSpan((j - 1) * h, h).CopyTo(q.Slice(2 * j * h));
                        LIB_NTT.ntt4(ref q, ref tmp);
                    }
                    Span<uint> spectrum = compact ? q : history[level].AsSpan(0, size);
                    // Reverse the transposed numerator throughout. Its odd
                    // coefficients become even, so a half-length transform
                    // supplies both halves of the spectrum. Swapping the two
                    // halves of Q evaluates Q(-x) without a permutation pass.
                    var even = b[..(2 * H)];
                    var work = tmp[..(2 * H)];
                    even.Clear();
                    for (int j = 0; j < 2 * k; ++j)
                        r.AsSpan(j * (h / 2), h / 2).CopyTo(even[(j * h + h / 2)..]);
                    LIB_NTT.ntt4(ref even, ref work);
                    LIB_NTT.Pointwise(b[(2 * H)..], even, spectrum[..(2 * H)]);
                    LIB_NTT.Pointwise(b[..(2 * H)], even, spectrum[(2 * H)..]);
                    LIB_NTT.ntt4(ref b, ref tmp, true);
                    for (int j = 0; j < k; ++j)
                        b.Slice(2 * H + (2 * j + 1) * h, h).CopyTo(r.AsSpan(j * h));
                }
                return r;
            }
            finally
            {
                pool.Return(memory);
                if (history != null)
                    foreach (var a in history) if (a != null) pool.Return(a);
            }
        }

        public LIB_FPS Composition(LIB_FPS g)
        {
            int n = Math.Max(Length, g.Length);
            var outer = Dense(); var inner = g.Dense();
            // Translate the constant away before power projection.
            if (inner[0] != 0) outer = LIB_Series.Taylor(outer, inner[0]);
            var r = Project(inner, outer, n);
            Array.Resize(ref r, n);
            return new LIB_FPS(r);
        }
        public void Composition_inplace(LIB_FPS g) => Replace(Composition(g).ary);

        static uint Twice(uint x) => LIB_Series.Add(x, x);
        static uint Neg(uint x) => x == 0 ? 0 : MOD - x;

        // These very short or very wide rows use natural-order evaluations.
        // Keep each row in place even if ntt4 swaps its two spans.
        static void TransformRow(Span<uint> row, Span<uint> scratch, bool inverse = false, bool half = false)
        {
            var tmp = scratch[..row.Length];
            var a = row;
            if (half) LIB_NTT.ForwardHalf(ref a, ref tmp);
            else LIB_NTT.ntt4(ref a, ref tmp, inverse);
            if (a != row) a.CopyTo(row);
        }

        // Extract [x^(size-1)] x^offset / (1-y*f(x)), where offset = size-1-K.
        // Each step keeps odd x powers of P(x)Q(-x) and even powers of Q(x)Q(-x).
        // For the first two steps there are so few y rows that we can multiply
        // the nonzero pairs explicitly. q is padded to twice the x width.
        static void FirstLevels(uint[] inner, int size, Span<uint> q, Span<uint> r, Span<uint> work)
        {
            int offset = size - inner.Length, half = size / 2, width = size / 4;
            var f = work[..(2 * size)];
            inner.CopyTo(f);
            f[inner.Length..].Clear();
            TransformRow(f, work[(2 * size)..], half: true);
            LIB_NTT.Pointwise(f[..size], f[size..]);
            TransformRow(f[..size], work[(2 * size)..], true);

            // Q1 = 1 + y*q1 + y^2*q2. The constant row of P1 is either zero
            // or x^(offset/2), so only its linear row p needs a transform.
            var q1 = work[..size];
            var q2 = work.Slice(size, size);
            var p = work.Slice(2 * size, size);
            var a = work.Slice(3 * size, size);
            f[..half].CopyTo(q2);
            q2[half..].Clear();
            q1.Clear();
            p.Clear();
            for (int j = 0; j < half; j++)
            {
                if (2 * j < inner.Length) q1[j] = Neg(Twice(inner[2 * j]));
                int i = 2 * j + 1 - offset;
                if (unchecked((uint)i) < inner.Length) p[j] = (i & 1) == 0 ? Neg(inner[i]) : inner[i];
            }

            q[..(5 * half)].Clear();
            q[0] = 1;
            for (int j = 0; j < width; j++)
            {
                q[half + j] = Twice(q1[2 * j]);
                q[2 * half + j] = Twice(q2[2 * j]);
                r[width + j] = p[2 * j + 1];
                if ((offset & 1) == 0) continue;
                int i = 2 * j + 1 - offset / 2;
                if (i == 0) r[j] = 1;
                if (i < 0) continue;
                r[width + j] = LIB_Series.Add(r[width + j], (i & 1) == 0 ? q1[i] : Neg(q1[i]));
                r[2 * width + j] = (i & 1) == 0 ? q2[i] : Neg(q2[i]);
            }

            // The unused tail of Q supplies all the temporary storage.
            var odd = q.Slice(5 * half, half);
            var tmp = q[(3 * size)..];
            TransformRow(q1, tmp, half: true);
            TransformRow(q2, tmp, half: true);
            TransformRow(p, tmp, half: true);
            LIB_Series.OddWeights(odd);
            for (int j = 2; j <= 3; ++j)
            {
                p.CopyTo(a);
                LIB_NTT.Fold(a, j == 2 ? q1 : q2, odd, false);
                TransformRow(a[..half], tmp, true);
                LIB_NTT.Combine(r[(j * width)..], a[..width], false);
            }
            q1.CopyTo(a);
            LIB_NTT.Fold(a, q2, default, false);
            TransformRow(a[..half], tmp, true);
            LIB_NTT.Scale(q.Slice(3 * half, width), a[..width], 2);
            LIB_NTT.Pointwise(q1[..half], q1[half..]);
            TransformRow(q1[..half], tmp, true);
            LIB_NTT.Combine(q[(2 * half)..], q1[..width], false);
            LIB_NTT.Pointwise(q2[..half], q2[half..]);
            TransformRow(q2[..half], tmp, true);
            q2[..width].CopyTo(q[(4 * half)..]);
            q[(5 * half)..].Clear();
        }

        // With just 8 x coefficients left, transpose to polynomials in y.
        // c_i = [x^i] Q(-x,y). The constant column is 1 and needs no transform.
        static void LastLevels(int size, Span<uint> q, Span<uint> r, Span<uint> work)
        {
            int rows = size / 8, d = size / 4, stride = size / 2;
            var c = work[..(8 * d)];
            var p = work.Slice(8 * d, 8 * d);
            work.Clear();
            for (int j = 0; j < rows; j++)
                for (int i = 0; i < 8; i++) p[i * d + j] = r[j * 8 + i];
            for (int j = 0; j <= rows; j++)
                for (int i = 1; i < 8; i++) c[i * d + j] = (i & 1) == 0 ? q[16 * j + i] : Neg(q[16 * j + i]);
            for (int i = 0; i < 8; i++)
            {
                TransformRow(p.Slice(i * d, d), q, half: true);
                if (i > 0) TransformRow(c.Slice(i * d, d), q);
            }

            // Halve the x width from 8 to 4 in the y frequency domain.
            q.Clear();
            var den = q[..(4 * stride)];
            var num = q[(4 * stride)..];
            for (int i = 0; i < d; i++)
            {
                uint a = c[d + i], b = c[2 * d + i], z = c[3 * d + i];
                den[stride + i] = LIB_Series.Sub(LIB_Series.Mul(a, a), Twice(b));
                den[2 * stride + i] = LIB_Series.Add(LIB_Series.Mul(b, b),
                    Twice(LIB_Series.Sub(c[4 * d + i], LIB_Series.Mul(a, z))));
                uint v = LIB_Series.Sub(LIB_Series.Mul(a, c[5 * d + i]), LIB_Series.Mul(b, c[4 * d + i]));
                den[3 * stride + i] = LIB_Series.Add(LIB_Series.Mul(z, z), Twice(LIB_Series.Sub(v, c[6 * d + i])));
                for (int j = 0; j < 4; j++)
                {
                    int top = 2 * j + 1;
                    ulong sum = p[top * d + i];
                    for (int m = 1; m <= top; m++) sum += (ulong)p[(top - m) * d + i] * c[m * d + i];
                    num[j * stride + i] = (uint)(sum % MOD);
                }
            }
            for (int j = 1; j < 8; j++)
            {
                var x = q.Slice(j * stride, stride);
                TransformRow(x[..d], work, true);
                // Nonconstant denominator columns have no y^0 term. The
                // coefficient at y^d was folded onto y^0 by the cyclic product.
                if (j < 4) { x[d] = x[0]; x[0] = 0; }
                TransformRow(x, work);
            }

            // Width 4 -> 2 -> 1. Only r1, r3 and the first nonconstant
            // denominator column are needed for the final product.
            var r1 = work[..size];
            var c1 = work.Slice(size, size);
            var r3 = work.Slice(2 * size, stride);
            var tmp = work[(3 * size)..];
            for (int i = 0; i < stride; i++)
            {
                uint a = den[stride + i], b = den[2 * stride + i], z = den[3 * stride + i];
                uint p0 = num[i], p1 = num[stride + i], p2 = num[2 * stride + i], p3 = num[3 * stride + i];
                r1[i] = LIB_Series.Add(p1, LIB_Series.Mul(p0, a));
                c1[i] = LIB_Series.Sub(LIB_Series.Mul(a, a), Twice(b));
                r3[i] = (uint)((p3 + (ulong)p2 * a + (ulong)p1 * b + (ulong)p0 * z) % MOD);
            }
            TransformRow(r1[..stride], tmp, true);
            TransformRow(c1[..stride], tmp, true);
            TransformRow(r3, tmp, true);
            r1[stride..].Clear();
            c1[stride..].Clear();
            c1[stride] = c1[0];
            c1[0] = 0;
            LIB_NTT.Prepare(ref r1, ref tmp, LIB_NTT.Part.Lower);
            LIB_NTT.Prepare(ref c1, ref tmp);
            LIB_NTT.Recover(ref r1, c1, ref tmp);
            LIB_NTT.Combine(r1, r3, false);
            r1.CopyTo(r);
        }

        static uint[] InverseProjection(uint[] inner)
        {
            int size = LIB_NTT.Size(inner.Length);
            int n = 4 * size;
            if (n > 1 << 23) throw new ArgumentOutOfRangeException(nameof(inner));
            var pool = System.Buffers.ArrayPool<uint>.Shared;
            var buf = pool.Rent(2 * n);
            var r = new uint[size];
            try
            {
                var q = buf.AsSpan(0, n);
                var p = buf.AsSpan(n, n);
                FirstLevels(inner, size, q, r, p);
                p[..(2 * size)].Clear();
                for (int j = 0; j < 4; j++)
                    r.AsSpan(j * (size / 4), size / 4).CopyTo(p[(j * (size / 2))..]);
                LIB_NTT.Project(p, q);
                for (int j = 0; j < size / 8; j++) p.Slice(16 * j, 8).CopyTo(r.AsSpan(8 * j));
                LastLevels(size, q, r, p);
                return r;
            }
            finally { pool.Return(buf); }
        }

        public LIB_FPS CompositionalInverse()
        {
            if (K < 1 || Get(0) != 0 || Get(1) == 0)
                throw new ArgumentException("Reversion requires f[0] = 0 and f[1] != 0.");
            int n = (int)K;
            var powers = n >= 32 && LIB_NTT.Blocks(n + 1) ? InverseProjection(Dense()) : Project(Dense(), null, n + 1);
            // Lagrange inversion: n/k * [x^n] f^k = [x^(n-k)] (x/f^{-1})^n.
            var inv = LIB_Series.Inverses(n + 1);
            var u = new uint[n];
            uint scale = LIB_Series.Mul((uint)n, LIB_NTT.Inv(powers[n]));
            for (int k = 1; k <= n; ++k) u[n - k] = LIB_Series.Mul(scale, LIB_Series.Mul(inv[k], powers[k]));
            var h = LIB_Series.Pow(u, MOD - inv[n]);
            var result = new uint[n + 1];
            uint a = LIB_NTT.Inv(Get(1));
            LIB_NTT.Scale(result.AsSpan(1), h, a);
            return new LIB_FPS(result);
        }
        public void CompositionalInverse_inplace() => Replace(CompositionalInverse().ary);
    }
    ////end
}
