using System.Collections.Generic;
using RunwaySort.Core;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// QA helper: plays the current level by itself using the solver's line. Disabled by default; tick the
    /// component in the scene (or toggle it at runtime) to watch a level solve, soak-test all 50 levels, or
    /// profile the game with real moves happening.
    /// </summary>
    public sealed class AutoPlayer : MonoBehaviour
    {
        public BoardController board;
        [Tooltip("Seconds between moves.")]
        public float interval = 0.45f;
        public int solverNodes = 300000;

        readonly BoardSolver _solver = new BoardSolver();
        readonly List<BoardMove> _path = new List<BoardMove>();
        LevelDefinition _solvedFor;
        int _next;
        float _timer;

        void Update()
        {
            // Plays straight through collections, like a quick player, which also exercises the non-blocking board.
            if (board == null || !board.IsActive) return;
            _timer -= Time.deltaTime;
            if (_timer > 0f) return;
            _timer = interval;

            // Re-solve whenever the level changed or the board is not where the line expects it to be.
            BoardState state = board.State;
            bool valid = _solvedFor == state.Level && _next < _path.Count
                         && state.CanDrop(_path[_next].from, _path[_next].index, _path[_next].to);
            if (!valid)
            {
                BoardSolver.Result result = _solver.Solve(state, solverNodes, _path);
                _solvedFor = state.Level;
                _next = 0;
                if (!result.solved)
                {
                    Debug.LogWarning("AutoPlayer: no solution found for level " + state.Level.level + " from this position.");
                    enabled = false;
                    return;
                }
            }

            // A move onto a ramp that is still rolling in is refused for now; try it again next tick.
            BoardMove move = _path[_next];
            if (board.PlayMove(move.from, move.index, move.to)) _next++;
        }
    }
}
