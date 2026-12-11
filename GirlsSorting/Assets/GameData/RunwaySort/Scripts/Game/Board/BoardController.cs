using System;
using System.Collections.Generic;
using RunwaySort.Core;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// Runs one level: owns the authoritative <see cref="BoardState"/>, turns pointer input into moves, and plays
    /// the resulting events through <see cref="BoardView"/>. The rules are applied instantly; the view catches up.
    /// Input is never blocked: while a collected line walks out, every other ramp stays playable. Only the win
    /// and the "no more moves" check wait until the board has settled.
    /// </summary>
    public sealed class BoardController : MonoBehaviour
    {
        public BoardView view;
        public GameConfig config;

        // Deselect is the select tap played lower and softer, so picking up feels livelier than putting down.
        const float DeselectPitch = 0.86f;
        const float DeselectGain = 0.7f;

        /// <summary>A collection finished: (color, collections so far, world position of the door).</summary>
        public event Action<DressColor, int, Vector3> Collected;
        public event Action Won;
        /// <summary>No useful move is left.</summary>
        public event Action Stuck;
        /// <summary>Something the HUD cares about changed: undo history, booster availability, busy state.</summary>
        public event Action Changed;
        public event Action<HintOutcome> HintReady;
        /// <summary>A plain move landed (count of moves made so far).</summary>
        public event Action<int> Moved;
        /// <summary>The position just became impossible to win while moves are still left. Fires once, then again
        /// only after a winnable position came back (for example after an undo).</summary>
        public event Action BecameLost;

        struct MoveRecord
        {
            public int fromId;
            public int toId;
            public int count;
        }

        enum PointerMode
        {
            None,
            Pressed,
            Dragging,
            Selected
        }

        readonly BoardState _state = new BoardState();
        readonly List<BoardEvent> _events = new List<BoardEvent>(16);
        readonly List<MoveRecord> _history = new List<MoveRecord>(64);
        readonly HintService _hints = new HintService();
        readonly HintService _watch = new HintService();     // background check after every move: can this still be won?
        readonly BoardSolver _undoSolver = new BoardSolver(); // main thread only, see UndoStepsToWinnable
        readonly BoardState _probe = new BoardState();
        // Rewind: the whole board before every move of this level, so play can go back past a finished line.
        readonly List<BoardState> _snapshots = new List<BoardState>(128);
        int _rewindVersion = -1;
        int _rewindTarget = -1;
        int _watchVersion = -1;
        int _lostVersion = -1;
        bool _lostWarned;

        PointerMode _mode;
        int _grabSlot;
        int _grabIndex;
        Vector2 _pressWorld;
        int _hoverSlot = -1;

        bool _active;
        bool _wonPending;
        bool _wasSettling;
        int _version;
        int _layoutSeen;

        // A hint for a ramp that is still rolling in or unlocking waits here until it can be shown.
        bool _hintWaiting;
        BoardMove _hintMove;
        int _hintVersion;
        // A bought hint stays free to show again until the board changes (a move, undo or extra ramp).
        bool _hintRequestPaid;
        int _paidHintVersion = -1;

        // ------------------------------------------------------------------ state for the rest of the game

        public BoardState State { get { return _state; } }
        public bool IsActive { get { return _active; } }
        /// <summary>Collections or ramp changes are still animating. Input works regardless.</summary>
        public bool IsBusy { get { return view.IsSettling; } }
        public bool CanUndo { get { return _active && _history.Count > 0; } }
        public bool CanAddExtraRamp { get { return _active && _state.CanAddExtraRamp; } }
        public bool HintPending { get { return _hints.IsBusy; } }
        /// <summary>The hint bought for this exact position has not been played yet: showing it again is free.</summary>
        public bool HasPaidHint { get { return _active && _paidHintVersion == _version && _hintVersion == _version && _state.CanDrop(_hintMove.from, _hintMove.index, _hintMove.to); } }
        /// <summary>The current position is proven lost: no winning line exists from here.</summary>
        public bool IsLost { get { return _active && _lostVersion == _version; } }
        /// <summary>An earlier position, further back than Undo can reach, can still be won.</summary>
        public bool CanRewind { get { return _active && FindRewindTarget() >= 0; } }

        public int MoveCount { get; private set; }
        public int UndoCount { get; private set; }
        public int HintCount { get; private set; }
        public bool ExtraRampUsed { get; private set; }
        /// <summary>The last move made, in the slot order it was made with.</summary>
        public BoardMove LastMove { get; private set; }

        void Awake()
        {
            view.CollectStarted += OnCollectStarted;
        }

        void OnCollectStarted(DressColor color, int total, Vector3 door)
        {
            if (Collected != null) Collected(color, total, door);
        }

        public void StartLevel(LevelDefinition level)
        {
            _hints.Cancel();
            _watch.Cancel();
            _watchVersion = -1;
            _lostVersion = -1;
            _lostWarned = false;
            _snapshots.Clear();
            _rewindVersion = -1;
            _hintWaiting = false;
            _wonPending = false;
            _wasSettling = false;
            _state.Load(level);
            _history.Clear();
            _events.Clear();
            _mode = PointerMode.None;
            _hoverSlot = -1;
            _active = true;
            _version++;
            MoveCount = 0;
            UndoCount = 0;
            HintCount = 0;
            ExtraRampUsed = false;
            view.Build(_state);
            Notify();
        }

        /// <summary>Stops play (level finished or abandoned). The board stays on screen until the next StartLevel.</summary>
        public void Stop()
        {
            ReleasePointer();
            _active = false;
            _wonPending = false;
            _hintWaiting = false;
            _hints.Cancel();
            _watch.Cancel();
            view.HideHint();
            Notify();
        }

        void OnDestroy()
        {
            _hints.Cancel();
            _watch.Cancel();
        }

        void Notify()
        {
            if (Changed != null) Changed();
        }

        // ------------------------------------------------------------------ pointer input

        public void PointerDown(Vector2 world)
        {
            if (!_active) return;
            view.HideHint();
            _hintWaiting = false;

            int slot, index;
            bool onModel = view.TryPick(world, out slot, out index);

            if (_mode == PointerMode.Selected)
            {
                // Second tap of tap-to-move: a ramp that accepts the selected group takes it.
                int target = view.RampAt(world);
                if (target >= 0 && target != _grabSlot && _state.CanDrop(_grabSlot, _grabIndex, target))
                {
                    Commit(_grabSlot, _grabIndex, target);
                    return;
                }

                bool sameGroup = onModel && slot == _grabSlot && index == _grabIndex;
                ReleasePointer();
                if (sameGroup || (!onModel && target < 0))
                {
                    // tapping the selection again, or empty floor, just puts it down
                    AudioService.PlaySfx(Sfx.Deselect, DeselectPitch, DeselectGain);
                    return;
                }
                if (!onModel)
                {
                    view.Refuse(target);
                    AudioService.PlaySfx(Sfx.Invalid);
                    return;
                }
                // Otherwise the tap landed on another model: select her instead (below).
            }

            if (!onModel) return;
            if (!_state.CanGrab(slot, index))
            {
                // Locked ramp, or a covered model is in the way: nothing in front of her can move yet.
                view.Refuse(slot);
                AudioService.PlaySfx(Sfx.Invalid, 1f, 0.6f);
                return;
            }

            _mode = PointerMode.Pressed;
            _grabSlot = slot;
            _grabIndex = index;
            _pressWorld = world;
            view.BeginDrag(slot, index, world);
            ShowTargets();
            AudioService.PlaySfx(Sfx.Pick, UnityEngine.Random.Range(0.95f, 1.08f));
        }

        public void PointerMove(Vector2 world)
        {
            if (_mode != PointerMode.Pressed && _mode != PointerMode.Dragging) return;
            if (_mode == PointerMode.Pressed)
            {
                if ((world - _pressWorld).sqrMagnitude < config.dragThreshold * config.dragThreshold) return;
                _mode = PointerMode.Dragging;
            }
            view.DragTo(world);
            SetHover(DropTarget(world));
        }

        public void PointerUp(Vector2 world)
        {
            if (_mode == PointerMode.Pressed)
            {
                // A tap: keep the group selected and wait for a tap on a target ramp.
                _mode = PointerMode.Selected;
                view.HoldSelection();
                return;
            }
            if (_mode != PointerMode.Dragging) return;

            int target = DropTarget(world);
            if (target >= 0 && target != _grabSlot && _state.CanDrop(_grabSlot, _grabIndex, target))
            {
                Commit(_grabSlot, _grabIndex, target);
                return;
            }
            if (target >= 0 && target != _grabSlot)
            {
                view.Refuse(target);
                AudioService.PlaySfx(Sfx.Invalid);
            }
            else AudioService.PlaySfx(Sfx.Deselect, DeselectPitch, DeselectGain); // dragged back home or onto empty floor: she is put down
            ReleasePointer();
        }

        public void PointerCancel()
        {
            ReleasePointer();
        }

        void ReleasePointer()
        {
            if (_mode == PointerMode.None) return;
            _mode = PointerMode.None;
            _hoverSlot = -1;
            view.ClearHighlights();
            view.CancelDrag();
        }

        void ShowTargets()
        {
            for (int r = 0; r < _state.RampCount; r++)
                view.SetHighlight(r, CanDropOn(r) ? RampHighlight.Valid : RampHighlight.None);
            if (_hoverSlot >= 0 && CanDropOn(_hoverSlot)) view.SetHighlight(_hoverSlot, RampHighlight.Hover);
        }

        // A drop counts for a ramp she may go to when she or the finger is within this many columns of its center:
        // the whole column plus a quarter into each neighbour, so a near miss beside a valid ramp still lands.
        const float DropReach = 0.75f;

        /// <summary>
        /// The ramp a drag would land on. A ramp she may go to wins whenever she (where she is drawn) or the finger
        /// is near it; otherwise it is the ramp under her, so a wrong ramp can still refuse her.
        /// </summary>
        int DropTarget(Vector2 finger)
        {
            Vector2 body = view.DragPoint;
            int best = -1;
            float bestDistance = DropReach;
            for (int r = 0; r < _state.RampCount; r++)
            {
                if (!CanDropOn(r)) continue;
                float d = Mathf.Min(view.ColumnDistance(r, body), view.ColumnDistance(r, finger));
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = r;
                }
            }
            if (best >= 0) return best;
            int under = view.RampAt(body);
            return under >= 0 ? under : view.RampAt(finger);
        }

        /// <summary>The held group may go to this ramp, and the ramp is on screen and taking touches.</summary>
        bool CanDropOn(int slot)
        {
            return slot != _grabSlot && view.IsReady(slot) && _state.CanDrop(_grabSlot, _grabIndex, slot);
        }

        void SetHover(int slot)
        {
            if (slot == _hoverSlot) return;
            if (_hoverSlot >= 0 && _hoverSlot < _state.RampCount)
                view.SetHighlight(_hoverSlot, CanDropOn(_hoverSlot) ? RampHighlight.Valid : RampHighlight.None);
            _hoverSlot = slot;
            if (slot >= 0 && CanDropOn(slot)) view.SetHighlight(slot, RampHighlight.Hover);
        }

        // ------------------------------------------------------------------ moves

        /// <summary>Makes a move without the pointer, under the same rules. Used by auto-play and tests.</summary>
        public bool PlayMove(int from, int index, int to)
        {
            if (!_active || !view.IsReady(from) || !view.IsReady(to) || !_state.CanDrop(from, index, to)) return false;
            ReleasePointer();
            view.HideHint();
            Commit(from, index, to);
            return true;
        }

        void Commit(int from, int index, int to)
        {
            int count = _state.Count(from) - index;
            int fromId = _state.RampId(from);
            int toId = _state.RampId(to);

            var before = new BoardState();
            before.CopyFrom(_state);
            _events.Clear();
            if (!_state.TryMove(from, index, to, _events))
            {
                ReleasePointer();
                return;
            }
            _snapshots.Add(before);

            _mode = PointerMode.None;
            _hoverSlot = -1;
            _version++;
            _hintWaiting = false;
            MoveCount++;
            LastMove = new BoardMove(from, index, to);
            view.ClearHighlights();
            view.CommitMove(from, index, to);
            AudioService.PlaySfx(Sfx.Drop, UnityEngine.Random.Range(0.94f, 1.06f));

            if (HasStructuralEvent())
            {
                // Models that walked out cannot come back: a collection is a checkpoint for undo.
                _history.Clear();
            }
            else
            {
                if (_history.Count >= config.undoHistory) _history.RemoveAt(0);
                _history.Add(new MoveRecord { fromId = fromId, toId = toId, count = count });
            }

            if (Moved != null) Moved(MoveCount);
            PlayEvents();
        }

        bool HasStructuralEvent()
        {
            for (int i = 0; i < _events.Count; i++)
                if (_events[i].type != BoardEventType.ModelRevealed) return true;
            return false;
        }

        /// <summary>
        /// Hands what the rules did to the view, which plays it without holding up input. The win and the
        /// "no more moves" check wait for the board to settle (see <see cref="Update"/>), so neither cuts a
        /// walk-out short.
        /// </summary>
        void PlayEvents()
        {
            for (int i = 0; i < _events.Count; i++)
            {
                if (_events[i].type != BoardEventType.LevelWon) continue;
                _active = false;
                _wonPending = true;
                ReleasePointer();
                view.HideHint();
            }
            view.ApplyEvents(_events, config.moveDuration + 0.04f);
            _events.Clear();
            Notify();
            if (!view.IsSettling) OnSettled();
        }

        void OnSettled()
        {
            if (_wonPending)
            {
                _wonPending = false;
                Notify();
                if (Won != null) Won();
                return;
            }
            Notify();
            if (_active && !_state.HasUsefulMove() && Stuck != null) Stuck();
        }

        // ------------------------------------------------------------------ boosters

        /// <summary>Takes back the last move. Free and unlimited, but it cannot reach back past a collection.</summary>
        public bool Undo()
        {
            if (!CanUndo) return false;
            ReleasePointer();
            view.HideHint();
            _hintWaiting = false;

            MoveRecord record = _history[_history.Count - 1];
            _history.RemoveAt(_history.Count - 1);
            int from = _state.IndexOfRamp(record.toId);
            int to = _state.IndexOfRamp(record.fromId);
            if (from < 0 || to < 0 || !_state.MoveBack(from, to, record.count))
            {
                _history.Clear();
                Notify();
                return false;
            }

            _version++;
            UndoCount++;
            if (_snapshots.Count > 0) _snapshots.RemoveAt(_snapshots.Count - 1);
            view.CommitMove(from, _state.Count(from), to);
            AudioService.PlaySfx(Sfx.Booster);

            // A model revealed by the undone move stays revealed, which can leave the line complete.
            _events.Clear();
            if (_state.ResolveCompleted(_events))
            {
                _history.Clear();
                PlayEvents();
                return true;
            }
            Notify();
            return true;
        }

        /// <summary>
        /// How many undos lead back to a position that can still be won. A dry run on a copy: the board is not touched.
        /// Stops at the last collection, where undo history ends. At least 1 whenever undo is possible.
        /// </summary>
        public int UndoStepsToWinnable()
        {
            bool reaches;
            return UndoStepsToWinnable(out reaches);
        }

        /// <param name="reachesWinnable">False when even undoing everything Undo can reach leaves the show lost.</param>
        public int UndoStepsToWinnable(out bool reachesWinnable)
        {
            reachesWinnable = false;
            if (!CanUndo) return 0;
            _probe.CopyFrom(_state);
            int steps = 0;
            for (int h = _history.Count - 1; h >= 0; h--)
            {
                MoveRecord record = _history[h];
                int from = _probe.IndexOfRamp(record.toId);
                int to = _probe.IndexOfRamp(record.fromId);
                if (from < 0 || to < 0 || !_probe.MoveBack(from, to, record.count)) break;
                steps++;
                if (_probe.ResolveCompleted(null)) { reachesWinnable = true; break; } // the real undo stops here too: history ends at a collection
                if (!_undoSolver.Solve(_probe, config.hintSolverNodes).exhausted) { reachesWinnable = true; break; } // winnable (or too big to prove lost)
            }
            return Mathf.Max(1, steps);
        }

        /// <summary>
        /// Whether an Extra Ramp would turn the current position back into one that can be won (a winning line is
        /// found, not merely "too big to prove lost"). A dry run on a copy: the board is not touched.
        /// </summary>
        public bool ExtraRampWouldSave()
        {
            if (!CanAddExtraRamp) return false;
            _probe.CopyFrom(_state);
            if (_probe.AddExtraRamp() < 0) return false;
            return _undoSolver.Solve(_probe, config.hintSolverNodes).solved;
        }

        /// <summary>
        /// Newest saved position further back than Undo can reach that can still be won, or -1. Cached per board
        /// version. A paid Extra Ramp is kept: it is added to the old position when that one did not have it yet.
        /// </summary>
        int FindRewindTarget()
        {
            if (_rewindVersion == _version) return _rewindTarget;
            _rewindVersion = _version;
            _rewindTarget = -1;
            int undoWindow = _snapshots.Count - _history.Count; // positions from here on are Undo's job
            for (int i = Mathf.Min(undoWindow, _snapshots.Count) - 1; i >= 0; i--)
            {
                _probe.CopyFrom(_snapshots[i]);
                if (ExtraRampUsed && !_probe.ExtraRampUsed) _probe.AddExtraRamp();
                if (!_undoSolver.Solve(_probe, config.hintSolverNodes).exhausted)
                {
                    _rewindTarget = i;
                    break;
                }
            }
            return _rewindTarget;
        }

        /// <summary>
        /// Goes back further than Undo can: to the newest earlier position that can still be won, even before a
        /// finished line. The board is rebuilt in that state. Returns how many moves were taken back (0 = none).
        /// </summary>
        public int Rewind()
        {
            int target = FindRewindTarget();
            if (!_active || target < 0) return 0;
            ReleasePointer();
            view.HideHint();
            _hintWaiting = false;
            _hints.Cancel();
            _watch.Cancel();

            int back = _snapshots.Count - target;
            _state.CopyFrom(_snapshots[target]);
            if (ExtraRampUsed && !_state.ExtraRampUsed) _state.AddExtraRamp(); // keep the ramp the player paid for
            _snapshots.RemoveRange(target, _snapshots.Count - target);
            _history.Clear();
            _events.Clear();
            _version++;
            _lostVersion = -1;
            _lostWarned = false;
            _rewindVersion = -1;
            _wonPending = false;
            view.Build(_state);
            Notify();
            return back;
        }

        /// <summary>Extra Ramp booster: one empty neutral ramp, once per level.</summary>
        public bool AddExtraRamp()
        {
            if (!CanAddExtraRamp) return false;
            ReleasePointer();
            view.HideHint();
            _hintWaiting = false;
            int slot = _state.AddExtraRamp();
            if (slot < 0) return false;
            _version++;
            ExtraRampUsed = true;
            _history.Clear(); // slots were re-fitted; keep undo simple and honest
            view.AddRamp(_state.RampId(slot));
            Notify();
            return true;
        }

        /// <summary>Shows a known move as the hint right away (tutorial lines). False if it is not playable now.</summary>
        public bool ShowHint(BoardMove m)
        {
            if (!_active || !_state.CanDrop(m.from, m.index, m.to) || !view.IsReady(m.from) || !view.IsReady(m.to)) return false;
            _hintWaiting = false;
            if (_mode == PointerMode.Selected) ReleasePointer();
            view.ShowHint(m.from, m.index, m.to);
            AudioService.PlaySfx(Sfx.Booster);
            return true;
        }

        /// <summary>Shows the bought hint again, at no cost. False if there is none for this position.</summary>
        public bool ReplayHint()
        {
            if (!HasPaidHint) return false;
            _hintWaiting = true;
            TryShowHint();
            return true;
        }

        /// <summary>Asks for a hint; the answer arrives through <see cref="HintReady"/> a few frames later.</summary>
        public bool RequestHint(bool countAsUsed = true)
        {
            if (!_active || _hints.IsBusy) return false;
            if (!_hints.Request(_state, _version, config.hintSolverNodes)) return false;
            _hintRequestPaid = countAsUsed;
            if (countAsUsed) HintCount++;
            Notify();
            return true;
        }

        void Update()
        {
            // Collections finished animating: now is the time for the win, or for "no more moves".
            bool settling = view.IsSettling;
            if (_wasSettling && !settling) OnSettled();
            _wasSettling = settling;

            // A ramp appeared or left while a group is held: refresh which ramps light up.
            if (_layoutSeen != view.LayoutVersion)
            {
                _layoutSeen = view.LayoutVersion;
                if (_mode != PointerMode.None) ShowTargets();
            }

            WatchPosition();
            if (_hintWaiting) TryShowHint();

            HintResult hint;
            if (!_hints.TryTake(out hint)) return;
            Notify();
            if (!_active || hint.version != _version) return; // the board moved on while the solver was thinking

            if (hint.outcome == HintOutcome.Solved || hint.outcome == HintOutcome.BestGuess)
            {
                _hintMove = hint.move;
                _hintVersion = hint.version;
                if (_hintRequestPaid) _paidHintVersion = hint.version;
                _hintWaiting = true;
                TryShowHint();
                Notify();
            }
            if (HintReady != null) HintReady(hint.outcome);
        }

        /// <summary>Keeps one background solve running on the latest position and reports when it is lost.</summary>
        void WatchPosition()
        {
            HintResult r;
            if (_watch.TryTake(out r) && _active && r.version == _version)
            {
                if (r.outcome == HintOutcome.Lost)
                {
                    _lostVersion = r.version;
                    if (!_lostWarned && _state.HasUsefulMove()) // no moves at all is the jam popup's job
                    {
                        _lostWarned = true;
                        if (BecameLost != null) BecameLost();
                    }
                }
                else if (r.outcome == HintOutcome.Solved)
                {
                    _lostWarned = false; // winnable again: warn again the next time it is lost
                }
            }
            if (!_active || _watchVersion == _version) return;
            if (_watch.IsBusy)
            {
                _watch.Cancel(); // stale search: drop it and ask again once it has stopped
                return;
            }
            if (_watch.Request(_state, _version, config.hintSolverNodes)) _watchVersion = _version;
        }

        /// <summary>Shows the hint once both of its ramps are on screen; drops it if the board has changed.</summary>
        void TryShowHint()
        {
            BoardMove m = _hintMove;
            if (!_active || _hintVersion != _version || !_state.CanDrop(m.from, m.index, m.to))
            {
                _hintWaiting = false;
                return;
            }
            if (!view.IsReady(m.from) || !view.IsReady(m.to)) return;
            _hintWaiting = false;
            if (_mode == PointerMode.Selected) ReleasePointer();
            view.ShowHint(m.from, m.index, m.to);
            AudioService.PlaySfx(Sfx.Booster);
        }
    }
}
