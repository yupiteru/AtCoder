using System;
using System.Numerics;
using System.Runtime.CompilerServices;

namespace LibraryWithAI
{
    ////start
    // Dynamic connectivity on a simple undirected graph. Cut returns true only
    // for a disconnection. The non-generic version has no vertex-value storage.
    class LIB_DynamicConnectivity
    {
        internal readonly struct NoValue { }
        readonly LIB_DynamicConnectivity<NoValue> graph;

        public LIB_DynamicConnectivity(long n) => graph = new(n, default, null);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void Link(long s, long t) => graph.Link(s, t);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool Cut(long s, long t) => graph.Cut(s, t);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsSame(long s, long t) => graph.IsSame(s, t);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public long Size(long s) => graph.Size(s);
    }

    // Eager component aggregates. f is a commutative monoid operation with
    // identity ei. Query just finds the root and reads its aggregate.
    class LIB_DynamicConnectivity<T>
    {
        // Maintain a hierarchy of Euler tour forests (Holm-de Lichtenberg-Thorup).
        // F[i] contains the tree edges of level >= i. A non-tree edge is stored
        // only at its own level. Only F[0] needs vertex values and aggregates.
        readonly Forest first;
        readonly Forest[] levels;
        // The JIT can eliminate all aggregate work for the NoValue specialization.
        static bool HasValues => typeof(T) != typeof(LIB_DynamicConnectivity.NoValue);
        readonly int count;

        // One stable ID per live edge. Top points to its highest pair of tour
        // nodes, or is zero for an edge in the two intrusive adjacency lists.
        struct Edge
        {
            public int U, V, HashNext, Level, Top;
            public int PrevU, NextU, PrevV, NextV;
        }
        Edge[] edges;
        int[] buckets;
        int used, free;
        readonly ulong salt = (ulong)Random.Shared.NextInt64();

        public LIB_DynamicConnectivity(long n, T ei, Func<T, T, T> f)
        {
            count = checked((int)n);
            if (count < 0) throw new ArgumentOutOfRangeException(nameof(n));
            levels = new Forest[BitOperations.Log2((uint)count) + 1];
            first = levels[0] = new Forest(count, true, ei, f);

            int capacity = (int)BitOperations.RoundUpToPowerOf2((uint)Math.Max(count, 8));
            buckets = new int[capacity];
            edges = new Edge[capacity + 1];
        }

        // Zero is the null node. Vertices 1..count have the same ID at all levels.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int Vertex(long index)
        {
            if (unchecked((ulong)index) >= (uint)count) throw new IndexOutOfRangeException();
            return (int)index + 1;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public bool IsSame(long s, long t) => first.CachedRoot(Vertex(s)) == first.CachedRoot(Vertex(t));

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public long Size(long s) => first.Nodes[first.CachedRoot(Vertex(s))].Size;

        public T this[long index]
        {
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            get => first.Values[Vertex(index)];
            set => first.Update(Vertex(index), value);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public T Query(long s)
        {
            int root = first.CachedRoot(Vertex(s));
            if (first.Sums != null) return first.Sums[root];
            // A legacy caller may explicitly pass null for connectivity only.
            if (first.Nodes[root].Size == 1) return first.Values[root];
            throw new InvalidOperationException("Query requires a component aggregation function.");
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int Bucket(int u, int v)
        {
            unchecked
            {
                ulong key = (((ulong)u << 32) | (uint)v) ^ salt;
                key = (key ^ (key >> 30)) * 0xbf58476d1ce4e5b9UL;
                return (int)(key ^ (key >> 32)) & (buckets.Length - 1);
            }
        }

        // Return the link pointing at this ID, so deletion needs just one lookup.
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        ref int Find(int u, int v)
        {
            ref int id = ref buckets[Bucket(u, v)];
            while (id != 0)
            {
                ref var e = ref edges[id];
                if (e.U == u && e.V == v) break;
                id = ref e.HashNext;
            }
            return ref id;
        }

        void Grow()
        {
            buckets = new int[buckets.Length * 2];
            Array.Resize(ref edges, buckets.Length + 1);
            // Called only when the free list is empty.
            for (int id = 1; id <= used; ++id)
            {
                ref var e = ref edges[id];
                ref int bucket = ref buckets[Bucket(e.U, e.V)];
                e.HashNext = bucket;
                bucket = id;
            }
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public void Link(long s, long t)
        {
            if (s == t) return;
            int u = Vertex(s), v = Vertex(t);
            if (u > v) (u, v) = (v, u);
            ref int slot = ref Find(u, v);
            if (slot != 0) return;

            int id = free;
            if (id != 0) free = edges[id].HashNext;
            else
            {
                if (used == buckets.Length)
                {
                    Grow();
                    slot = ref Find(u, v);
                }
                id = ++used;
            }
            ref var e = ref edges[id];
            e = new Edge { U = u, V = v };
            slot = id;
            if (first.Isolated(u) || first.Isolated(v) || first.CachedRoot(u) != first.CachedRoot(v))
                e.Top = first.Join(u, v, id, 0);
            else
                AddNonTree(first, id);
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        public bool Cut(long s, long t)
        {
            if (s == t) return false;
            int u = Vertex(s), v = Vertex(t);
            if (u > v) (u, v) = (v, u);
            ref int entry = ref Find(u, v);
            int id = entry;
            if (id == 0) return false;
            ref var e = ref edges[id];
            entry = e.HashNext;
            e.HashNext = free;
            free = id;

            int top = e.Top;
            if (top == 0)
            {
                RemoveNonTree(levels[e.Level], id);
                return false;
            }

            int replacement = 0;
            for (int i = e.Level; i >= 0; --i)
            {
                var forest = levels[i];
                int small = forest.Cut(top, out top);
                if (replacement == 0 && (forest.Nodes[small].Info & Incident) != 0)
                    replacement = Reconnect(forest, i, small);
            }
            if (replacement == 0) return true;

            ref var edge = ref edges[replacement];
            for (int i = 0; i <= edge.Level; ++i)
                edge.Top = levels[i].Join(edge.U, edge.V, i == edge.Level ? replacement : 0, edge.Top);
            return false;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static ref int Next(ref Edge e, int x) => ref (e.U == x ? ref e.NextU : ref e.NextV);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        static ref int Prev(ref Edge e, int x) => ref (e.U == x ? ref e.PrevU : ref e.PrevV);

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        int Push(Forest forest, int x, int id)
        {
            int head = forest.Nodes[x].Item >> 2;
            if (head != 0) Prev(ref edges[head], x) = id;
            forest.SetHead(x, id);
            return head;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void AddNonTree(Forest forest, int id)
        {
            ref var e = ref edges[id];
            e.PrevU = e.PrevV = 0;
            e.NextU = Push(forest, e.U, id);
            e.NextV = Push(forest, e.V, id);
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Unlink(Forest forest, int x, int prev, int next)
        {
            if (prev == 0) forest.SetHead(x, next);
            else Next(ref edges[prev], x) = next;
            if (next != 0) Prev(ref edges[next], x) = prev;
        }

        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void RemoveNonTree(Forest forest, int id)
        {
            ref var e = ref edges[id];
            Unlink(forest, e.U, e.PrevU, e.NextU);
            Unlink(forest, e.V, e.PrevV, e.NextV);
        }

        // A small bounded search often finds a crossing before promotions.
        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        int Probe(Forest forest, int root, int x, ref int budget)
        {
            ref var a = ref forest.Nodes[x];
            if ((a.Item & Incident) != 0)
            {
                int id = a.Item >> 2;
                do
                {
                    ref var e = ref edges[id];
                    if (forest.Root(e.U ^ e.V ^ x) != root) return id;
                    if (--budget == 0) return 0;
                    id = Next(ref e, x);
                } while (id != 0);
            }
            if ((forest.Nodes[a.Left].Info & Incident) != 0)
            {
                int id = Probe(forest, root, a.Left, ref budget);
                if (id != 0 || budget == 0) return id;
            }
            return (forest.Nodes[a.Right].Info & Incident) != 0
                ? Probe(forest, root, a.Right, ref budget) : 0;
        }

        [MethodImpl(MethodImplOptions.AggressiveOptimization)]
        int Reconnect(Forest forest, int level, int small)
        {
            int budget = 16;
            int candidate = Probe(forest, small, small, ref budget);
            if (candidate != 0)
            {
                RemoveNonTree(forest, candidate);
                return candidate;
            }
            // If the budget was not exhausted, every incident edge is internal.
            // Otherwise promote the smaller tree before moving internal edges.
            if (budget != 0) return 0;

            var higher = levels[level + 1] ??= new Forest(count, false);
            if ((forest.Nodes[small].Info & Exact) != 0)
                Promote(forest.Nodes, small, higher);
            do
            {
                int x = forest.FindIncident(small);
                int id = forest.Nodes[x].Item >> 2;
                do
                {
                    ref var e = ref edges[id];
                    int y = e.U ^ e.V ^ x;
                    RemoveNonTree(forest, id);
                    if (forest.Root(y) != small) return id;

                    ++e.Level;
                    AddNonTree(higher, id);
                    id = forest.Nodes[x].Item >> 2;
                } while (id != 0);
            } while ((forest.Nodes[small].Info & Incident) != 0);
            return 0;
        }

        // Higher-level edges already span parts of this component. Promote only
        // the missing ones. The smaller side has at most n / 2^(level + 1) vertices.
        void Promote(Node[] nodes, int x, Forest higher)
        {
            ref var a = ref nodes[x];
            a.Info &= ~Exact;
            if ((a.Item & Exact) != 0)
            {
                int id = a.Item >> 2;
                ref var e = ref edges[id];
                a.Item = 0;
                ++e.Level;
                e.Top = higher.Join(e.U, e.V, id, e.Top);
            }
            if ((nodes[a.Left].Info & Exact) != 0) Promote(nodes, a.Left, higher);
            if ((nodes[a.Right].Info & Exact) != 0) Promote(nodes, a.Right, higher);
        }

        // A tour is an implicit treap with one token per vertex and two per tree
        // edge. Item stores (ID << 2) | local flags. Info stores subtree vertex
        // count above the two low bits, and the OR of the two search flags.
        const int Incident = 1, Exact = 2, Flags = Incident | Exact;
        struct Node
        {
            public int Parent, Left, Right;
            public uint Priority;
            public int Item, Info;
            public readonly int Size
            {
                [MethodImpl(MethodImplOptions.AggressiveInlining)]
                get => Info >>> 2;
            }
        }

        sealed class Forest
        {
            public Node[] Nodes;
            public readonly T[] Values, Sums;
            readonly Func<T, T, T> f;
            readonly int n;
            int last, free, whole;
            // Cache roots across lookups until the spanning forest changes.
            readonly (uint Stamp, int Root)[] cache;
            uint stamp = 1;
            int lookups;
            uint random = (uint)Random.Shared.Next(1, int.MaxValue);

            public Forest(int n, bool baseLevel, T ei = default, Func<T, T, T> f = null)
            {
                this.n = last = n;
                if (baseLevel)
                {
                    cache = new (uint, int)[n + 1];
                    if (HasValues)
                    {
                        this.f = f;
                        Values = new T[n + 1];
                        Array.Fill(Values, ei);
                        if (f != null)
                        {
                            Sums = new T[n + 1];
                            Array.Fill(Sums, ei);
                        }
                    }
                }
                int pairs = baseLevel ? Math.Max(0, n - 1) : Math.Max(n >> 3, Math.Min(n, 16));
                Nodes = new Node[n + 1 + pairs * 2];
                for (int x = 1; x <= n; ++x)
                {
                    Nodes[x].Info = 1 << 2;
                    Nodes[x].Priority = Priority() | 0x80000000u;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            uint Priority()
            {
                random ^= random << 13;
                random ^= random >> 17;
                return random ^= random << 5;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool Isolated(int x) => Nodes[x].Parent == 0 && Nodes[x].Size == 1;

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public int CachedRoot(int x)
            {
                if (whole != 0) return whole;
                // Avoid writing the cache when links and cuts alternate.
                if (lookups < 8)
                {
                    ++lookups;
                    return Root(x);
                }
                ref var memo = ref cache[x];
                if (memo.Stamp != stamp) memo = (stamp, Root(x));
                return memo.Root;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            void Invalidate()
            {
                lookups = 0;
                if (unchecked(++stamp) == 0 && cache != null)
                {
                    Array.Clear(cache);
                    stamp = 1;
                }
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public int Root(int x)
            {
                var a = Nodes;
                while (a[x].Parent != 0) x = a[x].Parent;
                return x;
            }

            // Arc priorities are below vertex priorities. An arc-rooted subtree
            // contains no vertices, so only IDs 1..n need aggregate slots.
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            void PullValue(int x, ref Node a)
            {
                T value = Values[x];
                if (unchecked((uint)(a.Left - 1)) < (uint)n) value = f(Sums[a.Left], value);
                if (unchecked((uint)(a.Right - 1)) < (uint)n) value = f(value, Sums[a.Right]);
                Sums[x] = value;
            }

            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            public void Update(int x, T value)
            {
                Values[x] = value;
                if (f == null) return;
                do
                {
                    ref var a = ref Nodes[x];
                    PullValue(x, ref a);
                    x = a.Parent;
                } while (x != 0);
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            void Pull(int x, ref Node a)
            {
                int l = Nodes[a.Left].Info, r = Nodes[a.Right].Info;
                int self = (int)(a.Priority >> 31) << 2;
                int size = unchecked((l & ~Flags) + (r & ~Flags) + self);
                // A split can only remove a prefix or suffix. If the vertex
                // count did not change, only arcs were added or removed.
                if (HasValues && f != null && (a.Info & ~Flags) != size)
                    PullValue(x, ref a);
                a.Info = size | ((l | r | a.Item) & Flags);
            }

            // A list change affects only the incidence flag, never the aggregate.
            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            public void SetHead(int x, int id)
            {
                var nodes = Nodes;
                int item = id == 0 ? 0 : (id << 2) | Incident;
                int old = nodes[x].Item;
                nodes[x].Item = item;
                if (((old ^ item) & Incident) == 0) return;
                while (x != 0)
                {
                    ref var a = ref nodes[x];
                    int flag = (a.Item | nodes[a.Left].Info | nodes[a.Right].Info) & Incident;
                    if ((a.Info & Incident) == flag) break;
                    a.Info ^= Incident;
                    x = a.Parent;
                }
            }

            public int FindIncident(int x)
            {
                var nodes = Nodes;
                while ((nodes[x].Item & Incident) == 0)
                {
                    ref var a = ref nodes[x];
                    x = (nodes[a.Left].Info & Incident) != 0 ? a.Left : a.Right;
                }
                return x;
            }

            // The union's size and flags are already known before descending.
            // This makes merge a single forward pass with no stack or pull phase.
            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            int Merge(int l, int r)
            {
                var nodes = Nodes;
                int root = 0, parent = 0;
                ref int slot = ref root;
                do
                {
                    ref var a = ref nodes[l];
                    ref var b = ref nodes[r];
                    int info = unchecked((a.Info & ~Flags) + (b.Info & ~Flags))
                        | ((a.Info | b.Info) & Flags);
                    // Both input sums are still intact. Save the concatenation
                    // on the winning root before advancing down its boundary.
                    if (HasValues && f != null && l <= n && r <= n)
                        Sums[a.Priority > b.Priority ? l : r] = f(Sums[l], Sums[r]);
                    if (a.Priority > b.Priority)
                    {
                        a.Info = info;
                        a.Parent = parent;
                        slot = parent = l;
                        slot = ref a.Right;
                        l = slot;
                    }
                    else
                    {
                        b.Info = info;
                        b.Parent = parent;
                        slot = parent = r;
                        slot = ref b.Left;
                        r = slot;
                    }
                } while (l != 0 && r != 0);
                // Exactly one remaining subtree is nonempty.
                slot = l | r;
                nodes[slot].Parent = parent;
                return root;
            }

            // Split at a known token by walking up, without computing its rank.
            // With an incoming arc, keep x at the start of r after the arc.
            // Without one, remove the token at x.
            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            int Split(int x, int incoming, out int l, out int r)
            {
                var nodes = Nodes;
                ref var token = ref nodes[x];
                l = token.Left;
                r = token.Right;
                if (incoming != 0)
                {
                    token.Left = incoming;
                    nodes[incoming].Parent = x;
                    Pull(x, ref token);
                    r = x;
                }
                int p = token.Parent;
                while (p != 0)
                {
                    ref var a = ref nodes[p];
                    if (a.Left == x)
                    {
                        a.Left = r;
                        if (r != 0) nodes[r].Parent = p;
                        r = p;
                    }
                    else
                    {
                        a.Right = l;
                        if (l != 0) nodes[l].Parent = p;
                        l = p;
                    }
                    Pull(p, ref a);
                    x = p;
                    p = a.Parent;
                }
                if (l != 0) nodes[l].Parent = 0;
                if (r != 0) nodes[r].Parent = 0;
                return x;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            int Reroot(int x, int incoming)
            {
                Split(x, incoming, out int l, out int r);
                return l == 0 ? r : Merge(r, l);
            }

            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            public int Join(int u, int v, int exactId, int down)
            {
                Invalidate();
                int p = free;
                if (p != 0) free = Nodes[p].Parent;
                else
                {
                    p = last + 1;
                    last += 2;
                    if (last >= Nodes.Length)
                        Array.Resize(ref Nodes, n + 1 + Math.Min(2 * (n - 1), 2 * (Nodes.Length - n - 1)));
                }
                int flag = exactId == 0 ? 0 : Exact;
                Nodes[p] = new Node { Priority = Priority() >> 1, Item = (exactId << 2) | flag, Info = flag };
                // The reverse arc links to the same edge one level below.
                Nodes[p + 1] = new Node { Priority = Priority() >> 1, Item = down << 2 };

                // An arc always fits directly below its destination vertex.
                // Splice it into the split instead of doing two extra merges.
                int root = Merge(Reroot(u, p + 1), Reroot(v, p));
                if (Nodes[root].Size == n) whole = root;
                return p;
            }

            [MethodImpl(MethodImplOptions.AggressiveOptimization)]
            public int Cut(int p, out int down)
            {
                Invalidate();
                whole = 0;
                down = Nodes[p + 1].Item >> 2;
                Split(p, 0, out int a, out int b);
                int root = Split(p + 1, 0, out int c, out int d);
                // The reverse arc may precede the forward arc after a reroot.
                int inner, left, right;
                if (root == a) (left, inner, right) = (c, d, b);
                else (left, inner, right) = (a, c, d);
                int outer = left == 0 ? right : right == 0 ? left : Merge(left, right);
                Nodes[p].Parent = free;
                free = p;
                return Nodes[inner].Size < Nodes[outer].Size ? inner : outer;
            }
        }
    }
    ////end
}
