using System;
using System.Collections;
using System.Collections.Generic;
using RunwaySort.Core;
using UnityEngine;
using Random = UnityEngine.Random;

namespace RunwaySort
{
    /// <summary>
    /// Everything the player sees of the board. It never decides rules: <see cref="BoardController"/> tells it what
    /// happened (a move, then the <see cref="BoardEvent"/>s the rules produced) and it animates that.
    ///
    /// Two lists keep play responsive while collections animate:
    /// <list type="bullet">
    /// <item><c>_ramps</c> is the board as the rules see it, in <see cref="BoardState"/> order, updated the moment a
    /// move lands. A slot index means the same thing here and in the rules, so input never waits.</item>
    /// <item><c>_columns</c> is what is on screen, left to right. A collected ramp keeps its column while its line
    /// celebrates and walks out, then leaves; the next queued ramp takes a column once it has rolled in.</item>
    /// </list>
    /// Touches only land on ramps that are in both lists and ready. Ramps and models are pooled.
    /// </summary>
    public sealed class BoardView : MonoBehaviour
    {
        [Header("Scene")]
        public StageCamera stage;
        public Transform rampRoot;
        public Transform dragRoot;
        public Transform poolRoot;
        public ParticleSystem dragTrail;
        [Tooltip("Trail behind a dragged girl (VFX/Prefabs/Girls Placement trail). Used instead of Drag Trail when set.")]
        public GameObject placementTrailPrefab;
        FxTrail _placementTrail;
        public SpriteRenderer pointer;

        [Header("Assets")]
        public GameConfig config;
        public DressPalette palette;
        public RampView rampPrefab;
        public ModelView modelPrefab;

        /// <summary>A collection starts celebrating: (color, collections so far, world position of the door).</summary>
        public event Action<DressColor, int, Vector3> CollectStarted;

        readonly List<RampView> _ramps = new List<RampView>(BoardState.MaxRamps);
        readonly List<RampView> _columns = new List<RampView>(BoardState.MaxRamps + 2);
        readonly List<RampView> _live = new List<RampView>(BoardState.MaxRamps + 4);
        readonly List<ModelView> _drag = new List<ModelView>(BoardState.MaxCapacity);
        readonly Stack<List<BoardEvent>> _groupPool = new Stack<List<BoardEvent>>();
        ComponentPool<RampView> _rampPool;
        ComponentPool<ModelView> _modelPool;

        BoardMetrics _metrics;
        LevelDefinition _level;
        int _initialColumns;
        int _capacity;
        int _settling;
        float _introUntil;
        int _layoutVersion;

        // drag
        RampView _dragRamp;
        int _dragIndex;
        bool _dragging;
        bool _held;
        Vector3 _pointerWorld;
        Vector3 _grabOffset;
        float _tilt;

        // hint
        bool _hintActive;
        RampView _hintFrom;
        RampView _hintTo;
        int _hintIndex;
        float _hintStart;
        int _hintLoop;

        // shake
        float _shakeTime;
        float _shakeDuration;
        float _shakeAmplitude;

        public BoardMetrics Metrics { get { return _metrics; } }
        public bool IsDragging { get { return _dragging; } }
        /// <summary>The opening roll-in, a collection, a ramp change or a lock is still playing out.</summary>
        public bool IsSettling { get { return _settling > 0 || Time.time < _introUntil; } }
        /// <summary>Changes whenever a column appears or leaves, so the controller can refresh drop targets.</summary>
        public int LayoutVersion { get { return _layoutVersion; } }

        void Awake()
        {
            _rampPool = new ComponentPool<RampView>(rampPrefab, poolRoot, BoardState.MaxRamps);
            _modelPool = new ComponentPool<ModelView>(modelPrefab, poolRoot, 36);
            if (pointer != null) pointer.enabled = false;
            if (placementTrailPrefab != null) _placementTrail = FxTrail.Create(placementTrailPrefab, transform, SortOrder.Dragged - 1);
            SetTrail(false);
        }

        void OnEnable()
        {
            if (stage != null) stage.Changed += OnStageChanged;
        }

        void OnDisable()
        {
            if (stage != null) stage.Changed -= OnStageChanged;
        }

        void OnStageChanged()
        {
            if (_columns.Count == 0) return;
            ComputeMetrics();
            Place(true);
        }

        // ------------------------------------------------------------------ build

        public void Build(BoardState state)
        {
            Clear();
            _level = state.Level;
            _capacity = state.Capacity;
            _initialColumns = state.RampCount;
            ComputeMetrics();

            for (int r = 0; r < state.RampCount; r++)
            {
                RampView ramp = NewRamp(state.RampId(r));
                for (int i = 0; i < state.Count(r); i++) AddModel(ramp, state.ColorAt(r, i), state.IsCovered(r, i));
                ramp.Configure(_metrics, palette, state.Door(r));
                ramp.SetLock(state.LockOf(r), state.LockColor(r), state.LockCount(r), _metrics, palette);
                SetHidden(ramp, ramp.Locked);
                _ramps.Add(ramp);
                _columns.Add(ramp);
            }

            Place(false);
            for (int r = 0; r < _columns.Count; r++) _columns[r].RollIn(0.05f + r * 0.05f);
            _introUntil = Time.time + RampView.RollInTime(0.05f + _columns.Count * 0.05f);
            _layoutVersion++;
        }

        public void Clear()
        {
            StopAllCoroutines();
            HideHint();
            _dragging = false;
            _held = false;
            _drag.Clear();
            _dragRamp = null;
            SetTrail(false);
            for (int r = 0; r < _live.Count; r++) ReleaseRamp(_live[r]);
            _live.Clear();
            _ramps.Clear();
            _columns.Clear();
            _settling = 0;
            _introUntil = 0f;
            _layoutVersion++;
        }

        RampView NewRamp(int rampId)
        {
            RampView ramp = _rampPool.Get(rampRoot);
            ramp.Init(rampId);
            _live.Add(ramp);
            return ramp;
        }

        void ReleaseRamp(RampView ramp)
        {
            for (int i = 0; i < ramp.models.Count; i++)
            {
                ramp.models[i].StopTweens();
                _modelPool.Release(ramp.models[i]);
            }
            ramp.models.Clear();
            Tween.Kill(ramp.transform);
            _rampPool.Release(ramp);
        }

        ModelView AddModel(RampView ramp, DressColor color, bool covered)
        {
            ModelView model = _modelPool.Get(ramp.modelRoot);
            model.Init(palette, color, covered);
            ramp.models.Add(model);
            return model;
        }

        /// <summary>Models behind a lock are out of sight, as on the reference game, until it opens.</summary>
        static void SetHidden(RampView ramp, bool hidden)
        {
            for (int i = 0; i < ramp.models.Count; i++) ramp.models[i].SetHidden(hidden);
        }

        RampView FindRamp(int rampId)
        {
            for (int r = 0; r < _live.Count; r++)
                if (_live[r].RampId == rampId) return _live[r];
            return null;
        }

        // ------------------------------------------------------------------ layout

        void ComputeMetrics()
        {
            int columns = Mathf.Max(_initialColumns, Mathf.Max(_ramps.Count, _columns.Count));
            _metrics = BoardLayout.Compute(stage.BoardRect, columns, _capacity, config);
        }

        Vector3 ColumnPosition(int column)
        {
            return new Vector3(_metrics.RampX(column, _columns.Count), _metrics.originY, 0f);
        }

        Vector3 ColumnPosition(RampView ramp)
        {
            int column = _columns.IndexOf(ramp);
            return column >= 0 ? ColumnPosition(column) : ramp.transform.localPosition;
        }

        /// <summary>Puts every column, and every model standing in line, where the metrics say it belongs.</summary>
        void Place(bool animate)
        {
            for (int c = 0; c < _columns.Count; c++)
            {
                RampView ramp = _columns[c];
                Vector3 position = ColumnPosition(c);
                if (animate) Tween.MoveLocal(ramp.transform, position, config.rampSlideDuration, Ease.InOutCubic);
                else
                {
                    Tween.Kill(ramp.transform);
                    ramp.transform.localPosition = position;
                    ramp.transform.localScale = Vector3.one;
                }
                ramp.Configure(_metrics, palette, ramp.Door);
                ramp.RefreshLock(_metrics, palette);
                if (!ramp.leaving) PlaceModels(ramp, animate); // a leaving line is busy walking out
            }
        }

        void PlaceModels(RampView ramp, bool animate)
        {
            var scale = new Vector3(_metrics.modelScale, _metrics.modelScale, 1f);
            for (int i = 0; i < ramp.models.Count; i++)
            {
                ModelView model = ramp.models[i];
                if (_dragging && ramp == _dragRamp && i >= _dragIndex) continue;
                Transform t = model.transform;
                if (animate)
                {
                    Tween.MoveLocal(t, _metrics.SlotLocal(i), config.rampSlideDuration, Ease.OutCubic);
                    Tween.Scale(t, scale, config.rampSlideDuration);
                }
                else
                {
                    Tween.Kill(t);
                    t.localPosition = _metrics.SlotLocal(i);
                    t.localScale = scale;
                }
                model.SetOrder(SortOrder.Models + i * 2);
            }
        }

        // ------------------------------------------------------------------ hit testing

        /// <summary>True when the ramp at this rules slot is on screen and takes touches.</summary>
        public bool IsReady(int slot)
        {
            if (slot < 0 || slot >= _ramps.Count) return false;
            RampView ramp = _ramps[slot];
            return ramp.shown && !ramp.leaving && Time.time >= ramp.readyAt;
        }

        /// <summary>The rules slot of the ready ramp under a world point, or -1.</summary>
        public int RampAt(Vector2 world)
        {
            if (_columns.Count == 0) return -1;
            Rect board = stage.BoardRect;
            if (world.y < board.yMin - 0.8f || world.y > board.yMax + 0.8f) return -1;
            float first = _metrics.RampX(0, _columns.Count);
            int column = Mathf.RoundToInt((world.x - first) / _metrics.pitch);
            if (column < 0 || column >= _columns.Count) return -1;
            int slot = _ramps.IndexOf(_columns[column]);
            return IsReady(slot) ? slot : -1;
        }

        /// <summary>Where the dragged group is drawn (her body, not the finger under her).</summary>
        public Vector2 DragPoint { get { return _drag.Count > 0 ? (Vector2)_drag[0].Center : _pointerWorld; } }

        /// <summary>
        /// How far a point is from a ramp's column, in columns (0 = on its center line, 0.5 = halfway to the next).
        /// MaxValue when the point is off the board or the ramp is not on screen.
        /// </summary>
        public float ColumnDistance(int slot, Vector2 world)
        {
            if (slot < 0 || slot >= _ramps.Count) return float.MaxValue;
            Rect board = stage.BoardRect;
            if (world.y < board.yMin - 0.8f || world.y > board.yMax + 0.8f) return float.MaxValue;
            int column = _columns.IndexOf(_ramps[slot]);
            if (column < 0) return float.MaxValue;
            return Mathf.Abs(world.x - _metrics.RampX(column, _columns.Count)) / _metrics.pitch;
        }

        /// <summary>
        /// Which model a touch lands on. Models overlap like a queue seen from the front, so the test runs from the
        /// model nearest the camera backwards: each one owns her full height, minus whatever stands in front of her.
        /// </summary>
        public bool TryPick(Vector2 world, out int slot, out int index)
        {
            index = -1;
            slot = RampAt(world);
            if (slot < 0) return false;
            RampView ramp = _ramps[slot];
            int count = ramp.models.Count;
            if (count == 0) return false;

            float height = _metrics.modelHeight;
            for (int i = count - 1; i >= 0; i--)
            {
                float feet = _metrics.originY - (_metrics.slotStart + i * _metrics.slotSpacing);
                float reach = i == count - 1 ? height * 0.3f : 0f; // forgiving below the last pair of feet
                if (world.y >= feet - reach && world.y <= feet + height)
                {
                    index = i;
                    return true;
                }
            }
            return false;
        }

        public Vector3 ModelCenter(int slot, int index)
        {
            return ColumnPosition(_ramps[slot]) + _metrics.SlotLocal(index) + new Vector3(0f, _metrics.modelHeight * 0.55f, 0f);
        }

        public Vector3 RampCenter(int slot)
        {
            return ColumnPosition(_ramps[slot]) + new Vector3(0f, -_metrics.carpetLength * 0.4f, 0f);
        }

        public Vector3 DoorCenter(int rampId)
        {
            RampView ramp = FindRamp(rampId);
            return ramp != null ? ramp.DoorWorldCenter(_metrics) : Vector3.zero;
        }

        // ------------------------------------------------------------------ highlights

        public void SetHighlight(int slot, RampHighlight mode)
        {
            if (slot >= 0 && slot < _ramps.Count) _ramps[slot].SetHighlight(mode);
        }

        public void ClearHighlights()
        {
            for (int r = 0; r < _ramps.Count; r++) _ramps[r].SetHighlight(RampHighlight.None);
        }

        public void Refuse(int slot)
        {
            if (slot >= 0 && slot < _ramps.Count) _ramps[slot].Refuse();
        }

        // ------------------------------------------------------------------ drag

        /// <summary>Lifts the group from <paramref name="index"/> to the end of the line so it can follow the pointer.</summary>
        public void BeginDrag(int slot, int index, Vector2 pointerWorld)
        {
            if (_dragging) CancelDrag();
            RampView ramp = _ramps[slot];
            _dragRamp = ramp;
            _dragIndex = index;
            _dragging = true;
            _held = false;
            _tilt = 0f;
            _pointerWorld = pointerWorld;
            _drag.Clear();

            float lifted = _metrics.modelScale * config.dragScale;
            for (int i = index; i < ramp.models.Count; i++)
            {
                ModelView model = ramp.models[i];
                Transform t = model.transform;
                Tween.Kill(t);
                t.SetParent(dragRoot, true);
                model.SetPose(ModelPose.Drag);
                model.SetOrder(SortOrder.Dragged + (i - index));
                Tween.Scale(t, new Vector3(lifted, lifted, 1f), 0.14f, Ease.OutBack);
                _drag.Add(model);
            }

            _grabOffset = _drag[0].transform.position - (Vector3)pointerWorld;
            SetTrail(true);
            VfxService.PlayAt(Vfx.Sparkle, _drag[0].Center, ramp.Accent, Color.white, 0.8f);
        }

        public void DragTo(Vector2 pointerWorld)
        {
            _pointerWorld = pointerWorld;
            _held = false;
        }

        /// <summary>Tap-to-select: the group stays lifted above its own place, waiting for a tap on a target ramp.</summary>
        public void HoldSelection()
        {
            _held = true;
        }

        /// <summary>Puts the dragged group back where it came from.</summary>
        public void CancelDrag()
        {
            if (!_dragging) return;
            RampView ramp = _dragRamp;
            EndDragState();
            var scale = new Vector3(_metrics.modelScale, _metrics.modelScale, 1f);
            for (int i = _dragIndex; i < ramp.models.Count; i++)
            {
                ModelView model = ramp.models[i];
                Transform t = model.transform;
                t.SetParent(ramp.modelRoot, true);
                model.SetPose(ModelPose.Idle);
                model.SetTilt(0f);
                Tween.MoveLocal(t, _metrics.SlotLocal(i), config.returnDuration, Ease.OutBack);
                Tween.Scale(t, scale, config.returnDuration);
                model.SetOrder(SortOrder.Models + i * 2);
            }
        }

        void EndDragState()
        {
            _dragging = false;
            _held = false;
            _drag.Clear();
            SetTrail(false);
        }

        void SetTrail(bool on)
        {
            if (_placementTrail != null)
            {
                // in her dress color, a little lighter so it reads on the dark stage
                if (on && _drag.Count > 0) _placementTrail.Begin(_drag[0].Center, Color.Lerp(palette.Dress(_drag[0].DressColor), Color.white, 0.2f));
                else _placementTrail.End();
                return;
            }
            if (dragTrail == null) return;
            if (on) dragTrail.Play(true);
            else dragTrail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
        }

        // ------------------------------------------------------------------ moves

        /// <summary>
        /// Carries the models from <paramref name="index"/> to the end of ramp <paramref name="fromSlot"/> over to
        /// the end of ramp <paramref name="toSlot"/>. Used for player moves and, with swapped arguments, for undo.
        /// Call it before <see cref="ApplyEvents"/>: the slots are the ones the move was made with.
        /// </summary>
        public void CommitMove(int fromSlot, int index, int toSlot)
        {
            RampView from = _ramps[fromSlot];
            RampView to = _ramps[toSlot];
            if (_dragging) EndDragState();

            var scale = new Vector3(_metrics.modelScale, _metrics.modelScale, 1f);
            int count = from.models.Count - index;
            int baseIndex = to.models.Count;
            for (int k = 0; k < count; k++)
            {
                ModelView model = from.models[index + k];
                int newIndex = baseIndex + k;
                float delay = k * config.moveStagger;
                Transform t = model.transform;
                t.SetParent(to.modelRoot, true);
                model.SetPose(ModelPose.Idle);
                model.SetTilt(0f);
                model.SetOrder(SortOrder.Dragged + k);
                Tween.MoveLocal(t, _metrics.SlotLocal(newIndex), config.moveDuration, Ease.OutCubic, delay);
                Tween.Scale(t, scale, config.moveDuration, Ease.OutCubic, delay);
                model.SettleAfter(SortOrder.Models + newIndex * 2, config.moveDuration + delay);
                to.models.Add(model);
            }
            from.models.RemoveRange(index, count);
        }

        public void Reveal(int rampId, int index, DressColor color)
        {
            RampView ramp = FindRamp(rampId);
            if (ramp == null || index < 0 || index >= ramp.models.Count) return;
            ModelView model = ramp.models[index];
            model.Reveal(color);
            Vector3 center = model.Center;
            VfxService.PlayAt(Vfx.Poof, center, new Color(0.78f, 0.78f, 0.82f, 0.9f));
            VfxService.PlayAt(Vfx.Sparkle, center, palette.Dress(color), Color.white);
            AudioService.PlaySfx(Sfx.Reveal);
        }

        // ------------------------------------------------------------------ events

        /// <summary>
        /// Takes what a move caused. The ramp lists follow the rules right away, so the next move can be made at
        /// once; each collection then plays out on its own: celebrate, open the door, walk out, leave, and let the
        /// next queued ramp roll in. Several collections can be in flight at the same time.
        /// </summary>
        /// <param name="leadIn">Time for the moved models to land before a collection starts celebrating.</param>
        public void ApplyEvents(List<BoardEvent> events, float leadIn)
        {
            List<BoardEvent> group = null;
            for (int i = 0; i < events.Count; i++)
            {
                BoardEvent e = events[i];
                switch (e.type)
                {
                    case BoardEventType.RampCollected:
                    {
                        RampView ramp = FindRamp(e.rampId);
                        if (ramp == null) break;
                        ramp.leaving = true;
                        ramp.SetHighlight(RampHighlight.None);
                        group = _groupPool.Count > 0 ? _groupPool.Pop() : new List<BoardEvent>(8);
                        _settling++;
                        StartCoroutine(PlayCollection(ramp, e.color, e.value, leadIn, group));
                        break;
                    }
                    case BoardEventType.RampRemoved:
                    {
                        RampView ramp = FindRamp(e.rampId);
                        if (ramp != null) _ramps.Remove(ramp);
                        break;
                    }
                    case BoardEventType.RampSpawned:
                    {
                        // In play for the rules now; on screen once the collected ramp ahead of it has left.
                        RampView ramp = SpawnHidden(e.rampId, e.value);
                        if (ramp == null) break;
                        _ramps.Add(ramp);
                        if (group != null) group.Add(e);
                        else ShowSpawned(ramp); // nothing to wait for
                        break;
                    }
                    case BoardEventType.LockOpened:
                    {
                        // Out of play until its rope drops, when the line that opened it walks out.
                        RampView ramp = FindRamp(e.rampId);
                        if (ramp != null && group != null) ramp.readyAt = float.MaxValue;
                        if (group != null) group.Add(e);
                        else if (ramp != null) Unlock(ramp);
                        break;
                    }
                    case BoardEventType.LockProgress:
                    case BoardEventType.ModelRevealed:
                        if (group != null) group.Add(e);
                        else Apply(e);
                        break;
                }
            }
        }

        /// <summary>A lock or reveal, played now.</summary>
        void Apply(BoardEvent e)
        {
            RampView ramp = FindRamp(e.rampId);
            if (ramp == null) return;
            switch (e.type)
            {
                case BoardEventType.ModelRevealed:
                    if (ramp.shown) Reveal(e.rampId, e.slot, e.color);
                    break;
                case BoardEventType.LockProgress:
                    ramp.SetLockCount(e.value, ramp.shown);
                    break;
                case BoardEventType.LockOpened:
                    Unlock(ramp);
                    break;
            }
        }

        RampView SpawnHidden(int rampId, int queueIndex)
        {
            if (_level == null || queueIndex < 0 || queueIndex >= _level.queue.Length) return null;
            RampDef def = _level.queue[queueIndex];
            RampView ramp = NewRamp(rampId);
            for (int i = 0; i < def.models.Length && i < _capacity; i++)
                AddModel(ramp, def.models[i].color, def.models[i].covered);
            ramp.Configure(_metrics, palette, def.door);
            ramp.SetLock(def.lockType, def.lockColor, def.lockCount, _metrics, palette);
            SetHidden(ramp, ramp.Locked);
            ramp.shown = false;
            ramp.gameObject.SetActive(false);
            return ramp;
        }

        /// <summary>The whole line celebrates, the door opens, they walk out and the ramp makes way.</summary>
        IEnumerator PlayCollection(RampView ramp, DressColor color, int total, float leadIn, List<BoardEvent> group)
        {
            if (leadIn > 0f) yield return Wait.Seconds(leadIn);
            // In a chain, this ramp may still be rolling in, or waiting for its own lock to drop.
            while (!ramp.shown || Time.time < ramp.readyAt) yield return null;

            Color dress = palette.Dress(color);
            Color pale = Color.Lerp(dress, Color.white, 0.55f);
            int count = ramp.models.Count;

            if (CollectStarted != null) CollectStarted(color, total, ramp.DoorWorldCenter(_metrics));
            AudioService.PlaySfx(Sfx.Collect);
            ramp.SetHighlight(RampHighlight.None);
            ramp.Pulse();
            for (int i = 0; i < count; i++)
            {
                ModelView model = ramp.models[i];
                model.SetPose(ModelPose.Celebrate);
                model.Hop((count - 1 - i) * 0.05f);
                VfxService.PlayAt(Vfx.Sparkle, model.Center, dress, Color.white);
            }
            VfxService.PlayAt(Vfx.Confetti, ramp.transform.position + new Vector3(0f, -_metrics.carpetLength * 0.35f, 0f), dress, pale);
            Shake(0.06f, 0.25f);
            yield return Wait.Seconds(config.celebrateDuration);

            ramp.OpenDoor();
            VfxService.PlayAt(Vfx.DoorBurst, ramp.DoorWorldCenter(_metrics), pale, Color.white);
            PhotographerFlashes(3);

            // Locks counting this collection react as the line heads for the door.
            for (int i = 0; i < group.Count; i++)
                if (group[i].type != BoardEventType.RampSpawned) Apply(group[i]);

            var doorLocal = new Vector3(0f, _metrics.doorHeight * 0.12f, 0f);
            float small = _metrics.modelScale * 0.62f;
            for (int i = 0; i < count; i++)
            {
                ModelView model = ramp.models[i];
                float delay = i * 0.07f;
                model.SetPose(ModelPose.Walkout);
                model.shadow.enabled = false;
                Tween.MoveLocal(model.transform, doorLocal, config.walkoutDuration, Ease.InQuad, delay);
                Tween.Scale(model.transform, new Vector3(small, small, 1f), config.walkoutDuration, Ease.InQuad, delay);
                Tween.Alpha(model.body, 0f, config.walkoutDuration * 0.35f, Ease.InQuad, delay + config.walkoutDuration * 0.65f);
            }
            yield return Wait.Seconds(config.walkoutDuration + (count - 1) * 0.07f + 0.02f);

            for (int i = 0; i < count; i++)
            {
                ramp.models[i].StopTweens();
                _modelPool.Release(ramp.models[i]);
            }
            ramp.models.Clear();

            // The emptied carpet rolls back up into the door and the others close the gap.
            ramp.RollOut();
            yield return Wait.Seconds(RampView.RollOutDuration);
            _columns.Remove(ramp);
            _layoutVersion++;
            Place(true);

            // The next queued ramp rolls in at the end of the row.
            RampView spawned = null;
            for (int i = 0; i < group.Count; i++)
            {
                if (group[i].type != BoardEventType.RampSpawned) continue;
                spawned = FindRamp(group[i].rampId);
                if (spawned != null) ShowSpawned(spawned);
            }
            yield return Wait.Seconds(0.12f);
            _live.Remove(ramp);
            ReleaseRamp(ramp);

            if (spawned != null)
            {
                yield return Wait.Seconds(0.6f); // the carpet is down by now
                for (int i = 0; i < group.Count; i++)
                    if (group[i].type == BoardEventType.ModelRevealed && group[i].rampId == spawned.RampId) Reveal(spawned.RampId, group[i].slot, group[i].color);
            }

            group.Clear();
            _groupPool.Push(group);
            _settling--;
        }

        void ShowSpawned(RampView ramp)
        {
            ramp.gameObject.SetActive(true);
            ramp.shown = true;
            _columns.Add(ramp);
            _layoutVersion++;
            ComputeMetrics();
            Place(true);
            Tween.Kill(ramp.transform);
            ramp.transform.localPosition = ColumnPosition(_columns.Count - 1);
            PlaceModels(ramp, false);
            ramp.RollIn(0f);
        }

        void Unlock(RampView ramp)
        {
            ramp.readyAt = 0f;
            if (!ramp.shown)
            {
                // Opened before it rolled in: it arrives without a rope.
                ramp.SetLock(LockType.None, DressColor.None, 0, _metrics, palette);
                SetHidden(ramp, false);
                return;
            }
            ramp.PlayUnlock();
            for (int i = 0; i < ramp.models.Count; i++) ramp.models[i].Appear(0.18f + i * 0.05f);
            AudioService.PlaySfx(Sfx.Unlock);
            Vector3 at = ramp.transform.position + new Vector3(0f, -_metrics.carpetLength * 0.5f, 0f);
            VfxService.PlayAt(Vfx.Sparkle, at, palette.gold, Color.white, 1.6f);
            VfxService.PlayAt(Vfx.Sparkle, at + new Vector3(0f, _metrics.carpetLength * 0.3f, 0f), palette.gold, Color.white, 1.2f);
        }

        /// <summary>Extra Ramp booster: an empty ramp joins the row; everything re-fits around it.</summary>
        public void AddRamp(int rampId)
        {
            RampView ramp = NewRamp(rampId);
            _ramps.Add(ramp);
            _columns.Add(ramp);
            _layoutVersion++;
            ComputeMetrics();
            ramp.Configure(_metrics, palette, DressColor.None);
            Place(true);
            Tween.Kill(ramp.transform);
            ramp.transform.localPosition = ColumnPosition(_columns.Count - 1);
            ramp.RollIn(0f);
            VfxService.PlayAt(Vfx.Sparkle, ramp.transform.position, palette.gold, Color.white, 1.5f);
            AudioService.PlaySfx(Sfx.Booster);
        }

        /// <summary>Whatever ramps are left roll away once the show is over.</summary>
        public IEnumerator PlayExit()
        {
            HideHint();
            for (int c = 0; c < _columns.Count; c++) _columns[c].RollOut();
            yield return Wait.Seconds(RampView.RollOutDuration);
            Clear();
        }

        /// <summary>Camera flashes from the photographers' pit along the bottom of the stage.</summary>
        public void PhotographerFlashes(int count)
        {
            Rect world = stage.WorldRect;
            Rect board = stage.BoardRect;
            for (int i = 0; i < count; i++)
            {
                var at = new Vector3(Random.Range(world.xMin + 0.6f, world.xMax - 0.6f), board.yMin - Random.Range(0.1f, 0.9f), 0f);
                VfxService.PlayAt(Vfx.FlashBulb, at, Color.white, null, Random.Range(0.8f, 1.4f));
            }
            AudioService.PlaySfx(Sfx.Shutter, Random.Range(0.92f, 1.1f), 0.7f);
        }

        public void Shake(float amplitude, float duration)
        {
            _shakeAmplitude = amplitude;
            _shakeDuration = duration;
            _shakeTime = duration;
        }

        // ------------------------------------------------------------------ hint

        /// <summary>Loops a pointer from the group to move over to the ramp it should go to.</summary>
        public void ShowHint(int fromSlot, int index, int toSlot)
        {
            if (!IsReady(fromSlot) || !IsReady(toSlot)) return;
            HideHint();
            _hintActive = true;
            _hintFrom = _ramps[fromSlot];
            _hintTo = _ramps[toSlot];
            _hintIndex = index;
            _hintStart = Time.time;
            _hintLoop = -1;
            _hintTo.SetHighlight(RampHighlight.Valid);
            if (pointer != null) pointer.enabled = true;
        }

        public void HideHint()
        {
            if (!_hintActive) return;
            _hintActive = false;
            if (_hintTo != null) _hintTo.SetHighlight(RampHighlight.None);
            _hintFrom = null;
            _hintTo = null;
            if (pointer != null) pointer.enabled = false;
        }

        void UpdateHint()
        {
            int fromColumn = _columns.IndexOf(_hintFrom);
            int toColumn = _columns.IndexOf(_hintTo);
            if (fromColumn < 0 || toColumn < 0 || _hintFrom.leaving || _hintTo.leaving || _hintIndex >= _hintFrom.models.Count)
            {
                HideHint();
                return;
            }

            const float period = 1.7f;
            float elapsed = Time.time - _hintStart;
            int loop = (int)(elapsed / period);
            float t = (elapsed - loop * period) / period;
            if (loop != _hintLoop)
            {
                _hintLoop = loop;
                for (int i = _hintIndex; i < _hintFrom.models.Count; i++) _hintFrom.models[i].Hop((i - _hintIndex) * 0.04f);
            }
            if (pointer == null) return;

            var head = new Vector3(_metrics.rampWidth * 0.12f, _metrics.modelHeight * 0.42f, 0f); // fingertip on her dress, face clear
            Vector3 a = ColumnPosition(fromColumn) + _metrics.SlotLocal(_hintIndex) + head;
            Vector3 b = ColumnPosition(toColumn) + _metrics.SlotLocal(Mathf.Min(_hintTo.models.Count, _capacity - 1)) + head;
            float travel = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.22f, 0.72f, t));
            float alpha = Mathf.Min(Mathf.InverseLerp(0f, 0.1f, t), Mathf.InverseLerp(1f, 0.88f, t));
            float press = t < 0.22f ? Mathf.Lerp(1.15f, 1f, t / 0.22f) : 1f;
            pointer.transform.position = Vector3.Lerp(a, b, travel);
            // the glove (UI 2.0 hint art) is drawn a little wider than a ramp, its fingertip (the sprite's pivot) on the model
            float spriteWidth = pointer.sprite != null ? pointer.sprite.bounds.size.x : 1f;
            float size = _metrics.rampWidth * 1.35f / Mathf.Max(0.01f, spriteWidth);
            pointer.transform.localScale = new Vector3(press, press, 1f) * size;
            pointer.color = new Color(1f, 1f, 1f, alpha);
        }

        // ------------------------------------------------------------------ per-frame

        void Update()
        {
            float dt = Time.deltaTime;
            float time = Time.time;

            for (int r = 0; r < _ramps.Count; r++)
            {
                if (!_ramps[r].shown) continue;
                List<ModelView> models = _ramps[r].models;
                for (int i = 0; i < models.Count; i++) models[i].Breathe(time);
            }

            if (_dragging && _drag.Count > 0) UpdateDrag(dt);
            if (_hintActive) UpdateHint();

            if (_shakeTime > 0f)
            {
                _shakeTime -= dt;
                float k = Mathf.Max(0f, _shakeTime / _shakeDuration);
                Vector2 offset = _shakeTime > 0f ? Random.insideUnitCircle * (_shakeAmplitude * k) : Vector2.zero;
                rampRoot.localPosition = offset;
            }
        }

        void UpdateDrag(float dt)
        {
            Vector3 lift = new Vector3(0f, config.dragLift, 0f);
            Vector3 target;
            if (_held) target = ColumnPosition(_dragRamp) + _metrics.SlotLocal(_dragIndex) + lift * 0.7f;
            else target = _pointerWorld + _grabOffset + lift;

            // Exponential smoothing: frame-rate independent, snappy on the leader and lazier down the chain.
            Transform leader = _drag[0].transform;
            Vector3 before = leader.position;
            Vector3 now = Vector3.Lerp(before, target, 1f - Mathf.Exp(-dt * 30f));
            leader.position = now;

            float velocityX = dt > 0f ? (now.x - before.x) / dt : 0f;
            _tilt = Mathf.Lerp(_tilt, Mathf.Clamp(-velocityX * 1.3f, -14f, 14f), 1f - Mathf.Exp(-dt * 12f));
            _drag[0].SetTilt(_tilt);

            float gap = _metrics.slotSpacing * 0.85f;
            float follow = 1f - Mathf.Exp(-dt * 22f);
            for (int i = 1; i < _drag.Count; i++)
            {
                Transform t = _drag[i].transform;
                Vector3 want = _drag[i - 1].transform.position + new Vector3(0f, -gap, 0f);
                t.position = Vector3.Lerp(t.position, want, follow);
                _drag[i].SetTilt(_tilt * (1f - i * 0.12f));
            }

            if (_placementTrail != null) _placementTrail.transform.position = _drag[0].Center;
            else if (dragTrail != null) dragTrail.transform.position = _drag[0].Center;
        }
    }
}
