using System;

namespace RunwaySort.Core
{
    // Search support for BoardSolver: copying, compact serialization, move enumeration, hashing and the heuristic.
    // Kept beside the rules so it reads the same arrays the rules write, with no accessor overhead.
    public sealed partial class BoardState
    {
        /// <summary>Bytes needed by <see cref="WriteTo"/>.</summary>
        public const int SerializedSize = MaxRamps * MaxCapacity + MaxRamps * 4 + 6;

        /// <summary>Upper bound on moves returned by <see cref="GetMoves"/>.</summary>
        public const int MaxMoves = MaxRamps * MaxCapacity * (MaxRamps - 1);

        // Per-level tables, immutable after Load and shared by reference between copies.
        int[] _queueBlocks;   // [q] = color blocks in queue ramps q..end
        int[] _queueColors;   // [q * 10 + color] = models of that color in queue ramps q..end

        // Scratch (one BoardState is only ever used from one thread).
        readonly ulong[] _hashCodes = new ulong[MaxRamps];
        readonly int[] _anchors = new int[DressColors.Count + 1];
        readonly int[] _onBoard = new int[DressColors.Count + 1];

        void BuildQueueTables()
        {
            int q = _level.queue.Length;
            _queueBlocks = new int[q + 1];
            _queueColors = new int[(q + 1) * 10];
            for (int i = q - 1; i >= 0; i--)
            {
                ModelDef[] models = _level.queue[i].models;
                int blocks = 0;
                for (int m = 0; m < models.Length; m++)
                {
                    if (m == 0 || models[m].covered || models[m - 1].covered || models[m].color != models[m - 1].color) blocks++;
                }
                _queueBlocks[i] = _queueBlocks[i + 1] + blocks;
                for (int c = 0; c < 10; c++) _queueColors[i * 10 + c] = _queueColors[(i + 1) * 10 + c];
                for (int m = 0; m < models.Length; m++) _queueColors[i * 10 + (int)models[m].color]++;
            }
        }

        public void CopyFrom(BoardState other)
        {
            Buffer.BlockCopy(other._cells, 0, _cells, 0, _cells.Length);
            Buffer.BlockCopy(other._count, 0, _count, 0, MaxRamps);
            Buffer.BlockCopy(other._door, 0, _door, 0, MaxRamps);
            Buffer.BlockCopy(other._lockType, 0, _lockType, 0, MaxRamps);
            Buffer.BlockCopy(other._lockParam, 0, _lockParam, 0, MaxRamps);
            Array.Copy(other._id, _id, MaxRamps);
            _level = other._level;
            _capacity = other._capacity;
            _goal = other._goal;
            _rampCount = other._rampCount;
            _queueIndex = other._queueIndex;
            _collections = other._collections;
            _collectedMask = other._collectedMask;
            _nextId = other._nextId;
            _extraRampUsed = other._extraRampUsed;
            _queueBlocks = other._queueBlocks;
            _queueColors = other._queueColors;
        }

        /// <summary>Writes the dynamic part of the state (no ramp ids) into a flat buffer.</summary>
        public void WriteTo(byte[] dst, int offset)
        {
            const int cells = MaxRamps * MaxCapacity;
            Buffer.BlockCopy(_cells, 0, dst, offset, cells);
            offset += cells;
            Buffer.BlockCopy(_count, 0, dst, offset, MaxRamps);
            offset += MaxRamps;
            Buffer.BlockCopy(_door, 0, dst, offset, MaxRamps);
            offset += MaxRamps;
            Buffer.BlockCopy(_lockType, 0, dst, offset, MaxRamps);
            offset += MaxRamps;
            Buffer.BlockCopy(_lockParam, 0, dst, offset, MaxRamps);
            offset += MaxRamps;
            dst[offset] = (byte)_rampCount;
            dst[offset + 1] = (byte)_queueIndex;
            dst[offset + 2] = (byte)_collections;
            dst[offset + 3] = _extraRampUsed ? (byte)1 : (byte)0;
            dst[offset + 4] = (byte)_collectedMask;
            dst[offset + 5] = (byte)(_collectedMask >> 8);
        }

        /// <summary>Restores a state written by <see cref="WriteTo"/>; level data comes from <paramref name="shared"/>.</summary>
        public void ReadFrom(BoardState shared, byte[] src, int offset)
        {
            const int cells = MaxRamps * MaxCapacity;
            Buffer.BlockCopy(src, offset, _cells, 0, cells);
            offset += cells;
            Buffer.BlockCopy(src, offset, _count, 0, MaxRamps);
            offset += MaxRamps;
            Buffer.BlockCopy(src, offset, _door, 0, MaxRamps);
            offset += MaxRamps;
            Buffer.BlockCopy(src, offset, _lockType, 0, MaxRamps);
            offset += MaxRamps;
            Buffer.BlockCopy(src, offset, _lockParam, 0, MaxRamps);
            offset += MaxRamps;
            _rampCount = src[offset];
            _queueIndex = src[offset + 1];
            _collections = src[offset + 2];
            _extraRampUsed = src[offset + 3] != 0;
            _collectedMask = src[offset + 4] | (src[offset + 5] << 8);
            _level = shared._level;
            _capacity = shared._capacity;
            _goal = shared._goal;
            _nextId = shared._nextId;
            _queueBlocks = shared._queueBlocks;
            _queueColors = shared._queueColors;
        }

        /// <summary>
        /// Legal moves worth searching. Prunes moves that cannot help: carrying a whole line to an identical empty
        /// ramp, trying more than one of several identical empty ramps, and splitting a same-color run unless the
        /// whole run would not fit on the target.
        /// </summary>
        public int GetMoves(BoardMove[] buffer)
        {
            int n = 0;
            for (int from = 0; from < _rampCount; from++)
            {
                int cnt = _count[from];
                if (cnt == 0 || _lockType[from] != 0) continue;
                int fb = from * MaxCapacity;
                int min = MinGrabIndex(from);
                for (int index = min; index < cnt; index++)
                {
                    byte color = _cells[fb + index];
                    int len = cnt - index;
                    bool midRun = index > min && _cells[fb + index - 1] == color;
                    int emptyDoorsSeen = 0;
                    for (int to = 0; to < _rampCount; to++)
                    {
                        if (to == from || _lockType[to] != 0) continue;
                        int tn = _count[to];
                        if (tn + len > _capacity) continue;
                        if (tn == 0)
                        {
                            if (midRun) continue;
                            if (index == 0 && _door[to] == _door[from]) continue;
                            int bit = 1 << _door[to];
                            if ((emptyDoorsSeen & bit) != 0) continue;
                            emptyDoorsSeen |= bit;
                        }
                        else
                        {
                            if (_cells[to * MaxCapacity + tn - 1] != color) continue;
                            if (midRun)
                            {
                                int runStart = index;
                                while (runStart > min && _cells[fb + runStart - 1] == color) runStart--;
                                if (tn + (cnt - runStart) <= _capacity) continue;
                            }
                        }
                        buffer[n++] = new BoardMove(from, index, to);
                    }
                }
            }
            return n;
        }

        /// <summary>Order-independent 64-bit hash: two boards that differ only in ramp order hash the same.</summary>
        public ulong Hash()
        {
            for (int r = 0; r < _rampCount; r++)
            {
                int n = _count[r];
                ulong code = (ulong)(uint)n | ((ulong)_door[r] << 3) | ((ulong)_lockType[r] << 7) | ((ulong)_lockParam[r] << 9);
                int b = r * MaxCapacity;
                int shift = 13;
                for (int i = 0; i < n; i++)
                {
                    byte c = _cells[b + i];
                    code |= (ulong)(uint)((c & ColorMask) | ((c & CoveredFlag) != 0 ? 0x10 : 0)) << shift;
                    shift += 5;
                }
                // insertion sort
                int j = r - 1;
                while (j >= 0 && _hashCodes[j] > code)
                {
                    _hashCodes[j + 1] = _hashCodes[j];
                    j--;
                }
                _hashCodes[j + 1] = code;
            }

            ulong h = 0x9E3779B97F4A7C15UL ^ ((ulong)_queueIndex << 16) ^ ((ulong)_collections << 8) ^ (ulong)_rampCount
                ^ ((ulong)(uint)_collectedMask << 24);
            for (int r = 0; r < _rampCount; r++)
            {
                h ^= _hashCodes[r];
                h *= 0xBF58476D1CE4E5B9UL;
                h ^= h >> 31;
            }
            h *= 0x94D049BB133111EBUL;
            h ^= h >> 29;
            return h;
        }

        /// <summary>
        /// Estimated moves left: every same-color block needs at least one move, except a block already sitting at
        /// the door end of a ramp it could clear through. Blocks on ramps still in the queue count too, so the value
        /// does not jump when a ramp rolls in.
        /// </summary>
        public int Heuristic()
        {
            int h = _queueBlocks[_queueIndex];
            Array.Clear(_anchors, 0, _anchors.Length);
            Array.Clear(_onBoard, 0, _onBoard.Length);

            for (int r = 0; r < _rampCount; r++)
            {
                int n = _count[r];
                if (n == 0) continue;
                int b = r * MaxCapacity;
                byte prev = _cells[b];
                _onBoard[prev & ColorMask]++;
                int blocks = 1;
                for (int i = 1; i < n; i++)
                {
                    byte c = _cells[b + i];
                    _onBoard[c & ColorMask]++;
                    if (c != prev || (c & CoveredFlag) != 0) blocks++;
                    prev = c;
                }
                h += blocks;

                byte first = _cells[b];
                if ((first & CoveredFlag) == 0)
                {
                    if (_door[r] == first) _anchors[first]++;
                }
            }

            int qo = _queueIndex * 10;
            for (int c = 1; c <= DressColors.Count; c++)
            {
                if (_anchors[c] == 0) continue;
                int sets = (_onBoard[c] + _queueColors[qo + c] + _capacity - 1) / _capacity;
                h -= Math.Min(_anchors[c], sets);
            }
            return h;
        }
    }
}
