using System;
using System.Collections;
using RunwaySort.Core;
using UnityEngine;

namespace RunwaySort
{
    /// <summary>
    /// The game loop around the board: load progress, start a level, hand out boosters, react to collections,
    /// run the win and fail flows, and move on to the next show. It talks to the board only through
    /// <see cref="BoardController"/>'s public surface and events.
    /// </summary>
    public sealed class GameManager : MonoBehaviour
    {
        [Header("Data")]
        public GameConfig config;
        public LevelDatabase levels;
        public DressPalette palette;
        [Tooltip("The old (slim) girls. Used instead of the palette above when GirlCast says this player has the old cast.")]
        public DressPalette oldPalette;
        [Tooltip("Trail that flies from a sorted ramp's door to the goal bar, which fills when it lands (VFX/Prefabs/Tube Complete FX).")]
        public GameObject collectTrailPrefab;
        public ArtLibrary art;

        [Header("Scene")]
        public BoardController board;
        public StageBackdrop backdrop;
        public HudView hud;
        public PopupView popup;
        public LookbookView lookbook;
        public SettingsView settings;
        public PhotoShootView photoShoot;
        public AudioService audioService;

        [Header("UI 2.0 art")]
        [Tooltip("Lettered words (Graphics/ui 2.0/text): ratings on the victory screen and praise over the stage.")]
        public Sprite[] words = new Sprite[0];
        public Sprite goalIcon;
        public Sprite failBadge;
        public Sprite retryIcon;

        [Header("Internet check")]
        [Tooltip("The first time after install, winning this level needs an internet connection to go on. 0 = no checks. Remote Config 'internet_check_first_level' overrides it; 'internet_check_enabled' switches all checks off.")]
        public int internetCheckFirst = 5;
        [Tooltip("After the first check, every this many won levels need an internet connection again, on any day. 0 = no more checks. Remote Config 'internet_check_every' overrides it.")]
        public int internetCheckEvery = 5;
        [Tooltip("Once the first check is passed, the internet is checked again every this many seconds, and the No Internet card shows at once when it is gone. 0 = no timed checks. Remote Config 'internet_recheck_seconds' overrides it.")]
        public int internetRecheckSeconds = 60;
        [Tooltip("Optional icon for the No Internet card.")]
        public Sprite noInternetIcon;
        [Tooltip("Optional icon for the Ads Blocked card (Remote Config 'adblock_check_enabled', off by default).")]
        public Sprite adsBlockedIcon;

        [Header("Debug")]
        [Tooltip("Start at this level instead of the saved one (0 = use the save). Editor and development builds only.")]
        public int debugStartLevel;
        [Tooltip("Force a cast of girls in the editor and development builds. Auto = this player's saved choice.")]
        public DebugCast debugCast;

        public enum DebugCast { Auto, New, Old }

        // lettered praise words: a random one over the stage on every collection, never the same twice in a row
        static readonly string[] PraiseWords = { "splendid", "gorgeous", "fabulous", "enchanting", "perfect", "picture perfect" };
        static readonly string[] LegendaryWords = { "absolutely lovely", "picture perfect", "enchanting", "gorgeous" };
        static readonly string[] GreatWords = { "beautifully done", "splendid", "fabulous" };

        string _lastPraise;
        string _lastRating;

        /// <summary>A random word from the pool that is not the one shown last time (unless the pool has only one).</summary>
        static string PickFresh(string[] pool, ref string last)
        {
            int k = UnityEngine.Random.Range(0, pool.Length);
            if (pool.Length > 1 && pool[k] == last) k = (k + UnityEngine.Random.Range(1, pool.Length)) % pool.Length;
            last = pool[k];
            return last;
        }

        /// <summary>A lettered word by name (file names in Graphics/ui 2.0/text, e.g. "picture perfect").</summary>
        Sprite Word(string name)
        {
            string key = "text_" + name.Replace(' ', '_');
            for (int i = 0; i < words.Length; i++)
                if (words[i] != null && words[i].name == key) return words[i];
            return null;
        }
        const int TutorialHintMoves = 6;
        const float StartToastSeconds = 1.1f; // the level-start toast (streak, hard show) clears quickly

        PlayerProgress _progress;
        LevelDefinition _level;
        int _tutorialHintedMove = -1;
        bool _tutorial;
        bool _onTutorialLine;
        bool _tutorialTipShown; // a scripted tutorial tip is on screen (shown until the guided steps end)
        bool _failShown;
        bool _smartUndoRunning;
        bool _waitingForInternet;
        bool _internetCheckNow;
        bool _internetManualRetry;
        static string ConnectivityUrl = "https://clients3.google.com/generate_204"; // answers 204 only when the internet really works (not const: tests point it elsewhere)
        // Ad servers that ad blockers and ad-blocking DNS cut off (Google for AdMob, AppLovin for MAX; MAX loads its ads
        // from ms.applvn.com). Ads count as blocked as soon as any one of them does not resolve to a real address.
        static string[] AdServerHosts = { "googleads.g.doubleclick.net", "ms.applovin.com", "ms.applvn.com" };

        enum Access { Ok, Offline, AdsBlocked }
        float _levelStartTime;
        static bool _gameplayReadySent;

        void Awake()
        {
            BannerBackground.EnsureExists(); // the Splash canvas normally brings it; this covers editor runs of GamePlay alone
            Application.targetFrameRate = 60;
            QualitySettings.vSyncCount = 0;
            UseCast();
        }

        /// <summary>Puts this player's girls on the board, photo shoot and Lookbook, before anything is built.</summary>
        void UseCast()
        {
            Cast cast = GirlCast.Current;
            if (debugCast != DebugCast.Auto && (Application.isEditor || Debug.isDebugBuild))
                cast = debugCast == DebugCast.Old ? Cast.Old : Cast.New;
            if (cast == Cast.Old && oldPalette != null) palette = oldPalette;
            board.view.palette = palette;
            BoardLayout.UseFigure(palette);
        }

        void Start()
        {
            _progress = SaveService.Load();
            if (audioService != null) audioService.Muted = !_progress.sound;

            board.Collected += OnCollected;
            board.Won += OnWon;
            board.Stuck += OnStuck;
            board.Changed += OnBoardChanged;
            board.HintReady += OnHintReady;
            board.BecameLost += OnBecameLost;
            board.Moved += moves => Vibrate(HapticStrength.Tick);

            hud.undoButton.button.onClick.AddListener(UseUndo);
            hud.hintButton.button.onClick.AddListener(UseHint);
            hud.rampButton.button.onClick.AddListener(UseExtraRamp);
            hud.settingsButton.onClick.AddListener(ShowSettings);
            hud.lookbookButton.onClick.AddListener(ShowLookbook);
            if (settings != null) WireSettings();

            int level = _progress.level;
            if (debugStartLevel > 0 && (Application.isEditor || Debug.isDebugBuild)) level = debugStartLevel;
            hud.SetCoins(_progress.coins, false);
            BeginLevel(level);
            CheckPendingCheckpoint();
            StartCoroutine(InternetRecheckLoop());

            if (!_gameplayReadySent)
            {
                _gameplayReadySent = true;
                GameEvents.RaiseGameplayReady(Time.realtimeSinceStartup);
            }
        }

        float LevelSeconds { get { return Time.realtimeSinceStartup - _levelStartTime; } }

        void OnApplicationPause(bool paused)
        {
            if (paused && _progress != null) SaveService.Save(_progress);
            // Left while the No Internet card was up (often to turn Wi-Fi on: a "restored" may follow).
            if (paused) ReportLeftAtCard();
            // Back from the settings (Wi-Fi, Private DNS): check again at once instead of waiting for the next round.
            if (!paused && _waitingForInternet) _internetCheckNow = true;
        }

        // ------------------------------------------------------------------ level start

        // ------------------------------------------------------------------ goal trail

        const float GoalFlightSeconds = 0.6f;
        const float GoalTrailScale = 0.5f; // the prefab is drawn big; half reads as a spark, not a comet
        // The glow over the bar (Bar_Glow_BG_status) is a 7.05 x 2.38 particle whose bright pill fills 76% x 34% of it,
        // and it swells to 1.35x its size at its brightest. It is stretched per axis so at that peak the pill sits just
        // outside the bar: 8% wider and 1.3x as tall, the rest a soft halo.
        static readonly Vector2 BarGlowParticle = new Vector2(7.05f, 2.38f) * 1.35f;
        static readonly Vector2 BarGlowPill = new Vector2(0.76f, 0.34f);
        static readonly Vector2 BarGlowOverBar = new Vector2(1.08f, 1.3f);
        FxTrail[] _goalTrails;
        int _nextGoalTrail;
        int _levelRun; // bumped on every level start, so a trail still flying from the last level fills nothing

        /// <summary>
        /// A trail flies from the door to the point the goal bar is about to fill to; the bar fills and glows when it
        /// lands. False when there is no trail effect, so the caller fills the bar at once.
        /// </summary>
        bool FlyToGoal(int total, Vector3 doorWorld)
        {
            if (collectTrailPrefab == null || hud.goalBar == null) return false;
            if (_goalTrails == null)
            {
                _goalTrails = new FxTrail[3];
                for (int i = 0; i < _goalTrails.Length; i++) _goalTrails[i] = FxTrail.Create(collectTrailPrefab, transform, SortOrder.OverlayVfx, GoalTrailScale);
            }
            FxTrail trail = _goalTrails[_nextGoalTrail];
            _nextGoalTrail = (_nextGoalTrail + 1) % _goalTrails.Length;

            // The fill is sized to its value; the track it sits in is the whole bar.
            var track = (hud.goalBar.transform.parent as RectTransform) ?? (RectTransform)hud.goalBar.transform;
            var corners = new Vector3[4];
            track.GetWorldCorners(corners); // 0 bottom-left, 2 top-right
            float fill = _level.goal > 0 ? Mathf.Clamp01(total / (float)_level.goal) : 1f;
            Vector3 barCenter = (corners[0] + corners[2]) * 0.5f;
            var fillCorners = new Vector3[4];
            ((RectTransform)hud.goalBar.transform).GetWorldCorners(fillCorners);
            barCenter.y = (fillCorners[0].y + fillCorners[2].y) * 0.5f; // the visible bar line, not the track's padding
            Vector3 target = new Vector3(Mathf.Lerp(corners[0].x, corners[2].x, fill), barCenter.y, 0f);
            Vector3 start = new Vector3(doorWorld.x, doorWorld.y, 0f);
            barCenter.z = 0f;

            var glowScale = new Vector3(
                (corners[2].x - corners[0].x) * BarGlowOverBar.x / BarGlowPill.x / BarGlowParticle.x,
                (corners[2].y - corners[0].y) * BarGlowOverBar.y / BarGlowPill.y / BarGlowParticle.y, 1f);
            int run = _levelRun;
            int goal = _level.goal;
            Tween.Kill(trail.transform);
            trail.Begin(start);
            Tween.Jump(trail.transform, target, 1.2f, GoalFlightSeconds, Ease.InOutQuad, 0f, () =>
            {
                trail.End();
                if (run != _levelRun) return;
                hud.SetGoal(total, goal, true);
                VfxService.PlayAt(Vfx.BarGlow, barCenter, Color.white, glowScale);
            });
            return true;
        }

        void BeginLevel(int levelNumber)
        {
            _levelRun++;
            LevelProgress.SetCurrent(levelNumber); // for analytics (works in any scene)
            _level = levels.Get(levelNumber);
            if (_level == null)
            {
                Debug.LogError("Runway Sort: the level database is empty. Run Runway Sort ▸ Build ▸ Bake Levels.");
                return;
            }

            GrantUnlockedBoosters(levelNumber);
            _failShown = false;
            _tutorial = _level.intro == LevelIntro.Tutorial || (_level.tutorialMoves != null && _level.tutorialMoves.Length > 0);
            _tutorialHintedMove = -1;
            _onTutorialLine = _tutorial;
            _tutorialTipShown = false;

            hud.HideToast();
            board.view.stage.SetExtraBottomInset(_tutorial ? config.tutorialCaptionInset : 0f);
            hud.SetLevel(levelNumber, _level.difficulty);
            hud.SetGoal(0, _level.goal, false);
            hud.SetStreak(_progress.streak);
            board.StartLevel(_level);
            RefreshBoosters();

            // Analytics: attempt number at this level survives app restarts.
            if (_progress.attemptsLevel != levelNumber)
            {
                _progress.attemptsLevel = levelNumber;
                _progress.attempts = 0;
            }
            _progress.attempts++;
            _progress.levelsStarted++;
            SaveService.Save(_progress);
            _levelStartTime = Time.realtimeSinceStartup;
            GameEvents.RaiseLevelStarted(levelNumber, _level.difficulty, _progress.attempts);

            if (!_tutorial && goalIcon != null)
            {
                ShowGoal(AfterGoal);
                return;
            }
            AfterGoal();
        }

        /// <summary>What a level opens with once its goal card is dismissed: tutorial tip, a new mechanic, or a word of encouragement.</summary>
        void AfterGoal()
        {
            if (_tutorial)
            {
                hud.ShowToast("Drag a model onto a ramp that ends in her color.\nEveryone behind her comes along.", 600f);
                _tutorialTipShown = true; // goes when the guided steps end
                // A tutorial level can also introduce something; its card shows over the board.
                if (_level.intro != LevelIntro.Tutorial && _level.intro != LevelIntro.None && !_progress.HasSeen(_level.intro))
                    ShowIntro(_level.intro);
            }
            else if (_level.intro != LevelIntro.None && !_progress.HasSeen(_level.intro))
            {
                ShowIntro(_level.intro);
            }
            else if (_progress.streak >= 2)
            {
                hud.ShowToast(_progress.streak + " streak! You're on a roll!", StartToastSeconds);
            }
            else if (_level.difficulty == LevelDifficulty.Hard)
            {
                hud.ShowToast("Hard show: " + config.hardRewardMultiplier + "x coins", StartToastSeconds);
            }
            else if (_level.difficulty == LevelDifficulty.SuperHard)
            {
                hud.ShowToast("Super hard show! " + config.superHardRewardMultiplier + "x coins", StartToastSeconds);
            }
        }

        void GrantUnlockedBoosters(int levelNumber)
        {
            if (!_progress.hintsGranted && levelNumber >= config.hintUnlockLevel)
            {
                _progress.hintsGranted = true;
                _progress.hints += config.startingHints;
            }
            if (!_progress.extraRampsGranted && levelNumber >= config.extraRampUnlockLevel)
            {
                _progress.extraRampsGranted = true;
                _progress.extraRamps += config.startingExtraRamps;
            }
        }

        void ShowIntro(LevelIntro intro)
        {
            _progress.MarkSeen(intro);
            SaveService.Save(_progress);

            string title, body;
            Sprite icon;
            switch (intro)
            {
                case LevelIntro.Undo:
                    title = "Undo";
                    body = "Changed your mind? Undo takes back your last move. It is always free.";
                    icon = art.iconUndo;
                    break;
                case LevelIntro.Hint:
                    title = "Stylist Hint";
                    body = "Stuck? Your stylist points out a good move. You start with " + config.startingHints + ".";
                    icon = art.iconHint;
                    break;
                case LevelIntro.ExtraRamp:
                    title = "Extra Ramp";
                    body = "Stage too crowded? Roll out one more empty white ramp to park models on, once per show. You start with " + config.startingExtraRamps + ".";
                    icon = art.iconRamp;
                    break;
                case LevelIntro.Covered:
                    title = "Garment Bags";
                    body = "A model in a grey bag hides her dress. She steps out once nobody stands behind her. Until then she, and everyone ahead of her, stays put.";
                    icon = art.iconHanger;
                    break;
                case LevelIntro.VipLock:
                    title = "VIP Rope";
                    body = "A roped-off ramp hides who is behind the rope. It opens when you complete a collection in the color on its badge.";
                    icon = art.iconLock;
                    break;
                case LevelIntro.CountLock:
                    title = "Backstage Rope";
                    body = "The number on the badge counts down with every collection you complete. At zero, the ramp opens.";
                    icon = art.iconLock;
                    break;
                case LevelIntro.BothLocks:
                    title = "Double Booking";
                    body = "VIP ropes and backstage ropes on one stage. Decide which one to open first.";
                    icon = art.iconLock;
                    break;
                default:
                    return;
            }
            popup.Show(icon, palette.gold, title, body, "Got it", null);
        }

        // ------------------------------------------------------------------ board events

        void OnCollected(DressColor color, int total, Vector3 doorWorld)
        {
            Color dress = palette.Dress(color);
            if (!FlyToGoal(total, doorWorld))
            {
                hud.SetGoal(total, _level.goal, true);
                hud.Fly(art.iconHanger, dress, doorWorld, hud.goalIcon);
            }
            Sprite word = Word(PickFresh(PraiseWords, ref _lastPraise));
            hud.ShowPraise(word);
            Vibrate();
            if (backdrop != null) backdrop.Flare(dress);
            if (_tutorial && _level.intro == LevelIntro.Tutorial && total == 1)
            {
                hud.ShowToast("A full line walks out through the door of her color.\nWhite doors never open: park models there.", 600f);
                _tutorialTipShown = true; // goes when the guided steps end
            }
            // A scripted tutorial line (levels 1–3) runs to its last step; only free play wraps up here.
            else if (_tutorial && !_onTutorialLine && total >= Mathf.Min(2, _level.goal) && total < _level.goal)
            {
                _tutorial = false;
                board.view.HideHint();
                board.view.stage.SetExtraBottomInset(0f);
                hud.ShowToast("Fill every colored door with its own color. You've got it!", 3f);
            }
        }

        void OnBoardChanged()
        {
            RefreshBoosters();
            MaybeTutorialHint();
        }

        /// <summary>Level 1 shows the next good move for the first few moves, for free.</summary>
        void MaybeTutorialHint()
        {
            if (!_tutorial || !board.IsActive || board.IsBusy || board.HintPending) return;
            if (board.MoveCount >= TutorialHintMoves)
            {
                _tutorial = false;
                HideTutorialTip();
                return;
            }
            if (_tutorialHintedMove == board.MoveCount) return;
            if (TryTutorialLine()) return;
            if (board.RequestHint(false)) _tutorialHintedMove = board.MoveCount;
        }

        /// <summary>
        /// Points at the level's scripted tutorial move while the player follows the script. Once they make a
        /// different move the hints fall back to the solver, which always finds a way from wherever they are.
        /// </summary>
        bool TryTutorialLine()
        {
            int[] line = _level.tutorialMoves;
            int k = board.MoveCount;
            if (!_onTutorialLine || line == null || k * 3 + 2 >= line.Length)
            {
                return EndTutorialLine();
            }
            if (k > 0)
            {
                BoardMove last = board.LastMove;
                int p = (k - 1) * 3;
                if (last.from != line[p] || last.index != line[p + 1] || last.to != line[p + 2])
                {
                    return EndTutorialLine();
                }
            }
            if (!board.ShowHint(new BoardMove(line[k * 3], line[k * 3 + 1], line[k * 3 + 2])))
            {
                return EndTutorialLine();
            }
            _tutorialHintedMove = k;
            string[] tips = _level.tutorialTips;
            if (tips != null && k < tips.Length && !string.IsNullOrEmpty(tips[k]))
            {
                hud.ShowToast(tips[k], 600f);
                _tutorialTipShown = true;
            }
            else HideTutorialTip(); // this step has no tip of its own: the previous one is done
            return true;
        }

        /// <summary>The scripted line is over (finished, or the player went their own way): its tip goes too.</summary>
        bool EndTutorialLine()
        {
            _onTutorialLine = false;
            HideTutorialTip();
            return false;
        }

        void HideTutorialTip()
        {
            if (!_tutorialTipShown) return;
            _tutorialTipShown = false;
            hud.HideToast();
        }

        void OnHintReady(HintOutcome outcome)
        {
            if (_tutorial) return;
            if (outcome == HintOutcome.Lost) hud.ShowToast("No way through from here. Try Undo or an Extra Ramp.", 3f);
            else if (outcome == HintOutcome.NoMoves) hud.ShowToast("No moves left.");
        }

        /// <summary>The board can no longer be won although moves are left: say so now, not only at the jam.</summary>
        void OnBecameLost()
        {
            if (_tutorial || popup.IsOpen || !board.IsActive) return;
            GameEvents.RaiseLevelLost(_level.level, LevelSeconds, board.MoveCount);
            if (RampUnlocked && !RewardedAds.Busy && board.ExtraRampWouldSave())
            {
                OfferRescue();
                return;
            }
            string tip = UndoUnlocked && (board.CanUndo || board.CanRewind) ? "Tap Undo to go back to where it still works."
                : RampUnlocked && board.CanAddExtraRamp ? "An Extra Ramp may help, or restart the show."
                : "Restart the show to try again.";
            hud.ShowToast("This show can't be finished from here.\n" + tip, 4f);
            if (UndoUnlocked && (board.CanUndo || board.CanRewind)) hud.undoButton.Bump();
            RefreshBoosters();
        }

        /// <summary>
        /// The board just became impossible to win and one more ramp would make it winnable again: offer that ramp
        /// (a rewarded video when none is in stock and coins are short) instead of leaving the player to restart.
        /// Undo stays on offer when it can help. Closing the card keeps playing. Analytics: "rescue_offer".
        /// </summary>
        void OfferRescue()
        {
            bool withAd = NeedsAd(_progress.extraRamps, config.extraRampPrice);
            int level = _level.level;
            GameEvents.RaiseRescueOffer("shown", level, withAd);
            var options = new System.Collections.Generic.List<PopupButton>();
            if (UndoUnlocked && (board.CanUndo || board.CanRewind))
                options.Add(new PopupButton("Undo", () =>
                {
                    GameEvents.RaiseRescueOffer("undo", level, withAd);
                    UseUndo();
                }));
            options.Add(new PopupButton("+1 Ramp", () =>
            {
                GameEvents.RaiseRescueOffer("ramp", level, withAd);
                UseExtraRamp("rescue_ramp");
            }, true, art.iconRamp, withAd));
            popup.Show(new PopupCard
            {
                title = "NO WAY THROUGH",
                // the coloured ramp from the booster bar: the plain white glyph is lost on the cream card
                icon = hud.rampButton.icon.sprite != null ? hud.rampButton.icon.sprite : art.iconRamp,
                body = "This show can't be finished from here.\nRoll out one more ramp to park on and keep going.",
                showClose = true,
                onClose = () => GameEvents.RaiseRescueOffer("declined", level, withAd),
                buttons = options.ToArray()
            });
            if (UndoUnlocked && (board.CanUndo || board.CanRewind)) hud.undoButton.Bump();
            RefreshBoosters();
        }

        void OnStuck()
        {
            if (_failShown && popup.IsOpen) return;
            _failShown = true;
            AudioService.PlaySfx(Sfx.Fail);
            GameEvents.RaiseLevelStuck(_level.level, LevelSeconds);

            // Rewind (rewarded video) takes the Undo slot: back to where the show can still be won, a few moves
            // or, when needed, past a finished line.
            bool undoFixes = false;
            if (UndoUnlocked && board.CanUndo) board.UndoStepsToWinnable(out undoFixes);
            bool canRewind = UndoUnlocked && (undoFixes || board.CanRewind);
            bool canRamp = RampUnlocked && board.CanAddExtraRamp;
            string body = canRewind && canRamp ? "The stage is jammed. Rewind to where the show can still be won, roll out an extra ramp, or start again."
                : canRewind ? "The stage is jammed. Rewind to where the show can still be won, or start again."
                : canRamp ? "The stage is jammed. Roll out an extra ramp, or start the show again."
                : "The stage is jammed. Start the show again. Your streak resets.";
            if (canRamp && !_progress.HasSeen(LevelIntro.ExtraRamp))
            {
                // First jam since Extra Ramp unlocked: explain it where it helps (its intro card is then skipped).
                _progress.MarkSeen(LevelIntro.ExtraRamp);
                SaveService.Save(_progress);
                body = "The stage is jammed. New: Extra Ramp rolls out one more empty white ramp to park models on, once per show."
                    + (canRewind ? " Or Rewind." : "");
            }
            // UI 2.0 "Level Failed": sad hanger, how far the show got, then the ways out (Retry on the right).
            var card = new PopupCard
            {
                title = "LEVEL FAILED",
                icon = goalIcon != null ? goalIcon : art.iconRestart,
                iconHeight = 260f,
                badge = failBadge,
                body = canRamp && body.Contains("New: Extra Ramp")
                    ? "Out of Moves!\n<size=60%>New: Extra Ramp rolls out one more empty ramp to park models on, once per show.</size>"
                    : "Out of Moves!",
                progress = board.State.Collections,
                progressTotal = _level.goal,
                showClose = true
            };
            var options = new System.Collections.Generic.List<PopupButton>();
            if (canRewind) options.Add(new PopupButton("Rewind", OfferRewind, false, null, true));
            if (canRamp) options.Add(new PopupButton("Extra Ramp", UseExtraRamp, false, null,
                NeedsAd(_progress.extraRamps, config.extraRampPrice)));
            options.Add(new PopupButton("Retry", Restart, true, retryIcon));
            card.buttons = options.ToArray();
            popup.Show(card);
        }

        void OnWon()
        {
            Vibrate(HapticStrength.Success);
            StartCoroutine(WinSequence());
        }

        IEnumerator WinSequence()
        {
            popup.Close();
            hud.HideToast();

            // Rating: how clean was the run?
            int help = board.UndoCount + board.HintCount;
            string rating;
            int ratingBonus;
            if (help == 0 && !board.ExtraRampUsed)
            {
                rating = "Flawless!";
                ratingBonus = config.flawlessBonus;
            }
            else if (!board.ExtraRampUsed && help <= 3)
            {
                rating = "Legendary!";
                ratingBonus = config.legendaryBonus;
            }
            else
            {
                rating = "Great!";
                ratingBonus = 0;
            }

            // Reward: base + per collection, multiplied on Hard and Super Hard, plus streak and rating bonuses.
            int multiplier = _level.difficulty == LevelDifficulty.SuperHard ? config.superHardRewardMultiplier
                : _level.difficulty == LevelDifficulty.Hard ? config.hardRewardMultiplier : 1;
            int streak = _progress.streak + 1;
            int reward = config.baseReward + config.rewardPerCollection * _level.goal;
            reward *= multiplier;
            int streakPercent = Mathf.Min(config.maxStreakBonusPercent, config.streakBonusPercent * (streak - 1));
            reward += reward * streakPercent / 100 + ratingBonus;

            // Commit progress before any animation, so quitting mid-celebration loses nothing.
            _progress.level = Mathf.Max(_progress.level, _level.level) + 1;
            _progress.streak = streak;
            _progress.bestStreak = Mathf.Max(_progress.bestStreak, streak);
            _progress.coins += reward;
            _progress.levelsCompleted++;
            for (int i = 0; i < _level.colors.Length; i++) _progress.lookbook[(int)_level.colors[i]]++;
            SaveService.Save(_progress);

            GameEvents.RaiseLevelCompleted(new LevelResult
            {
                level = _level.level,
                difficulty = _level.difficulty,
                rating = rating.TrimEnd('!'),
                reward = reward,
                streak = streak,
                seconds = LevelSeconds,
                attempt = _progress.attemptsLevel == _level.level ? _progress.attempts : 1,
                undos = board.UndoCount,
                hints = board.HintCount,
                extraRamp = board.ExtraRampUsed
            });
            if (_tutorial) GameEvents.RaiseTutorialCompleted(_level.level);

            Rect view = board.view.stage.WorldRect;
            Vector3 confettiTop = new Vector3(view.center.x, view.yMax + 0.5f, 0f);
            if (VfxService.Has(Vfx.WinConfetti)) VfxService.PlayAt(Vfx.WinConfetti, confettiTop, Color.white);
            else VfxService.PlayAt(Vfx.ConfettiRain, confettiTop, Color.white, palette.gold);
            board.view.PhotographerFlashes(5);
            yield return Wait.Seconds(0.7f);
            yield return board.view.PlayExit();

            if (ScreenFlash.Instance != null) ScreenFlash.Instance.Flash(Color.white, 0.9f, 0.5f);
            string[] pool = rating == "Flawless!" ? new[] { "flawless" } : rating == "Legendary!" ? LegendaryWords : GreatWords;
            photoShoot.Show(_level, palette, Word(PickFresh(pool, ref _lastRating)), reward, NextShow);
        }

        void NextShow()
        {
            // At the checkpoints the show only goes on with an internet connection: the first once level
            // internet_check_first_level is won after install, then every internet_check_every won levels.
            if (_level != null && !_waitingForInternet && CheckpointDue(_level.level))
            {
                // Saved only once the check passes: a player who quits at the card (or closes the app) is asked again
                // at the next launch, see CheckPendingCheckpoint.
                int checkpoint = _level.level;
                StartCoroutine(RequireInternet(() => { MarkCheckpointPassed(checkpoint); ContinueNextShow(); }));
                return;
            }
            ContinueNextShow();
        }

        bool CheckpointDue(int wonLevel)
        {
            return (InternetGate.Enabled || InternetGate.AdsCheckEnabled)
                && InternetGate.IsDue(wonLevel, _progress.internetCheckedLevel, InternetGate.FirstLevel(internetCheckFirst), InternetGate.Every(internetCheckEvery));
        }

        void MarkCheckpointPassed(int wonLevel)
        {
            _progress.internetCheckedLevel = Mathf.Max(_progress.internetCheckedLevel, wonLevel);
            SaveService.Save(_progress);
        }

        /// <summary>
        /// At launch: the last won level brought a checkpoint the player never got through (quit at the No Internet or
        /// Ads Blocked card, or closed the app while it was up). The card comes back over the current level, which
        /// waits behind it, so closing and reopening the app no longer skips a checkpoint.
        /// </summary>
        void CheckPendingCheckpoint()
        {
            if (_level == null || _waitingForInternet) return;
            int lastWon = _progress.level - 1;
            if (lastWon <= 0 || !CheckpointDue(lastWon)) return;
            StartCoroutine(RequireInternet(() => MarkCheckpointPassed(lastWon)));
        }

        /// <summary>
        /// After the first checkpoint is passed, the internet (and, with the ads check on, the ad servers) is checked
        /// every internet_recheck_seconds while the game is in front. When it is gone, the No Internet / Ads Blocked
        /// card shows at once, over the level, and stays until the player is back online. The count waits while
        /// another card or popup is up.
        /// </summary>
        IEnumerator InternetRecheckLoop()
        {
            float waited = 0f;
            while (true)
            {
                yield return null;
                int every = InternetGate.RecheckSeconds(internetRecheckSeconds);
                bool on = every > 0 && _level != null && _progress.internetCheckedLevel > 0
                    && (InternetGate.Enabled || InternetGate.AdsCheckEnabled);
                if (!on || _waitingForInternet || popup.IsOpen)
                {
                    waited = 0f;
                    continue;
                }
                waited += Time.unscaledDeltaTime;
                if (waited < every) continue;
                waited = 0f;

                Access access = Access.Ok;
                yield return CheckAccess(r => access = r);
                // Checked again inside RequireInternet before the card shows, so a one-off failure doesn't bring it up.
                if (access != Access.Ok && !_waitingForInternet && _level != null)
                    yield return RequireInternet(() => { });
            }
        }

        void ContinueNextShow()
        {
            GameEvents.RaiseNextShowPressed(_progress.level);
            hud.SetCoins(_progress.coins, true);
            if (ScreenFlash.Instance != null) ScreenFlash.Instance.Flash(Color.black, 0.6f, 0.45f);
            BeginLevel(_progress.level);
        }

        // ------------------------------------------------------------------ internet check

        /// <summary>
        /// Real check (Wi-Fi or mobile data alike): Google's connectivity address answers 204 only when the internet
        /// actually works, so Wi-Fi without internet, used-up data and login-page Wi-Fi all count as offline.
        /// </summary>
        IEnumerator CheckInternet(Action<bool> done)
        {
            if (Application.internetReachability == NetworkReachability.NotReachable)
            {
                _offlineReason = ConnectionCheck.NoNetwork;
                done(false);
                yield break;
            }
            using (var req = UnityEngine.Networking.UnityWebRequest.Head(ConnectivityUrl))
            {
                req.timeout = 5;
                yield return req.SendWebRequest();
                _offlineReason = ConnectionCheck.Classify(req);
                done(_offlineReason == ConnectionCheck.Ok);
            }
        }

        /// <summary>Why the last check failed (<see cref="ConnectionCheck"/>), for analytics.</summary>
        string _offlineReason = ConnectionCheck.Ok;

        string AccessReason(Access access)
        {
            return access == Access.AdsBlocked ? ConnectionCheck.AdsBlocked : access == Access.Offline ? _offlineReason : ConnectionCheck.Ok;
        }

        /// <summary>The player left the game (home button, app switch, closed it) while the card was up: the
        /// "left" action, so leaving is told apart from pressing Quit. Players who went to turn Wi-Fi on and came
        /// back send a "restored" afterwards.</summary>
        bool _quittingAtCard;

        void ReportLeftAtCard()
        {
            if (_quittingAtCard || !_waitingForInternet || !popup.IsOpen || _level == null) return;
            GameEvents.RaiseInternetPopup(PopupAction(_cardAccess, "left"), _level.level, Time.realtimeSinceStartup - _cardSince, AccessReason(_cardAccess));
        }

        Access _cardAccess = Access.Ok;
        float _cardSince;

        /// <summary>
        /// Ad servers: blocked when any of them does not resolve to a real address (a blocklist may cut off AppLovin but
        /// not Google, or the other way round, and either leaves the player without ads). Ad blockers (Private DNS such
        /// as AdGuard, blocking VPNs) answer 0.0.0.0, 127.0.0.1 or nothing. All hosts are looked up at once, so the
        /// check takes at most 5 seconds. This asks the system resolver, which forgets the old answers as soon as
        /// Private DNS is switched off; UnityWebRequest keeps its own DNS cache, so a check through it would still see
        /// the blocked answer for a while after the player turned the blocker off.
        /// </summary>
        IEnumerator CheckAdServers(Action<bool> done)
        {
            var lookups = new System.Threading.Tasks.Task<System.Net.IPAddress[]>[AdServerHosts.Length];
            for (int i = 0; i < AdServerHosts.Length; i++)
            {
                try { lookups[i] = System.Net.Dns.GetHostAddressesAsync(AdServerHosts[i]); }
                catch (Exception) { done(false); yield break; } // a host that cannot even be looked up counts as blocked
            }
            float timeout = 5f;
            while (timeout > 0f && !Array.TrueForAll(lookups, l => l.IsCompleted))
            {
                timeout -= Time.unscaledDeltaTime;
                yield return null;
            }
            foreach (var lookup in lookups)
            {
                // not answered in time, failed, or answered with a blocking address: blocked
                if (lookup.Status != System.Threading.Tasks.TaskStatus.RanToCompletion || !HasRealAddress(lookup.Result))
                {
                    done(false);
                    yield break;
                }
            }
            done(true);
        }

        static bool HasRealAddress(System.Net.IPAddress[] addresses)
        {
            if (addresses == null) return false;
            foreach (System.Net.IPAddress a in addresses)
            {
                if (System.Net.IPAddress.IsLoopback(a)) continue;
                if (a.Equals(System.Net.IPAddress.Any) || a.Equals(System.Net.IPAddress.IPv6Any)) continue;
                return true;
            }
            return false;
        }

        IEnumerator CheckAccess(Action<Access> done)
        {
            bool online = false;
            yield return CheckInternet(r => online = r);
            if (!online)
            {
                done(Access.Offline);
                yield break;
            }
            if (!InternetGate.AdsCheckEnabled)
            {
                done(Access.Ok);
                yield break;
            }
            bool ads = false;
            yield return CheckAdServers(r => ads = r);
            done(ads ? Access.Ok : Access.AdsBlocked);
        }

        /// <summary>
        /// Online (and, when the ads check is on, ads reachable): goes straight on. Otherwise the No Internet or Ads
        /// Blocked card stays up and it is checked again every two seconds (or at once on Retry); the card closes by
        /// itself as soon as the problem is gone.
        /// </summary>
        IEnumerator RequireInternet(Action then)
        {
            _waitingForInternet = true;
            Access access = Access.Ok;
            yield return CheckAccess(r => access = r);
            if (access != Access.Ok)
            {
                float since = Time.realtimeSinceStartup;
                Access shown = Access.Ok;
                while (access != Access.Ok)
                {
                    if (access != shown || !popup.IsOpen)
                    {
                        if (access != shown) GameEvents.RaiseInternetPopup(PopupAction(access, "shown"), _level.level, 0f, AccessReason(access));
                        shown = access;
                        _cardAccess = access;
                        _cardSince = since;
                        ShowAccessCard(access);
                    }
                    _internetCheckNow = false;
                    float wait = 2f;
                    while (wait > 0f && !_internetCheckNow)
                    {
                        wait -= Time.unscaledDeltaTime;
                        yield return null;
                    }
                    bool manual = _internetManualRetry;
                    _internetManualRetry = false;
                    yield return CheckAccess(r => access = r);
                    if (manual && access == Access.Offline) hud.ShowToast("Still no internet. Turn on Wi-Fi or mobile data.", 2f);
                    if (manual && access == Access.AdsBlocked) hud.ShowToast("Ads are still blocked. Turn off your ad blocker.", 2f);
                }
                popup.Close();
                hud.ShowToast(shown == Access.Offline ? "You're back online!" : "Thank you! The show goes on.", 1.5f);
                GameEvents.RaiseInternetPopup(PopupAction(shown, "restored"), _level.level, Time.realtimeSinceStartup - since, ConnectionCheck.Ok);
            }
            _waitingForInternet = false;
            then();
        }

        /// <summary>Analytics action: "shown" / "restored" / "quit" / "left" for No Internet, "adblock_..." for Ads Blocked.</summary>
        static string PopupAction(Access access, string action)
        {
            return access == Access.AdsBlocked ? "adblock_" + action : action;
        }

        void ShowAccessCard(Access access)
        {
            bool offline = access == Access.Offline;
            popup.Show(new PopupCard
            {
                title = offline ? "No Internet" : "Ads Blocked",
                icon = offline ? noInternetIcon : adsBlockedIcon,
                body = offline
                    ? "Turn on Wi-Fi or mobile data to keep playing.\nThe show goes on as soon as you're back online."
                    : "Ads keep the show free.\nTurn off your ad blocker or Private DNS to keep playing.",
                showClose = false,
                buttons = new[]
                {
                    new PopupButton("Quit", () => QuitForInternet(access)),
                    new PopupButton("Retry", () => { _internetCheckNow = true; _internetManualRetry = true; }, true)
                }
            });
        }

        void QuitForInternet(Access access)
        {
            GameEvents.RaiseInternetPopup(PopupAction(access, "quit"), _level.level, Time.realtimeSinceStartup - _cardSince, AccessReason(access));
            _quittingAtCard = true; // Application.Quit pauses the app: not also "left"
            SaveService.Save(_progress);
            Application.Quit(); // does nothing in the Editor: the card simply comes back
        }

        /// <summary>Starting over counts as failing the level: the win streak resets.</summary>
        void Restart()
        {
            // Analytics: level_fail is the one "lost this attempt" event. Its reason says what the board was like:
            // restart_stuck (out of moves), restart_lost (unwinnable, moves still left) or restart (a free choice).
            GameEvents.RaiseLevelFailed(_level.level, _failShown ? "restart_stuck" : board.IsLost ? "restart_lost" : "restart", LevelSeconds);
            _progress.streak = 0;
            SaveService.Save(_progress);
            if (ScreenFlash.Instance != null) ScreenFlash.Instance.Flash(Color.black, 0.6f, 0.4f);
            BeginLevel(_level.level);
        }

        // ------------------------------------------------------------------ boosters

        bool UndoUnlocked { get { return _level != null && _level.level >= config.undoUnlockLevel; } }
        bool HintUnlocked { get { return _level != null && _level.level >= config.hintUnlockLevel; } }
        bool RampUnlocked { get { return _level != null && _level.level >= config.extraRampUnlockLevel; } }

        void RefreshBoosters()
        {
            bool playing = board.IsActive;
            hud.undoButton.SetState(UndoUnlocked, BoosterButton.Unlimited, 0, board.CanUndo || (board.IsLost && !_smartUndoRunning && board.CanRewind));
            hud.hintButton.SetState(HintUnlocked, _progress.hints, config.hintPrice, playing && !board.HintPending && !RewardedAds.Busy,
                NeedsAd(_progress.hints, config.hintPrice), board.HasPaidHint);
            hud.rampButton.SetState(RampUnlocked, _progress.extraRamps, config.extraRampPrice, board.CanAddExtraRamp && !RewardedAds.Busy,
                NeedsAd(_progress.extraRamps, config.extraRampPrice));
        }

        void UseUndo()
        {
            if (!UndoUnlocked || _smartUndoRunning) return;
            if (board.IsLost)
            {
                SmartUndo(); // known dead end: go straight back to where the show can still be won
                return;
            }
            if (board.Undo())
            {
                hud.undoButton.Bump();
                GameEvents.RaiseBoosterUsed("undo", _level.level, false);
            }
        }

        /// <summary>Undo out of a dead end: takes back as many moves as needed to reach a position that can still be won.</summary>
        void SmartUndo()
        {
            if (!UndoUnlocked || _smartUndoRunning) return;
            bool fixes;
            int steps = board.UndoStepsToWinnable(out fixes);
            if (!fixes && board.CanRewind)
            {
                AskRewind(steps);
                return;
            }
            if (steps <= 0) return;
            hud.HideToast();
            hud.undoButton.Bump();
            GameEvents.RaiseBoosterUsed(steps > 1 ? "undo_smart" : "undo", _level.level, false);
            StartCoroutine(UndoSeveral(steps));
        }

        /// <summary>Undo was tapped in a dead end that Undo cannot get out of.</summary>
        void AskRewind(int undoSteps)
        {
            if (popup.IsOpen) return;
            AudioService.PlaySfx(Sfx.Button);
            var options = new System.Collections.Generic.List<PopupButton>();
            if (undoSteps > 0) options.Add(new PopupButton("Undo anyway", () => StartCoroutine(UndoSeveral(undoSteps))));
            options.Add(new PopupButton("Not now", null));
            options.Add(new PopupButton("Rewind", OfferRewind, true, null, true));
            popup.Show(new PopupCard
            {
                title = "Rewind?",
                icon = art.iconUndo,
                iconColor = palette.gold,
                iconHeight = 150f,
                body = "The wrong turn came before your last finished line, so Undo can't fix this show. Rewind goes back to where it can still be won.",
                buttons = options.ToArray()
            });
        }

        /// <summary>Rewind costs a rewarded video (or one of the daily free uses when no video can show).</summary>
        void OfferRewind()
        {
            if (RewardedAds.Busy || _smartUndoRunning) return;
            AudioService.PlaySfx(Sfx.Button);
            RewardedAds.Show("rewind", result =>
            {
                switch (result)
                {
                    case RewardedResult.Rewarded:
                    case RewardedResult.FreeNoAd:
                        RewindNow();
                        break;
                    case RewardedResult.Cancelled:
                        hud.ShowToast("Watch the whole video to rewind.");
                        break;
                    default:
                        hud.ShowToast("No video available right now. Try again in a moment.");
                        break;
                }
                RefreshBoosters();
            });
            RefreshBoosters();
        }

        /// <summary>Back to the newest position that can still be won: by undoing when that is enough, otherwise
        /// past the last finished line.</summary>
        void RewindNow()
        {
            bool fixes = false;
            int steps = board.CanUndo ? board.UndoStepsToWinnable(out fixes) : 0;
            if (fixes && steps > 0)
            {
                _failShown = false;
                GameEvents.RaiseBoosterUsed("rewind", _level.level, false);
                StartCoroutine(UndoSeveral(steps)); // also points at the next good move
                return;
            }
            DoRewind();
        }

        void DoRewind()
        {
            int back = board.Rewind();
            if (back <= 0)
            {
                hud.ShowToast("Nothing to rewind.");
                return;
            }
            _failShown = false;
            hud.SetGoal(board.State.Collections, _level.goal, false);
            hud.undoButton.Bump();
            GameEvents.RaiseBoosterUsed("rewind", _level.level, false);
            if (ScreenFlash.Instance != null) ScreenFlash.Instance.Flash(Color.white, 0.5f, 0.35f);
            hud.ShowToast("Rewound " + back + " moves, to where the show can still be won.", 2.5f);
            board.RequestHint(false); // point at the way out, free (also before the Hint booster unlocks)
            RefreshBoosters();
        }

        IEnumerator UndoSeveral(int steps)
        {
            _smartUndoRunning = true;
            int done = 0;
            for (int i = 0; i < steps; i++)
            {
                if (!board.Undo()) break;
                done++;
                if (i < steps - 1) yield return Wait.Seconds(0.12f);
            }
            _smartUndoRunning = false;
            if (done > 1) hud.ShowToast("Went back " + done + " moves, to where the show can still be won.", 2.5f);
            // The way out is often narrow (players re-jammed within seconds): point at the next good move, free.
            if (done > 0) board.RequestHint(false); // free pointer, also before the Hint booster unlocks
            RefreshBoosters();
        }

        /// <summary>None in stock and not enough coins: the booster is earned with a rewarded video instead.</summary>
        bool NeedsAd(int stock, int price)
        {
            return stock <= 0 && _progress.coins < price;
        }

        /// <summary>
        /// Plays a rewarded video for one booster. Watched to the end: one goes into the stock and is used at once.
        /// Closed early or no video: a toast, nothing spent.
        /// </summary>
        void EarnWithVideo(string placement, string boosterName, Action grantOne, Action useNow)
        {
            if (RewardedAds.Busy) return;
            AudioService.PlaySfx(Sfx.Button);
            RewardedAds.Show(placement, result =>
            {
                switch (result)
                {
                    case RewardedResult.Rewarded:
                    case RewardedResult.FreeNoAd: // no ad could show: given free (limited per day)
                        grantOne();
                        SaveService.Save(_progress);
                        useNow();
                        break;
                    case RewardedResult.Cancelled:
                        hud.ShowToast("Watch the whole video to get a free " + boosterName + ".");
                        break;
                    default:
                        hud.ShowToast("No video available right now. Try again in a moment.");
                        break;
                }
                RefreshBoosters();
            });
            RefreshBoosters();
        }

        void UseHint()
        {
            if (!HintUnlocked || !board.IsActive || board.HintPending || RewardedAds.Busy) return;
            if (board.ReplayHint())
            {
                hud.hintButton.Bump(); // already paid for: until that move is played, it is shown again for free
                return;
            }
            if (NeedsAd(_progress.hints, config.hintPrice))
            {
                EarnWithVideo("hint", "hint", () => _progress.hints++, UseHint);
                return;
            }
            if (!Pay(ref _progress.hints, config.hintPrice)) return;
            if (!board.RequestHint())
            {
                Refund(ref _progress.hints, config.hintPrice);
                return;
            }
            hud.hintButton.Bump();
            GameEvents.RaiseBoosterUsed("hint", _level.level, _paidWithCoins);
            AfterSpend();
        }

        void UseExtraRamp() { UseExtraRamp("extra_ramp"); }

        /// <param name="placement">Rewarded-ad placement when a video is needed: "extra_ramp" (booster button or jam
        /// card) or "rescue_ramp" (the lost-board rescue card).</param>
        void UseExtraRamp(string placement)
        {
            if (!RampUnlocked || !board.CanAddExtraRamp || RewardedAds.Busy) return;
            if (NeedsAd(_progress.extraRamps, config.extraRampPrice))
            {
                EarnWithVideo(placement, "extra ramp", () => _progress.extraRamps++, () => UseExtraRamp(placement));
                return;
            }
            if (!Pay(ref _progress.extraRamps, config.extraRampPrice)) return;
            if (!board.AddExtraRamp())
            {
                Refund(ref _progress.extraRamps, config.extraRampPrice);
                return;
            }
            hud.rampButton.Bump();
            GameEvents.RaiseBoosterUsed("extra_ramp", _level.level, _paidWithCoins);
            AfterSpend();
        }

        bool _paidWithCoins;

        /// <summary>Uses one from the stock, or buys one with coins when the stock is empty.</summary>
        bool Pay(ref int stock, int price)
        {
            if (stock > 0)
            {
                stock--;
                _paidWithCoins = false;
                return true;
            }
            if (_progress.coins >= price)
            {
                _progress.coins -= price;
                _paidWithCoins = true;
                return true;
            }
            hud.ShowToast("Not enough coins. Win shows to earn more.");
            return false;
        }

        void Refund(ref int stock, int price)
        {
            if (_paidWithCoins) _progress.coins += price;
            else stock++;
        }

        void AfterSpend()
        {
            hud.SetCoins(_progress.coins, true);
            SaveService.Save(_progress);
            RefreshBoosters();
        }

        // ------------------------------------------------------------------ menus

        void ShowSettings()
        {
            if (popup.IsOpen || (settings != null && settings.IsOpen)) return;
            AudioService.PlaySfx(Sfx.Button);
            GameEvents.RaiseScreenOpened("settings", _level.level);
            if (settings != null) { settings.Show(_progress); return; }
            popup.Show(art.iconGear, palette.gold, "Settings",
                "Show " + _level.level + "  ·  Best streak " + _progress.bestStreak,
                "Resume", null,
                _progress.sound ? "Sound: On" : "Sound: Off", ToggleSound,
                "Restart show", Restart);
        }

        /// <summary>UI 2.0 "Are You Sure?": restarting gives up the show (and the streak).</summary>
        void ConfirmRestart()
        {
            if (popup.IsOpen) return;
            popup.Show(new PopupCard
            {
                title = "Are You Sure?",
                body = "Do you want to quit the level?",
                showClose = true,
                buttons = new[] { new PopupButton("Cancel", null), new PopupButton("Yes", Restart, true) }
            });
        }

        /// <summary>UI 2.0 level goal card: what this show asks for, before the curtain opens.</summary>
        void ShowGoal(Action then)
        {
            popup.Show(new PopupCard
            {
                title = "SHOW " + _level.level,
                subtitle = "GOAL",
                icon = goalIcon,
                iconHeight = 290f,
                body = "Collect " + _level.goal + " Outfits",
                progress = 0,
                progressTotal = _level.goal,
                showClose = true,
                onClose = then,
                buttons = new[] { new PopupButton("PLAY", then, true) }
            });
        }

        void ToggleSound()
        {
            _progress.sound = !_progress.sound;
            if (audioService != null) audioService.Muted = !_progress.sound;
            SaveService.Save(_progress);
            AudioService.PlaySfx(Sfx.Button);
            ShowSettings();
        }

        void WireSettings()
        {
            settings.music.Changed += on => { _progress.music = on; MusicPlayer.SetOn(on); SaveService.Save(_progress); AudioService.PlaySfx(Sfx.Button); };
            settings.sound.Changed += on =>
            {
                _progress.sound = on;
                if (audioService != null) audioService.Muted = !on;
                SaveService.Save(_progress);
                AudioService.PlaySfx(Sfx.Button);
            };
            settings.vibration.Changed += on =>
            {
                _progress.vibration = on;
                SaveService.Save(_progress);
                AudioService.PlaySfx(Sfx.Button);
                Vibrate(HapticStrength.Light); // a taste of it when switched on
            };
            settings.restartButton.onClick.AddListener(() =>
            {
                settings.Close(); // plays the button sound
                ConfirmRestart();
            });
        }

        /// <summary>A short message where the player is looking: on the settings card when it is open.</summary>
        void Note(string text)
        {
            if (settings != null && settings.IsOpen) settings.ShowNote(text);
            else hud.ShowToast(text);
        }

        void Vibrate(HapticStrength strength = HapticStrength.Medium)
        {
            if (_progress != null && _progress.vibration) Haptics.Play(strength);
        }

        void ShowLookbook()
        {
            if (popup.IsOpen || (settings != null && settings.IsOpen)) return;
            GameEvents.RaiseScreenOpened("lookbook", _level.level);
            lookbook.Show(_progress, palette);
        }
    }
}
