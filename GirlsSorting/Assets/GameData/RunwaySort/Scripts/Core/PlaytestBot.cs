using System;
using System.Collections.Generic;

namespace RunwaySort.Core
{
    /// <summary>
    /// A simulated casual player, used at bake time to measure how hard a level plays. It never plans ahead: each
    /// move is scored with simple human habits (finish a line at its own door, keep same-color groups together, avoid
    /// spending empty ramps, uncover models) plus noise, and when it gets stuck it undoes a few moves back toward the
    /// last collection and tries again, as players do with the free undo. It is weaker than a person, so its win rate
    /// is a relative measure: compare levels with each other, not with real players.
    /// Bake-time only; allocates freely.
    /// </summary>
    public sealed class PlaytestBot
    {
        public int noise = 25;
        public int undoBudget = 8;
        public int stepLimit = 600;

        readonly BoardState _board = new BoardState();
        readonly List<BoardMove> _history = new List<BoardMove>(256);

        /// <summary>
        /// From the last <see cref="WinPercent"/> call: percent of games in which the bot first ran out of moves
        /// in the opening (before a third of the goal was collected). High = the level is hard at the start
        /// rather than as it goes on, which feels unfair: difficulty should grow as the board fills in.
        /// </summary>
        public int EarlyStuckPercent { get; private set; }

        /// <summary>From the last <see cref="WinPercent"/> call: average share of the goal (0–100) collected when the
        /// bot first ran out of moves, over the games where it did.</summary>
        public int AverageFirstStuck { get; private set; }

        int _firstStuck;

        /// <summary>Plays <paramref name="games"/> games and returns the percentage won (0–100).</summary>
        public int WinPercent(LevelDefinition level, int games, ulong seed)
        {
            var rng = new Rng(seed);
            int won = 0, early = 0, stuckGames = 0, stuckSum = 0;
            int earlyLimit = Math.Max(1, (level.goal + 2) / 3);
            for (int g = 0; g < games; g++)
            {
                if (Play(level, rng)) won++;
                if (_firstStuck < 0) continue;
                stuckGames++;
                stuckSum += level.goal > 0 ? _firstStuck * 100 / level.goal : 0;
                if (_firstStuck < earlyLimit) early++;
            }
            EarlyStuckPercent = games > 0 ? early * 100 / games : 0;
            AverageFirstStuck = stuckGames > 0 ? stuckSum / stuckGames : 100;
            return games > 0 ? won * 100 / games : 0;
        }

        bool Play(LevelDefinition level, Rng rng)
        {
            BoardState b = _board;
            b.Load(level);
            _history.Clear();
            int safe = 0, undos = undoBudget, nz = noise;
            int lastFrom = -1, lastTo = -1;
            _firstStuck = -1;

            for (int step = 0; step < stepLimit; step++)
            {
                if (b.IsWon) return true;
                if (!b.HasUsefulMove())
                {
                    if (_firstStuck < 0) _firstStuck = b.Collections;
                    if (undos <= 0 || _history.Count <= safe) return false;
                    // Undo cannot reach back past a collection.
                    undos--;
                    int back = Math.Min(_history.Count - safe, 2 + rng.Range(6));
                    _history.RemoveRange(_history.Count - back, back);
                    b.Load(level);
                    for (int k = 0; k < _history.Count; k++) b.TryMove(_history[k].from, _history[k].index, _history[k].to);
                    lastFrom = lastTo = -1;
                    nz += 6;
                    continue;
                }

                int best = int.MinValue, bf = 0, bi = 0, bt = 0;
                for (int f = 0; f < b.RampCount; f++)
                {
                    for (int i = b.MinGrabIndex(f); i < b.Count(f); i++)
                    {
                        for (int t = 0; t < b.RampCount; t++)
                        {
                            if (!b.CanDrop(f, i, t)) continue;
                            if (i == 0 && b.Count(t) == 0 && b.Door(t) == b.Door(f)) continue;
                            int s = Score(b, f, i, t) + rng.Range(nz + 1);
                            if (f == lastTo && t == lastFrom) s -= 30;
                            if (s > best) { best = s; bf = f; bi = i; bt = t; }
                        }
                    }
                }

                int fromId = b.RampId(bf), toId = b.RampId(bt), before = b.Collections;
                b.TryMove(bf, bi, bt);
                _history.Add(new BoardMove(bf, bi, bt));
                if (b.Collections != before) safe = _history.Count;
                lastFrom = b.IndexOfRamp(fromId);
                lastTo = b.IndexOfRamp(toId);
            }
            return b.IsWon;
        }

        static int Score(BoardState b, int f, int i, int t)
        {
            int n = b.Count(f), len = n - i;
            DressColor c = b.ColorAt(f, i);
            bool mono = true;
            for (int k = i; k < n; k++) if (b.ColorAt(f, k) != c || b.IsCovered(f, k)) { mono = false; break; }
            int s = mono ? 0 : -12;
            if (i > 0 && !b.IsCovered(f, i - 1) && b.ColorAt(f, i - 1) == c) s -= 10;   // splits a group

            int tn = b.Count(t);
            bool targetPure = true;
            for (int k = 0; k < tn; k++) if (b.ColorAt(t, k) != c || b.IsCovered(t, k)) { targetPure = false; break; }
            if (b.Door(t) == c && targetPure)
            {
                s += 6 * len;
                if (tn + len == b.Capacity && mono) s += 100;                               // completes a line
            }
            else if (tn == 0) s -= 8;                                                         // spends an empty ramp
            else s += 3;
            if (i > 0 && b.IsCovered(f, i - 1)) s += 6;                                      // uncovers someone
            if (i == 0 && b.Door(f) == c) s -= 6;                                            // leaves its own door
            return s;
        }
    }
}
