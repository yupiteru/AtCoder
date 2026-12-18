using System;
using System.Runtime.CompilerServices;

namespace LibraryWithAI
{
    ////start
    // Dense formal series kernels shared by the fixed-prime and runtime-modulus APIs.
    internal static class LIB_Series
    {
        const uint P = LIB_NTT.Mod;
        const MethodImplOptions Inline = MethodImplOptions.AggressiveInlining;
        static System.Buffers.ArrayPool<uint> Pool => System.Buffers.ArrayPool<uint>.Shared;

        [MethodImpl(Inline)]
        internal static uint Add(uint x, uint y, uint p = P)
        {
            ulong s = (ulong)x + y;
            return (uint)(s < p ? s : s - p);
        }
        [MethodImpl(Inline)]
        internal static uint Sub(uint x, uint y, uint p = P)
            => unchecked(x >= y ? x - y : x - y + p);
        [MethodImpl(Inline)]
        internal static uint Mul(uint x, uint y, uint p = P)
            => unchecked((uint)(p == P ? (ulong)x * y % P : (ulong)x * y % p));

        internal static uint Power(uint a, long e, uint p = P)
        {
            if (e < 0) a = LIB_NTT.Inv(a, p);
            ulong k = e < 0 ? unchecked((ulong)-e) : (ulong)e;
            uint y = 1;
            for (; k != 0; k >>= 1)
            {
                if ((k & 1) != 0) y = Mul(y, a, p);
                a = Mul(a, a, p);
            }
            return y;
        }

        static volatile uint[] inverses = { 0, 1 };
        internal static uint[] Inverses(int n, uint p = P)
        {
            var old = inverses;
            if (p == P && old.Length >= n) return old;
            if (n > p) throw new ArithmeticException("Series precision exceeds the characteristic.");
            int size = p == P ? LIB_NTT.Size(n) : Math.Max(2, n);
            var v = new uint[size];
            if (p == P) old.CopyTo(v, 0);
            v[1] = 1;
            for (uint i = p == P ? (uint)old.Length : 2; i < size; ++i)
            {
                uint q = p / i, r = p - q * i;
                if (r == 0) throw new ArithmeticException("Non-invertible integer in series integration.");
                v[i] = p - Mul(q, v[r], p);
            }
            if (p == P) inverses = v;
            return v;
        }

        static void Derivative(ReadOnlySpan<uint> f, Span<uint> dst, uint p)
        {
            if (p == P) LIB_NTT.Derivative(f[1..], dst);
            else for (int i = 1; i < f.Length; ++i) dst[i - 1] = Mul(f[i], (uint)i, p);
        }
        internal static void Differential(Span<uint> a, uint p = P)
        {
            Derivative(a, a[..^1], p);
            a[^1] = 0;
        }
        internal static void Integral(Span<uint> a, uint p = P)
        {
            var inv = Inverses(a.Length, p);
            if (p == P && a.Length >= 32)
            {
                a[..^1].CopyTo(a[1..]);
                LIB_NTT.Pointwise(a, inv.AsSpan(0, a.Length));
            }
            else for (int i = a.Length - 1; i >= 1; --i) a[i] = Mul(a[i - 1], inv[i], p);
            a[0] = 0;
        }

        // Stop scanning as soon as the series is dense enough to justify doubling.
        static int Terms(ReadOnlySpan<uint> a, Span<int> indices)
        {
            int k = 0;
            for (int i = 1; i < a.Length; ++i)
                if (a[i] != 0)
                {
                    if (k == indices.Length) return -1;
                    indices[k++] = i;
                }
            return k;
        }

        static void Pad(ReadOnlySpan<uint> src, Span<uint> dst)
        {
            int take = Math.Min(src.Length, dst.Length);
            src[..take].CopyTo(dst);
            dst[take..].Clear();
        }

        // Given g = 1/f mod x^m, only [m,2m) of f*g is needed. The cyclic
        // wraparound from terms of degree >= 2m lands below m and is discarded.
        static void ExtendInverse(ReadOnlySpan<uint> f, Span<uint> g, int m, Span<uint> work, uint p)
        {
            int n = 2 * m, take = Math.Min(m, g.Length - m);
            var x = work[..n];
            var y = work.Slice(n, n);
            if (p == P && n <= 1 << 23)
            {
                var t = LIB_NTT.Blocks(n) ? default : work.Slice(2 * n, n);
                Pad(f, x); g[..m].CopyTo(y);
                LIB_NTT.Prepare(ref x, ref t);
                LIB_NTT.Prepare(ref y, ref t, LIB_NTT.Part.Lower);
                LIB_NTT.Recover(ref x, y, ref t, LIB_NTT.Part.Upper);
                LIB_NTT.Prepare(ref x, ref t, LIB_NTT.Part.Upper);
                LIB_NTT.Recover(ref x, y, ref t, LIB_NTT.Part.Upper);
                for (int i = 0; i < take; ++i) g[m + i] = Sub(0, x[m + i]);
            }
            else
            {
                LIB_NTT.Convolve(f, g[..m], x[..take], p, m);
                LIB_NTT.Convolve(x[..take], g[..m], g.Slice(m, take), p);
                for (int i = 0; i < take; ++i) g[m + i] = Sub(0, g[m + i], p);
            }
        }

        static void InvertTo(ReadOnlySpan<uint> f, Span<uint> g, Span<uint> work, uint p)
        {
            g[0] = LIB_NTT.Inv(f[0], p);
            // Seed eight coefficients directly to avoid tiny transforms.
            int seed = Math.Min(8, g.Length);
            for (int i = 1; i < seed; ++i)
            {
                uint v = 0;
                for (int j = 1; j <= i && j < f.Length; ++j)
                    v = Sub(v, Mul(f[j], g[i - j], p), p);
                g[i] = Mul(v, g[0], p);
            }
            for (int m = 8; m < g.Length; m *= 2) ExtendInverse(f, g, m, work, p);
        }

        // Finish a short tail by recurrence instead of doubling the entire
        // transform for a few coefficients past a power of two.
        static int Precision(int n, uint p)
        {
            if (n < 128) return n;
            int m = 1 << System.Numerics.BitOperations.Log2((uint)n);
            if (p == P && m >= 512 && n - m <= m / 8) return m;
            return n - m <= (p == P ? 32 : 6) ? m : n;
        }

        // For m < precision <= m + m/8, only a narrow band of a product
        // contributes. Partition x into r-term blocks and align the matching
        // 2r-term windows of y. Summing spectra needs just one inverse transform.
        static void Middle(ReadOnlySpan<uint> x, ReadOnlySpan<uint> y, Span<uint> dst, Span<uint> work)
        {
            int m = x.Length, r = Block(m, dst.Length), n = r * 2;
            var a = work[..n];
            var b = work.Slice(n, n);
            var s = work.Slice(2 * n, n);
            var t = LIB_NTT.Blocks(n) ? default : work.Slice(3 * n, n);
            s.Clear();
            for (int i = 0; i < m; i += r)
            {
                int start = m - i - r;
                if (start >= y.Length) continue;
                x.Slice(i, r).CopyTo(a);
                Pad(y[start..], b);
                LIB_NTT.Prepare(ref a, ref t, LIB_NTT.Part.Lower);
                LIB_NTT.Prepare(ref b, ref t);
                LIB_NTT.MultiplyAdd(s, a, b);
            }
            LIB_NTT.RecoverProduct(ref s, ref t, LIB_NTT.Part.Upper);
            s.Slice(r, dst.Length).CopyTo(dst);
        }

        static int Block(int m, int take)
            => Math.Max(Math.Min(512, m / 8), LIB_NTT.Size(take));

        static void ExtendQuotient(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> g, int m)
        {
            int take = g.Length - m, r = Block(m, take);
            int buffers = LIB_NTT.Blocks(2 * r) ? 6 : 8;
            var rented = Pool.Rent((buffers + 2) * r);
            try
            {
                var residual = rented.AsSpan(buffers * r, take);
                Middle(g[..m], b, residual, rented);
                for (int i = 0; i < take; ++i)
                    residual[i] = Sub(m + i < a.Length ? a[m + i] : 0, residual[i]);
                var inv = a.IsEmpty ? g[..take] : rented.AsSpan((buffers + 1) * r, take);
                if (!a.IsEmpty) InvertTo(b, inv, rented, P);
                LIB_NTT.Convolve(residual, inv, g[m..]);
            }
            finally { Pool.Return(rented); }
        }

        static void ExtendRoot(ReadOnlySpan<uint> f, Span<uint> h, int m, uint[] inv, Span<uint> work)
        {
            int take = h.Length - m;
            var residual = work.Slice(m, take);
            var reciprocal = work.Slice(m + take, take);
            if (inv != null)
                Middle(h[..m], f, residual, work[..m]);
            else
            {
                Middle(h[..m], h[..m], residual, work[..m]);
                for (int i = 0; i < take; ++i)
                    residual[i] = Mul(Sub(f[m + i], residual[i]), (P + 1) / 2);
            }
            InvertTo(h[..m], reciprocal, work[..m], P);
            if (inv == null) LIB_NTT.Convolve(residual, reciprocal, h[m..]);
            else
            {
                var correction = work[..take];
                LIB_NTT.Convolve(residual, reciprocal, correction);
                LIB_NTT.Pointwise(correction, inv.AsSpan(m, take));
                LIB_NTT.Convolve(correction, h[..take], h[m..]);
            }
        }

        // Empty numerator means the constant polynomial 1.
        internal static uint[] Divide(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, int n, uint p = P, bool dense = false)
        {
            var g = GC.AllocateUninitializedArray<uint>(n);
            DivideTo(a, b, g, p, dense);
            return g;
        }

        static void DivideTo(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> g, uint p, bool dense)
        {
            int n = g.Length;
            bool inverse = a.IsEmpty;
            Span<int> idx = stackalloc int[p == P ? 36 : 96];
            int count = dense ? -1 : Terms(b, idx);
            if (count >= 0)
            {
                uint inv = LIB_NTT.Inv(b[0], p);
                for (int i = 0; i < n; ++i)
                {
                    uint v = inverse ? (i == 0 ? 1u : 0u) : (i < a.Length ? a[i] : 0);
                    if (p == P)
                    {
                        ulong s = 0;
                        for (int j = 0; j < count && idx[j] <= i; ++j)
                        {
                            if (j == 18) s %= P;
                            s += (ulong)b[idx[j]] * g[i - idx[j]];
                        }
                        v = Sub(v, (uint)(s % P));
                    }
                    else
                        for (int j = 0; j < count && idx[j] <= i; ++j)
                            v = Sub(v, Mul(b[idx[j]], g[i - idx[j]], p), p);
                    g[i] = Mul(v, inv, p);
                }
                return;
            }
            n = Precision(n, p);
            DenseQuotient(a, b, g[..n], p, inverse);
            if (n == g.Length) return;
            if (g.Length - n > 32) { ExtendQuotient(a, b, g, n); return; }
            uint factor = LIB_NTT.Inv(b[0], p);
            for (int i = n; i < g.Length; ++i)
            {
                int len = Math.Min(i, b.Length - 1);
                uint v = LIB_NTT.Dot(b.Slice(1, len), g.Slice(i - len, len), p);
                g[i] = Mul(Sub(i < a.Length ? a[i] : 0, v, p), factor, p);
            }
        }

        static void DenseQuotient(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> g, uint p, bool inverse)
        {
            int n = g.Length;
            int size = LIB_NTT.Size(n), m = size / 2;
            bool compact = p == P && LIB_NTT.Blocks(size);
            var rented = Pool.Rent(((inverse ? 3 : 4) - (compact ? 1 : 0)) * size);
            try
            {
                if (inverse) { InvertTo(b, g, rented, p); return; }
                if (n == 1) { g[0] = Mul(a[0], LIB_NTT.Inv(b[0], p), p); return; }
                // Use only a half-precision inverse for the quotient. Solve the
                // upper half from the residual a-b*g and the same inverse.
                var x = rented.AsSpan(0, size);
                var y = rented.AsSpan(size, size);
                var t = compact ? default : rented.AsSpan(2 * size, size);
                InvertTo(b, g[..m], rented, p);
                if (p == P && size <= 1 << 23)
                {
                    g[..m].CopyTo(y); Pad(a, x[..m]);
                    LIB_NTT.Prepare(ref y, ref t, LIB_NTT.Part.Lower);
                    LIB_NTT.Prepare(ref x, ref t, LIB_NTT.Part.Lower);
                    LIB_NTT.Recover(ref x, y, ref t, LIB_NTT.Part.Lower);
                    x[..m].CopyTo(g);
                    LIB_NTT.Prepare(ref x, ref t, LIB_NTT.Part.Lower);
                    var z = rented.AsSpan((compact ? 2 : 3) * size, size);
                    Pad(b, z);
                    LIB_NTT.Prepare(ref z, ref t);
                    LIB_NTT.Recover(ref x, z, ref t, LIB_NTT.Part.Upper);
                    for (int i = m; i < n; ++i) x[i] = Sub(i < a.Length ? a[i] : 0, x[i]);
                    LIB_NTT.Prepare(ref x, ref t, LIB_NTT.Part.Upper);
                    LIB_NTT.Recover(ref x, y, ref t, LIB_NTT.Part.Upper);
                    x[m..n].CopyTo(g[m..]);
                }
                else
                {
                    g[..m].CopyTo(y);
                    LIB_NTT.Convolve(a, y[..m], g[..m], p);
                    LIB_NTT.Convolve(b, g[..m], x[..(n - m)], p, m);
                    for (int i = m; i < n; ++i) x[i - m] = Sub(i < a.Length ? a[i] : 0, x[i - m], p);
                    LIB_NTT.Convolve(x[..(n - m)], y[..m], g[m..], p);
                }
            }
            finally { Pool.Return(rented); }
        }

        // Keep the coefficient indices aligned with f: d = x*f'/f.
        static void LogDerivative(ReadOnlySpan<uint> f, Span<uint> d, uint p, bool dense)
        {
            d[0] = 0;
            var buf = Pool.Rent(f.Length - 1);
            try
            {
                var derivative = buf.AsSpan(0, f.Length - 1);
                Derivative(f, derivative, p);
                DivideTo(derivative, f[..^1], d[1..], p, dense);
            }
            finally { Pool.Return(buf); }
        }

        internal static uint[] Log(ReadOnlySpan<uint> f, uint p = P, bool dense = false)
        {
            if (f[0] != 1) throw new ArgumentException("Log requires f[0] = 1.");
            int n = f.Length;
            var r = new uint[n];
            if (n == 1) return r;
            LogDerivative(f, r, p, dense);
            var inv = Inverses(n, p);
            if (p == P) LIB_NTT.Pointwise(r, inv.AsSpan(0, n));
            else for (int i = 1; i < n; ++i) r[i] = Mul(r[i], inv[i], p);
            return r;
        }

        // h is the root/exp approximation, g its reciprocal. At each doubling:
        // sqrt: delta = (f-h^2)/(2h)
        // For exp, f already holds the weighted log derivative x*h'/h.
        // All corrections start at m. Use x*d/dx so coefficient indices stay put.
        static uint[] Newton(ReadOnlySpan<uint> f, bool exp, uint root, uint p)
        {
            int length = Precision(f.Length, p);
            var h = new uint[f.Length];
            h[0] = root;
            if (length == 1) return h;
            int size = LIB_NTT.Size(length);
            var inv = exp ? Inverses(f.Length, p) : null;
            var rented = Pool.Rent(size * 4);
            try
            {
                var g = rented.AsSpan(3 * size, size / 2);
                g[0] = LIB_NTT.Inv(root, p);
                for (int m = 1; m < length; m *= 2)
                {
                    int n = m * 2, end = Math.Min(n, length);
                    if (m > 1 && (p != P || m > 1 << 23)) ExtendInverse(h, g[..m], m / 2, rented, p);
                    var x = rented.AsSpan(0, n);
                    var y = rented.AsSpan(n, n);
                    var t = rented.AsSpan(2 * n, n);
                    if (p == P && n <= 1 << 23)
                    {
                        h.AsSpan(0, m).CopyTo(y);
                        LIB_NTT.Prepare(ref y, ref t, LIB_NTT.Part.Lower);
                        if (exp)
                        {
                            Pad(f[..end], x);
                            LIB_NTT.Prepare(ref x, ref t);
                        }
                        else
                        {
                            y.CopyTo(x);
                        }
                        LIB_NTT.Recover(ref x, y, ref t, LIB_NTT.Part.Upper);
                        if (!exp)
                            for (int i = m; i < end; ++i) x[i] = Sub(f[i], x[i]);
                        LIB_NTT.Prepare(ref x, ref t, LIB_NTT.Part.Upper);
                        // Before the last step these four transform buffers occupy
                        // at most 2*size. The final step may overwrite g itself.
                        var gh = rented.AsSpan(3 * n, n);
                        g[..m].CopyTo(gh);
                        LIB_NTT.Prepare(ref gh, ref t, LIB_NTT.Part.Lower);
                        LIB_NTT.Recover(ref x, gh, ref t, LIB_NTT.Part.Upper);
                        if (exp)
                        {
                            LIB_NTT.Pointwise(x[m..end], inv.AsSpan(m, end - m));
                            if (n < length) x[m..].CopyTo(rented.AsSpan(2 * size, m));
                            LIB_NTT.Prepare(ref x, ref t, LIB_NTT.Part.Upper);
                            LIB_NTT.Recover(ref x, y, ref t, LIB_NTT.Part.Upper);
                            x[m..end].CopyTo(h.AsSpan(m));
                        }
                        else
                            for (int i = m; i < end; ++i) h[i] = Mul(x[i], (P + 1) / 2);
                        if (n < length)
                        {
                            // Update the reciprocal before discarding both spectra.
                            // For exp, h_new = h*(1+s), so h_new*g-1 = h*g-1+s
                            // modulo x^(2m). The saved s starts in degree m.
                            if (exp) y.CopyTo(x);
                            else
                            {
                                h.AsSpan(0, n).CopyTo(x);
                                LIB_NTT.Prepare(ref x, ref t);
                            }
                            LIB_NTT.Recover(ref x, gh, ref t, LIB_NTT.Part.Upper);
                            if (exp)
                            {
                                var saved = rented.AsSpan(2 * size, m);
                                LIB_NTT.Combine(x[m..], saved, false);
                            }
                            LIB_NTT.Prepare(ref x, ref t, LIB_NTT.Part.Upper);
                            LIB_NTT.Recover(ref x, gh, ref t, LIB_NTT.Part.Upper);
                            for (int i = m; i < n; ++i) g[i] = Sub(0, x[i]);
                        }
                    }
                    else
                    {
                        int take = end - m;
                        if (exp)
                        {
                            LIB_NTT.Convolve(f[..end], h.AsSpan(0, m), x[..take], p, m);
                        }
                        else
                        {
                            LIB_NTT.Convolve(h.AsSpan(0, m), h.AsSpan(0, m), x[..take], p, m);
                            for (int j = 0; j < take; ++j) x[j] = Sub(f[m + j], x[j], p);
                        }
                        LIB_NTT.Convolve(x[..take], g[..m], y[..take], p);
                        if (exp)
                        {
                            for (int j = 0; j < take; ++j) y[j] = Mul(y[j], inv[m + j], p);
                            LIB_NTT.Convolve(y[..take], h.AsSpan(0, m), h.AsSpan(m), p);
                        }
                        else
                            for (int j = 0; j < take; ++j) h[m + j] = Mul(y[j], (P + 1) / 2);
                    }
                }
                if (f.Length - length > 32) ExtendRoot(f, h, length, inv, rented);
                else if (length < f.Length)
                {
                    if (exp)
                    {
                        for (int i = length; i < f.Length; ++i)
                            h[i] = Mul(LIB_NTT.Dot(f.Slice(1, i), h.AsSpan(0, i), p), inv[i], p);
                    }
                    else
                    {
                        uint scale = LIB_NTT.Inv(Add(root, root, p), p);
                        for (int i = length; i < f.Length; ++i)
                        {
                            var t = h.AsSpan(1, i - 1);
                            h[i] = Mul(Sub(f[i], LIB_NTT.Dot(t, t, p), p), scale, p);
                        }
                    }
                }
                return h;
            }
            finally { Pool.Return(rented); }
        }

        internal static uint[] Exp(ReadOnlySpan<uint> f, uint p = P, bool dense = false)
            => SolveExp(f, p, dense, false);

        static uint[] SolveExp(ReadOnlySpan<uint> f, uint p, bool dense, bool weighted)
        {
            if (f[0] != 0) throw new ArgumentException("Exp requires f[0] = 0.");
            Span<int> idx = stackalloc int[p == P ? 72 : 160];
            int count = dense ? -1 : Terms(f, idx);
            int n = f.Length;
            if (count < 0)
            {
                if (weighted) return Newton(f, true, 1, p);
                var tmp = Pool.Rent(n);
                try
                {
                    var d = tmp.AsSpan(0, n);
                    d[0] = 0;
                    Derivative(f, d[1..], p);
                    return Newton(d, true, 1, p);
                }
                finally { Pool.Return(tmp); }
            }
            var h = new uint[n];
            h[0] = 1;
            if (count == 0) return h;
            var inv = Inverses(n, p);
            Span<uint> weights = stackalloc uint[count];
            for (int j = 0; j < count; ++j) weights[j] = weighted ? f[idx[j]] : Mul(f[idx[j]], (uint)idx[j], p);
            for (int i = 1; i < n; ++i)
            {
                ulong v = 0;
                for (int j = 0; j < count && idx[j] <= i; ++j)
                {
                    if (p == P && j % 18 == 0) v %= P;
                    v += (ulong)weights[j] * h[i - idx[j]];
                    if (p != P) v %= p;
                }
                h[i] = Mul((uint)(v % p), inv[i], p);
            }
            return h;
        }

        static uint[] UnitPower(uint[] f, uint exponent, uint p, bool sqrt)
        {
            int n = f.Length;
            Span<int> idx = stackalloc int[p == P ? 48 : 96];
            int count = Terms(f, idx);
            if (count < 0)
            {
                if (sqrt) return Newton(f, false, 1, p);
                // For h = f^e solve x*h' = (e*x*f'/f)*h directly. This
                // avoids integrating to form log(f) and differentiating it again.
                var buf = Pool.Rent(n);
                try
                {
                    var d = buf.AsSpan(0, n);
                    LogDerivative(f, d, p, true);
                    LIB_NTT.Scale(d, d, exponent, p);
                    return SolveExp(d, p, false, true);
                }
                finally { Pool.Return(buf); }
            }
            var h = new uint[n]; h[0] = 1;
            if (count == 0) return h;
            var inv = Inverses(n, p);
            Span<uint> w = stackalloc uint[count];
            for (int i = 0; i < count; ++i) w[i] = Mul(Add(exponent, 1, p), (uint)idx[i], p);
            for (int k = 1; k < n; ++k)
            {
                uint v = 0;
                for (int j = 0; j < count && idx[j] <= k; ++j)
                {
                    int i = idx[j];
                    uint t = Mul(f[i], h[k - i], p);
                    v = Add(v, Mul(t, Sub(w[j], (uint)k, p), p), p);
                }
                h[k] = Mul(v, inv[k], p);
            }
            return h;
        }

        // Log/exp requires the leading coefficient and 1,...,n-1 to be units.
        // Nonnegative powers also exist over smaller fields and composite rings.
        static bool CanUseLog(uint c, int n, uint p)
        {
            if (n > p) return false;
            uint x = c, y = p;
            while (y != 0) (x, y) = (y, x % y);
            if (x != 1) return false;
            for (uint i = 2; i < n && (ulong)i * i <= p; i += i == 2 ? 1u : 2u)
                if (p % i == 0) return false;
            return true;
        }

        static uint[] BinaryPower(uint[] f, long exponent, uint p)
        {
            if (exponent < 0) f = Divide(default, f, f.Length, p);
            ulong e = exponent < 0 ? unchecked((ulong)-exponent) : (ulong)exponent;
            var h = (uint[])f.Clone();
            var tmp = new uint[h.Length];
            for (int i = System.Numerics.BitOperations.Log2(e) - 1; i >= 0; --i)
            {
                LIB_NTT.Convolve(h, h, tmp, p);
                (h, tmp) = (tmp, h);
                if (((e >> i) & 1) != 0)
                {
                    LIB_NTT.Convolve(h, f, tmp, p);
                    (h, tmp) = (tmp, h);
                }
            }
            return h;
        }

        internal static uint[] Pow(uint[] f, long exponent, uint p = P)
        {
            int n = f.Length;
            if (exponent == 0) { var one = new uint[n]; one[0] = 1; return one; }
            if (exponent == 1) return (uint[])f.Clone();
            if (exponent == -1) return Divide(default, f, n, p);
            int d = 0;
            while (d < n && f[d] == 0) ++d;
            if (d != 0 && exponent < 0) throw new ArithmeticException("Negative power requires a unit.");
            if (d == n || (d > 0 && exponent > (n - 1) / d)) return new uint[n];
            if (exponent == 2 || exponent == 3)
            {
                var square = new uint[n];
                LIB_NTT.Convolve(f, f, square, p);
                if (exponent == 2) return square;
                var cube = new uint[n];
                LIB_NTT.Convolve(square, f, cube, p);
                return cube;
            }
            int shift = (int)(d * exponent);
            if (p != P && !CanUseLog(f[d], n - shift, p)) return BinaryPower(f, exponent, p);
            uint c = f[d], scale = Power(c, exponent, p);
            var unit = f;
            if (d != 0 || c != 1)
            {
                uint inv = LIB_NTT.Inv(c, p);
                unit = new uint[n - shift];
                LIB_NTT.Scale(unit, f.AsSpan(d, unit.Length), inv, p);
            }
            var g = UnitPower(unit, LIB_NTT.Norm(exponent, p), p, false);
            if (shift == 0 && scale == 1) return g;
            var output = shift == 0 ? g : new uint[n];
            LIB_NTT.Scale(output.AsSpan(shift), g, scale, p);
            return output;
        }

        // Keep the original Cipolla seed and exponent so that the choice of sign
        // (observable through every coefficient of Sqrt) stays compatible.
        static uint ScalarRoot(uint x)
        {
            if (x == 1) return 1;
            if (Power(x, (P - 1) / 2) != 1) return 0;
            var random = new Random(0);
            uint a, d;
            do
            {
                a = (uint)random.Next(2, (int)P);
                d = Sub(Mul(a, a), x);
                if (d == 0) return a;
            }
            while (Power(d, (P - 1) / 2) == 1);
            uint b = 1, u = 1, v = 0;
            for (uint k = (P + 1) / 2; k > 0; k >>= 1)
            {
                if ((k & 1) != 0)
                    (u, v) = (Add(Mul(a, u), Mul(d, Mul(b, v))), Add(Mul(b, u), Mul(a, v)));
                (a, b) = (Add(Mul(a, a), Mul(d, Mul(b, b))), Mul(2 * a, b));
            }
            return u;
        }

        internal static uint[] Sqrt(uint[] f)
        {
            int d = 0;
            while (d < f.Length && f[d] == 0) ++d;
            if (d == f.Length) return new uint[f.Length];
            if ((d & 1) != 0) return null;
            uint root = ScalarRoot(f[d]);
            if (root == 0) return null;
            if (d == 0 && f[0] == 1) return UnitPower(f, (P + 1) / 2, P, true);
            var unit = new uint[f.Length - d];
            uint inv = LIB_NTT.Inv(f[d]);
            LIB_NTT.Scale(unit, f.AsSpan(d), inv);
            var h = UnitPower(unit, (P + 1) / 2, P, true);
            var result = new uint[f.Length];
            LIB_NTT.Scale(result.AsSpan(d / 2, h.Length), h, root);
            return result;
        }

        internal static void OddWeights(Span<uint> w)
        {
            uint step = Power(3, P - 1 - (P - 1) / (2 * (uint)w.Length));
            w[0] = (P + 1) / 2;
            for (int i = 1; i < w.Length; ++i) w[i] = Mul(w[i - 1], step);
        }

        internal static uint BostanMori(long N, ReadOnlySpan<uint> numerator, ReadOnlySpan<uint> denominator, uint p = P)
        {
            if (N < 0) throw new ArgumentOutOfRangeException(nameof(N));
            if (denominator.IsEmpty || denominator[0] == 0) throw new ArithmeticException("Missing denominator constant.");
            int limit = N >= int.MaxValue ? int.MaxValue : (int)N + 1;
            var u = LIB_NTT.Trim(numerator[..Math.Min(limit, numerator.Length)]);
            var v = LIB_NTT.Trim(denominator[..Math.Min(limit, denominator.Length)]);
            if (u.IsEmpty) return 0;
            if (v.Length == 1) return N >= u.Length ? 0 : Mul(u[(int)N], LIB_NTT.Inv(v[0], p), p);
            int h = LIB_NTT.Size(Math.Max(u.Length, v.Length)), n = 2 * h;
            bool blocks = p == P && n >= 128 && n <= 1 << 23 && LIB_NTT.Blocks(n);
            var rented = Pool.Rent(n * (blocks ? 2 : 4));
            try
            {
                var a = rented.AsSpan(0, n);
                var b = rented.AsSpan(n, n);
                if (blocks)
                {
                    Pad(u, a[..h]); Pad(v, b[..h]);
                    int k = (int)LIB_NTT.Halve(a, b, N);
                    var answer = a.Slice(h, k + 1);
                    DivideTo(a[..(k + 1)], b[..(k + 1)], answer, P, false);
                    return answer[k];
                }
                var t = rented.AsSpan(2 * n, n);
                var w = rented.AsSpan(3 * n, n);
                Pad(u, a); Pad(v, b);
                if (p == P && h > 32 && n <= 1 << 23)
                {
                    OddWeights(w[..h]);
                    while (N >= h / 2)
                    {
                        LIB_NTT.ForwardHalf(ref a, ref t);
                        LIB_NTT.ForwardHalf(ref b, ref t);
                        LIB_NTT.Fold(a, b, (N & 1) == 0 ? default : w[..h], true);
                        var x = a[..h]; var y = b[..h]; var tmp = t[..h];
                        LIB_NTT.ntt4(ref x, ref tmp, true);
                        LIB_NTT.ntt4(ref y, ref tmp, true);
                        if (x != a[..h]) { var old = a; a = t; t = b; b = old; }
                        N >>= 1;
                        if (N < h / 2) break;
                        a[h..].Clear(); b[h..].Clear();
                    }
                    // Once the requested prefix is short, one division costs
                    // less than continuing with full-sized transforms per bit.
                    int len = (int)N + 1;
                    DivideTo(a[..len], b[..len], t[..len], P, false);
                    return t[len - 1];
                }
                else
                {
                    for (; N != 0; N >>= 1)
                    {
                        for (int i = 0; i < h; ++i) t[i] = (i & 1) == 0 ? b[i] : Sub(0, b[i], p);
                        LIB_NTT.Convolve(a[..h], t[..h], w, p);
                        for (int i = 0; i < h; ++i) a[i] = w[2 * i + (int)(N & 1)];
                        LIB_NTT.Convolve(b[..h], t[..h], w, p);
                        for (int i = 0; i < h; ++i) b[i] = w[2 * i];
                    }
                }
                return Mul(a[0], LIB_NTT.Inv(b[0], p), p);
            }
            finally { Pool.Return(rented); }
        }

        sealed class Factorials
        {
            public readonly uint[] Fact, Inverse;
            public Factorials(int n)
            {
                Fact = new uint[n]; Inverse = new uint[n];
                Fact[0] = 1;
                for (int i = 1; i < n; ++i) Fact[i] = Mul(Fact[i - 1], (uint)i);
                Inverse[n - 1] = LIB_NTT.Inv(Fact[n - 1]);
                for (int i = n - 1; i > 0; --i) Inverse[i - 1] = Mul(Inverse[i], (uint)i);
            }
        }
        static volatile Factorials factorials;

        internal static uint[] Taylor(uint[] f, uint c)
        {
            int n = f.Length;
            if (c == 0 || n == 1) return (uint[])f.Clone();
            var tables = factorials;
            if (tables == null || tables.Fact.Length < n)
            {
                tables = new Factorials(LIB_NTT.Size(n));
                if (n <= 1 << 20) factorials = tables;
            }
            var fact = tables.Fact; var inv = tables.Inverse;
            var work = Pool.Rent(2 * n);
            try
            {
                var a = work.AsSpan(0, n);
                var b = work.AsSpan(n, n);
                f.CopyTo(a);
                LIB_NTT.Pointwise(a, fact.AsSpan(0, n));
                a.Reverse();
                if (c == 1) inv.AsSpan(0, n).CopyTo(b);
                else
                {
                    uint power = 1;
                    for (int i = 0; i < n; ++i)
                    {
                        b[i] = Mul(power, inv[i]);
                        power = Mul(power, c);
                    }
                }
                var result = new uint[n];
                LIB_NTT.Convolve(a, b, result);
                Array.Reverse(result);
                LIB_NTT.Pointwise(result, inv.AsSpan(0, n));
                return result;
            }
            finally { Pool.Return(work); }
        }
    }
    ////end
}
