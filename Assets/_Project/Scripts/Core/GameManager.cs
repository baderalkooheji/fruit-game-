using System;
using System.Collections;
using UnityEngine;
using UnityEngine.Events;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;

namespace FruitArcher
{
    /// <summary>High-level game states.</summary>
    public enum GameState
    {
        Menu,
        Playing,
        GameOver
    }

    /// <summary>What kind of feedback a ScoreFeedback describes (used by score popups).</summary>
    public enum ScoreFeedbackType
    {
        Hit,
        Bomb,
        TimeBonus
    }

    /// <summary>
    /// Everything a popup needs to show "+30 x3", "MULTI-HIT!", "-50" or "+5s".
    /// </summary>
    public readonly struct ScoreFeedback
    {
        public readonly ScoreFeedbackType Type;

        /// <summary>Signed points this event changed the score by (negative for bombs).</summary>
        public readonly int Points;

        /// <summary>Combo multiplier applied (1..maxComboMultiplier).</summary>
        public readonly int ComboMultiplier;

        /// <summary>Pierce multiplier applied (1 = single hit, 2+ = MULTI-HIT).</summary>
        public readonly int PierceCount;

        /// <summary>Seconds added (TimeBonus only).</summary>
        public readonly float Seconds;

        /// <summary>World position where the popup should appear.</summary>
        public readonly Vector3 Position;

        public ScoreFeedback(ScoreFeedbackType type, int points, int comboMultiplier, int pierceCount, float seconds, Vector3 position)
        {
            Type = type;
            Points = points;
            ComboMultiplier = comboMultiplier;
            PierceCount = pierceCount;
            Seconds = seconds;
            Position = position;
        }
    }

    /// <summary>
    /// Singleton that owns the game loop: state, timer, score, combo, misses and best score.
    /// Other systems report to it (RegisterHit / RegisterMiss / RegisterBomb / AddTime)
    /// and listen to its events. It never searches the scene for anything.
    /// </summary>
    [DefaultExecutionOrder(-100)] // Awake before everything else so Instance is ready.
    public class GameManager : MonoBehaviour
    {
        private const string BestScoreKey = "FruitArcher.BestScore";

        public static GameManager Instance { get; private set; }

        [Header("Round")]
        [Tooltip("Length of a round in seconds (golden fruit can extend it).")]
        [SerializeField, Min(1f)] private float roundDuration = 60f;

        [Tooltip("Missed non-bomb fruit allowed before game over.")]
        [SerializeField, Min(1)] private int maxMisses = 5;

        [Tooltip("Seconds between game over and the start melon reappearing.")]
        [SerializeField, Min(0f)] private float returnToMenuDelay = 3f;

        [Header("Combo")]
        [Tooltip("Max seconds between hits to keep the combo going.")]
        [SerializeField, Min(0.1f)] private float comboWindow = 1.5f;

        [Tooltip("Highest combo multiplier.")]
        [SerializeField, Range(1, 10)] private int maxComboMultiplier = 5;

        [Header("Bomb")]
        [SerializeField, Min(0)] private int bombPenalty = 50;
        [SerializeField, Range(0f, 1f)] private float bombHapticAmplitude = 1f;
        [SerializeField, Min(0f)] private float bombHapticDuration = 0.4f;

        [Header("Haptics (HapticImpulsePlayer on each controller)")]
        [SerializeField] private HapticImpulsePlayer leftHandHaptics;
        [SerializeField] private HapticImpulsePlayer rightHandHaptics;

        [Header("Audio (2D sources)")]
        [Tooltip("2D AudioSource for jingles. Pitch stays at 1.")]
        [SerializeField] private AudioSource jingleSource;

        [Tooltip("Separate 2D AudioSource for the combo chime, because its pitch changes.")]
        [SerializeField] private AudioSource comboSource;

        [SerializeField] private AudioClip startJingle;
        [SerializeField] private AudioClip gameOverJingle;
        [SerializeField] private AudioClip newBestJingle;
        [SerializeField] private AudioClip comboChime;

        [Tooltip("Pitch added per combo step (combo 2 = 1 + step, combo 3 = 1 + 2*step ...).")]
        [SerializeField, Range(0f, 0.3f)] private float comboPitchStep = 0.12f;

        [Tooltip("The chime starts playing from this combo count.")]
        [SerializeField, Min(2)] private int comboChimeFromCombo = 2;

        [Header("Events (Inspector wiring)")]
        [SerializeField] private UnityEvent onGameStarted = new UnityEvent();
        [SerializeField] private UnityEvent onGameOver = new UnityEvent();
        [SerializeField] private UnityEvent onReturnedToMenu = new UnityEvent();
        [SerializeField] private UnityEvent<Vector3> onBombHit = new UnityEvent<Vector3>();

        // ---------- C# events for code (HUD, popups, launcher) ----------
        public event Action<GameState> StateChanged;
        public event Action<int> ScoreChanged;
        /// <summary>Args: combo count, combo multiplier.</summary>
        public event Action<int, int> ComboChanged;
        /// <summary>Args: misses so far, max misses.</summary>
        public event Action<int, int> MissesChanged;
        public event Action<ScoreFeedback> FeedbackRaised;

        // ---------- Runtime state ----------
        private GameState state = GameState.Menu;
        private int score;
        private int bestScore;
        private bool isNewBest;
        private int combo;
        private float lastHitTime = float.NegativeInfinity;
        private int misses;
        private float timeRemaining;
        private float elapsedPlayTime;
        private Coroutine returnToMenuRoutine;

        // ---------- Public read-only API ----------
        public GameState State => state;
        public bool IsPlaying => state == GameState.Playing;
        public int Score => score;
        public int BestScore => bestScore;
        public bool IsNewBest => isNewBest;
        public int Combo => combo;
        public int ComboMultiplier => Mathf.Clamp(combo, 1, maxComboMultiplier);
        public int Misses => misses;
        public int MaxMisses => maxMisses;
        public int LivesRemaining => Mathf.Max(0, maxMisses - misses);
        public float TimeRemaining => timeRemaining;
        public float RoundDuration => roundDuration;

        /// <summary>0..1 over the base round length. Drives difficulty curves. Bonus time doesn't slow the ramp.</summary>
        public float RoundProgress => Mathf.Clamp01(elapsedPlayTime / roundDuration);

        public UnityEvent OnGameStarted => onGameStarted;
        public UnityEvent OnGameOver => onGameOver;
        public UnityEvent OnReturnedToMenu => onReturnedToMenu;
        public UnityEvent<Vector3> OnBombHit => onBombHit;

        private void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Debug.LogWarning("[GameManager] Duplicate GameManager destroyed.", this);
                Destroy(gameObject);
                return;
            }

            Instance = this;
            bestScore = PlayerPrefs.GetInt(BestScoreKey, 0);
            timeRemaining = roundDuration;
        }

        private void OnDestroy()
        {
            if (Instance == this)
            {
                Instance = null;
            }
        }

        private void Update()
        {
            if (state != GameState.Playing)
            {
                return;
            }

            float deltaTime = Time.deltaTime;
            timeRemaining -= deltaTime;
            elapsedPlayTime += deltaTime;

            // Combo expires when no hit lands within the window.
            if (combo > 0 && Time.time - lastHitTime > comboWindow)
            {
                SetCombo(0);
            }

            if (timeRemaining <= 0f)
            {
                timeRemaining = 0f;
                EndGame();
            }
        }

        // =====================================================================
        // Game flow
        // =====================================================================

        /// <summary>Starts a new round. Only valid from the Menu state (called by the start melon).</summary>
        public void StartGame()
        {
            if (state != GameState.Menu)
            {
                return;
            }

            if (returnToMenuRoutine != null)
            {
                StopCoroutine(returnToMenuRoutine);
                returnToMenuRoutine = null;
            }

            isNewBest = false;
            elapsedPlayTime = 0f;
            timeRemaining = roundDuration;
            lastHitTime = float.NegativeInfinity;
            SetScore(0);
            SetCombo(0);
            SetMisses(0);

            SetState(GameState.Playing);
            PlayJingle(startJingle);
            onGameStarted.Invoke();
        }

        /// <summary>Ends the round (timer ran out or too many misses).</summary>
        public void EndGame()
        {
            if (state != GameState.Playing)
            {
                return;
            }

            isNewBest = score > bestScore;
            if (isNewBest)
            {
                bestScore = score;
                PlayerPrefs.SetInt(BestScoreKey, bestScore);
                PlayerPrefs.Save(); // Quest apps are often killed without a clean quit, so save right away.
            }

            SetCombo(0);
            SetState(GameState.GameOver);
            PlayJingle(isNewBest && newBestJingle != null ? newBestJingle : gameOverJingle);
            onGameOver.Invoke();

            returnToMenuRoutine = StartCoroutine(ReturnToMenuAfterDelay());
        }

        private IEnumerator ReturnToMenuAfterDelay()
        {
            yield return new WaitForSeconds(returnToMenuDelay);
            returnToMenuRoutine = null;
            SetState(GameState.Menu);
            onReturnedToMenu.Invoke();
        }

        // =====================================================================
        // Reporting API (called by Fruit, StartTarget, etc.)
        // =====================================================================

        /// <summary>
        /// Registers a fruit hit. Returns the points actually awarded.
        /// total = points * comboMultiplier * pierceCount
        /// </summary>
        public int RegisterHit(int points, int pierceCount, Vector3 position)
        {
            if (state != GameState.Playing)
            {
                return 0;
            }

            bool chained = combo > 0 && Time.time - lastHitTime <= comboWindow;
            SetCombo(chained ? combo + 1 : 1);
            lastHitTime = Time.time;

            int pierceMultiplier = Mathf.Max(1, pierceCount);
            int comboMultiplier = ComboMultiplier;
            int total = Mathf.Max(0, points) * comboMultiplier * pierceMultiplier;

            SetScore(score + total);
            PlayComboChime();

            FeedbackRaised?.Invoke(new ScoreFeedback(
                ScoreFeedbackType.Hit, total, comboMultiplier, pierceMultiplier, 0f, position));

            return total;
        }

        /// <summary>Registers a non-bomb fruit that fell without being hit.</summary>
        public void RegisterMiss()
        {
            if (state != GameState.Playing)
            {
                return;
            }

            SetMisses(misses + 1);

            if (misses >= maxMisses)
            {
                EndGame();
            }
        }

        /// <summary>Registers a bomb hit: penalty, combo reset, two-hand rumble, bomb event.</summary>
        public void RegisterBomb(Vector3 position)
        {
            if (state != GameState.Playing)
            {
                return;
            }

            SetScore(Mathf.Max(0, score - bombPenalty));
            SetCombo(0);
            lastHitTime = float.NegativeInfinity;

            XRHaptics.SendBoth(leftHandHaptics, rightHandHaptics, bombHapticAmplitude, bombHapticDuration);

            onBombHit.Invoke(position);
            FeedbackRaised?.Invoke(new ScoreFeedback(
                ScoreFeedbackType.Bomb, -bombPenalty, 1, 1, 0f, position));
        }

        /// <summary>Adds bonus time (golden fruit).</summary>
        public void AddTime(float seconds, Vector3 position)
        {
            if (state != GameState.Playing || seconds <= 0f)
            {
                return;
            }

            timeRemaining += seconds;
            FeedbackRaised?.Invoke(new ScoreFeedback(
                ScoreFeedbackType.TimeBonus, 0, 1, 1, seconds, position));
        }

        // =====================================================================
        // Internal setters that raise events
        // =====================================================================

        private void SetState(GameState newState)
        {
            if (state == newState)
            {
                return;
            }

            state = newState;
            StateChanged?.Invoke(state);
        }

        private void SetScore(int newScore)
        {
            score = newScore;
            ScoreChanged?.Invoke(score);
        }

        private void SetCombo(int newCombo)
        {
            if (combo == newCombo)
            {
                return;
            }

            combo = newCombo;
            ComboChanged?.Invoke(combo, ComboMultiplier);
        }

        private void SetMisses(int newMisses)
        {
            misses = newMisses;
            MissesChanged?.Invoke(misses, maxMisses);
        }

        // =====================================================================
        // Audio
        // =====================================================================

        private void PlayJingle(AudioClip clip)
        {
            if (jingleSource == null || clip == null)
            {
                return;
            }

            jingleSource.PlayOneShot(clip);
        }

        private void PlayComboChime()
        {
            if (comboSource == null || comboChime == null || combo < comboChimeFromCombo)
            {
                return;
            }

            // The pitch keeps rising past the max multiplier but is capped at 2 so it never gets shrill.
            comboSource.pitch = Mathf.Min(2f, 1f + comboPitchStep * (combo - 1));
            comboSource.PlayOneShot(comboChime);
        }

        // =====================================================================
        // Debug helpers (right-click the component header in Play mode)
        // =====================================================================

        [ContextMenu("Debug/Start Game")]
        private void DebugStartGame()
        {
            StartGame();
        }

        [ContextMenu("Debug/End Game")]
        private void DebugEndGame()
        {
            EndGame();
        }

        [ContextMenu("Debug/Reset Best Score")]
        private void DebugResetBestScore()
        {
            bestScore = 0;
            PlayerPrefs.DeleteKey(BestScoreKey);
            PlayerPrefs.Save();
            Debug.Log("[GameManager] Best score reset.");
        }
    }
}
