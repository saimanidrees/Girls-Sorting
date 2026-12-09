using System;
using System.Collections.Generic;
using System.Threading;

namespace RunwaySort.Core
{
    /// <summary>
    /// Greedy best-first search over <see cref="BoardState"/>. Used three ways: the level baker proves every level
    /// solvable, the Stylist Hint asks for the first move of a solution, and the fail check can ask whether a
    /// position is already lost. One instance owns its buffers and is reused across calls; it is not thread-safe,
    /// so give each thread its own.
    /// </summary>
    public sealed class BoardSolver
    {
        public struct Result
        {
            /// <summary>A winning line was found.</summary>
            public bool solved;
            /// <summary>The whole reachable space was searched without a win (the position is lost).</summary>
            public bool exhausted;
            public bool cancelled;
            public int nodes;
            /// <summary>Length of the winning line found (not necessarily the shortest).</summary>
            public int moves;
            /// <summary>First move of the winning line, in the start state's slot numbering.</summary>
            public BoardMove first;
        }

        const int Stride = BoardState.SerializedSize;

        byte[] _arena = Array.Empty<byte>();
        int[] _parent = Array.Empty<int>();
        int[] _move = Array.Empty<int>();
        long[] _heapKey = Array.Empty<long>();
        int[] _heapNode = Array.Empty<int>();
        int _heapCount;
        int _nodeCount;

        readonly HashSet<ulong> _visited = new HashSet<ulong>();
        readonly BoardState _current = new BoardState();
        readonly BoardState _child = new BoardState();
        readonly BoardMove[] _moves = new BoardMove[BoardState.MaxMoves];

        /// <param name="start">Position to solve. Not modified.</param>
        /// <param name="maxNodes">Search budget: positions stored before giving up.</param>
        /// <param name="path">Optional; receives the winning line.</param>
        public Result Solve(BoardState start, int maxNodes, List<BoardMove> path = null, CancellationToken cancel = default(CancellationToken))
        {
            var result = new Result();
            if (path != null) path.Clear();
            if (start.IsWon)
            {
                result.solved = true;
                return result;
            }

            EnsureCapacity(maxNodes);
            _visited.Clear();
            _heapCount = 0;
            _nodeCount = 0;

            _visited.Add(start.Hash());
            int root = AddNode(start, -1, default(BoardMove));
            Push(start.Heuristic(), root);

            int expansions = 0;
            while (_heapCount > 0)
            {
                if ((++expansions & 0xFF) == 0 && cancel.IsCancellationRequested)
                {
                    result.cancelled = true;
                    result.nodes = _nodeCount;
                    return result;
                }

                int node = Pop();
                _current.ReadFrom(start, _arena, node * Stride);
                int moveCount = _current.GetMoves(_moves);

                for (int i = 0; i < moveCount; i++)
                {
                    BoardMove m = _moves[i];
                    _child.CopyFrom(_current);
                    _child.TryMove(m.from, m.index, m.to);

                    if (_child.IsWon)
                    {
                        result.solved = true;
                        result.nodes = _nodeCount;
                        BuildPath(node, m, path, ref result);
                        return result;
                    }

                    if (!_visited.Add(_child.Hash())) continue;
                    if (_nodeCount >= maxNodes)
                    {
                        result.nodes = _nodeCount;
                        return result;
                    }
                    int childNode = AddNode(_child, node, m);
                    Push(_child.Heuristic(), childNode);
                }
            }

            result.exhausted = true;
            result.nodes = _nodeCount;
            return result;
        }

        /// <summary>
        /// Cheap fallback when the search runs out of budget: the legal move whose resulting position looks best.
        /// Returns false if there is no legal move at all.
        /// </summary>
        public bool BestGreedyMove(BoardState start, out BoardMove best)
        {
            best = default(BoardMove);
            int count = start.GetMoves(_moves);
            int bestScore = int.MaxValue;
            for (int i = 0; i < count; i++)
            {
                BoardMove m = _moves[i];
                _child.CopyFrom(start);
                _child.TryMove(m.from, m.index, m.to);
                int score = _child.IsWon ? int.MinValue : _child.Heuristic() - 4 * (_child.Collections - start.Collections);
                if (score < bestScore)
                {
                    bestScore = score;
                    best = m;
                }
            }
            return count > 0;
        }

        void BuildPath(int node, BoardMove last, List<BoardMove> path, ref Result result)
        {
            int moves = 1;
            BoardMove first = last;
            if (path != null) path.Add(last);
            while (_parent[node] >= 0)
            {
                first = Unpack(_move[node]);
                if (path != null) path.Add(first);
                node = _parent[node];
                moves++;
            }
            if (path != null) path.Reverse();
            result.moves = moves;
            result.first = first;
        }

        int AddNode(BoardState state, int parent, BoardMove move)
        {
            int n = _nodeCount++;
            state.WriteTo(_arena, n * Stride);
            _parent[n] = parent;
            _move[n] = move.from | (move.index << 8) | (move.to << 16);
            return n;
        }

        static BoardMove Unpack(int packed)
        {
            return new BoardMove(packed & 0xFF, (packed >> 8) & 0xFF, (packed >> 16) & 0xFF);
        }

        void EnsureCapacity(int maxNodes)
        {
            int needed = maxNodes + 1;
            if (_parent.Length >= needed) return;
            _arena = new byte[needed * Stride];
            _parent = new int[needed];
            _move = new int[needed];
            _heapKey = new long[needed];
            _heapNode = new int[needed];
        }

        // Min-heap. Lower heuristic first; among equals the most recently added node first, which makes the search
        // plunge depth-first along promising lines instead of sweeping a plateau breadth-first.
        void Push(int heuristic, int node)
        {
            long key = ((long)heuristic << 32) | (uint)(int.MaxValue - node);
            int i = _heapCount++;
            while (i > 0)
            {
                int p = (i - 1) >> 1;
                if (_heapKey[p] <= key) break;
                _heapKey[i] = _heapKey[p];
                _heapNode[i] = _heapNode[p];
                i = p;
            }
            _heapKey[i] = key;
            _heapNode[i] = node;
        }

        int Pop()
        {
            int top = _heapNode[0];
            int last = --_heapCount;
            long key = _heapKey[last];
            int node = _heapNode[last];
            int i = 0;
            while (true)
            {
                int c = i * 2 + 1;
                if (c >= last) break;
                if (c + 1 < last && _heapKey[c + 1] < _heapKey[c]) c++;
                if (_heapKey[c] >= key) break;
                _heapKey[i] = _heapKey[c];
                _heapNode[i] = _heapNode[c];
                i = c;
            }
            _heapKey[i] = key;
            _heapNode[i] = node;
            return top;
        }
    }
}
