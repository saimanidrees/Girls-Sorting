using System;
using System.Collections.Generic;

namespace RunwaySort.Core
{
    /// <summary>A move in board coordinates: take the models from <c>index</c> to the end of ramp <c>from</c> and append them to ramp <c>to</c>.</summary>
    public struct BoardMove
    {
        public byte from;
        public byte index;
        public byte to;

        public BoardMove(int from, int index, int to)
        {
            this.from = (byte)from;
            this.index = (byte)index;
            this.to = (byte)to;
        }
    }

    public enum BoardEventType : byte
    {
        /// <summary>A covered model lost her garment bag. slot = model index, color = her dress.</summary>
        ModelRevealed,
        /// <summary>A full single-color ramp walked out. slot = ramp slot, color = collection color, value = collections so far.</summary>
        RampCollected,
        /// <summary>A count lock ticked down. value = collections still needed.</summary>
        LockProgress,
        LockOpened,
        /// <summary>The collected ramp left the board. slot = the slot it occupied; ramps to its right shift down by one.</summary>
        RampRemoved,
        /// <summary>A queued ramp rolled in. slot = its slot (always the last one), value = its index in the level queue.</summary>
        RampSpawned,
        LevelWon
    }

    /// <summary>What happened as a result of a move, in order. The view replays these; it never re-derives rules.</summary>
    public struct BoardEvent
    {
        public BoardEventType type;
        /// <summary>Stable id of the ramp concerned (survives slot shifts).</summary>
        public int rampId;
        public int slot;
        public int value;
        public DressColor color;
    }

    /// <summary>
    /// The authoritative rules of the sorting puzzle. Pure data plus logic: no Unity types, no allocation after
    /// construction, cheap to copy. The game, the hint solver and the level generator all run this same class, so a
    /// level the generator proved solvable is solvable under exactly the rules the player gets.
    ///
    /// Layout: up to <see cref="MaxRamps"/> ramps, each a line of up to <see cref="MaxCapacity"/> models.
    /// Index 0 is the model nearest the door; the last index is the end of the line, the one the player can reach.
    /// </summary>
    public sealed partial class BoardState
    {
        /// <summary>One row on screen: six ramps (LevelSpec.MaxStartRamps) plus one Extra Ramp.</summary>
        public const int MaxRamps = 7;
        public const int MaxCapacity = 6;

        const byte CoveredFlag = 0x80;
        const byte ColorMask = 0x0F;

        readonly byte[] _cells = new byte[MaxRamps * MaxCapacity];
        readonly byte[] _count = new byte[MaxRamps];
        readonly byte[] _door = new byte[MaxRamps];
        readonly byte[] _lockType = new byte[MaxRamps];
        readonly byte[] _lockParam = new byte[MaxRamps];
        readonly int[] _id = new int[MaxRamps];

        LevelDefinition _level;
        int _capacity;
        int _goal;
        int _rampCount;
        int _queueIndex;
        int _collections;
        /// <summary>Colors collected so far (bit per color): a VIP-locked ramp that rolls in later opens on arrival.</summary>
        int _collectedMask;
        int _nextId;
        bool _extraRampUsed;

        // ------------------------------------------------------------------ setup

        public void Load(LevelDefinition level)
        {
            if (level == null) throw new ArgumentNullException(nameof(level));
            if (level.capacity < 1 || level.capacity > MaxCapacity)
                throw new ArgumentException("Level " + level.level + ": capacity " + level.capacity + " is out of range.");
            if (level.startRamps.Length > MaxRamps)
                throw new ArgumentException("Level " + level.level + ": too many start ramps.");

            _level = level;
            _capacity = level.capacity;
            _goal = level.goal;
            _rampCount = 0;
            _queueIndex = 0;
            _collections = 0;
            _collectedMask = 0;
            _nextId = 1;
            _extraRampUsed = false;
            Array.Clear(_cells, 0, _cells.Length);
            Array.Clear(_count, 0, MaxRamps);

            for (int i = 0; i < level.startRamps.Length; i++) AppendRamp(level.startRamps[i]);
            // Invariant from here on: the last model of an unlocked ramp is never covered.
            for (int r = 0; r < _rampCount; r++) RevealLast(r, null);

            BuildQueueTables();
        }

        void AppendRamp(RampDef def)
        {
            int r = _rampCount++;
            int n = Math.Min(def.models.Length, _capacity);
            int b = r * MaxCapacity;
            for (int i = 0; i < n; i++)
                _cells[b + i] = (byte)((int)def.models[i].color | (def.models[i].covered ? CoveredFlag : 0));
            _count[r] = (byte)n;
            _door[r] = (byte)def.door;
            _lockType[r] = (byte)def.lockType;
            _lockParam[r] = def.lockType == LockType.Color ? (byte)def.lockColor
                : def.lockType == LockType.Count ? (byte)Math.Max(1, def.lockCount)
                : (byte)0;
            _id[r] = _nextId++;
        }

        // ------------------------------------------------------------------ queries

        public LevelDefinition Level { get { return _level; } }
        public int RampCount { get { return _rampCount; } }
        public int Capacity { get { return _capacity; } }
        public int Goal { get { return _goal; } }
        public int Collections { get { return _collections; } }
        public int QueueIndex { get { return _queueIndex; } }
        public int QueueRemaining { get { return _level == null ? 0 : _level.queue.Length - _queueIndex; } }
        public bool IsWon { get { return _collections >= _goal; } }
        public bool ExtraRampUsed { get { return _extraRampUsed; } }
        public bool CanAddExtraRamp { get { return !_extraRampUsed && _rampCount < MaxRamps && !IsWon; } }

        public int Count(int ramp) { return _count[ramp]; }
        public int FreeSpots(int ramp) { return _capacity - _count[ramp]; }
        public DressColor ColorAt(int ramp, int index) { return (DressColor)(_cells[ramp * MaxCapacity + index] & ColorMask); }
        public bool IsCovered(int ramp, int index) { return (_cells[ramp * MaxCapacity + index] & CoveredFlag) != 0; }
        public DressColor Door(int ramp) { return (DressColor)_door[ramp]; }
        public LockType LockOf(int ramp) { return (LockType)_lockType[ramp]; }
        public bool IsLocked(int ramp) { return _lockType[ramp] != 0; }
        public DressColor LockColor(int ramp) { return _lockType[ramp] == (byte)LockType.Color ? (DressColor)_lockParam[ramp] : DressColor.None; }
        public int LockCount(int ramp) { return _lockType[ramp] == (byte)LockType.Count ? _lockParam[ramp] : 0; }
        public int RampId(int ramp) { return _id[ramp]; }

        public int IndexOfRamp(int rampId)
        {
            for (int r = 0; r < _rampCount; r++)
                if (_id[r] == rampId) return r;
            return -1;
        }

        /// <summary>
        /// Smallest index the player may grab on this ramp. A covered model cannot be dragged and blocks everyone
        /// between her and the door, so it is one past the last covered model. Equals Count when nothing can move.
        /// </summary>
        public int MinGrabIndex(int ramp)
        {
            int n = _count[ramp];
            if (_lockType[ramp] != 0) return n;
            int b = ramp * MaxCapacity;
            for (int i = n - 1; i >= 0; i--)
                if ((_cells[b + i] & CoveredFlag) != 0) return i + 1;
            return 0;
        }

        public bool CanGrab(int ramp, int index)
        {
            return (uint)ramp < (uint)_rampCount && index < _count[ramp] && index >= MinGrabIndex(ramp);
        }

        /// <summary>
        /// The drop rule: the group fits, and the target is empty or its last model matches the group's first.
        /// </summary>
        public bool CanDrop(int from, int index, int to)
        {
            if (from == to || (uint)from >= (uint)_rampCount || (uint)to >= (uint)_rampCount) return false;
            if (_lockType[to] != 0) return false;
            int n = _count[from];
            if (index < 0 || index >= n || index < MinGrabIndex(from)) return false;
            int tn = _count[to];
            if (tn + (n - index) > _capacity) return false;
            if (tn == 0) return true;
            byte last = _cells[to * MaxCapacity + tn - 1];
            if ((last & CoveredFlag) != 0) return false;
            return (last & ColorMask) == (_cells[from * MaxCapacity + index] & ColorMask);
        }

        /// <summary>Full, unlocked, one visible color, and the ramp's door is that color.</summary>
        public bool IsComplete(int ramp)
        {
            if (_count[ramp] != _capacity || _lockType[ramp] != 0) return false;
            int b = ramp * MaxCapacity;
            byte first = _cells[b];
            if ((first & CoveredFlag) != 0) return false;
            for (int i = 1; i < _capacity; i++)
                if (_cells[b + i] != first) return false;
            // A white door (0) never clears: it is a holding ramp. Every collection needs a door of its own color.
            return _door[ramp] == first;
        }

        /// <summary>
        /// False when the player is stuck: no legal move changes anything. Carrying a whole line onto an identical
        /// empty ramp is legal but pointless, so it does not count.
        /// </summary>
        public bool HasUsefulMove()
        {
            for (int from = 0; from < _rampCount; from++)
            {
                int n = _count[from];
                if (n == 0 || _lockType[from] != 0) continue;
                for (int index = MinGrabIndex(from); index < n; index++)
                {
                    for (int to = 0; to < _rampCount; to++)
                    {
                        if (!CanDrop(from, index, to)) continue;
                        if (index == 0 && _count[to] == 0 && _door[to] == _door[from]) continue;
                        return true;
                    }
                }
            }
            return false;
        }

        // ------------------------------------------------------------------ mutation

        /// <summary>
        /// Applies a move if it is legal and resolves everything it causes: reveals, collections, lock openings,
        /// the cleared ramp leaving and the next queued ramp rolling in. Events are appended in the order they happen.
        /// </summary>
        public bool TryMove(int from, int index, int to, List<BoardEvent> events = null)
        {
            if (!CanDrop(from, index, to)) return false;

            int len = _count[from] - index;
            Buffer.BlockCopy(_cells, from * MaxCapacity + index, _cells, to * MaxCapacity + _count[to], len);
            _count[to] += (byte)len;
            _count[from] = (byte)index;

            RevealLast(from, events);
            Resolve(to, events);
            return true;
        }

        /// <summary>
        /// Undo support: puts the last <paramref name="count"/> models of <paramref name="from"/> back at the end of
        /// <paramref name="to"/> with no rule check. Models revealed by the original move stay revealed.
        /// </summary>
        public bool MoveBack(int from, int to, int count)
        {
            if (from == to || (uint)from >= (uint)_rampCount || (uint)to >= (uint)_rampCount) return false;
            if (count <= 0 || _count[from] < count || _count[to] + count > _capacity) return false;
            Buffer.BlockCopy(_cells, from * MaxCapacity + _count[from] - count, _cells, to * MaxCapacity + _count[to], count);
            _count[from] -= (byte)count;
            _count[to] += (byte)count;
            return true;
        }

        /// <summary>
        /// Collects any ramp that is complete right now. Needed after <see cref="MoveBack"/>: undoing a move that
        /// revealed a covered model can hand back a line that is now full, one color and fully visible.
        /// Returns true if something was collected.
        /// </summary>
        public bool ResolveCompleted(List<BoardEvent> events = null)
        {
            int before = _collections;
            int first = FindComplete();
            if (first >= 0) Resolve(first, events);
            return _collections != before;
        }

        /// <summary>Extra Ramp booster: appends one empty holding ramp (white door). Returns its slot, or -1.</summary>
        public int AddExtraRamp()
        {
            if (!CanAddExtraRamp) return -1;
            int r = _rampCount++;
            _count[r] = 0;
            _door[r] = 0;
            _lockType[r] = 0;
            _lockParam[r] = 0;
            _id[r] = _nextId++;
            _extraRampUsed = true;
            return r;
        }

        void RevealLast(int ramp, List<BoardEvent> events)
        {
            int n = _count[ramp];
            if (n == 0 || _lockType[ramp] != 0) return;
            int i = ramp * MaxCapacity + n - 1;
            if ((_cells[i] & CoveredFlag) == 0) return;
            _cells[i] &= ColorMask;
            if (events != null)
                events.Add(new BoardEvent { type = BoardEventType.ModelRevealed, rampId = _id[ramp], slot = n - 1, color = (DressColor)_cells[i] });
        }

        void Resolve(int preferred, List<BoardEvent> events)
        {
            // A collection can open a lock or bring in a ramp that is itself complete, so loop until stable.
            int guard = 0;
            int r = IsComplete(preferred) ? preferred : FindComplete();
            while (r >= 0 && guard++ < 32)
            {
                Collect(r, events);
                if (IsWon) break;
                r = FindComplete();
            }
            if (IsWon && events != null)
                events.Add(new BoardEvent { type = BoardEventType.LevelWon, rampId = -1, value = _collections });
        }

        int FindComplete()
        {
            for (int r = 0; r < _rampCount; r++)
                if (IsComplete(r)) return r;
            return -1;
        }

        void Collect(int ramp, List<BoardEvent> events)
        {
            byte color = (byte)(_cells[ramp * MaxCapacity] & ColorMask);
            _collections++;
            _collectedMask |= 1 << color;
            if (events != null)
                events.Add(new BoardEvent { type = BoardEventType.RampCollected, rampId = _id[ramp], slot = ramp, color = (DressColor)color, value = _collections });

            for (int r = 0; r < _rampCount; r++)
            {
                if (r == ramp || _lockType[r] == 0) continue;
                bool open = false;
                if (_lockType[r] == (byte)LockType.Color)
                {
                    open = _lockParam[r] == color;
                }
                else
                {
                    if (_lockParam[r] > 0) _lockParam[r]--;
                    open = _lockParam[r] == 0;
                    if (!open && events != null)
                        events.Add(new BoardEvent { type = BoardEventType.LockProgress, rampId = _id[r], slot = r, value = _lockParam[r] });
                }
                if (!open) continue;
                _lockType[r] = 0;
                _lockParam[r] = 0;
                if (events != null)
                    events.Add(new BoardEvent { type = BoardEventType.LockOpened, rampId = _id[r], slot = r });
                RevealLast(r, events);
            }

            int removedId = _id[ramp];
            RemoveRamp(ramp);
            if (events != null)
                events.Add(new BoardEvent { type = BoardEventType.RampRemoved, rampId = removedId, slot = ramp });

            if (_level != null && _queueIndex < _level.queue.Length && _rampCount < MaxRamps)
            {
                int queueIndex = _queueIndex++;
                AppendRamp(_level.queue[queueIndex]);
                int slot = _rampCount - 1;
                if (events != null)
                    events.Add(new BoardEvent { type = BoardEventType.RampSpawned, rampId = _id[slot], slot = slot, value = queueIndex });
                // A VIP rope whose color was already collected opens as the ramp arrives.
                if (_lockType[slot] == (byte)LockType.Color && (_collectedMask & (1 << _lockParam[slot])) != 0)
                {
                    _lockType[slot] = 0;
                    _lockParam[slot] = 0;
                    if (events != null)
                        events.Add(new BoardEvent { type = BoardEventType.LockOpened, rampId = _id[slot], slot = slot });
                }
                RevealLast(slot, events);
            }
        }

        void RemoveRamp(int ramp)
        {
            int tail = _rampCount - 1 - ramp;
            if (tail > 0)
            {
                Buffer.BlockCopy(_cells, (ramp + 1) * MaxCapacity, _cells, ramp * MaxCapacity, tail * MaxCapacity);
                Buffer.BlockCopy(_count, ramp + 1, _count, ramp, tail);
                Buffer.BlockCopy(_door, ramp + 1, _door, ramp, tail);
                Buffer.BlockCopy(_lockType, ramp + 1, _lockType, ramp, tail);
                Buffer.BlockCopy(_lockParam, ramp + 1, _lockParam, ramp, tail);
                Array.Copy(_id, ramp + 1, _id, ramp, tail);
            }
            _rampCount--;
            _count[_rampCount] = 0;
        }
    }
}
