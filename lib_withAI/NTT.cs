using System;
using System.Collections.Generic;
using System.Runtime.CompilerServices;

namespace LibraryWithAI
{
    ////start
    class LIB_NTT
    {
        internal interface IPrime
        {
            static abstract uint Mod { get; }
            static abstract uint Root { get; }
            static abstract uint Imag { get; }
            static abstract byte Shift { get; }
            static abstract int MaxLog { get; }
        }

        // Value types give the JIT a separate, constant-folded kernel per prime.
        readonly struct P1 : IPrime
        {
            public static uint Mod => 167772161;
            public static uint Root => 3;
            public static uint Imag => 65249968;
            public static byte Shift => 27;
            public static int MaxLog => 24;
        }
        readonly struct P2 : IPrime
        {
            public static uint Mod => 469762049;
            public static uint Root => 3;
            public static uint Imag => 450151958;
            public static byte Shift => 28;
            public static int MaxLog => 24;
        }
        readonly struct P3 : IPrime
        {
            public static uint Mod => 754974721;
            public static uint Root => 11;
            public static uint Imag => 323860177;
            public static byte Shift => 29;
            public static int MaxLog => 24;
        }
        readonly struct P4 : IPrime
        {
            public static uint Mod => 998244353;
            public static uint Root => 3;
            public static uint Imag => 911660635;
            public static byte Shift => 29;
            public static int MaxLog => 23;
        }

        internal const uint Mod = 998244353;
        const uint M1 = 167772161, M2 = 469762049, M3 = 754974721;
        const ulong M12 = (ulong)M1 * M2;
        static readonly uint Inv1 = Inv(M1, M2), Inv12 = Inv((uint)(M12 % M3), M3);
        static System.Buffers.ArrayPool<uint> Pool => System.Buffers.ArrayPool<uint>.Shared;

        /// <summary>Natural-order NTT. Normalized input, disjoint equal-sized spans.
        /// The output is in a. The spans swap iff log2(n) is odd.</summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public static void ntt4(ref Span<uint> a, ref Span<uint> buffer, bool rev = false)
            => NttInternal.Transform<P4>.Run(ref a, ref buffer, rev);

        public static void NTT998244353(ref Span<uint> ary, ref Span<uint> buf, bool isInverse = false)
            => ntt4(ref ary, ref buf, isInverse);

        internal static void Scale(Span<uint> dst, ReadOnlySpan<uint> src, uint w, uint p = Mod, bool add = false)
            => NttInternal.Transform<P4>.Scale(dst, src, w, p, add);

        internal static void Combine(Span<uint> dst, ReadOnlySpan<uint> src, bool subtract, uint p = Mod)
            => NttInternal.Transform<P4>.Combine(dst, src, subtract, p);

        internal static void Read(ReadOnlySpan<long> a, Span<uint> dst, uint p = Mod)
            => NttInternal.Transform<P4>.Read(a, dst, p);

        internal static void Derivative(ReadOnlySpan<uint> src, Span<uint> dst)
            => NttInternal.Transform<P4>.Derivative(src, dst);

        internal static void Pointwise(Span<uint> a, ReadOnlySpan<uint> b)
            => NttInternal.Transform<P4>.Pointwise(a, a, b);

        internal static void Pointwise(Span<uint> dst, ReadOnlySpan<uint> a, ReadOnlySpan<uint> b)
            => NttInternal.Transform<P4>.Pointwise(dst, a, b);

        internal static void Fold(Span<uint> a, Span<uint> b, ReadOnlySpan<uint> odd, bool update)
            => NttInternal.Transform<P4>.Fold(a, b, odd, update);

        internal static void ForwardHalf(ref Span<uint> a, ref Span<uint> tmp)
            => NttInternal.Transform<P4>.Run(ref a, ref tmp, false, true);

        internal static int Size(int n)
        {
            if (n <= 1) return 1;
            if (n > 1 << 24) throw new ArgumentOutOfRangeException(nameof(n));
            return (int)System.Numerics.BitOperations.RoundUpToPowerOf2((uint)n);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        internal static uint Norm(long x, uint p = Mod)
        {
            if (unchecked((ulong)x) < p) return (uint)x;
            long r = p == Mod ? x % Mod : x % p;
            return (uint)(r < 0 ? r + p : r);
        }

        internal static uint Inv(uint x, uint mod = Mod)
        {
            long a = x, b = mod, u = 1, v = 0;
            while (b != 0)
            {
                long q = a / b;
                (a, b) = (b, a - b * q);
                (u, v) = (v, u - v * q);
            }
            if (a != 1) throw new ArithmeticException("Non-invertible coefficient.");
            return (uint)(u < 0 ? u + mod : u);
        }

        // With the half-input kernel the first pass reads only [0,n/2).
        // Small and scalar transforms still need the entire zero padding.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void PadProduct(Span<uint> dst, int used)
        {
            int end = dst.Length;
            if (System.Runtime.Intrinsics.X86.Avx2.IsSupported && end >= 32 && used <= end / 2)
                end /= 2;
            dst[used..end].Clear();
        }

        static void Fill<T>(ReadOnlySpan<uint> a, Span<uint> dst) where T : struct, IPrime
        {
            if (typeof(T) == typeof(P4)) a.CopyTo(dst);
            else for (int i = 0; i < a.Length; ++i) dst[i] = a[i] % T.Mod;
            PadProduct(dst, a.Length);
        }

        // Convolution spectra are private: AVX2 uses blocks of eight coefficients
        // modulo X^8-w, while ntt4 always exposes individual evaluations.
        internal static long Halve(Span<uint> p, Span<uint> q, long index)
            => NttInternal.Transform<P4>.Halve(p, q, index);

        internal static void Project(Span<uint> p, Span<uint> q) => NttInternal.Transform<P4>.Project(p, q);

        internal enum Part { Full, Lower, Upper }
        internal static bool Blocks(int n) => System.Runtime.Intrinsics.X86.Avx2.IsSupported && n >= 32;

        internal static void Prepare(ref Span<uint> x, ref Span<uint> tmp, Part input = Part.Full)
        {
            if (Blocks(x.Length))
                NttInternal.Transform<P4>.Leaves(x, false, input);
            else
            {
                if (input == Part.Lower) x[(x.Length / 2)..].Clear();
                if (input == Part.Upper) x[..(x.Length / 2)].Clear();
                ntt4(ref x, ref tmp);
            }
        }

        static void MultiplySpectrum(Span<uint> x, ReadOnlySpan<uint> y)
        {
            if (Blocks(x.Length)) NttInternal.Transform<P4>.Products(x, y);
            else Pointwise(x, y);
        }

        // Consumes the first multiplicand. All summands carry the same scale.
        internal static void MultiplyAdd(Span<uint> sum, Span<uint> x, ReadOnlySpan<uint> y)
        {
            if (Blocks(x.Length))
            {
                NttInternal.Transform<P4>.Products(x, y);
                NttInternal.Transform<P4>.AddLazy(sum, x);
            }
            else NttInternal.Transform<P4>.MultiplyAdd(sum, x, y);
        }

        internal static void RecoverProduct(ref Span<uint> x, ref Span<uint> tmp, Part output)
        {
            if (Blocks(x.Length)) NttInternal.Transform<P4>.Leaves(x, true, output);
            else ntt4(ref x, ref tmp, true);
        }

        internal static void Recover(ref Span<uint> x, ReadOnlySpan<uint> y, ref Span<uint> tmp, Part output = Part.Full)
        {
            MultiplySpectrum(x, y);
            RecoverProduct(ref x, ref tmp, output);
        }

        static void Product<T>(ref Span<uint> x, ref Span<uint> y, ref Span<uint> tmp, bool square, int na, int nb)
            where T : struct, IPrime
        {
            if (Blocks(x.Length))
            {
                NttInternal.Transform<T>.Convolution(x, y, square, na, nb);
                return;
            }
            NttInternal.Transform<T>.Run(ref x, ref tmp, false, na <= x.Length / 2);
            if (!square) NttInternal.Transform<T>.Run(ref y, ref tmp, false, nb <= y.Length / 2);
            NttInternal.Transform<T>.Pointwise(x, x, square ? x : y);
            NttInternal.Transform<T>.Run(ref x, ref tmp, true);
        }

        static void PrimeProduct<T>(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> dst,
            int n, int offset, bool square) where T : struct, IPrime
        {
            int count = (square ? 1 : 2) + (Blocks(n) ? 0 : 1);
            var buf = Pool.Rent(n * count);
            try
            {
                var x = buf.AsSpan(0, n);
                var y = buf.AsSpan(square ? 0 : n, n);
                var tmp = Blocks(n) ? default : buf.AsSpan(square ? n : 2 * n, n);
                Fill<T>(a, x);
                if (!square) Fill<T>(b, y);
                Product<T>(ref x, ref y, ref tmp, square, a.Length, b.Length);
                x.Slice(offset, dst.Length).CopyTo(dst);
            }
            finally { Pool.Return(buf); }
        }

        // Garner digits c = low + M1*M2*high, 0 <= c < M1*M2*M3.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static ulong Digits(uint x, uint y, uint z, out uint high)
        {
            ulong low = x + (ulong)M1 * ((ulong)(y + M2 - x) * Inv1 % M2);
            high = (uint)((z + M3 - low % M3) * Inv12 % M3);
            return low;
        }

        // If the coefficient bound fits in one or two primes, avoid the
        // remaining transforms. Divide the bound first to cover Int64.MinValue.
        const ulong M23 = (ulong)M2 * M3;
        static readonly uint Inv2 = Inv(M2, M3);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static ulong Reconstruct(uint x, uint y)
            => x + (ulong)M2 * ((ulong)(y + M3 - x) * Inv2 % M3);

        static ulong AbsMax(long[] a)
        {
            ulong m = 0;
            foreach (long x in a) m = Math.Max(m, unchecked((ulong)(x < 0 ? -x : x)));
            return m;
        }

        static void SignedProduct(long[] a, long[] b, long[] result, int terms)
        {
            ulong ma = AbsMax(a);
            UInt128 bound = (UInt128)ma * (a == b ? ma : AbsMax(b));
            if (bound > M23 / 2 / (uint)terms)
            {
                Accumulate(a, b, result, 0, 1);
                return;
            }
            int n = result.Length;
            bool single = bound <= M3 / 2 / (uint)terms;
            var buf = Pool.Rent(single ? n : 2 * n);
            try
            {
                var x = buf.AsSpan(0, n);
                SignedPrime<P3>(a, b, x);
                if (single)
                {
                    for (int i = 0; i < n; ++i)
                        result[i] = x[i] > M3 / 2 ? (long)x[i] - M3 : x[i];
                    return;
                }
                var y = buf.AsSpan(n, n);
                SignedPrime<P2>(a, b, y);
                for (int i = 0; i < n; ++i)
                {
                    long r = (long)Reconstruct(y[i], x[i]);
                    result[i] = r > (long)M23 / 2 ? r - (long)M23 : r;
                }
            }
            finally { Pool.Return(buf); }
        }

        static void CrtProduct(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> dst,
            uint mod, int n, int offset, bool square)
        {
            int len = dst.Length;
            ulong max = NttInternal.Transform<P4>.Maximum(a);
            ulong bound = max * (square ? max : NttInternal.Transform<P4>.Maximum(b));
            if (bound <= (M3 - 1) / (uint)a.Length)
            {
                PrimeProduct<P3>(a, b, dst, n, offset, square);
                if ((ulong)(mod - 1) / (uint)a.Length < bound)
                    for (int i = 0; i < len; ++i) dst[i] %= mod;
                return;
            }
            bool two = bound <= (M23 - 1) / (uint)a.Length;
            var buf = Pool.Rent(two ? len : 2 * len);
            try
            {
                var v = buf.AsSpan(0, len);
                if (two)
                {
                    PrimeProduct<P2>(a, b, v, n, offset, square);
                    PrimeProduct<P3>(a, b, dst, n, offset, square);
                    for (int i = 0; i < len; ++i) dst[i] = (uint)(Reconstruct(v[i], dst[i]) % mod);
                    return;
                }
                var w = buf.AsSpan(len, len);
                PrimeProduct<P1>(a, b, v, n, offset, square);
                PrimeProduct<P2>(a, b, w, n, offset, square);
                PrimeProduct<P3>(a, b, dst, n, offset, square);
                ulong m = M12 % mod;
                for (int i = 0; i < len; ++i)
                {
                    ulong low = Digits(v[i], w[i], dst[i], out uint high);
                    dst[i] = (uint)((low + m * high) % mod);
                }
            }
            finally { Pool.Return(buf); }
        }

        internal static ReadOnlySpan<uint> Trim(ReadOnlySpan<uint> x)
        {
            int n = x.Length;
            while (n > 0 && x[n - 1] == 0) --n;
            return x[..n];
        }

        // Write a prefix of a*b. No aliasing with dst. A middle product may wrap
        // only below offset; this allows using a transform of length offset+count.
        internal static void Convolve(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> dst,
            uint mod = Mod, int offset = 0)
        {
            if (dst.IsEmpty) return;
            int end = offset + dst.Length;
            a = Trim(a[..Math.Min(a.Length, end)]);
            b = Trim(b[..Math.Min(b.Length, end)]);
            if (a.Length > b.Length) { var t = a; a = b; b = t; }
            int full = a.Length + b.Length - 1;
            if (a.IsEmpty || full <= offset) { dst.Clear(); return; }
            if (full < end) { dst[(full - offset)..].Clear(); dst = dst[..(full - offset)]; }
            int n = Size(Math.Max(offset + dst.Length, full - offset));
            if (mod == Mod && a.Length <= 32 && dst.Length >= 256 && System.Runtime.Intrinsics.X86.Avx2.IsSupported)
            {
                NttInternal.Transform<P4>.ShortProduct(a, b, dst, offset);
                return;
            }
            if (mod == Mod && Unbalanced(a.Length, b.Length))
            {
                OverlapSave(a, b, dst, offset);
                return;
            }
            if (a.Length <= (mod == Mod ? 24 : 48) || (long)a.Length * b.Length <= 2048)
            {
                Schoolbook(a, b, dst, mod, offset);
                return;
            }
            if (offset == 0 && Wrap(n, full, b.Length) && mod <= int.MaxValue)
                ShortTail(a, b, dst, mod, n / 2);
            else Cyclic(a, b, dst, mod, n, offset);
        }

        static bool Unbalanced(int shorter, int longer)
            => shorter > 12 && longer >= 512 && shorter <= longer / 4 && Size(shorter) <= longer / 4;

        // Overlap-save: transform the short polynomial once. Only the first
        // a.Length-1 coefficients of each cyclic product can contain wraparound.
        static void OverlapSave(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> dst, int offset)
        {
            int n = Size(a.Length) * (a.Length <= 128 ? 8 : 4);
            int skip = a.Length - 1, step = n - skip;
            var buffer = Pool.Rent((Blocks(n) ? 2 : 3) * n);
            try
            {
                var x = buffer.AsSpan(0, n);
                var y = buffer.AsSpan(n, n);
                var t = Blocks(n) ? default : buffer.AsSpan(2 * n, n);
                Fill<P4>(a, x);
                Prepare(ref x, ref t, Part.Lower);
                for (int i = 0; i < dst.Length; i += step)
                {
                    int start = offset + i - skip, end = Math.Min(b.Length, start + n);
                    int lo = Math.Max(start, 0);
                    if (lo != start) y[..(-start)].Clear();
                    b[lo..end].CopyTo(y[(lo - start)..]);
                    y[(end - start)..].Clear();
                    Prepare(ref y, ref t);
                    Recover(ref y, x, ref t);
                    y.Slice(skip, Math.Min(step, dst.Length - i)).CopyTo(dst[i..]);
                }
            }
            finally { Pool.Return(buffer); }
        }

        // For products just beyond a power of two, compute a cyclic product
        // and undo the wrap with a short product of the reversed high tails.
        static bool Wrap(int n, int length, int longest)
            => n >= 256 && longest <= n / 2 && length - n / 2 <= n / 16;

        static void ShortTail(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> dst, uint mod, int n)
        {
            int r = a.Length + b.Length - 1 - n;
            int take = Math.Min(n, dst.Length);
            Cyclic(a, b, dst[..take], mod, n, 0);
            var pool = Pool.Rent(3 * r);
            try
            {
                var x = pool.AsSpan(0, r);
                var y = pool.AsSpan(r, r);
                var z = pool.AsSpan(2 * r, r);
                a[^r..].CopyTo(x);
                x.Reverse();
                if (a == b) y = x;
                else { b[^r..].CopyTo(y); y.Reverse(); }
                Convolve(x, y, z, mod);
                z.Reverse();
                for (int i = 0; i < Math.Min(take, r); ++i)
                    dst[i] = unchecked(dst[i] - z[i] + (dst[i] < z[i] ? mod : 0));
                if (dst.Length > n) z[..(dst.Length - n)].CopyTo(dst[n..]);
            }
            finally { Pool.Return(pool); }
        }

        static void Cyclic(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> dst, uint mod, int n, int offset)
        {
            bool square = a == b;
            if (mod == Mod && n <= 1 << 23) PrimeProduct<P4>(a, b, dst, n, offset, square);
            else if (mod == M1) PrimeProduct<P1>(a, b, dst, n, offset, square);
            else if (mod == M2) PrimeProduct<P2>(a, b, dst, n, offset, square);
            else if (mod == M3) PrimeProduct<P3>(a, b, dst, n, offset, square);
            else if ((UInt128)(mod - 1) * (mod - 1) * (uint)a.Length < (UInt128)M12 * M3)
                CrtProduct(a, b, dst, mod, n, offset, square);
            else
            {
                // Very large uint moduli may exceed the CRT range. Split the short
                // operand into blocks so each reconstructed coefficient is exact.
                int block = (int)(((UInt128)M12 * M3 - 1) / (mod - 1) / (mod - 1));
                var part = Pool.Rent(dst.Length);
                dst.Clear();
                try
                {
                    for (int i = 0; i < a.Length; i += block)
                    {
                        int start = Math.Max(0, i - offset);
                        var z = part.AsSpan(0, dst.Length - start);
                        Convolve(a.Slice(i, Math.Min(block, a.Length - i)), b, z, mod, offset + start - i);
                        for (int j = 0; j < z.Length; ++j)
                            dst[j + start] = (uint)(((ulong)dst[j + start] + z[j]) % mod);
                    }
                }
                finally { Pool.Return(part); }
            }
        }

        internal static uint Dot(ReadOnlySpan<uint> x, ReadOnlySpan<uint> y, uint p)
        {
            if (p == Mod) return NttInternal.Transform<P4>.Dot(x, y);
            ulong s = 0;
            for (int j = 0; j < x.Length; ++j) s = (s + (ulong)x[j] * y[^(j + 1)]) % p;
            return (uint)s;
        }

        static void Schoolbook(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> dst, uint p, int offset)
        {
            if (p == Mod && dst.Length >= 64 && System.Runtime.Intrinsics.X86.Avx2.IsSupported)
            {
                dst.Clear();
                for (int i = 0; i < a.Length; ++i)
                {
                    int start = Math.Max(0, offset - i);
                    int end = Math.Min(b.Length, offset + dst.Length - i);
                    if (end > start && a[i] != 0)
                        Scale(dst.Slice(i + start - offset, end - start), b[start..end], a[i], Mod, true);
                }
            }
            else if (p == Mod)
            {
                for (int k = 0; k < dst.Length; ++k)
                {
                    int d = offset + k, end = Math.Min(d + 1, a.Length);
                    ulong s = 0;
                    for (int j = Math.Max(0, d + 1 - b.Length); j < end;)
                    {
                        int stop = Math.Min(j + 18, end);
                        for (; j < stop; ++j) s += (ulong)a[j] * b[d - j];
                        s %= Mod;
                    }
                    dst[k] = (uint)s;
                }
            }
            else
            {
                dst.Clear();
                for (int i = 0; i < a.Length; ++i)
                {
                    ulong x = a[i];
                    if (x == 0) continue;
                    int end = Math.Min(b.Length, offset + dst.Length - i);
                    for (int j = Math.Max(0, offset - i); j < end; ++j)
                    {
                        int k = i + j - offset;
                        dst[k] = (uint)((dst[k] + x * b[j]) % p);
                    }
                }
            }
        }

        public static long[] Multiply(Span<long> a, Span<long> b) => MultiplyMod(a, b, Mod);

        public static long[] Multiply(long[] a, long[] b, long mod)
        {
            if (mod < 1) throw new ArgumentOutOfRangeException(nameof(mod));
            if (mod <= uint.MaxValue) return MultiplyMod(a, b, (uint)mod);
            return Wide(a, b, mod);
        }

        static long[] MultiplyMod(ReadOnlySpan<long> a, ReadOnlySpan<long> b, uint p)
        {
            if (a.IsEmpty || b.IsEmpty) return Array.Empty<long>();
            int length = a.Length + b.Length - 1;
            if (p == 1) return new long[length];
            // A nonzero count on prefixes is a lower bound. Once it rules out
            // the sparse algorithm, avoid another pass over the dense inputs.
            int na = Math.Min(a.Length, 8192), nb = Math.Min(b.Length, 8192);
            int ca = NttInternal.Transform<P4>.Count(a[..na]);
            int cb = a == b ? ca : NttInternal.Transform<P4>.Count(b[..nb]);
            bool sparse = (long)ca * cb <= 3L * length;
            if (sparse)
            {
                ca += NttInternal.Transform<P4>.Count(a[na..]);
                if (ca == 0) return new long[length];
                cb = a == b ? ca : cb + NttInternal.Transform<P4>.Count(b[nb..]);
                if (cb == 0) return new long[length];
                sparse = (long)ca * cb <= 3L * length && Math.Min(ca, cb) < Math.Min(a.Length, b.Length);
            }
            var result = sparse ? new long[length] : GC.AllocateUninitializedArray<long>(length);
            if (sparse)
            {
                if (ca > cb) { var t = a; a = b; b = t; (ca, cb) = (cb, ca); }
                var terms = new (int k, uint v)[ca];
                for (int i = 0, j = 0; i < a.Length; ++i)
                    if (a[i] != 0) terms[j++] = (i, Norm(a[i], p));
                for (int j = 0; j < b.Length; ++j)
                {
                    if (b[j] == 0) continue;
                    ulong v = Norm(b[j], p);
                    foreach (var term in terms)
                    {
                        int k = j + term.k;
                        result[k] = (long)(((ulong)result[k] + v * term.v) % p);
                    }
                }
                return result;
            }

            int n = Size(length);
            bool square = a == b;
            if (p == Mod && Math.Min(a.Length, b.Length) > 24 && (long)a.Length * b.Length > 2048
                && n <= 1 << 23 && !Wrap(n, length, Math.Max(a.Length, b.Length))
                && !Unbalanced(Math.Min(a.Length, b.Length), Math.Max(a.Length, b.Length)))
            {
                bool blocks = Blocks(n);
                var buf = Pool.Rent((square || blocks ? 1 : 2) * n);
                try
                {
                    var x = buf.AsSpan(0, n);
                    // The result has room for the second operand, or for the
                    // scratch space used by a conventional transform.
                    var tmp = System.Runtime.InteropServices.MemoryMarshal.Cast<long, uint>(result.AsSpan())[..n];
                    var y = square ? x : blocks ? tmp : buf.AsSpan(n, n);
                    Read(a, x, p);
                    PadProduct(x, a.Length);
                    if (!square)
                    {
                        Read(b, y, p);
                        PadProduct(y, b.Length);
                    }
                    if (blocks) NttInternal.Transform<P4>.Convolution(x, y, square, a.Length, b.Length, result);
                    else
                    {
                        Product<P4>(ref x, ref y, ref tmp, square, a.Length, b.Length);
                        NttInternal.Transform<P4>.Write(x, result);
                    }
                }
                finally { Pool.Return(buf); }
            }
            else
            {
                var buf = Pool.Rent(length + 1);
                try
                {
                    var x = buf.AsSpan(0, a.Length);
                    var y = buf.AsSpan(square ? 0 : a.Length, b.Length);
                    Read(a, x, p);
                    if (!square) Read(b, y, p);
                    // Use the low half of the answer allocation as temporary uint storage.
                    var z = System.Runtime.InteropServices.MemoryMarshal.Cast<long, uint>(result.AsSpan())[..length];
                    Convolve(x, y, z, p);
                    NttInternal.Transform<P4>.Write(z, result);
                }
                finally { Pool.Return(buf); }
            }
            return result;
        }

        static void SignedPrime<T>(long[] a, long[] b, Span<uint> dst) where T : struct, IPrime
        {
            int n = Size(dst.Length);
            bool square = ReferenceEquals(a, b);
            int count = (square ? 1 : 2) + (Blocks(n) ? 0 : 1);
            var buf = Pool.Rent(n * count);
            try
            {
                var x = buf.AsSpan(0, n);
                var y = buf.AsSpan(square ? 0 : n, n);
                var tmp = Blocks(n) ? default : buf.AsSpan(square ? n : 2 * n, n);
                for (int i = 0; i < a.Length; ++i) x[i] = Norm(a[i], T.Mod);
                PadProduct(x, a.Length);
                if (!square)
                {
                    for (int i = 0; i < b.Length; ++i) y[i] = Norm(b[i], T.Mod);
                    PadProduct(y, b.Length);
                }
                Product<T>(ref x, ref y, ref tmp, square, a.Length, b.Length);
                x[..dst.Length].CopyTo(dst);
            }
            finally { Pool.Return(buf); }
        }

        // mod == 0 means signed convolution, with every answer fitting in Int64.
        static void Accumulate(long[] a, long[] b, long[] result, ulong mod, ulong weight)
        {
            int n = result.Length;
            var buf = Pool.Rent(3 * n);
            try
            {
                var x = buf.AsSpan(0, n);
                var y = buf.AsSpan(n, n);
                var z = buf.AsSpan(n * 2, n);
                SignedPrime<P1>(a, b, x);
                SignedPrime<P2>(a, b, y);
                SignedPrime<P3>(a, b, z);
                for (int i = 0; i < n; ++i)
                {
                    ulong low = Digits(x[i], y[i], z[i], out uint high);
                    if (mod == 0)
                    {
                        long q = high > M3 / 2 ? (long)high - M3 : high;
                        result[i] = unchecked((long)low + (long)M12 * q);
                    }
                    else
                    {
                        UInt128 r = (low + (UInt128)M12 * high) % mod;
                        result[i] = (long)((r * weight + (ulong)result[i]) % mod);
                    }
                }
            }
            finally { Pool.Return(buf); }
        }

        public static long[] MultiplyLong(long[] a, long[] b)
        {
            if (a.Length == 0 || b.Length == 0) return Array.Empty<long>();
            var result = new long[a.Length + b.Length - 1];
            int ca = NttInternal.Transform<P4>.Count(a);
            int cb = a == b ? ca : NttInternal.Transform<P4>.Count(b);
            if (ca == 0 || cb == 0) return result;
            if (ca > cb) { (a, b) = (b, a); (ca, cb) = (cb, ca); }
            if ((long)ca * cb <= 3L * result.Length && ca < a.Length)
            {
                var terms = new (int k, long v)[ca];
                for (int i = 0, j = 0; i < a.Length; ++i)
                    if (a[i] != 0) terms[j++] = (i, a[i]);
                for (int j = 0; j < b.Length; ++j)
                    if (b[j] != 0)
                        foreach (var term in terms)
                            result[j + term.k] = unchecked(result[j + term.k] + term.v * b[j]);
            }
            else if (ca <= 48)
            {
                for (int i = 0; i < a.Length; ++i)
                    if (a[i] != 0)
                        for (int j = 0; j < b.Length; ++j)
                            result[i + j] = unchecked(result[i + j] + a[i] * b[j]);
            }
            else SignedProduct(a, b, result, ca);
            return result;
        }

        // Split large residues into base 2^30 limbs so that every partial product
        // is below M1*M2*M3 even for the largest supported transform.
        static long[] Wide(long[] a, long[] b, long mod)
        {
            if (a.Length == 0 || b.Length == 0) return Array.Empty<long>();
            var result = new long[a.Length + b.Length - 1];
            const long radix = 1L << 30;
            long[][] Split(long[] input)
            {
                var parts = new long[3][];
                for (int i = 0; i < input.Length; ++i)
                {
                    long v = input[i] % mod;
                    if (v < 0) v += mod;
                    for (int j = 0; v != 0; v >>= 30, ++j)
                        (parts[j] ??= new long[input.Length])[i] = v & (radix - 1);
                }
                return parts;
            }
            var x = Split(a);
            var y = Split(b);
            ulong weight = 1;
            for (int k = 0; k <= 4; ++k)
            {
                for (int i = Math.Max(k - 2, 0); i <= Math.Min(k, 2); ++i)
                    if (x[i] != null && y[k - i] != null)
                        Accumulate(x[i], y[k - i], result, (ulong)mod, weight);
                weight = (ulong)(((UInt128)weight << 30) % (ulong)mod);
            }
            return result;
        }

        public class RelaxedConvolutionImpl
        {
            readonly uint[] a, b, c;
            readonly uint[][] prefixes = new uint[24][];
            int q;

            public RelaxedConvolutionImpl(long N)
            {
                if (N < 0 || N >= 1 << 23) throw new ArgumentOutOfRangeException(nameof(N));
                a = new uint[N + 1]; b = new uint[N + 1]; c = new uint[N + 1];
            }

            public long Get(long x, long y)
            {
                a[q] = Norm(x); b[q] = Norm(y);
                uint answer = (uint)((c[q] + (ulong)a[q] * b[0] + (q == 0 ? 0 : (ulong)b[q] * a[0])) % Mod);
                if (++q == c.Length) return answer;
                int d = q & -q, count = Math.Min(d, c.Length - q);
                if (d <= 16 || count == 1)
                {
                    for (int i = 0; i < d; ++i)
                    {
                        int first = q - d + i;
                        int stop = Math.Min(count, (q == d ? 0 : d) + i);
                        for (int j = 0; j < stop; ++j)
                        {
                            int second = d + j - i;
                            ulong v = (ulong)a[first] * b[second];
                            if (q != d) v += (ulong)b[first] * a[second];
                            c[q + j] = (uint)((c[q + j] + v) % Mod);
                        }
                    }
                    return answer;
                }

                int n = 2 * d;
                var buf = Pool.Rent((Blocks(n) ? 2 : 3) * n);
                try
                {
                    var f = buf.AsSpan(0, n);
                    var g = buf.AsSpan(n, n);
                    var tmp = Blocks(n) ? default : buf.AsSpan(2 * n, n);
                    if (q != d)
                    {
                        int log = System.Numerics.BitOperations.TrailingZeroCount((uint)d);
                        if (prefixes[log] == null)
                        {
                            a.AsSpan(0, n).CopyTo(f); b.AsSpan(0, n).CopyTo(g);
                            Prepare(ref f, ref tmp); Prepare(ref g, ref tmp);
                            var cache = new uint[2 * n];
                            f.CopyTo(cache); g.CopyTo(cache.AsSpan(n));
                            prefixes[log] = cache;
                        }
                    }
                    a.AsSpan(q - d, d).CopyTo(f);
                    b.AsSpan(q - d, d).CopyTo(g);
                    Prepare(ref f, ref tmp, Part.Lower);
                    Prepare(ref g, ref tmp, Part.Lower);
                    if (q == d) MultiplySpectrum(f, g);
                    else
                    {
                        var cache = prefixes[System.Numerics.BitOperations.TrailingZeroCount((uint)d)];
                        MultiplySpectrum(f, cache.AsSpan(n));
                        MultiplyAdd(f, g, cache.AsSpan(0, n));
                    }
                    RecoverProduct(ref f, ref tmp, Part.Upper);
                    Combine(c.AsSpan(q, count), f.Slice(d, count), false);
                }
                finally { Pool.Return(buf); }
                return answer;
            }
        }

        public static RelaxedConvolutionImpl RelaxedConvolution(long N) => new RelaxedConvolutionImpl(N);
    }

    namespace NttInternal
    {
        using System.Runtime.Intrinsics;
        using System.Runtime.Intrinsics.X86;
        using Part = LIB_NTT.Part;
        using V = System.Runtime.Intrinsics.Vector256<uint>;
        using static System.Runtime.Intrinsics.X86.Avx2;

        internal static class Transform<T> where T : struct, LIB_NTT.IPrime
        {
            static uint P => T.Mod;
            static uint P2 => 2 * P;
            static uint I => T.Imag;
            static uint InverseI => P - I;
            const MethodImplOptions Inline = MethodImplOptions.AggressiveInlining;
            const MethodImplOptions Optimize = MethodImplOptions.AggressiveOptimization;

            static uint Pow(uint a, uint n)
            {
                uint x = 1;
                while (n != 0)
                {
                    if ((n & 1) != 0) x = Mul(x, a);
                    a = Mul(a, a);
                    n >>= 1;
                }
                return x;
            }

            [MethodImpl(Inline)]
            static uint Mul(uint x, uint y) => unchecked((uint)((ulong)x * y % P));
            [MethodImpl(Inline)]
            static uint Quotient(uint w) => unchecked((uint)(((ulong)w << 32) / P));

            readonly struct Factor
            {
                public readonly V W, Q;
                [MethodImpl(Inline)]
                public Factor(uint w)
                {
                    W = Vector256.Create(w);
                    Q = Vector256.Create(Quotient(w));
                }
                public Factor(V w)
                {
                    W = w;
                    Q = Vector256.Create(Quotient(w[0]), Quotient(w[1]), Quotient(w[2]), Quotient(w[3]),
                        Quotient(w[4]), Quotient(w[5]), Quotient(w[6]), Quotient(w[7]));
                }
                public Factor(V w, V q) { W = w; Q = q; }
            }

            // For w < P, rounding 2^(32+s)/P to nearest gives an error
            // strictly below one in the quotient. The signed remainder fits
            // in int (-P .. 2P), so a single comparison fixes the estimate.
            [MethodImpl(Inline)]
            static Factor VectorFactor(V w)
            {
                ulong numerator = 1UL << (32 + T.Shift);
                uint mu = (uint)((numerator + P / 2) / P);
                var k = Vector256.Create(mu);
                var a = Top(Multiply(w, k));
                var b = Top(Multiply(ShiftRightLogical(w.AsUInt64(), 32).AsUInt32(), k));
                V q = Blend(a, ShiftLeftLogical(b.AsUInt64(), 32).AsUInt32(), 0xaa);
                V rem = V.Zero - MultiplyLow(q, Vector256.Create(P));
                if ((ulong)mu * P > numerator)
                    q += ShiftRightArithmetic(rem.AsInt32(), 31).AsUInt32();
                else
                    q -= CompareGreaterThan(rem.AsInt32(), Vector256.Create((int)P - 1)).AsUInt32();
                return new Factor(w, q);
            }

            // Cache the first two stages, capping their size on very large inputs.
            // Large transforms split each exponent into tile offset + local index.
            sealed class Plan
            {
                public readonly uint Root, Step, Step16;
                public readonly Factor[] First, Second;
                public readonly int Tile;
                public Plan(int n, bool rev, bool expanded = false)
                {
                    uint e = (P - 1) / (uint)n;
                    Root = Pow(T.Root, rev ? P - 1 - e : e);
                    if (!Avx2.IsSupported) return;
                    if (n < 32)
                    {
                        uint r = n == 8 ? Root : Mul(Root, Root);
                        uint i = Mul(r, r);
                        First = new Factor[3];
                        First[0] = new Factor(Vector256.Create(1u, 1, 1, 1, 1, r, i, Mul(i, r)));
                        First[1] = new Factor(Vector256.Create(1u, 1, 1, i, 1, 1, 1, i));
                        First[2] = new Factor(Vector256.Create(1u, Root, r, Mul(r, Root),
                            i, Mul(i, Root), Mul(i, r), Mul(Mul(i, r), Root)));
                        return;
                    }
                    Tile = expanded ? n / 4 : Math.Min(n / 4, 2048);
                    Step = Pow(Root, (uint)Tile);
                    Step16 = Pow(Root, 16);
                    First = GC.AllocateUninitializedArray<Factor>(Tile / 8 * 3);
                    Second = GC.AllocateUninitializedArray<Factor>(First.Length);
                    Span<uint> seed = stackalloc uint[8];
                    uint power = 1;
                    for (int i = 0; i < 8; ++i)
                    {
                        seed[i] = power;
                        power = Mul(power, Root);
                    }
                    var next = new Factor(power);
                    V w = Load(ref seed[0]);
                    for (int i = 0; i < First.Length; i += 3)
                    {
                        V square = MultiplyMod(w, w);
                        First[i] = VectorFactor(w);
                        First[i + 1] = VectorFactor(square);
                        First[i + 2] = VectorFactor(MultiplyMod(square, w));
                        w = Canonical(Times(w, next));
                        // Stage two repeats each fourth root across a 128-bit half.
                        for (int j = i; j < i + 3; ++j)
                        {
                            ref var f = ref First[j];
                            Second[j] = new Factor(Shuffle(f.W, 0), Shuffle(f.Q, 0));
                        }
                    }
                }
            }

            // Start with at most 96 KiB per length/direction. Expand repeatedly
            // used mid-size transforms. All expanded plans together use < 6 MiB
            // per prime including both directions. Published tables are immutable.
            static readonly int[] Uses = new int[50];
            static readonly Plan[] Plans = new Plan[50];
            static Plan GetPlan(int log, bool rev)
            {
                int index = 2 * log + (rev ? 1 : 0);
                ref var slot = ref Plans[index];
                var plan = System.Threading.Volatile.Read(ref slot);
                if (plan == null)
                {
                    plan = new Plan(1 << log, rev);
                    System.Threading.Volatile.Write(ref slot, plan);
                }
                else if (Avx2.IsSupported && log >= 14 && log <= 17 && plan.Tile == 2048 &&
                         System.Threading.Interlocked.Increment(ref Uses[index]) == 3)
                {
                    plan = new Plan(1 << log, rev, true);
                    System.Threading.Volatile.Write(ref slot, plan);
                }
                return plan;
            }

            [MethodImpl(Inline)]
            static V Load(ref uint p, int i = 0) => Vector256.LoadUnsafe(ref Unsafe.Add(ref p, i));
            [MethodImpl(Inline)]
            static void Store(ref uint p, int i, V x) => x.StoreUnsafe(ref Unsafe.Add(ref p, i));
            [MethodImpl(Inline)]
            static V Reduce(V x) => Min(x, x - Vector256.Create(P2));
            [MethodImpl(Inline)]
            static V Canonical(V x) => Min(x, x - Vector256.Create(P));
            [MethodImpl(Inline)]
            static V Diff(V x, V y) => x + Vector256.Create(P2) - y;

            // Shoup product. q=floor(w*2^32/P), x < 4P < 2^32.
            // x*w - high32(x*q)*P is in [0, 2P), so only its low word is needed.
            [MethodImpl(Inline)]
            static V Product(V x, in Factor f)
            {
                V q = f.Q;
                var even = Multiply(x, q);
                var odd = Multiply(ShiftRightLogical(x.AsUInt64(), 32).AsUInt32(),
                                   ShiftRightLogical(q.AsUInt64(), 32).AsUInt32());
                var hi = Blend(ShiftRightLogical(even, 32).AsUInt32(), odd.AsUInt32(), 0xaa);
                return MultiplyLow(x, f.W) - MultiplyLow(hi, Vector256.Create(P));
            }

            [MethodImpl(Inline)]
            static V Top(Vector256<ulong> x) => (T.Shift == 29 ? ShiftRightLogical(x, 29) :
                T.Shift == 28 ? ShiftRightLogical(x, 28) : ShiftRightLogical(x, 27)).AsUInt32();

            // Variable-by-variable Barrett reduction. t=x*y < P^2, s=floor(log2 P).
            // floor((t >> s)*floor(2^(32+s)/P)/2^32) undershoots t/P by < 2.
            [MethodImpl(Inline)]
            static V MultiplyMod(V a, V b)
            {
                byte s = T.Shift;
                var mu = Vector256.Create(unchecked((uint)((1UL << (32 + s)) / P)));
                var lo = Multiply(a, b);
                var hi = Multiply(ShiftRightLogical(a.AsUInt64(), 32).AsUInt32(),
                                  ShiftRightLogical(b.AsUInt64(), 32).AsUInt32());
                var q0 = Multiply(Top(lo), mu);
                var q1 = Multiply(Top(hi), mu);
                var q = Blend(ShiftRightLogical(q0, 32).AsUInt32(), q1.AsUInt32(), 0xaa);
                var t = Blend(lo.AsUInt32(), ShiftLeftLogical(hi, 32).AsUInt32(), 0xaa);
                return Canonical(Reduce(t - MultiplyLow(q, Vector256.Create(P))));
            }

            [MethodImpl(Optimize)]
            internal static void Pointwise(Span<uint> dst, ReadOnlySpan<uint> a, ReadOnlySpan<uint> b)
            {
                if (a.Length != b.Length || a.Length != dst.Length) throw new ArgumentException();
                int i = 0;
                if (Avx2.IsSupported && a.Length >= 8)
                {
                    ref uint d = ref dst[0];
                    ref uint u = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(a);
                    ref uint v = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(b);
                    for (; i <= a.Length - 8; i += 8)
                        Store(ref d, i, MultiplyMod(Load(ref u, i), Load(ref v, i)));
                }
                for (; i < a.Length; ++i) dst[i] = Mul(a[i], b[i]);
            }

            [MethodImpl(Optimize)]
            internal static uint Maximum(ReadOnlySpan<uint> a)
            {
                uint max = 0;
                int i = 0;
                if (Avx2.IsSupported && a.Length >= 8)
                {
                    ref uint src = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(a);
                    V acc = V.Zero;
                    for (; i <= a.Length - 8; i += 8) acc = Max(acc, Load(ref src, i));
                    for (int j = 0; j < 8; ++j) max = Math.Max(max, acc[j]);
                }
                for (; i < a.Length; ++i) max = Math.Max(max, a[i]);
                return max;
            }

            // Count nonzero coefficients without a branch per term. Each zero
            // contributes -1 to its lane. The horizontal sum fits in a signed long.
            [MethodImpl(Optimize)]
            internal static int Count(ReadOnlySpan<long> a)
            {
                int i = 0, count = a.Length;
                if (Avx2.IsSupported && a.Length >= 4)
                {
                    ref long src = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(a);
                    var zeros = Vector256<long>.Zero;
                    for (; i <= a.Length - 4; i += 4)
                        zeros += CompareEqual(Vector256.LoadUnsafe(ref Unsafe.Add(ref src, i)), Vector256<long>.Zero);
                    count += (int)Vector256.Sum(zeros);
                }
                for (; i < a.Length; ++i) if (a[i] == 0) --count;
                return count;
            }

            [MethodImpl(Optimize)]
            internal static void Read(ReadOnlySpan<long> a, Span<uint> dst, uint p)
            {
                if (dst.Length < a.Length) throw new ArgumentException(nameof(dst));
                int i = 0;
                if (Avx2.IsSupported && a.Length >= 8)
                {
                    ref long src = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(a);
                    ref uint d = ref dst[0];
                    var max = Vector256.Create((ulong)p - 1);
                    for (; i <= a.Length - 8; i += 8)
                    {
                        var x = Vector256.LoadUnsafe(ref Unsafe.Add(ref src, i)).AsUInt64();
                        var y = Vector256.LoadUnsafe(ref Unsafe.Add(ref src, i + 4)).AsUInt64();
                        if (Vector256.GreaterThanAny(x, max) || Vector256.GreaterThanAny(y, max))
                        {
                            for (int j = i; j < i + 8; ++j) dst[j] = LIB_NTT.Norm(a[j], p);
                        }
                        else Store(ref d, i, Vector256.Narrow(x, y));
                    }
                }
                for (; i < a.Length; ++i) dst[i] = LIB_NTT.Norm(a[i], p);
            }

            // Work backwards: the input may occupy the low half of the result.
            [MethodImpl(Optimize)]
            internal static void Write(ReadOnlySpan<uint> src, Span<long> dst)
            {
                int i = dst.Length;
                if (src.Length < i) throw new ArgumentException(nameof(src));
                if (Avx2.IsSupported && i >= 8)
                {
                    ref uint u = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(src);
                    ref long v = ref dst[0];
                    while (i >= 8)
                    {
                        i -= 8;
                        var (lo, hi) = Vector256.Widen(Load(ref u, i));
                        hi.AsInt64().StoreUnsafe(ref Unsafe.Add(ref v, i + 4));
                        lo.AsInt64().StoreUnsafe(ref Unsafe.Add(ref v, i));
                    }
                }
                while (i > 0) { --i; dst[i] = src[i]; }
            }

            // Project A(x)B(-x) onto even or odd powers in the frequency
            // domain. Each pair of frequencies x and -x yields one output.
            [MethodImpl(Optimize)]
            internal static void Fold(Span<uint> a, Span<uint> b, ReadOnlySpan<uint> odd, bool update)
            {
                int h = a.Length / 2;
                if (a.Length != b.Length || (!odd.IsEmpty && odd.Length != h)) throw new ArgumentException();
                int i = 0;
                if (Avx2.IsSupported && h >= 8)
                {
                    ref uint u = ref a[0];
                    ref uint v = ref b[0];
                    ref uint w = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(odd);
                    for (; i <= h - 8; i += 8)
                    {
                        var x = Load(ref v, i);
                        var y = Load(ref v, i + h);
                        var l = MultiplyMod(Load(ref u, i), y);
                        var r = MultiplyMod(Load(ref u, i + h), x);
                        var sum = l + r;
                        var z = odd.IsEmpty
                            ? ShiftRightLogical(sum + (Vector256.Create(P) & (V.Zero - (sum & Vector256.Create(1u)))), 1)
                            : MultiplyMod(Canonical(l + Vector256.Create(P) - r), Load(ref w, i));
                        Store(ref u, i, Canonical(z));
                        if (update) Store(ref v, i, MultiplyMod(x, y));
                    }
                }
                for (; i < h; ++i)
                {
                    uint l = Mul(a[i], b[i + h]), r = Mul(a[i + h], b[i]);
                    a[i] = odd.IsEmpty ? Half(Mod(l + r)) : Mul(Mod(l + P - r), odd[i]);
                    if (update) b[i] = Mul(b[i], b[i + h]);
                }
            }

            // Dot product against a reversed slice. 16*(P-1)^2 fits in
            // UInt64. Each AVX2 accumulator lane gets two products per load.
            [MethodImpl(Optimize)]
            internal static uint Dot(ReadOnlySpan<uint> x, ReadOnlySpan<uint> y)
            {
                int n = x.Length, i = 0;
                if (n != y.Length) throw new ArgumentException(nameof(y));
                ulong sum = 0;
                if (Avx2.IsSupported && n >= 64)
                {
                    ref uint u = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(x);
                    ref uint v = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(y);
                    V reverse = Vector256.Create(7u, 6, 5, 4, 3, 2, 1, 0);
                    for (; i <= n - 64;)
                    {
                        var acc = Vector256<ulong>.Zero;
                        int end = i + 64;
                        for (; i < end; i += 8)
                        {
                            var a = Load(ref u, i);
                            var b = PermuteVar8x32(Load(ref v, n - i - 8), reverse);
                            acc += Multiply(a, b);
                            acc += Multiply(ShiftRightLogical(a.AsUInt64(), 32).AsUInt32(),
                                            ShiftRightLogical(b.AsUInt64(), 32).AsUInt32());
                        }
                        sum += acc[0] % P + acc[1] % P + acc[2] % P + acc[3] % P;
                    }
                    sum %= P;
                }
                while (i < n)
                {
                    int end = Math.Min(n, i + 18);
                    for (; i < end; ++i) sum += (ulong)x[i] * y[n - i - 1];
                    sum %= P;
                }
                return (uint)sum;
            }

            [MethodImpl(Optimize)]
            internal static void Combine(Span<uint> dst, ReadOnlySpan<uint> src, bool subtract, uint p)
            {
                if (dst.Length < src.Length) throw new ArgumentException(nameof(dst));
                int i = 0;
                if (Avx2.IsSupported && p <= int.MaxValue && src.Length >= 8)
                {
                    ref uint u = ref dst[0];
                    ref uint v = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(src);
                    V mod = Vector256.Create(p);
                    for (; i <= src.Length - 8; i += 8)
                    {
                        V x = Load(ref u, i), y = Load(ref v, i);
                        V z = subtract ? x + mod - y : x + y;
                        Store(ref u, i, Min(z, z - mod));
                    }
                }
                for (; i < src.Length; ++i)
                {
                    ulong z = subtract ? (ulong)dst[i] + p - src[i] : (ulong)dst[i] + src[i];
                    dst[i] = (uint)(z < p ? z : z - p);
                }
            }

            // Shoup also works for runtime moduli as long as 2p fits in uint.
            [MethodImpl(Optimize)]
            internal static void Scale(Span<uint> dst, ReadOnlySpan<uint> src, uint w, uint p, bool add)
            {
                if (dst.Length != src.Length) throw new ArgumentException(nameof(src));
                int i = 0;
                if (Avx2.IsSupported && p <= int.MaxValue && dst.Length >= 8)
                {
                    ref uint u = ref dst[0];
                    ref uint v = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(src);
                    V mod = Vector256.Create(p);
                    var f = new Factor(Vector256.Create(w), Vector256.Create((uint)(((ulong)w << 32) / p)));
                    for (; i <= dst.Length - 8; i += 8)
                    {
                        V z = Times(Load(ref v, i), f, mod);
                        z = Min(z, z - mod);
                        if (add)
                        {
                            z += Load(ref u, i);
                            z = Min(z, z - mod);
                        }
                        Store(ref u, i, z);
                    }
                }
                for (; i < dst.Length; ++i)
                {
                    ulong z = (ulong)src[i] * w + (add ? dst[i] : 0u);
                    dst[i] = (uint)(p == P ? z % P : z % p);
                }
            }

            [MethodImpl(Optimize)]
            internal static void Derivative(ReadOnlySpan<uint> src, Span<uint> dst)
            {
                if (dst.Length != src.Length) throw new ArgumentException(nameof(src));
                int i = 0;
                if (Avx2.IsSupported && src.Length >= 8)
                {
                    ref uint u = ref dst[0];
                    ref uint v = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(src);
                    V k = Vector256.Create(1u, 2, 3, 4, 5, 6, 7, 8);
                    for (; i <= src.Length - 8; i += 8)
                    {
                        Store(ref u, i, MultiplyMod(Load(ref v, i), k));
                        k += Vector256.Create(8u);
                    }
                }
                for (; i < src.Length; ++i) dst[i] = Mul(src[i], (uint)(i + 1));
            }

            [MethodImpl(Optimize)]
            internal static void MultiplyAdd(Span<uint> s, ReadOnlySpan<uint> a, ReadOnlySpan<uint> b)
            {
                if (s.Length != a.Length || s.Length != b.Length) throw new ArgumentException();
                int i = 0;
                if (Avx2.IsSupported && s.Length >= 8)
                {
                    ref uint d = ref s[0];
                    ref uint u = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(a);
                    ref uint v = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(b);
                    for (; i <= s.Length - 8; i += 8)
                        Store(ref d, i, Canonical(Load(ref d, i) + MultiplyMod(Load(ref u, i), Load(ref v, i))));
                }
                for (; i < s.Length; ++i) s[i] = Mod(s[i] + Mul(a[i], b[i]));
            }

            // Both operands are below 2P, so a single subtraction suffices.
            internal static void AddLazy(Span<uint> sum, Span<uint> x)
            {
                if (sum.Length != x.Length || (x.Length & 7) != 0) throw new ArgumentException();
                for (int i = 0; i < x.Length; i += 8)
                    Store(ref sum[i], 0, Reduce(Load(ref sum[i]) + Load(ref x[i])));
            }

            // Uniform multiplier. Odd and even lanes use the same quotient.
            [MethodImpl(Inline)]
            static V Times(V x, Factor f) => Times(x, f, Vector256.Create(P));

            [MethodImpl(Inline)]
            static V Times(V x, Factor f, V mod)
            {
                var even = Multiply(x, f.Q);
                var odd = Multiply(ShiftRightLogical(x.AsUInt64(), 32).AsUInt32(), f.Q);
                var hi = Blend(ShiftRightLogical(even, 32).AsUInt32(), odd.AsUInt32(), 0xaa);
                return MultiplyLow(x, f.W) - MultiplyLow(hi, mod);
            }

            // Radix-4 DIF. Input < 2P. Only the first output needs reduction
            // here, since the other three are immediately multiplied by roots.
            [MethodImpl(Inline)]
            static void Butterfly(V a, V b, V c, V d, Factor imag,
                out V r0, out V r1, out V r2, out V r3)
            {
                V ac = Reduce(a + c), bd = Reduce(b + d);
                V u = Reduce(Diff(a, c)), v = Times(Diff(b, d), imag);
                r0 = Reduce(ac + bd);
                r1 = u + v;
                r2 = Diff(ac, bd);
                r3 = Diff(u, v);
            }

            // The upper half is known to be zero for many Newton products.
            // Only a and b survive the first radix-4 butterfly.
            [MethodImpl(Inline)]
            static void HalfButterfly(V a, V b, Factor imag,
                out V x, out V y, out V z, out V t)
            {
                var ib = Times(b, imag);
                x = a + b;
                y = a + ib;
                z = Diff(a, b);
                t = Diff(a, ib);
            }

            [MethodImpl(Optimize)]
            static void PackedPass(ref uint src, ref uint dst, int n, Plan plan, Factor imag, bool second, bool half = false)
            {
                unchecked
                {
                    int m = n >> 2;
                    ref Factor tw = ref (second ? plan.Second : plan.First)[0];
                    uint w = 1;
                    for (int start = 0; start < m; start += plan.Tile)
                    {
                        uint ww = Mul(w, w);
                        var f1 = new Factor(w);
                        var f2 = new Factor(ww);
                        var f3 = new Factor(Mul(w, ww));
                        int stop = Math.Min(start + plan.Tile, m);
                        for (int i = start, j = 0; i < stop; i += 8, j += 3)
                        {
                            V a, b, c, d;
                            if (half)
                                HalfButterfly(Load(ref src, i), Load(ref src, i + m), imag, out a, out b, out c, out d);
                            else
                                Butterfly(Load(ref src, i), Load(ref src, i + m), Load(ref src, i + 2 * m),
                                    Load(ref src, i + 3 * m), imag, out a, out b, out c, out d);
                            b = Product(b, in Unsafe.Add(ref tw, j));
                            c = Product(c, in Unsafe.Add(ref tw, j + 1));
                            d = Product(d, in Unsafe.Add(ref tw, j + 2));
                            if (start != 0)
                            {
                                b = Times(b, f1);
                                c = Times(c, f2);
                                d = Times(d, f3);
                            }
                            if (second)
                            {
                                Store(ref dst, i * 4, Permute2x128(a, b, 0x20));
                                Store(ref dst, i * 4 + 8, Permute2x128(c, d, 0x20));
                                Store(ref dst, i * 4 + 16, Permute2x128(a, b, 0x31));
                                Store(ref dst, i * 4 + 24, Permute2x128(c, d, 0x31));
                            }
                            else
                            {
                                // Transpose eight size-4 butterflies into natural frequency order.
                                var ab0 = UnpackLow(a, b).AsUInt64();
                                var ab1 = UnpackHigh(a, b).AsUInt64();
                                var cd0 = UnpackLow(c, d).AsUInt64();
                                var cd1 = UnpackHigh(c, d).AsUInt64();
                                V x = UnpackLow(ab0, cd0).AsUInt32(), y = UnpackHigh(ab0, cd0).AsUInt32();
                                V z = UnpackLow(ab1, cd1).AsUInt32(), t = UnpackHigh(ab1, cd1).AsUInt32();
                                Store(ref dst, i * 4, Permute2x128(x, y, 0x20));
                                Store(ref dst, i * 4 + 8, Permute2x128(z, t, 0x20));
                                Store(ref dst, i * 4 + 16, Permute2x128(x, y, 0x31));
                                Store(ref dst, i * 4 + 24, Permute2x128(z, t, 0x31));
                            }
                        }
                        w = Mul(w, plan.Step);
                    }
                }
            }

            // Stockham writes 4 adjacent blocks (jump=4, stride=width).
            // In-place DIF writes to the original quarters (jump=1, stride=n/4).
            [MethodImpl(Optimize)]
            static void Pass(ref uint src, ref uint dst, int n, int width, uint step, Factor imag, int stride, int jump)
            {
                unchecked
                {
                    int m = n >> 2;
                    uint w = 1;
                    for (int offset = 0; offset < m; offset += width)
                    {
                        uint ww = Mul(w, w);
                        var f1 = new Factor(w);
                        var f2 = new Factor(ww);
                        var f3 = new Factor(Mul(w, ww));
                        for (int i = 0; i < width; i += 8)
                        {
                            int p = offset + i, q = jump * offset + i;
                            Butterfly(Load(ref src, p), Load(ref src, p + m), Load(ref src, p + 2 * m),
                                Load(ref src, p + 3 * m), imag, out V a, out V b, out V c, out V d);
                            Store(ref dst, q, a);
                            Store(ref dst, q + stride, Times(b, f1));
                            Store(ref dst, q + 2 * stride, Times(c, f2));
                            Store(ref dst, q + 3 * stride, Times(d, f3));
                        }
                        w = Mul(w, step);
                    }
                }
            }

            // On large inputs, split in place and finish one contiguous subproblem
            // at a time. The final stores interleave the radix-4 digits in natural order.
            [MethodImpl(Optimize)]
            static void Split(ref uint src, ref uint dst, int n, int len, int width, int stride, uint step, Factor imag, bool rev)
            {
                unchecked
                {
                    if (len <= 4 * width)
                    {
                        LastPass(ref src, ref dst, n, width, stride, imag, rev);
                        return;
                    }
                    int m = len / 4;
                    Pass(ref src, ref src, len, width, step, imag, m, 1);
                    step = Mul(step, step);
                    step = Mul(step, step);
                    for (int j = 0; j < 4; ++j)
                        Split(ref Unsafe.Add(ref src, j * m), ref Unsafe.Add(ref dst, j * stride),
                            n, m, width, 4 * stride, step, imag, rev);
                }
            }

            [MethodImpl(Inline)]
            static V Finish(V x, Factor scale, bool rev) =>
                Canonical(rev ? Times(x, scale) : Reduce(x));

            [MethodImpl(Optimize)]
            static void LastPass(ref uint src, ref uint dst, int n, int width, int stride, Factor imag, bool rev)
            {
                unchecked
                {
                    // n divides P-1, so -(P-1)/n is the inverse of n (mod P).
                    var scale = new Factor(P - ((P - 1) / (uint)n));
                    if (stride == n / 2)
                    {
                        for (int i = 0; i < width; i += 8)
                        {
                            var x = Load(ref src, i);
                            var y = Load(ref src, i + width);
                            Store(ref dst, i, Finish(x + y, scale, rev));
                            Store(ref dst, i + stride, Finish(Diff(x, y), scale, rev));
                        }
                    }
                    else
                    {
                        for (int i = 0; i < width; i += 8)
                        {
                            Butterfly(Load(ref src, i), Load(ref src, i + width), Load(ref src, i + 2 * width),
                                Load(ref src, i + 3 * width), imag, out V a, out V b, out V c, out V d);
                            Store(ref dst, i, Canonical(rev ? Times(a, scale) : a));
                            Store(ref dst, i + stride, Finish(b, scale, rev));
                            Store(ref dst, i + 2 * stride, Finish(c, scale, rev));
                            Store(ref dst, i + 3 * stride, Finish(d, scale, rev));
                        }
                    }
                }
            }

            // One register holds an entire eight-point DIF. Restore natural order
            // with a single permutation after the butterflies at distances 4, 2, 1.
            [MethodImpl(Inline)]
            static V Eight(V x, Factor[] roots, bool rev, Factor scale)
            {
                V y = Permute2x128(x, x, 0x01);
                x = Product(Blend(x + y, Diff(y, x), 0xf0), in roots[0]);
                y = Shuffle(x, 0x4e);
                x = Product(Blend(x + y, Diff(y, x), 0xcc), in roots[1]);
                y = Shuffle(x, 0xb1);
                x = Finish(Blend(x + y, Diff(y, x), 0xaa), scale, rev);
                return PermuteVar8x32(x, Vector256.Create(0u, 4u, 2u, 6u, 1u, 5u, 3u, 7u));
            }

            [MethodImpl(Optimize)]
            static void Small(ref uint src, ref uint dst, int n, Factor[] roots, bool rev)
            {
                var scale = new Factor(P - (P - 1) / (uint)n);
                V x = Load(ref src);
                if (n == 8)
                {
                    Store(ref dst, 0, Eight(x, roots, rev, scale));
                    return;
                }
                V y = Load(ref src, 8);
                V even = Eight(Reduce(x + y), roots, rev, scale);
                V odd = Eight(Product(Diff(x, y), in roots[2]), roots, rev, scale);
                V lo = UnpackLow(even, odd), hi = UnpackHigh(even, odd);
                Store(ref dst, 0, Permute2x128(lo, hi, 0x20));
                Store(ref dst, 8, Permute2x128(lo, hi, 0x31));
            }

            [MethodImpl(Inline)]
            static V Load(ref uint p, nint i) => Vector256.LoadUnsafe(ref Unsafe.Add(ref p, i));
            [MethodImpl(Inline)]
            static void Store(ref uint p, nint i, V x) => x.StoreUnsafe(ref Unsafe.Add(ref p, i));

            // An internal transform keeps blocks modulo X^8 - w in bit-reversed
            // order. At level i, block j corresponds to the low i frequency bits.
            readonly struct Root
            {
                public readonly uint W;
                readonly uint q;
                public Root(uint x) { W = x; q = Quotient(x); }
                public Factor Value
                {
                    [MethodImpl(Inline)]
                    get => new Factor(Vector256.Create(W), Vector256.Create(q));
                }
                // P is odd, so floor((P-W)*R/P) = R-1-floor(W*R/P).
                public Factor Negative
                {
                    [MethodImpl(Inline)]
                    get => new Factor(Vector256.Create(P - W), Vector256.Create(~q));
                }
            }

            // Each radix-4 node uses w, w^2, w^3. Its four leaves have
            // moduli X^8 - t for t = w, -w, iw, -iw. Store only 4 roots.
            readonly struct Node
            {
                public readonly Root B, C, D, Rotated;
                public Node(uint x, uint imag)
                {
                    uint y = Mul(x, x);
                    B = new Root(x); C = new Root(y);
                    D = new Root(Mul(x, y)); Rotated = new Root(Mul(x, imag));
                }
            }

            sealed class Tree
            {
                public readonly Node[] Forward, Backward;
                public Tree(int n, Tree previous)
                {
                    Forward = Build(n / 32, previous?.Forward, false);
                    Backward = Build(n / 32, previous?.Backward, true);
                }

                // The bit-reversed roots of a smaller transform are a prefix.
                static Node[] Build(int count, Node[] previous, bool rev)
                {
                    var nodes = GC.AllocateUninitializedArray<Node>(count);
                    uint imag = rev ? InverseI : I;
                    if (previous == null) nodes[0] = new Node(1, imag);
                    else previous.CopyTo(nodes, 0);
                    for (int m = previous?.Length ?? 1; m < count; m *= 2)
                    {
                        uint e = (P - 1) / (uint)(8 * m);
                        uint step = Pow(T.Root, rev ? P - 1 - e : e);
                        for (int j = 0; j < m; ++j)
                            nodes[m + j] = new Node(Mul(nodes[j].B.W, step), imag);
                    }
                    return nodes;
                }

                [MethodImpl(Inline)]
                public static Root Pair(Node[] nodes, int index)
                {
                    ref readonly var node = ref nodes[index >> 1];
                    return (index & 1) == 0 ? node.B : node.Rotated;
                }
            }
            static Tree tree;
            static readonly object TreeLock = new object();
            static Tree GetTree(int n)
            {
                var r = System.Threading.Volatile.Read(ref tree);
                if (r != null && r.Forward.Length >= n / 32) return r;
                lock (TreeLock)
                {
                    r = tree;
                    if (r == null || r.Forward.Length < n / 32)
                        System.Threading.Volatile.Write(ref tree, r = new Tree(n, r));
                    return r;
                }
            }

            [MethodImpl(Optimize)]
            static void Descend(ref uint src, int first, int count, nint width, Node[] table)
            {
                unchecked
                {
                    var imag = new Factor(I);
                    for (int k = first; k < first + count; ++k)
                    {
                        ref readonly var tw = ref table[k];
                        var f = tw.B.Value; var g = tw.C.Value; var h = tw.D.Value;
                        nint start = k * width * 4;
                        for (nint i = start; i < start + width; i += 8)
                        {
                            V a = Reduce(Load(ref src, i));
                            V b = Times(Load(ref src, i + width), f);
                            V c = Times(Load(ref src, i + width * 2), g);
                            V d = Times(Load(ref src, i + width * 3), h);
                            Butterfly(a, b, c, d, imag, out V x, out V y, out V z, out V t);
                            Store(ref src, i, x);
                            Store(ref src, i + width, z);
                            Store(ref src, i + width * 2, y);
                            Store(ref src, i + width * 3, t);
                        }
                    }
                }
            }

            [MethodImpl(Optimize)]
            static void Ascend(ref uint src, int first, int count, nint width, Node[] table)
            {
                unchecked
                {
                    var imag = new Factor(InverseI);
                    for (int k = first; k < first + count; ++k)
                    {
                        ref readonly var tw = ref table[k];
                        var f = tw.B.Value; var g = tw.C.Value; var h = tw.D.Value;
                        nint start = k * width * 4;
                        for (nint i = start; i < start + width; i += 8)
                        {
                            Butterfly(Load(ref src, i), Load(ref src, i + 2 * width), Load(ref src, i + width),
                                Load(ref src, i + 3 * width), imag, out V x, out V y, out V z, out V t);
                            Store(ref src, i, x);
                            Store(ref src, i + width, Times(y, f));
                            Store(ref src, i + 2 * width, Times(z, g));
                            Store(ref src, i + 3 * width, Times(t, h));
                        }
                    }
                }
            }

            [MethodImpl(Optimize)]
            static void DescendBottom(ref uint src, int first, int count, Node[] table)
            {
                unchecked
                {
                    var imag = new Factor(I);
                    for (int k = first; k < first + count; ++k)
                    {
                        ref readonly var tw = ref table[k];
                        var f = tw.B.Value; var g = tw.C.Value; var h = tw.D.Value;
                        nint i = k * 32;
                        {
                            V a = Reduce(Load(ref src, i));
                            V b = Times(Load(ref src, i + 8), f);
                            V c = Times(Load(ref src, i + 16), g);
                            V d = Times(Load(ref src, i + 24), h);
                            Butterfly(a, b, c, d, imag, out V x, out V y, out V z, out V t);
                            Store(ref src, i, x);
                            Store(ref src, i + 8, Reduce(z));
                            Store(ref src, i + 16, Reduce(y));
                            Store(ref src, i + 24, Reduce(t));
                        }
                    }
                }
            }

            [MethodImpl(Optimize)]
            static void AscendBottom(ref uint src, int first, int count, Node[] table)
            {
                unchecked
                {
                    var imag = new Factor(InverseI);
                    for (int k = first; k < first + count; ++k)
                    {
                        ref readonly var tw = ref table[k];
                        var f = tw.B.Value; var g = tw.C.Value; var h = tw.D.Value;
                        nint i = k * 32;
                        {
                            Butterfly(Load(ref src, i), Load(ref src, i + 2 * 8), Load(ref src, i + 8),
                                Load(ref src, i + 3 * 8), imag, out V x, out V y, out V z, out V t);
                            Store(ref src, i, x);
                            Store(ref src, i + 8, Times(y, f));
                            Store(ref src, i + 2 * 8, Times(z, g));
                            Store(ref src, i + 3 * 8, Times(t, h));
                        }
                    }
                }
            }

            // Top radix-2 or radix-4 group has only unit roots. No unused
            // coefficients in a half-filled input are read.
            [MethodImpl(Optimize)]
            static void First(ref uint src, int n, Part part, bool binary)
            {
                unchecked
                {
                    int m = n / 2;
                    if (binary)
                    {
                        if (part == Part.Upper)
                        {
                            for (int i = 0; i < m; i += 8)
                            {
                                V x = Load(ref src, i + m);
                                Store(ref src, i, x);
                                Store(ref src, i + m, Vector256.Create(P) - x);
                            }
                            return;
                        }
                        for (int i = 0; i < m; i += 8)
                        {
                            V a = Load(ref src, i), b = Load(ref src, i + m);
                            Store(ref src, i, a + b);
                            Store(ref src, i + m, a + Vector256.Create(P) - b);
                        }
                        return;
                    }
                    m >>= 1;
                    var imag = new Factor(I);
                    for (int i = 0; i < m; i += 8)
                    {
                        int p = part == Part.Upper ? i + 2 * m : i;
                        V a = Load(ref src, p), b = Load(ref src, p + m);
                        V x, y, z, t;
                        if (part != Part.Full) HalfButterfly(a, b, imag, out x, out y, out z, out t);
                        else Butterfly(a, b, Load(ref src, i + 2 * m), Load(ref src, i + 3 * m), imag, out x, out y, out z, out t);
                        Store(ref src, i, x);
                        Store(ref src, i + m, Reduce(z));
                        Store(ref src, i + 2 * m, part == Part.Upper ? Reduce(Vector256.Create(P2) - Reduce(y)) : Reduce(y));
                        Store(ref src, i + 3 * m, part == Part.Upper ? Reduce(Vector256.Create(P2) - Reduce(t)) : Reduce(t));
                    }
                }
            }

            // Widen directly from the last butterfly for the long[] API.
            // The final vector may straddle the end of a non-power-of-two result.
            [MethodImpl(Inline)]
            static void Emit<TOut>(Span<TOut> dst, int i, V x) where TOut : struct
            {
                if (typeof(TOut) == typeof(uint))
                {
                    Store(ref Unsafe.As<TOut, uint>(ref dst[0]), i, x);
                    return;
                }
                if (typeof(TOut) != typeof(long)) throw new NotSupportedException();
                if (i >= dst.Length) return;
                ref long d = ref Unsafe.As<TOut, long>(ref dst[i]);
                if (i <= dst.Length - 8)
                {
                    var (lo, hi) = Vector256.Widen(x);
                    lo.AsInt64().StoreUnsafe(ref d);
                    hi.AsInt64().StoreUnsafe(ref Unsafe.Add(ref d, 4));
                }
                else for (int j = 0; j < dst.Length - i; ++j) Unsafe.Add(ref d, j) = x[j];
            }

            [MethodImpl(Optimize)]
            static void Last<TOut>(ref uint src, int n, bool binary, Part part, bool product, Span<TOut> dst) where TOut : struct
            {
                unchecked
                {
                    uint scale = product ? (uint)((1UL << 35) / (uint)n % P) : P - (P - 1) / (uint)(n / 8);
                    var f = new Factor(scale);
                    int m = n / 2;
                    if (binary)
                    {
                        for (int i = 0; i < m; i += 8)
                        {
                            V x = Load(ref src, i), y = Load(ref src, i + m);
                            if (part != Part.Upper) Emit(dst, i, Canonical(Times(x + y, f)));
                            if (part != Part.Lower) Emit(dst, i + m, Canonical(Times(Diff(x, y), f)));
                        }
                        return;
                    }
                    m >>= 1;
                    var imag = new Factor(InverseI);
                    for (int i = 0; i < m; i += 8)
                    {
                        Butterfly(Load(ref src, i), Load(ref src, i + 2 * m), Load(ref src, i + m),
                            Load(ref src, i + 3 * m), imag, out V a, out V b, out V c, out V d);
                        if (part != Part.Upper)
                        {
                            Emit(dst, i, Canonical(Times(a, f)));
                            Emit(dst, i + m, Canonical(Times(b, f)));
                        }
                        if (part != Part.Lower)
                        {
                            Emit(dst, i + 2 * m, Canonical(Times(c, f)));
                            Emit(dst, i + 3 * m, Canonical(Times(d, f)));
                        }
                    }
                }
            }

            // Complete small subtrees in cache. A plain convolution consumes a
            // pair of subtrees immediately, without a third transform buffer.
            const int Chunk = 2048;

            static void Begin(Span<uint> x, Part input, int len, Tree r)
            {
                int n = x.Length;
                bool binary = len == n / 2;
                if (binary && input == Part.Lower) x[..len].CopyTo(x[len..]);
                else First(ref x[0], n, input, binary);
                for (int m = len; m > Chunk; m /= 4) Descend(ref x[0], 0, n / m, m / 4, r.Forward);
            }

            [MethodImpl(Inline)]
            static void ForwardBlock(ref uint src, int start, int count, int top, Tree r)
            {
                for (int m = top; m > 32; m /= 4) Descend(ref src, start / m, count / m, m / 4, r.Forward);
                if (top >= 32) DescendBottom(ref src, start / 32, count / 32, r.Forward);
            }

            [MethodImpl(Inline)]
            static void BackwardBlock(ref uint src, int start, int count, int top, Tree r)
            {
                if (top >= 32) AscendBottom(ref src, start / 32, count / 32, r.Backward);
                for (int m = 128; m <= top; m *= 4) Ascend(ref src, start / m, count / m, m / 4, r.Backward);
            }

            static void End(Span<uint> x, Part output, int len, Tree r, bool product, Span<long> wide = default)
            {
                int n = x.Length;
                for (int m = Chunk * 4; m <= len; m *= 4) Ascend(ref x[0], 0, n / m, m / 4, r.Backward);
                if (wide.IsEmpty) Last(ref x[0], n, len == n / 2, output, product, x);
                else Last(ref x[0], n, len == n / 2, output, product, wide);
            }

            [MethodImpl(Inline)]
            static int TopSize(int n)
            {
                if (n < 32 || n > 1 << T.MaxLog || !System.Numerics.BitOperations.IsPow2(n))
                    throw new ArgumentOutOfRangeException(nameof(n));
                return (System.Numerics.BitOperations.Log2((uint)n) & 1) == 0 ? n / 2 : n / 4;
            }

            [MethodImpl(Optimize)]
            internal static void Leaves(Span<uint> x, bool rev, Part part = Part.Full, bool product = true)
            {
                int n = x.Length, len = TopSize(n);
                var r = GetTree(n);
                if (!rev) Begin(x, part, len, r);
                int count = Math.Min(n, Chunk), top = Math.Min(len, Chunk);
                for (int i = 0; i < n; i += Chunk)
                {
                    if (rev) BackwardBlock(ref x[0], i, count, top, r);
                    else ForwardBlock(ref x[0], i, count, top, r);
                }
                if (rev) End(x, part, len, r, product);
            }

            [MethodImpl(Optimize)]
            internal static void Convolution(Span<uint> x, Span<uint> y, bool square, int na, int nb, Span<long> wide = default)
            {
                int n = x.Length, len = TopSize(n);
                if (y.Length != n) throw new ArgumentException(nameof(y));
                var r = GetTree(n);
                Begin(x, na <= n / 2 ? Part.Lower : Part.Full, len, r);
                if (!square) Begin(y, nb <= n / 2 ? Part.Lower : Part.Full, len, r);
                int count = Math.Min(n, Chunk), top = Math.Min(len, Chunk);
                ref uint a = ref x[0];
                ref uint b = ref (square ? ref a : ref y[0]);
                for (int i = 0; i < n; i += Chunk)
                {
                    ForwardBlock(ref a, i, count, top, r);
                    if (!square) ForwardBlock(ref b, i, count, top, r);
                    ProductBlock(ref a, ref b, i, i + count, r);
                    BackwardBlock(ref a, i, count, top, r);
                }
                End(x, Part.Full, len, r, true, wide);
            }

            // The same shifted window contributes to even outputs at tap i
            // and odd outputs at i+1. Weight a by R once per chunk of taps.
            [MethodImpl(Optimize)]
            internal static void ShortProduct(ReadOnlySpan<uint> a, ReadOnlySpan<uint> b, Span<uint> dst, int offset)
            {
                int n = a.Length;
                if (n <= 0 || n > 32 || b.Length < n || offset < 0 || offset + dst.Length > n + b.Length - 1)
                    throw new ArgumentException();
                int first = Math.Clamp(n - 1 - offset, 0, dst.Length);
                int last = first + (Math.Max(0, Math.Min(dst.Length, b.Length - offset) - first) & ~15);
                Span<uint> taps = stackalloc uint[32];
                for (int i = 0; i < n; ++i) taps[i] = (uint)(((ulong)a[i] << 32) % P);
                ref uint src = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(b);
                for (int j = 0; j < n; j += 16)
                {
                    int end = Math.Min(n, j + 16);
                    ref uint tap = ref taps[0];
                    for (int k = first; k < last; k += 16)
                    {
                        int start = offset + k - j;
                        V x = Load(ref src, start), y = Load(ref src, start + 8), w = Vector256.Create(Unsafe.Add(ref tap, j));
                        var even = Multiply(w, x);
                        var odd = Multiply(w, ShiftRightLogical(x.AsUInt64(), 32).AsUInt32());
                        var even2 = Multiply(w, y);
                        var odd2 = Multiply(w, ShiftRightLogical(y.AsUInt64(), 32).AsUInt32());
                        for (int i = j + 1; i < end; ++i)
                        {
                            w = Vector256.Create(Unsafe.Add(ref tap, i));
                            odd += Multiply(w, x);
                            odd2 += Multiply(w, y);
                            x = Load(ref src, --start);
                            y = Load(ref src, start + 8);
                            even += Multiply(w, x);
                            even2 += Multiply(w, y);
                        }
                        x = Montgomery(even, odd);
                        y = Montgomery(even2, odd2);
                        if (j != 0)
                        {
                            x = Reduce(Load(ref dst[k]) + x);
                            y = Reduce(Load(ref dst[k + 8]) + y);
                        }
                        Store(ref dst[k], 0, Canonical(x));
                        Store(ref dst[k + 8], 0, Canonical(y));
                    }
                }
                // Only the clipped ends and a possible vector remainder remain.
                for (int t = 0; t < first + (dst.Length - last); ++t)
                {
                    int k = t < first ? t : last + (t - first);
                    int d = offset + k, lo = Math.Max(0, d + 1 - b.Length), hi = Math.Min(n, d + 1);
                    dst[k] = Dot(a[lo..hi], b.Slice(d + 1 - hi, hi - lo));
                }
            }

            // Multiply in R[X]/(X^8-w) with two sums for the even and odd lanes.
            // The shifted vector for even outputs at tap i is the same vector as
            // for odd outputs at tap i+1. Each sum is below 16P^2.
            [MethodImpl(Inline)]
            static V LeafProduct(ref uint src, V y, Factor root)
            {
                V b = Canonical(y), c = Canonical(Times(b, root)), mid = Permute2x128(c, b, 0x21);
                V a0 = Vector256.Create(Unsafe.Add(ref src, 0));
                var ev = Multiply(a0, b);
                var od = Multiply(a0, ShiftRightLogical(b.AsUInt64(), 32).AsUInt32());
                V v = b, a;
                a = Vector256.Create(Unsafe.Add(ref src, 1)); od += Multiply(a, v);
                v = AlignRight(b.AsByte(), mid.AsByte(), 12).AsUInt32(); ev += Multiply(a, v);
                a = Vector256.Create(Unsafe.Add(ref src, 2)); od += Multiply(a, v);
                v = AlignRight(b.AsByte(), mid.AsByte(), 8).AsUInt32(); ev += Multiply(a, v);
                a = Vector256.Create(Unsafe.Add(ref src, 3)); od += Multiply(a, v);
                v = AlignRight(b.AsByte(), mid.AsByte(), 4).AsUInt32(); ev += Multiply(a, v);
                a = Vector256.Create(Unsafe.Add(ref src, 4)); od += Multiply(a, v);
                v = mid; ev += Multiply(a, v);
                a = Vector256.Create(Unsafe.Add(ref src, 5)); od += Multiply(a, v);
                v = AlignRight(mid.AsByte(), c.AsByte(), 12).AsUInt32(); ev += Multiply(a, v);
                a = Vector256.Create(Unsafe.Add(ref src, 6)); od += Multiply(a, v);
                v = AlignRight(mid.AsByte(), c.AsByte(), 8).AsUInt32(); ev += Multiply(a, v);
                a = Vector256.Create(Unsafe.Add(ref src, 7)); od += Multiply(a, v);
                v = AlignRight(mid.AsByte(), c.AsByte(), 4).AsUInt32(); ev += Multiply(a, v);
                return Montgomery(ev, od);
            }

            [MethodImpl(Inline)]
            static V Montgomery(Vector256<ulong> ev, Vector256<ulong> od)
            {
                // R=2^32. P^-1 = 2-P (mod R) for these primes.
                V lo = Blend(ev.AsUInt32(), ShiftLeftLogical(od, 32).AsUInt32(), 0xaa);
                V hi = Blend(ShiftRightLogical(ev, 32).AsUInt32(), od.AsUInt32(), 0xaa);
                V q = MultiplyLow(lo, Vector256.Create(unchecked(2u - P)));
                var pe = Multiply(q, Vector256.Create(P));
                var po = Multiply(ShiftRightLogical(q.AsUInt64(), 32).AsUInt32(), Vector256.Create(P));
                V corr = Blend(ShiftRightLogical(pe, 32).AsUInt32(), po.AsUInt32(), 0xaa);
                return Reduce(Reduce(hi) + Vector256.Create(P) - corr);
            }

            [MethodImpl(Optimize)]
            internal static void Products(Span<uint> x, ReadOnlySpan<uint> y)
            {
                if (x.Length != y.Length || x.Length < 32 || !System.Numerics.BitOperations.IsPow2(x.Length) || x.Length > 1 << T.MaxLog) throw new ArgumentException();
                var r = GetTree(x.Length);
                ref uint a = ref x[0];
                ref uint b = ref System.Runtime.InteropServices.MemoryMarshal.GetReference(y);
                ProductBlock(ref a, ref b, 0, x.Length, r);
            }

            [MethodImpl(Optimize)]
            static void ProductBlock(ref uint a, ref uint b, int start, int end, Tree r)
            {
                for (int i = start; i < end; i += 16)
                {
                    var w = Tree.Pair(r.Forward, i / 16);
                    Store(ref a, i, LeafProduct(ref Unsafe.Add(ref a, i), Load(ref b, i), w.Value));
                    Store(ref a, i + 8, LeafProduct(ref Unsafe.Add(ref a, i + 8), Load(ref b, i + 8), w.Negative));
                }
            }

            // One register interleaves even coefficients of Q(X)Q(-X) and
            // the selected parity of P(X)Q(-X) modulo X^8-w, both scaled by 1/R.
            [MethodImpl(Inline)]
            static V Cross(ref uint q, ref uint p, Factor root, bool odd)
            {
                V y = Canonical(Load(ref q));
                V b = Blend(y, Vector256.Create(P) - y, 0xaa), c = Canonical(Times(b, root)), mid = Permute2x128(c, b, 0x21);
                V a0 = Vector256.Create(p);
                var ev = Multiply(Vector256.Create(q), b);
                var od = Multiply(a0, odd ? ShiftRightLogical(b.AsUInt64(), 32).AsUInt32() : b);
                V v = b, a;
                a = Vector256.Create(Unsafe.Add(ref p, 1));
                var prev1 = v; v = AlignRight(b.AsByte(), mid.AsByte(), 12).AsUInt32();
                od += Multiply(a, odd ? prev1 : v); ev += Multiply(Vector256.Create(Unsafe.Add(ref q, 1)), v);
                a = Vector256.Create(Unsafe.Add(ref p, 2));
                var prev2 = v; v = AlignRight(b.AsByte(), mid.AsByte(), 8).AsUInt32();
                od += Multiply(a, odd ? prev2 : v); ev += Multiply(Vector256.Create(Unsafe.Add(ref q, 2)), v);
                a = Vector256.Create(Unsafe.Add(ref p, 3));
                var prev3 = v; v = AlignRight(b.AsByte(), mid.AsByte(), 4).AsUInt32();
                od += Multiply(a, odd ? prev3 : v); ev += Multiply(Vector256.Create(Unsafe.Add(ref q, 3)), v);
                a = Vector256.Create(Unsafe.Add(ref p, 4));
                var prev4 = v; v = mid;
                od += Multiply(a, odd ? prev4 : v); ev += Multiply(Vector256.Create(Unsafe.Add(ref q, 4)), v);
                a = Vector256.Create(Unsafe.Add(ref p, 5));
                var prev5 = v; v = AlignRight(mid.AsByte(), c.AsByte(), 12).AsUInt32();
                od += Multiply(a, odd ? prev5 : v); ev += Multiply(Vector256.Create(Unsafe.Add(ref q, 5)), v);
                a = Vector256.Create(Unsafe.Add(ref p, 6));
                var prev6 = v; v = AlignRight(mid.AsByte(), c.AsByte(), 8).AsUInt32();
                od += Multiply(a, odd ? prev6 : v); ev += Multiply(Vector256.Create(Unsafe.Add(ref q, 6)), v);
                a = Vector256.Create(Unsafe.Add(ref p, 7));
                var prev7 = v; v = AlignRight(mid.AsByte(), c.AsByte(), 4).AsUInt32();
                od += Multiply(a, odd ? prev7 : v); ev += Multiply(Vector256.Create(Unsafe.Add(ref q, 7)), v);
                return Montgomery(ev, od);
            }


            [MethodImpl(Optimize)]
            static void ProjectPairs(Span<uint> numerator, Span<uint> denominator, Tree tree, bool oddPart = true)
            {
                ref uint p = ref numerator[0], q = ref denominator[0];
                for (int i = 0; i < numerator.Length; i += 16)
                {
                    var root = Tree.Pair(tree.Forward, i / 16);
                    V a = Cross(ref Unsafe.Add(ref q, i), ref Unsafe.Add(ref p, i), root.Value, oddPart);
                    V b = Cross(ref Unsafe.Add(ref q, i + 8), ref Unsafe.Add(ref p, i + 8), root.Negative, oddPart);
                    // CRT at U^4 = +/-w (U=X^2). Keep the common factor of 2.
                    V x = Reduce(a + b);
                    V y = Times(Diff(a, b), Tree.Pair(tree.Backward, i / 16).Value);
                    var even = Avx.Shuffle(x.AsSingle(), y.AsSingle(), 0x88);
                    var odd = Avx.Shuffle(x.AsSingle(), y.AsSingle(), 0xdd);
                    Store(ref q, i / 2, Permute4x64(even.AsUInt64(), 0xd8).AsUInt32());
                    Store(ref p, i / 2, Permute4x64(odd.AsUInt64(), 0xd8).AsUInt32());
                }
            }

            [MethodImpl(Optimize)]
            static void Binary(ref uint src, int width, bool rotate)
            {
                var imag = new Factor(I);
                for (int i = 0; i < width; i += 8)
                {
                    V a = Load(ref src, i), b = Load(ref src, i + width);
                    if (rotate) b = Times(b, imag);
                    Store(ref src, i, Reduce(a + b));
                    Store(ref src, i + width, Reduce(Diff(a, b)));
                }
            }

            static void ForwardUpper(ref uint src, int half, Tree tree)
            {
                bool binary = (System.Numerics.BitOperations.Log2((uint)half) & 1) == 0;
                if (binary) Binary(ref Unsafe.Add(ref src, half), half / 2, true);
                ForwardBlock(ref src, half, half, binary ? half / 2 : half, tree);
            }

            // The low half of an inverse block is both saved for the y
            // transform and fed straight into a forward block with zero high
            // half. Their top butterflies cancel one pair of twiddle factors.
            [MethodImpl(Optimize)]
            static void Truncate(ref uint src, ref uint copy, int length, int stride, Tree tree)
            {
                unchecked
                {
                    int half = stride / 2;
                    bool binary = (System.Numerics.BitOperations.Log2((uint)stride) & 1) == 0;
                    int top = binary ? half : half / 2;
                    if (top >= 32) AscendBottom(ref src, 0, length / 32, tree.Backward);
                    for (int m = 128; m <= top; m *= 4)
                        Ascend(ref src, 0, length / m, m / 4, tree.Backward);

                    if (binary)
                    {
                        for (int k = 0; k < length; k += stride)
                            for (int j = 0; j < half; j += 8)
                            {
                                V x = Reduce(Load(ref src, k + j) + Load(ref src, k + j + half));
                                Store(ref copy, k / 2 + j, x);
                                Store(ref src, k + j, x);
                                Store(ref src, k + j + half, x);
                            }
                    }
                    else
                    {
                        var imag = new Factor(I);
                        var inverse = new Factor(InverseI);
                        for (int k = 0, group = 0; k < length; k += stride, ++group)
                        {
                            var undo = tree.Backward[group].B.Value;
                            for (int j = 0; j < top; j += 8)
                            {
                                int i = k + j;
                                V a = Load(ref src, i), b = Load(ref src, i + top);
                                V c = Load(ref src, i + half), d = Load(ref src, i + half + top);
                                V x = Reduce(Reduce(a + b) + Reduce(c + d));
                                V y = Reduce(Reduce(Diff(a, b)) + Times(Diff(c, d), inverse));
                                Store(ref copy, k / 2 + j, x);
                                Store(ref copy, k / 2 + j + top, Times(y, undo));
                                V iy = Times(y, imag);
                                Store(ref src, i, Reduce(x + y));
                                Store(ref src, i + top, Reduce(Diff(x, y)));
                                Store(ref src, i + half, Reduce(x + iy));
                                Store(ref src, i + half + top, Reduce(Diff(x, iy)));
                            }
                        }
                    }

                    for (int m = top; m > 32; m /= 4)
                        Descend(ref src, 0, length / m, m / 4, tree.Forward);
                    if (top >= 32) DescendBottom(ref src, 0, length / 32, tree.Forward);
                }
            }

            // Keep the y transform in the first half. Only the upper spectral
            // half needs an inverse along y and evaluation at the new roots.
            [MethodImpl(Optimize)]
            static void Double(Span<uint> a, int stride, Tree tree, uint scale, bool denominator)
            {
                int half = a.Length / 2, width = stride / 2, rows = half / stride;
                ref uint src = ref a[0];
                ref uint tmp = ref a[half];
                Truncate(ref src, ref tmp, half, stride, tree);
                int rem = rows;
                for (int step = width; rem >= 4; step *= 4, rem /= 4)
                    Ascend(ref tmp, 0, rem / 4, step, tree.Backward);
                if (rem == 2) Binary(ref tmp, half / 4, false);
                var inv = new Factor(P - (P - 1) / (uint)rows);
                for (int j = rows - 1; j >= 0; --j)
                {
                    for (int i = 0; i < width; i += 8)
                    {
                        V x = Times(Load(ref tmp, j * width + i), inv);
                        Store(ref tmp, j * stride + i, x);
                    }
                    a.Slice(half + j * stride + width, width).Clear();
                }
                if (denominator)
                {
                    // The row at y^rows wrapped onto the known constant row 1.
                    for (int i = 0; i < width; i += 8)
                        Store(ref tmp, i, Reduce(Vector256.Create(P2) - Load(ref tmp, i)));
                    tmp = Mod(tmp) + 2 * scale;
                    if (tmp >= P2) tmp -= P2;
                }
                ForwardUpper(ref src, half, tree);
            }

            // P and Q enter with x degree < H/4 and 4 and 5 rows respectively.
            // The loop leaves only 8 coefficients per row, at stride 16.
            internal static void Project(Span<uint> p, Span<uint> q)
            {
                int n = p.Length;
                if (n != q.Length || n < 256 || n > 1 << T.MaxLog || !System.Numerics.BitOperations.IsPow2(n))
                    throw new ArgumentException();
                var r = GetTree(n);
                Leaves(p, false, Part.Lower);
                Leaves(q, false);
                // ProjectPairs scales by 2/R and Truncate by stride/8.
                // Track the common multiplier so only the final output and
                // the wrapped constant in Double need a scale correction.
                uint scale = 1;
                uint factor = Pow(2, P - 1 - 31);
                for (int stride = n / 16; ; stride /= 2)
                {
                    ProjectPairs(p, q, r);
                    if (stride == 16) break;
                    scale = Mul(Mul(scale, scale), Mul(factor, (uint)(stride / 8)));
                    Double(p, stride, r, scale, false);
                    Double(q, stride, r, scale, true);
                }
                Leaves(p[..(n / 2)], true);
                Leaves(q[..(n / 2)], true);
                uint norm = Pow(Mul(2, Mul(scale, scale)), P - 2);
                Scale(p[..(n / 2)], p[..(n / 2)], norm, P, false);
                Scale(q[..(n / 2)], q[..(n / 2)], norm, P, false);
                q.Slice(1, 7).CopyTo(q[(n / 2 + 1)..]);
                q[..8].Clear();
                q[0] = 1;
            }

            // The first half of the longer bit-reversed transform is exactly
            // the current spectrum. Only evaluate the missing roots.
            static void Extend(Span<uint> a, Tree tree)
            {
                int half = a.Length / 2;
                a[..half].CopyTo(a[half..]);
                Leaves(a[half..], true, Part.Full, false);
                ForwardUpper(ref a[0], half, tree);
            }

            internal static long Halve(Span<uint> p, Span<uint> q, long index)
            {
                int n = p.Length;
                if (n != q.Length || n < 64 || n > 1 << T.MaxLog || !System.Numerics.BitOperations.IsPow2(n))
                    throw new ArgumentException();
                var r = GetTree(n);
                Leaves(p, false, Part.Lower);
                Leaves(q, false, Part.Lower);
                while (true)
                {
                    ProjectPairs(p, q, r, (index & 1) != 0);
                    index >>= 1;
                    if (index < n / 4) break;
                    Extend(p, r);
                    Extend(q, r);
                }
                // Both polynomials carry the same nonzero scale, which cancels.
                Leaves(p[..(n / 2)], true, Part.Lower);
                Leaves(q[..(n / 2)], true, Part.Lower);
                return index;
            }

            // x < 2P, so the signed difference x - P fits in int.
            [MethodImpl(Inline)]
            static uint Mod(uint x) => unchecked(x - P + ((uint)((int)(x - P) >> 31) & P));

            [MethodImpl(Inline)]
            static uint Half(uint x) => (x + (x & 1) * P) >> 1;

            [MethodImpl(Inline)]
            static void Tiny(Span<uint> a, Span<uint> buffer, bool rev)
            {
                if (a.Length == 2)
                {
                    uint s = Mod(a[0] + a[1]), t = Mod(a[0] + P - a[1]);
                    buffer[0] = rev ? Half(s) : s;
                    buffer[1] = rev ? Half(t) : t;
                    return;
                }
                uint u = Mod(a[0] + a[2]), v = Mod(a[1] + a[3]);
                uint x = Mod(a[0] + P - a[2]), y = Mul(a[1] + P - a[3], rev ? InverseI : I);
                a[0] = Mod(u + v);
                a[1] = Mod(x + y);
                a[2] = Mod(u + P - v);
                a[3] = Mod(x + P - y);
                if (rev)
                    for (int j = 0; j < 4; ++j) a[j] = Mul(a[j], P - (P - 1) / 4);
            }

            // Same Stockham layout without vector intrinsics. For the final
            // radix-2 or radix-4 pass the source and destination may coincide.
            [MethodImpl(Optimize)]
            static void Scalar(Span<uint> a, Span<uint> b, uint step, bool rev)
            {
                unchecked
                {
                    int n = a.Length, m = n / 4, width = 1;
                    var result = (System.Numerics.BitOperations.Log2((uint)n) & 1) != 0 ? b : a;
                    uint imag = rev ? InverseI : I;
                    while (width <= m)
                    {
                        uint w = 1;
                        if (width == m) b = result;
                        for (int off = 0; off < m; off += width)
                        {
                            uint w2 = Mul(w, w), w3 = Mul(w, w2);
                            for (int i = 0; i < width; ++i)
                            {
                                int p = off + i, q = 4 * off + i;
                                uint x = a[p], y = a[p + m], z = a[p + 2 * m], t = a[p + 3 * m];
                                uint u = Mod(x + z), v = Mod(y + t);
                                uint r = Mod(x + P - z), s = Mul(y + P - t, imag);
                                b[q] = Mod(u + v);
                                b[q + width] = Mul(r + s, w);
                                b[q + 2 * width] = Mul(u + P - v, w2);
                                b[q + 3 * width] = Mul(r + P - s, w3);
                            }
                            w = Mul(w, step);
                        }
                        step = Mul(step, step);
                        step = Mul(step, step);
                        width *= 4;
                        var tmp = a; a = b; b = tmp;
                    }
                    if (width == n / 2)
                    {
                        for (int i = 0; i < width; ++i)
                        {
                            uint u = a[i], v = a[i + width];
                            result[i] = Mod(u + v);
                            result[i + width] = Mod(u + P - v);
                        }
                    }
                    if (rev)
                    {
                        uint scale = P - (P - 1) / (uint)n;
                        for (int i = 0; i < n; ++i) result[i] = Mul(result[i], scale);
                    }
                }
            }

            [MethodImpl(Optimize)]
            internal static void Run(ref Span<uint> a, ref Span<uint> buffer, bool rev, bool half = false)
            {
                int n = a.Length;
                if (n <= 1) return;
                if (!System.Numerics.BitOperations.IsPow2(n) || n > 1 << T.MaxLog)
                    throw new ArgumentOutOfRangeException(nameof(a));
                if (buffer.Length < n || a.Overlaps(buffer.Slice(0, n)))
                    throw new ArgumentException("NTT scratch must contain n disjoint elements.", nameof(buffer));

                int log = System.Numerics.BitOperations.Log2((uint)n);
                if (n <= 4)
                {
                    Tiny(a, buffer, rev);
                }
                else if (!Avx2.IsSupported)
                    Scalar(a, buffer, GetPlan(log, rev).Root, rev);
                else if (n < 32)
                    Small(ref a[0], ref (n == 8 ? ref buffer[0] : ref a[0]), n, GetPlan(log, rev).First, rev);
                else
                {
                    var plan = GetPlan(log, rev);
                    var imag = new Factor(rev ? InverseI : I);
                    ref uint src = ref a[0];
                    ref uint dst = ref buffer[0];
                    PackedPass(ref src, ref dst, n, plan, imag, false, half);
                    PackedPass(ref dst, ref src, n, plan, imag, true);
                    int width = 16;
                    uint step = plan.Step16;
                    // Use one or two more Stockham passes before splitting. Their
                    // parity puts src opposite the final destination for large n.
                    int limit = n >= 1 << 17 ? ((log & 1) == 0 ? 64 : 256) : n;
                    while (width < n / 4 && width < limit)
                    {
                        Pass(ref src, ref dst, n, width, step, imag, width, 4);
                        ref uint t = ref src; src = ref dst; dst = ref t;
                        width *= 4;
                        step = Mul(step, step);
                        step = Mul(step, step);
                    }
                    if (width < n / 4)
                        Split(ref src, ref dst, n, n, width, width, step, imag, rev);
                    else
                        // The last pass may run in place to match the original span swap parity.
                        LastPass(ref src, ref ((log & 1) == 0 ? ref a[0] : ref buffer[0]), n, width, width, imag, rev);
                }
                if ((log & 1) != 0)
                {
                    var tmp = a; a = buffer; buffer = tmp;
                }
            }
        }
    }
    ////end
}
