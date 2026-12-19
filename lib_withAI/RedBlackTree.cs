using System;
using System.Collections.Generic;
using System.Numerics;
using System.Runtime.Intrinsics;
using System.Runtime.CompilerServices;

namespace LibraryWithAI
{
    ////start
    class LIB_RedBlackTree
    {
        internal struct NoValue { }
        public static LIB_RedBlackTree<long, long, long> CreateRangeUpdateRangeMin() => new(long.MaxValue, Math.Min, (x, y, c) => y);
        public static LIB_RedBlackTree<long, long, long> CreateRangeAddRangeMin() => new(long.MaxValue, 0, Math.Min, (x, y, c) => x + y, (x, y) => x + y);
        public static LIB_RedBlackTree<long, long, long> CreateRangeUpdateRangeMax() => new(long.MinValue, Math.Max, (x, y, c) => y);
        public static LIB_RedBlackTree<long, long, long> CreateRangeAddRangeMax() => new(long.MinValue, 0, Math.Max, (x, y, c) => x + y, (x, y) => x + y);
        public static LIB_RedBlackTree<long, long, long> CreateRangeUpdateRangeSum() => new(0, (x, y) => x + y, (x, y, c) => y * c);
        public static LIB_RedBlackTree<long, long, long> CreateRangeAddRangeSum() => new(0, 0, (x, y) => x + y, (x, y, c) => x + y * c, (x, y) => x + y);
    }

    // Rank-augmented AVL tree for arbitrary range actions.
    class LIB_RedBlackTree<Key, ValueT, ValueE> where ValueE : IEquatable<ValueE>
    {
        sealed class Node
        {
            internal Key Key;
            internal ValueT Value, Aggregate;
            internal ValueE Lazy;
            internal Node Left, Right;
            internal int Size;
            internal byte Height;
            internal bool Pending;
        }

        readonly Func<ValueT, ValueT, ValueT> f;
        readonly Func<ValueT, ValueE, int, ValueT> g;
        readonly Func<ValueE, ValueE, ValueE> h;
        readonly ValueT ti;
        readonly ValueE ei;
        readonly Comparison<Key> compare;
        readonly bool assignment;
        bool aggregate;
        static readonly Node Empty = new Node();
        Node root = Empty, free;

        public LIB_RedBlackTree(ValueT ti, ValueE ei, Func<ValueT, ValueT, ValueT> f, Func<ValueT, ValueE, int, ValueT> g, Func<ValueE, ValueE, ValueE> h, Comparison<Key> c, bool ope = true)
        {
            this.ti = ti;
            this.ei = ei;
            this.f = f;
            this.g = g;
            this.h = h;
            compare = c;
            aggregate = ope && f != null;
        }

        public LIB_RedBlackTree(ValueT ti, ValueE ei, Func<ValueT, ValueT, ValueT> f, Func<ValueT, ValueE, int, ValueT> g, Func<ValueE, ValueE, ValueE> h)
            : this(ti, ei, f, g, h, null) { }

        // The assignment factories have no reserved value: every long is a valid assignment.
        internal LIB_RedBlackTree(ValueT ti, Func<ValueT, ValueT, ValueT> f, Func<ValueT, ValueE, int, ValueT> g)
            : this(ti, default, f, g, null, null) { assignment = true; }

        public bool Any() => root != Empty;
        public long Count => root.Size;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int Compare(Key x, Key y) => compare == null ? Comparer<Key>.Default.Compare(x, y) : compare(x, y);

        // Aggregate already includes Lazy. Push only before descending into
        // values or changing children.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Apply(Node n, ValueE action)
        {
            n.Aggregate = g(n.Aggregate, action, n.Size);
            if (n.Size == 1) n.Value = n.Aggregate;
            else
            {
                if (n.Pending && !assignment)
                {
                    n.Lazy = h(n.Lazy, action);
                    n.Pending = !EqualityComparer<ValueE>.Default.Equals(n.Lazy, ei);
                }
                else
                {
                    n.Lazy = action;
                    n.Pending = true;
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Push(Node n)
        {
            if (n.Pending) Propagate(n);
        }

        void Propagate(Node n)
        {
            n.Value = g(n.Value, n.Lazy, 1);
            if (n.Left != Empty) Apply(n.Left, n.Lazy);
            if (n.Right != Empty) Apply(n.Right, n.Lazy);
            n.Pending = false;
            if (RuntimeHelpers.IsReferenceOrContainsReferences<ValueE>()) n.Lazy = default;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Pull(Node n)
        {
            ValueT value = n.Value;
            if (n.Left != Empty) value = f(n.Left.Aggregate, value);
            if (n.Right != Empty) value = f(value, n.Right.Aggregate);
            n.Aggregate = value;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Refresh(Node n)
        {
            var left = n.Left;
            var right = n.Right;
            n.Size = left.Size + 1 + right.Size;
            n.Height = (byte)(1 + Math.Max(left.Height, right.Height));
            if (aggregate) Pull(n);
        }

        Node RotateLeft(Node n)
        {
            var m = n.Right;
            Push(m);
            n.Right = m.Left;
            m.Left = n;
            Refresh(n);
            Refresh(m);
            return m;
        }

        Node RotateRight(Node n)
        {
            var m = n.Left;
            Push(m);
            n.Left = m.Right;
            m.Right = n;
            Refresh(n);
            Refresh(m);
            return m;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        Node Balance(Node n)
        {
            var left = n.Left;
            var right = n.Right;
            int diff = left.Height - right.Height;
            if (diff > 1)
            {
                if (left.Left.Height < left.Right.Height)
                {
                    Push(left);
                    n.Left = RotateLeft(n.Left);
                }
                return RotateRight(n);
            }
            if (diff < -1)
            {
                if (right.Right.Height < right.Left.Height)
                {
                    Push(right);
                    n.Right = RotateRight(n.Right);
                }
                return RotateLeft(n);
            }
            Refresh(n);
            return n;
        }

        public void Add(Key key, ValueT val)
        {
            var added = free;
            if (added == null) added = new Node();
            else free = added.Left;
            added.Left = added.Right = Empty;
            added.Key = key;
            added.Value = added.Aggregate = val;
            added.Size = added.Height = 1;
            root = Insert(root, key, added);
        }

        Node Insert(Node n, Key key, Node added)
        {
            if (n == Empty) return added;
            Push(n);
            if (Compare(key, n.Key) < 0)
            {
                var left = Insert(n.Left, key, added);
                if (left != n.Left) n.Left = left;
            }
            else
            {
                var right = Insert(n.Right, key, added);
                if (right != n.Right) n.Right = right;
            }
            return Balance(n);
        }

        public (Key Key, ValueT Value) Remove(Key key) => RemoveCore(key, -1);
        public (Key Key, ValueT Value) RemoveAt(long index)
        {
            if (index < 0 || index >= Count) throw new NullReferenceException();
            return RemoveCore(default, (int)index);
        }

        (Key Key, ValueT Value) RemoveCore(Key key, int index)
        {
            root = Erase(root, key, index, out Node n);
            var result = (n.Key, n.Value);
            if (RuntimeHelpers.IsReferenceOrContainsReferences<Key>()) n.Key = default;
            if (RuntimeHelpers.IsReferenceOrContainsReferences<ValueT>()) n.Value = n.Aggregate = default;
            if (RuntimeHelpers.IsReferenceOrContainsReferences<ValueE>()) n.Lazy = default;
            n.Right = null;
            n.Left = free;
            free = n;
            return result;
        }

        Node Erase(Node n, Key key, int index, out Node removed)
        {
            if (n == Empty) throw new NullReferenceException();
            Push(n);
            int d = index < 0 ? Compare(key, n.Key) : index - n.Left.Size;
            if (d < 0) n.Left = Erase(n.Left, key, index, out removed);
            else if (d > 0) n.Right = Erase(n.Right, key, index < 0 ? -1 : d - 1, out removed);
            else
            {
                removed = n;
                if (n.Left == Empty) return n.Right;
                if (n.Right == Empty) return n.Left;
                Node right = ExtractMin(n.Right, out Node successor);
                successor.Left = n.Left;
                successor.Right = right;
                return Balance(successor);
            }
            return Balance(n);
        }

        Node ExtractMin(Node n, out Node min)
        {
            Push(n);
            if (n.Left == Empty)
            {
                min = n;
                return n.Right;
            }
            n.Left = ExtractMin(n.Left, out min);
            return Balance(n);
        }

        public bool ContainsKey(Key key)
        {
            Node n = root;
            while (n != Empty)
            {
                int d = Compare(key, n.Key);
                if (d == 0) return true;
                n = d < 0 ? n.Left : n.Right;
            }
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        long Bound(Key key, bool upper)
        {
            Node n = root;
            int rank = 0;
            while (n != Empty)
            {
                if (Compare(key, n.Key) < (upper ? 0 : 1)) n = n.Left;
                else
                {
                    rank += n.Left.Size + 1;
                    n = n.Right;
                }
            }
            return rank;
        }

        public long LowerBound(Key key) => Bound(key, false);
        public long UpperBound(Key key) => Bound(key, true);

        public (Key Key, ValueT Value) this[long i]
        {
            get
            {
                if (i < 0 || i >= Count) throw new NullReferenceException();
                Node n = root;
                int k = (int)i;
                while (true)
                {
                    Push(n);
                    int d = k - n.Left.Size;
                    if (d == 0) return (n.Key, n.Value);
                    if (d < 0) n = n.Left;
                    else { k = d - 1; n = n.Right; }
                }
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        (Key Key, ValueT Value) Extreme(bool max)
        {
            if (root == Empty) throw new NullReferenceException();
            Node n = root;
            while (true)
            {
                Push(n);
                Node next = max ? n.Right : n.Left;
                if (next == Empty) return (n.Key, n.Value);
                n = next;
            }
        }

        public (Key Key, ValueT Value) Min() => Extreme(false);
        public (Key Key, ValueT Value) Max() => Extreme(true);

        public void ChangeValue(long i, ValueT v)
        {
            if (i < 0 || i >= Count) throw new NullReferenceException();
            Change(root, (int)i, v);
        }

        void Change(Node n, int k, ValueT value)
        {
            Push(n);
            int d = k - n.Left.Size;
            if (d < 0) Change(n.Left, k, value);
            else if (d > 0) Change(n.Right, d - 1, value);
            else n.Value = value;
            if (aggregate) Pull(n);
        }

        // With ope:false the caller can use only the ordered collection.
        // If a range operation is later requested, initialize the aggregates once.
        void EnableAggregation()
        {
            BuildAggregates(root);
            aggregate = true;
        }

        void BuildAggregates(Node n)
        {
            if (n.Left != Empty) BuildAggregates(n.Left);
            if (n.Right != Empty) BuildAggregates(n.Right);
            Pull(n);
        }

        public void Update(long l, long r, ValueE val)
        {
            l = Math.Max(0, l);
            r = Math.Min(Count, r);
            if (l >= r || (!assignment && EqualityComparer<ValueE>.Default.Equals(val, ei))) return;
            if (!aggregate) EnableAggregation();
            Update(root, (int)l, (int)r, val);
        }

        void Update(Node n, int l, int r, ValueE val)
        {
            if (l == 0 && r == n.Size) { Apply(n, val); return; }
            Push(n);
            int k = n.Left.Size;
            if (l < k)
            {
                if (l == 0 && r >= k) Apply(n.Left, val);
                else Update(n.Left, l, Math.Min(k, r), val);
            }
            if (l <= k && k < r) n.Value = g(n.Value, val, 1);
            if (k + 1 < r)
            {
                if (l <= k + 1 && r == n.Size) Apply(n.Right, val);
                else Update(n.Right, Math.Max(0, l - k - 1), r - k - 1, val);
            }
            Pull(n);
        }

        public ValueT Query(long l, long r)
        {
            l = Math.Max(0, l);
            r = Math.Min(Count, r);
            if (l >= r) return ti;
            if (!aggregate) EnableAggregation();
            return Query(root, (int)l, (int)r);
        }

        ValueT Query(Node n, int l, int r)
        {
            while (true)
            {
                if (l == 0 && r == n.Size) return n.Aggregate;
                Push(n);
                int k = n.Left.Size;
                if (r <= k) { n = n.Left; continue; }
                if (l > k) { n = n.Right; l -= k + 1; r -= k + 1; continue; }
                var result = n.Value;
                // Fold the left suffix from right to left, then the right
                // prefix from left to right. f need not commute.
                r -= k + 1;
                Node a = n.Left;
                while (l < k)
                {
                    if (l == 0) { result = f(a.Aggregate, result); break; }
                    Push(a);
                    int s = a.Left.Size;
                    if (l <= s)
                    {
                        if (a.Right != Empty) result = f(a.Right.Aggregate, result);
                        result = f(a.Value, result);
                        k = s;
                        a = a.Left;
                    }
                    else
                    {
                        l -= s + 1;
                        k -= s + 1;
                        a = a.Right;
                    }
                }
                Node b = n.Right;
                while (r > 0)
                {
                    if (r == b.Size) { result = f(result, b.Aggregate); break; }
                    Push(b);
                    int s = b.Left.Size;
                    if (r > s)
                    {
                        if (b.Left != Empty) result = f(result, b.Left.Aggregate);
                        result = f(result, b.Value);
                        r -= s + 1;
                        b = b.Right;
                    }
                    else b = b.Left;
                }
                return result;
            }
        }

        public (Key Key, ValueT Value)[] List()
        {
            var result = new (Key, ValueT)[root.Size];
            if (root != Empty) Write(root, 0, result);
            return result;
        }

        void Write(Node n, int offset, (Key, ValueT)[] result)
        {
            Push(n);
            if (n.Left != Empty) Write(n.Left, offset, result);
            offset += n.Left.Size;
            result[offset] = (n.Key, n.Value);
            if (n.Right != Empty) Write(n.Right, offset + 1, result);
        }
    }

    // B+ tree. The keys in a branch are the actual maxima of its children.
    // Start[i] counts entries before child i. Leaves store keys contiguously.
    class LIB_RedBlackTree<Key, Value>
    {
        const int Fanout = 16, LeafSize = 32;
        static bool HasValues => typeof(Value) != typeof(LIB_RedBlackTree.NoValue);

        sealed class Node
        {
            internal int Count;
            internal readonly Key[] Keys;
            internal readonly Value[] Values;
            internal readonly Node[] Children;
            internal readonly int[] Start;
            internal Node NextFree;

            internal Node(bool leaf)
            {
                // One spare slot for bottom-up splitting.
                Keys = new Key[(leaf ? LeafSize : Fanout) + 1];
                if (leaf)
                {
                    if (HasValues) Values = new Value[LeafSize + 1];
                }
                else
                {
                    Children = new Node[Fanout + 1];
                    Start = new int[Fanout + 2];
                }
            }

            internal void Rebuild()
            {
                if (Children == null) return;
                int total = 0;
                for (int i = 0; i < Count; ++i)
                {
                    var child = Children[i];
                    Keys[i] = child.Keys[child.Count - 1];
                    total += child.Children == null ? child.Count : child.Start[child.Count];
                    Start[i + 1] = total;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            internal (Key Key, Value Value) Get(int i) => (Keys[i], HasValues ? Values[i] : default);
        }

        readonly Comparison<Key> compare;
        Node root, first, last, freeLeaves, freeBranches;
        int count;

        public LIB_RedBlackTree(Comparison<Key> c) { compare = c; }
        public LIB_RedBlackTree() { }
        public long Count => count;
        public bool Any() => count != 0;

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int Compare(Key x, Key y) => compare == null ? Comparer<Key>.Default.Compare(x, y) : compare(x, y);

        // Only fixed-size arrays are scanned. Both capacities are multiples of
        // the vector width. Ignore lanes beyond the last live key in a block.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static uint Matches<T>(ref T start, int offset, Vector256<T> target, bool upper)
        {
            var block = Vector256.LoadUnsafe(ref start, (nuint)offset);
            return (upper ? Vector256.GreaterThan(block, target) : Vector256.GreaterThanOrEqual(block, target))
                .ExtractMostSignificantBits();
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int SearchVector<T>(ref T start, int length, T key, bool upper)
        {
            var target = Vector256.Create(key);
            int w = Vector256<T>.Count;
            for (int i = 0; i < length; i += 16)
            {
                uint bits = Matches(ref start, i, target, upper) |
                           (Matches(ref start, i + w, target, upper) << w);
                if (w == 4)
                {
                    bits |= Matches(ref start, i + 8, target, upper) << 8;
                    bits |= Matches(ref start, i + 12, target, upper) << 12;
                }
                if (bits != 0) return Math.Min(length, i + BitOperations.TrailingZeroCount(bits));
            }
            return length;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int Search(Node n, Key key, bool upper)
        {
            if (Vector256.IsHardwareAccelerated && compare == null &&
                (typeof(Key) == typeof(int) || typeof(Key) == typeof(long) ||
                 typeof(Key) == typeof(uint) || typeof(Key) == typeof(ulong)))
                return SearchVector(ref n.Keys[0], n.Count, key, upper);

            int lo = 0, hi = n.Count;
            while (lo < hi)
            {
                int m = (lo + hi) >> 1;
                if (Compare(key, n.Keys[m]) < (upper ? 0 : 1)) hi = m;
                else lo = m + 1;
            }
            return lo;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static int ChildAt(Node n, ref int index)
        {
            int i;
            if (Vector256.IsHardwareAccelerated)
                i = SearchVector(ref n.Start[1], n.Count, index, true);
            else
            {
                i = 0;
                while (n.Start[i + 1] <= index) ++i;
            }
            index -= n.Start[i];
            return i;
        }

        // Increment/decrement all prefix sums after the modified child.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void ShiftStarts(Node n, int child, int delta)
        {
            var a = n.Start;
            if (Vector256.IsHardwareAccelerated)
            {
                var threshold = Vector256.Create(child);
                var change = Vector256.Create(delta);
                var lo = Vector256.GreaterThanOrEqual(Vector256.Create(0, 1, 2, 3, 4, 5, 6, 7), threshold);
                var hi = Vector256.GreaterThanOrEqual(Vector256.Create(8, 9, 10, 11, 12, 13, 14, 15), threshold);
                (Vector256.LoadUnsafe(ref a[1]) + (lo & change)).StoreUnsafe(ref a[1]);
                (Vector256.LoadUnsafe(ref a[9]) + (hi & change)).StoreUnsafe(ref a[9]);
            }
            else for (int i = child + 1; i <= n.Count; ++i) a[i] += delta;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        long Bound(Key key, bool upper)
        {
            var n = root;
            int rank = 0;
            while (n != null)
            {
                int i = Search(n, key, upper);
                if (n.Children == null) return rank + i;
                rank += n.Start[i];
                if (i == n.Count) break;
                n = n.Children[i];
            }
            return rank;
        }

        public long LowerBound(Key key) => Bound(key, false);
        public long UpperBound(Key key) => Bound(key, true);

        public bool ContainsKey(Key key)
        {
            var n = root;
            while (n != null)
            {
                int i = Search(n, key, false);
                if (i == n.Count) return false;
                if (n.Children == null) return Compare(key, n.Keys[i]) == 0;
                n = n.Children[i];
            }
            return false;
        }

        public (Key Key, Value Value) this[long i]
        {
            get
            {
                if (i < 0 || i >= count) throw new NullReferenceException();
                var n = root;
                int k = (int)i;
                while (n.Children != null) n = n.Children[ChildAt(n, ref k)];
                return n.Get(k);
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public (Key Key, Value Value) Min() => count == 0 ? throw new NullReferenceException() : first.Get(0);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public (Key Key, Value Value) Max() => count == 0 ? throw new NullReferenceException() : last.Get(last.Count - 1);

        Node Rent(bool leaf)
        {
            ref Node head = ref (leaf ? ref freeLeaves : ref freeBranches);
            var n = head;
            if (n == null) return new Node(leaf);
            head = n.NextFree;
            n.NextFree = null;
            return n;
        }

        static void Truncate(Node n, int size)
        {
            int len = n.Count - size;
            if (RuntimeHelpers.IsReferenceOrContainsReferences<Key>()) Array.Clear(n.Keys, size, len);
            if (n.Children != null) Array.Clear(n.Children, size, len);
            else if (HasValues && RuntimeHelpers.IsReferenceOrContainsReferences<Value>()) Array.Clear(n.Values, size, len);
            n.Count = size;
        }

        void Recycle(Node n)
        {
            Truncate(n, 0);
            ref Node head = ref (n.Children == null ? ref freeLeaves : ref freeBranches);
            n.NextFree = head;
            head = n;
        }

        // Branch keys and offsets are rebuilt from the children after a move.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static void Copy(Node src, int a, Node dst, int b, int len)
        {
            if (src.Children != null) Array.Copy(src.Children, a, dst.Children, b, len);
            else
            {
                src.Keys.AsSpan(a, len).CopyTo(dst.Keys.AsSpan(b));
                if (HasValues) src.Values.AsSpan(a, len).CopyTo(dst.Values.AsSpan(b));
            }
        }

        Node Split(Node n)
        {
            var next = Rent(n.Children == null);
            int half = n.Count >> 1;
            next.Count = n.Count - half;
            Copy(n, half, next, 0, next.Count);
            Truncate(n, half);
            n.Rebuild();
            next.Rebuild();
            if (n == last) last = next;
            return next;
        }

        public void Add(Key key, Value val)
        {
            if (root == null) root = first = last = new Node(true);
            var split = Insert(root, key, val);
            if (split != null)
            {
                var top = Rent(false);
                top.Count = 2;
                top.Children[0] = root;
                top.Children[1] = split;
                top.Rebuild();
                root = top;
            }
            ++count;
        }

        Node Insert(Node n, Key key, Value val)
        {
            int i = Search(n, key, true);
            if (n.Children == null)
            {
                if (i != n.Count) Copy(n, i, n, i + 1, n.Count - i);
                n.Keys[i] = key;
                if (HasValues) n.Values[i] = val;
                return ++n.Count > LeafSize ? Split(n) : null;
            }
            bool extends = i == n.Count;
            if (extends) --i;
            var split = Insert(n.Children[i], key, val);
            if (split == null)
            {
                if (extends) n.Keys[i] = key;
                ShiftStarts(n, i, 1);
                return null;
            }
            ++i;
            Copy(n, i, n, i + 1, n.Count - i);
            n.Children[i] = split;
            if (++n.Count > Fanout) return Split(n);
            n.Rebuild();
            return null;
        }

        // Leave some slack after a merge to avoid repeated splits on churn.
        void Repair(Node parent, int i)
        {
            if (i == parent.Count - 1) --i;
            var a = parent.Children[i];
            var b = parent.Children[i + 1];
            int capacity = a.Children == null ? LeafSize : Fanout;
            int total = a.Count + b.Count;
            if (total <= capacity * 3 / 4)
            {
                Copy(b, 0, a, a.Count, b.Count);
                a.Count = total;
                if (last == b) last = a;
                Recycle(b);
                Copy(parent, i + 2, parent, i + 1, parent.Count - i - 2);
                Truncate(parent, parent.Count - 1);
            }
            else
            {
                int move = (total >> 1) - a.Count;
                if (move > 0)
                {
                    Copy(b, 0, a, a.Count, move);
                    Copy(b, move, b, 0, b.Count - move);
                    a.Count += move;
                    Truncate(b, b.Count - move);
                }
                else
                {
                    Copy(b, 0, b, -move, b.Count);
                    Copy(a, a.Count + move, b, 0, -move);
                    b.Count -= move;
                    Truncate(a, a.Count + move);
                }
                b.Rebuild();
            }
            a.Rebuild();
            parent.Rebuild();
        }

        public (Key Key, Value Value) Remove(Key key) => Erase(key, -1);
        public (Key Key, Value Value) RemoveAt(long index)
        {
            if (index < 0 || index >= count) throw new NullReferenceException();
            return Erase(default, (int)index);
        }

        (Key Key, Value Value) Erase(Key key, int index)
        {
            var item = Erase(root, key, index);
            if (root.Children != null && root.Count == 1)
            {
                var old = root;
                root = old.Children[0];
                Recycle(old);
            }
            --count;
            return item;
        }

        (Key Key, Value Value) Erase(Node n, Key key, int index)
        {
            if (n.Children == null)
            {
                int pos = index;
                if (pos < 0)
                {
                    pos = Search(n, key, false);
                    if (pos == n.Count || Compare(key, n.Keys[pos]) != 0) throw new NullReferenceException();
                }
                var item = n.Get(pos);
                if (pos + 1 < n.Count) Copy(n, pos + 1, n, pos, n.Count - pos - 1);
                Truncate(n, n.Count - 1);
                return item;
            }
            int i = index < 0 ? Search(n, key, false) : ChildAt(n, ref index);
            if (i == n.Count) throw new NullReferenceException();
            var child = n.Children[i];
            var result = Erase(child, key, index);
            if (child.Count < (child.Children == null ? LeafSize : Fanout) / 4)
                Repair(n, i);
            else
            {
                n.Keys[i] = child.Keys[child.Count - 1];
                ShiftStarts(n, i, -1);
            }
            return result;
        }

        public (Key Key, Value Value)[] List()
        {
            var result = new (Key, Value)[count];
            if (count != 0) Write(root, 0, result, null);
            return result;
        }

        internal Key[] Keys()
        {
            var result = new Key[count];
            if (count != 0) Write(root, 0, null, result);
            return result;
        }

        static void Write(Node n, int offset, (Key, Value)[] pairs, Key[] keys)
        {
            if (n.Children != null)
            {
                for (int i = 0; i < n.Count; ++i) Write(n.Children[i], offset + n.Start[i], pairs, keys);
            }
            else if (keys != null) Array.Copy(n.Keys, 0, keys, offset, n.Count);
            else for (int i = 0; i < n.Count; ++i) pairs[offset + i] = n.Get(i);
        }
    }

    class LIB_RedBlackTree<T>
    {
        readonly LIB_RedBlackTree<T, LIB_RedBlackTree.NoValue> tree;
        public LIB_RedBlackTree(Comparison<T> c) { tree = new(c); }
        public LIB_RedBlackTree() { tree = new(); }
        public void Add(T val) => tree.Add(val, default);
        public T Remove(T val) => tree.Remove(val).Key;
        public T RemoveAt(long index) => tree.RemoveAt(index).Key;
        public T this[long i] => tree[i].Key;
        public bool ContainsKey(T val) => tree.ContainsKey(val);
        public long UpperBound(T val) => tree.UpperBound(val);
        public long LowerBound(T val) => tree.LowerBound(val);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T Min() => tree.Min().Key;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T Max() => tree.Max().Key;
        public bool Any() => tree.Any();
        public long Count => tree.Count;
        public T[] List() => tree.Keys();
    }
    ////end
}
