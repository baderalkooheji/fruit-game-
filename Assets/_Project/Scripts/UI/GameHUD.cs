using TMPro;
using UnityEngine;

namespace FruitArcher
{
    /// <summary>
    /// World-space scoreboard with Menu / Playing / GameOver panels, driven by GameManager events.
    /// Also spawns ScorePopups for every score feedback event.
    /// </summary>
    [DisallowMultipleComponent]
    public class GameHUD : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameManager gameManager;

        [Tooltip("The XR camera (PlayerRig/Camera Offset/Main Camera). Popups face it.")]
        [SerializeField] private Transform cameraTransform;

        [Header("Panels")]
        [SerializeField] private GameObject menuPanel;
        [SerializeField] private GameObject playingPanel;
        [SerializeField] private GameObject gameOverPanel;

        [Header("Menu Panel")]
        [SerializeField] private TMP_Text menuBestText;

        [Header("Playing Panel")]
        [SerializeField] private TMP_Text scoreText;
        [SerializeField] private TMP_Text timeText;
        [SerializeField] private TMP_Text comboText;

        [Tooltip("One object per life, left to right. Lost lives are hidden.")]
        [SerializeField] private GameObject[] lifeDots;

        [Header("Game Over Panel")]
        [SerializeField] private TMP_Text finalScoreText;
        [SerializeField] private TMP_Text gameOverBestText;
        [SerializeField] private GameObject newBestLabel;

        [Header("Time Colours")]
        [SerializeField] private Color timeNormalColor = Color.white;
        [SerializeField] private Color timeWarningColor = new Color(1f, 0.3f, 0.25f);
        [SerializeField, Min(0f)] private float timeWarningThreshold = 10f;

        [Header("Popups")]
        [SerializeField] private ScorePopup popupPrefab;
        [SerializeField] private float popupHeightOffset = 0.25f;
        [SerializeField] private Color hitColor = Color.white;
        [SerializeField] private Color comboColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color multiHitColor = new Color(1f, 0.35f, 0.9f);
        [SerializeField] private Color bombColor = new Color(1f, 0.25f, 0.2f);
        [SerializeField] private Color timeBonusColor = new Color(0.4f, 1f, 0.5f);
        [SerializeField, Min(1f)] private float multiHitSizeMultiplier = 1.4f;

        private int lastShownSeconds = -1;
        private bool lastWarningState;

        private void OnEnable()
        {
            if (gameManager == null)
            {
                gameManager = GameManager.Instance;
            }

            if (gameManager == null)
            {
                Debug.LogError("[GameHUD] No GameManager assigned or found.", this);
                return;
            }

            gameManager.StateChanged += HandleStateChanged;
            gameManager.ScoreChanged += HandleScoreChanged;
            gameManager.ComboChanged += HandleComboChanged;
            gameManager.MissesChanged += HandleMissesChanged;
            gameManager.FeedbackRaised += HandleFeedback;

            RefreshAll();
        }

        private void OnDisable()
        {
            if (gameManager == null)
            {
                return;
            }

            gameManager.StateChanged -= HandleStateChanged;
            gameManager.ScoreChanged -= HandleScoreChanged;
            gameManager.ComboChanged -= HandleComboChanged;
            gameManager.MissesChanged -= HandleMissesChanged;
            gameManager.FeedbackRaised -= HandleFeedback;
        }

        private void Update()
        {
            if (gameManager != null && gameManager.IsPlaying)
            {
                UpdateTime(false);
            }
        }

        // =====================================================================
        // Event handlers
        // =====================================================================

        private void HandleStateChanged(GameState state)
        {
            ShowPanel(state);

            switch (state)
            {
                case GameState.Menu:
                    SetText(menuBestText, "BEST {0}", gameManager.BestScore);
                    break;

                case GameState.Playing:
                    HandleScoreChanged(gameManager.Score);
                    HandleComboChanged(gameManager.Combo, gameManager.ComboMultiplier);
                    HandleMissesChanged(gameManager.Misses, gameManager.MaxMisses);
                    UpdateTime(true);
                    break;

                case GameState.GameOver:
                    SetText(finalScoreText, "{0}", gameManager.Score);
                    SetText(gameOverBestText, "BEST {0}", gameManager.BestScore);
                    if (newBestLabel != null)
                    {
                        newBestLabel.SetActive(gameManager.IsNewBest);
                    }

                    break;
            }
        }

        private void HandleScoreChanged(int score)
        {
            SetText(scoreText, "{0}", score);
        }

        private void HandleComboChanged(int combo, int multiplier)
        {
            if (comboText == null)
            {
                return;
            }

            bool show = multiplier > 1;
            comboText.gameObject.SetActive(show);
            if (show)
            {
                comboText.SetText("COMBO x{0}", multiplier);
            }
        }

        private void HandleMissesChanged(int misses, int maxMisses)
        {
            if (lifeDots == null)
            {
                return;
            }

            int livesRemaining = Mathf.Max(0, maxMisses - misses);
            for (int i = 0; i < lifeDots.Length; i++)
            {
                if (lifeDots[i] != null)
                {
                    lifeDots[i].SetActive(i < livesRemaining);
                }
            }
        }

        private void HandleFeedback(ScoreFeedback feedback)
        {
            if (popupPrefab == null)
            {
                return;
            }

            string message;
            Color color;
            float size = 1f;

            switch (feedback.Type)
            {
                case ScoreFeedbackType.Bomb:
                    message = feedback.Points.ToString();
                    color = bombColor;
                    break;

                case ScoreFeedbackType.TimeBonus:
                    message = $"+{Mathf.RoundToInt(feedback.Seconds)}s";
                    color = timeBonusColor;
                    break;

                default:
                    if (feedback.PierceCount >= 2)
                    {
                        message = $"MULTI-HIT x{feedback.PierceCount}!\n+{feedback.Points}";
                        color = multiHitColor;
                        size = multiHitSizeMultiplier;
                    }
                    else if (feedback.ComboMultiplier > 1)
                    {
                        message = $"+{feedback.Points} x{feedback.ComboMultiplier}";
                        color = comboColor;
                    }
                    else
                    {
                        message = $"+{feedback.Points}";
                        color = hitColor;
                    }

                    break;
            }

            Vector3 position = feedback.Position + Vector3.up * popupHeightOffset;
            ScorePopup popup = Instantiate(popupPrefab, position, Quaternion.identity);
            popup.Show(message, color, cameraTransform, size);
        }

        // =====================================================================
        // Helpers
        // =====================================================================

        private void RefreshAll()
        {
            HandleStateChanged(gameManager.State);
            HandleScoreChanged(gameManager.Score);
            HandleComboChanged(gameManager.Combo, gameManager.ComboMultiplier);
            HandleMissesChanged(gameManager.Misses, gameManager.MaxMisses);
            UpdateTime(true);
        }

        private void UpdateTime(bool force)
        {
            if (timeText == null)
            {
                return;
            }

            float remaining = gameManager.TimeRemaining;
            int seconds = Mathf.CeilToInt(remaining);
            bool warning = remaining < timeWarningThreshold;

            // Only touch the text when the visible value changes (no per-frame allocations).
            if (force || seconds != lastShownSeconds)
            {
                lastShownSeconds = seconds;
                timeText.SetText("{0}", seconds);
            }

            if (force || warning != lastWarningState)
            {
                lastWarningState = warning;
                timeText.color = warning ? timeWarningColor : timeNormalColor;
            }
        }

        private void ShowPanel(GameState state)
        {
            if (menuPanel != null)
            {
                menuPanel.SetActive(state == GameState.Menu);
            }

            if (playingPanel != null)
            {
                playingPanel.SetActive(state == GameState.Playing);
            }

            if (gameOverPanel != null)
            {
                gameOverPanel.SetActive(state == GameState.GameOver);
            }
        }

        private static void SetText(TMP_Text target, string format, int value)
        {
            if (target != null)
            {
                target.SetText(format, value);
            }
        }
    }
}
