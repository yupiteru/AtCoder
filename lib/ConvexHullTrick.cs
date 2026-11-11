using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using static System.Math;
using System.Text;
using System.Threading;
using System.Globalization;
using System.Runtime.CompilerServices;
using System.Diagnostics.CodeAnalysis;

namespace Library
{
    ////start
    class LIB_ConvexHullTrickRangeQuery
    {
        public const long INF = 1000000000000000000;
        struct Line : IEquatable<Line>
        {
            public long a;
            public long b;
            public Line(long a, long b)
            {
                this.a = a;
                this.b = b;
            }

            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public long f(long x)
            {
                return a * x + b;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public void Add(long c)
            {
                if (b >= INF || c >= INF)
                {
                    a = 0;
                    b = INF;
                }
                else
                {
                    b += c;
                }
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public bool Equals(Line other) => a == other.a && b == other.b;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public override bool Equals(object obj) => this.Equals((Line)obj);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public override int GetHashCode() => (a * 31 + b).GetHashCode();
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static bool operator ==(Line lhs, Line rhs) => lhs.Equals(rhs);
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public static bool operator !=(Line lhs, Line rhs) => !(lhs == rhs);
        }
        static readonly Line INF_LINE = new Line(0, INF);
        struct Node
        {
            public int left;
            public int right;
            public Line line;
            public long lazy;
            public long min;
            public long minLeft;
        }
        List<Node> nodeList = new List<Node>();
        int root;
        long xl;
        long xr;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        bool Compare(Line l0, Line l1, long x) => l0.f(x) <= l1.f(x);
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void PushLine(int nodeIdx, long l, long r)
        {
            var node = nodeList[nodeIdx];
            if (node.line == INF_LINE) return;
            var m = (l + r) / 2;
            node.left = AddLine(node.left, node.line, l, m);
            node.right = AddLine(node.right, node.line, m, r);
            node.line = INF_LINE;
            nodeList[nodeIdx] = node;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void AddLazy(int nodeIdx, long c)
        {
            if (nodeIdx == 0) return;
            var node = nodeList[nodeIdx];
            node.line.Add(c);
            node.lazy = Min(node.lazy + c, INF);
            node.min = Min(node.min + c, INF);
            nodeList[nodeIdx] = node;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void PushLazy(int nodeIdx, long l, long r)
        {
            var node = nodeList[nodeIdx];
            if (node.lazy == 0) return;
            AddLazy(node.left, node.lazy);
            AddLazy(node.right, node.lazy);
            node.lazy = 0;
            nodeList[nodeIdx] = node;
        }
        int AddLine(int nodeIdx, Line line, long l, long r)
        {
            if (r <= l) return 0;
            if (nodeIdx == 0)
            {
                var node = new Node();
                node.line = line;
                var lv = line.f(l);
                var rv = line.f(r - 1);
                if (rv < lv)
                {
                    node.min = rv;
                    node.minLeft = r - 1;
                }
                else
                {
                    node.min = lv;
                    node.minLeft = l;
                }
                nodeIdx = nodeList.Count;
                nodeList.Add(node);
            }
            else
            {
                var m = (l + r) / 2;
                PushLazy(nodeIdx, l, r);
                var node = nodeList[nodeIdx];
                var left = Compare(line, node.line, l);
                var mid = Compare(line, node.line, m);
                var right = Compare(line, node.line, r);
                if (mid)
                {
                    {
                        var tmpv = line.f(l);
                        if (tmpv < node.min)
                        {
                            node.min = tmpv;
                            node.minLeft = l;
                        }
                        else if (tmpv == node.min)
                        {
                            node.minLeft = Min(node.minLeft, l);
                        }
                    }
                    {
                        var tmpv = line.f(r - 1);
                        if (tmpv < node.min)
                        {
                            node.min = tmpv;
                            node.minLeft = r - 1;
                        }
                        else if (tmpv == node.min)
                        {
                            node.minLeft = Min(node.minLeft, r - 1);
                        }
                    }
                    {
                        var tmpv = nodeList[node.right].min;
                        if (tmpv < node.min)
                        {
                            node.min = tmpv;
                            node.minLeft = nodeList[node.right].minLeft;
                        }
                        else if (tmpv == node.min)
                        {
                            node.minLeft = Min(node.minLeft, nodeList[node.right].minLeft);
                        }
                    }
                    {
                        var tmpv = nodeList[node.left].min;
                        if (tmpv < node.min)
                        {
                            node.min = tmpv;
                            node.minLeft = nodeList[node.left].minLeft;
                        }
                        else if (tmpv == node.min)
                        {
                            node.minLeft = Min(node.minLeft, nodeList[node.left].minLeft);
                        }
                    }
                    var t = node.line; node.line = line; line = t;
                }
                if (r - l > 1 && left != right)
                {
                    if (left != mid)
                    {
                        node.left = AddLine(node.left, line, l, m);
                        if (nodeList[node.left].min < node.min)
                        {
                            node.min = nodeList[node.left].min;
                            node.minLeft = nodeList[node.left].minLeft;
                        }
                        else if (nodeList[node.left].min == node.min)
                        {
                            node.minLeft = Min(node.minLeft, nodeList[node.left].minLeft);
                        }
                    }
                    else
                    {
                        node.right = AddLine(node.right, line, m, r);
                        if (nodeList[node.right].min < node.min)
                        {
                            node.min = nodeList[node.right].min;
                            node.minLeft = nodeList[node.right].minLeft;
                        }
                        else if (nodeList[node.right].min == node.min)
                        {
                            node.minLeft = Min(node.minLeft, nodeList[node.right].minLeft);
                        }
                    }
                }
                nodeList[nodeIdx] = node;
            }
            return nodeIdx;
        }
        int AddValue(long a, long b, int nodeIdx, long c, long l, long r)
        {
            if (r <= a || b <= l)
            {
                return nodeIdx;
            }
            if (a <= l && r <= b)
            {
                AddLazy(nodeIdx, c);
                return nodeIdx;
            }
            PushLazy(nodeIdx, l, r);
            PushLine(nodeIdx, l, r);
            if (nodeIdx == 0)
            {
                var tmp = new Node();
                nodeIdx = nodeList.Count;
                tmp.line = INF_LINE;
                tmp.min = INF;
                tmp.minLeft = l;
                nodeList.Add(tmp);
            }
            var node = nodeList[nodeIdx];
            var m = (l + r) / 2;
            node.left = AddValue(a, b, node.left, c, l, m);
            node.right = AddValue(a, b, node.right, c, m, r);

            {
                var tmpv = node.line.f(l);
                if (tmpv < node.min)
                {
                    node.min = tmpv;
                    node.minLeft = l;
                }
                else if (tmpv == node.min)
                {
                    node.minLeft = Min(node.minLeft, l);
                }
            }
            {
                var tmpv = node.line.f(r - 1);
                if (tmpv < node.min)
                {
                    node.min = tmpv;
                    node.minLeft = r - 1;
                }
                else if (tmpv == node.min)
                {
                    node.minLeft = Min(node.minLeft, r - 1);
                }
            }
            {
                var tmpv = nodeList[node.right].min;
                if (tmpv < node.min)
                {
                    node.min = tmpv;
                    node.minLeft = nodeList[node.right].minLeft;
                }
                else if (tmpv == node.min)
                {
                    node.minLeft = Min(node.minLeft, nodeList[node.right].minLeft);
                }
            }
            {
                var tmpv = nodeList[node.left].min;
                if (tmpv < node.min)
                {
                    node.min = tmpv;
                    node.minLeft = nodeList[node.left].minLeft;
                }
                else if (tmpv == node.min)
                {
                    node.minLeft = Min(node.minLeft, nodeList[node.left].minLeft);
                }
            }
            nodeList[nodeIdx] = node;
            return nodeIdx;
        }
        int AddSegmentLine(long a, long b, int nodeIdx, Line line, long l, long r)
        {
            if (r <= a || b <= l) return nodeIdx;
            if (a <= l && r <= b) return AddLine(nodeIdx, line, l, r);
            PushLazy(nodeIdx, l, r);
            if (nodeIdx == 0)
            {
                nodeIdx = nodeList.Count;
                var tmp = new Node();
                tmp.line = INF_LINE;
                tmp.min = INF;
                tmp.minLeft = l;
                nodeList.Add(tmp);
            }
            var node = nodeList[nodeIdx];
            var m = (l + r) / 2;
            node.left = AddSegmentLine(a, b, node.left, line, l, m);
            node.right = AddSegmentLine(a, b, node.right, line, m, r);

            {
                var tmpv = node.line.f(l);
                if (tmpv < node.min)
                {
                    node.min = tmpv;
                    node.minLeft = l;
                }
                else if (tmpv == node.min)
                {
                    node.minLeft = Min(node.minLeft, l);
                }
            }
            {
                var tmpv = node.line.f(r - 1);
                if (tmpv < node.min)
                {
                    node.min = tmpv;
                    node.minLeft = r - 1;
                }
                else if (tmpv == node.min)
                {
                    node.minLeft = Min(node.minLeft, r - 1);
                }
            }
            {
                var tmpv = nodeList[node.right].min;
                if (tmpv < node.min)
                {
                    node.min = tmpv;
                    node.minLeft = nodeList[node.right].minLeft;
                }
                else if (tmpv == node.min)
                {
                    node.minLeft = Min(node.minLeft, nodeList[node.right].minLeft);
                }
            }
            {
                var tmpv = nodeList[node.left].min;
                if (tmpv < node.min)
                {
                    node.min = tmpv;
                    node.minLeft = nodeList[node.left].minLeft;
                }
                else if (tmpv == node.min)
                {
                    node.minLeft = Min(node.minLeft, nodeList[node.left].minLeft);
                }
            }
            nodeList[nodeIdx] = node;
            return nodeIdx;
        }
        (long val, long leftIdx) QueryMin(long a, long b, int nodeIdx, long l, long r)
        {
            if (nodeIdx == 0) return (INF, -1);
            if (r <= a || b <= l) return (INF, -1);
            if (a <= l && r <= b) return (nodeList[nodeIdx].min, nodeList[nodeIdx].minLeft);
            PushLazy(nodeIdx, l, r);
            var m = (l + r) / 2;
            var node = nodeList[nodeIdx];
            var minVal = INF;
            var minPos = xr;
            {
                var tmpv = node.line.f(Max(a, l));
                if (tmpv < minVal)
                {
                    minVal = tmpv;
                    minPos = Max(a, l);
                }
                else if (tmpv == minVal)
                {
                    minPos = Min(minPos, Max(a, l));
                }
            }
            {
                var tmpv = node.line.f(Min(b, r) - 1);
                if (tmpv < minVal)
                {
                    minVal = tmpv;
                    minPos = Min(b, r) - 1;
                }
                else if (tmpv == minVal)
                {
                    minPos = Min(minPos, Min(b, r) - 1);
                }
            }
            {
                var tmpQuery = QueryMin(a, b, node.left, l, m);
                if (tmpQuery.val < minVal)
                {
                    minVal = tmpQuery.val;
                    minPos = tmpQuery.leftIdx;
                }
                else if (tmpQuery.val == minVal)
                {
                    minPos = Min(minPos, tmpQuery.leftIdx);
                }
            }
            {
                var tmpQuery = QueryMin(a, b, node.right, m, r);
                if (tmpQuery.val < minVal)
                {
                    minVal = tmpQuery.val;
                    minPos = tmpQuery.leftIdx;
                }
                else if (tmpQuery.val == minVal)
                {
                    minPos = Min(minPos, tmpQuery.leftIdx);
                }
            }
            return (minVal, minPos);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LIB_ConvexHullTrickRangeQuery(long leftLimit, long rightLimit)
        {
            var tmp = new Node();
            tmp.min = INF;
            tmp.minLeft = leftLimit;
            tmp.line = INF_LINE;
            nodeList.Add(tmp);
            xl = leftLimit;
            xr = rightLimit;
        }
        /// <summary>
        /// a_i := min(a_i, a*i + b) for i in [xl, xr)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddLine(long a, long b)
        {
            root = AddLine(root, new Line(a, b), xl, xr);
        }
        /// <summary>
        /// a_i := min(a_i, a*i + b) for i in [l, r)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddSegmentLine(long a, long b, long left, long right)
        {
            root = AddSegmentLine(left, right, root, new Line(a, b), xl, xr);
        }
        /// <summary>
        /// a_i := a_i + (a*i + b) for i in [l, r)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddValue(long c, long left, long right)
        {
            root = AddValue(left, right, root, c, xl, xr);
        }
        /// <summary>
        /// a_i := +∞ for i in [l, r)
        /// </summary>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void ResetValue(long left, long right)
        {
            root = AddValue(left, right, root, INF, xl, xr);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public (long val, long leftIdx) QueryMin(long l, long r)
        {
            return QueryMin(l, r, root, xl, xr);
        }
    }
    class LIB_ConvexHullTrickDouble
    {
        class Node
        {
            public Node left;
            public Node right;
            public double a;
            public double b;
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public Node(double a, double b)
            {
                this.a = a;
                this.b = b;
            }
            [MethodImpl(MethodImplOptions.AggressiveInlining)]
            public double f(double x)
            {
                return a * x + b;
            }
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        void Swap(Node x, Node y)
        {
            var t = x.a; x.a = y.a; y.a = t;
            var t2 = x.b; x.b = y.b; y.b = t2;
        }
        void AddLine(Node cur, Node nw, double l, double r)
        {
            while (true)
            {
                if (nw.f(l) < cur.f(l)) Swap(cur, nw);
                if (cur.f(r - 1) <= nw.f(r - 1)) break;
                var mid = (l + r) / 2;
                if (cur.f(mid) <= nw.f(mid))
                {
                    if (cur.right == null)
                    {
                        cur.right = nw;
                        break;
                    }
                    else
                    {
                        cur = cur.right;
                        l = mid;
                    }
                }
                else
                {
                    Swap(cur, nw);
                    if (cur.left == null)
                    {
                        cur.left = nw;
                        break;
                    }
                    else
                    {
                        cur = cur.left;
                        r = mid;
                    }
                }
            }
        }
        double Query(Node cur, double k, double l, double r)
        {
            var ans = double.MaxValue;
            while (cur != null)
            {
                ans = Min(ans, cur.f(k));
                var mid = (l + r) / 2;
                if (k < mid)
                {
                    cur = cur.left;
                    r = mid;
                }
                else
                {
                    cur = cur.right;
                    l = mid;
                }
            }
            return ans;
        }
        double lpos;
        double rpos;
        Node root;
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public LIB_ConvexHullTrickDouble(double leftLimit, double rightLimit)
        {
            root = new Node(0, double.MaxValue);
            lpos = leftLimit;
            rpos = rightLimit;
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public void AddLine(double a, double b)
        {
            var nw = new Node(a, b);
            AddLine(root, nw, lpos, rpos);
        }
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public double Query(double x)
        {
            return Query(root, x, lpos, rpos);
        }
    }
    ////end
}
