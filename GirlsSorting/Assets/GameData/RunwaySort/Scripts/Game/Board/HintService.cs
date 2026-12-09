using System.Threading;
using System.Threading.Tasks;
using RunwaySort.Core;

namespace RunwaySort
{
    public enum HintOutcome
    {
        /// <summary>A move that is on a winning line.</summary>
        Solved,
        /// <summary>The search ran out of budget; this is the most promising-looking move.</summary>
        BestGuess,
        /// <summary>No winning line exists from this position.</summary>
        Lost,
        /// <summary>No legal move at all.</summary>
        NoMoves
    }

    public struct HintResult
    {
        public HintOutcome outcome;
        public BoardMove move;
        /// <summary>The board version the hint was computed for; stale if the player has moved since.</summary>
        public int version;
    }

    /// <summary>
    /// Finds a good move off the main thread. The solver works on a private copy of the board, so the game keeps
    /// running at full frame rate while it searches; the controller polls <see cref="TryTake"/> from Update.
    /// </summary>
    public sealed class HintService
    {
        readonly BoardSolver _solver = new BoardSolver();
        readonly BoardState _snapshot = new BoardState();
        Task<HintResult> _task;
        CancellationTokenSource _cancel;

        public bool IsBusy { get { return _task != null; } }

        public bool Request(BoardState state, int version, int nodeBudget)
        {
            if (_task != null) return false; // one search at a time: the solver's buffers are not shared
            _snapshot.CopyFrom(state);
            _cancel = new CancellationTokenSource();
            CancellationToken token = _cancel.Token;
            _task = Task.Run(() => Search(version, nodeBudget, token), token);
            return true;
        }

        HintResult Search(int version, int nodeBudget, CancellationToken token)
        {
            var result = new HintResult { version = version };
            BoardSolver.Result solved = _solver.Solve(_snapshot, nodeBudget, null, token);
            if (solved.solved)
            {
                result.outcome = HintOutcome.Solved;
                result.move = solved.first;
            }
            else if (solved.exhausted)
            {
                result.outcome = HintOutcome.Lost;
            }
            else
            {
                BoardMove best;
                result.outcome = _solver.BestGreedyMove(_snapshot, out best) ? HintOutcome.BestGuess : HintOutcome.NoMoves;
                result.move = best;
            }
            return result;
        }

        /// <summary>True once, when a finished result is available.</summary>
        public bool TryTake(out HintResult result)
        {
            result = default(HintResult);
            if (_task == null || !_task.IsCompleted) return false;
            bool ok = _task.Status == TaskStatus.RanToCompletion;
            if (ok) result = _task.Result;
            _task = null;
            if (_cancel != null)
            {
                _cancel.Dispose();
                _cancel = null;
            }
            return ok;
        }

        /// <summary>Abandons a running search (level change, quit). The result is discarded when it arrives.</summary>
        public void Cancel()
        {
            if (_cancel != null) _cancel.Cancel();
        }
    }
}
