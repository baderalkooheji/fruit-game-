using UnityEngine;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
using UnityEngine.InputSystem;
#endif

namespace FruitArcher.DebugTools
{
    /// <summary>
    /// Editor/development-only keyboard harness for the GameManager.
    /// F1 Start | F2 Hit (10 pts) | F3 Pierce x3 hit | F4 Miss | F5 Bomb | F6 +5s | F7 End game
    /// Logs every GameManager event to the Console.
    /// </summary>
    public class GameManagerDebugInput : MonoBehaviour
    {
        [SerializeField] private GameManager gameManager;
        [SerializeField] private bool logEvents = true;

        private void OnEnable()
        {
            if (gameManager == null)
            {
                Debug.LogWarning("[DebugInput] Assign the GameManager reference.", this);
                return;
            }

            gameManager.StateChanged += HandleStateChanged;
            gameManager.ScoreChanged += HandleScoreChanged;
            gameManager.ComboChanged += HandleComboChanged;
            gameManager.MissesChanged += HandleMissesChanged;
            gameManager.FeedbackRaised += HandleFeedback;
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
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            Keyboard keyboard = Keyboard.current;
            if (keyboard == null || gameManager == null)
            {
                return;
            }

            Vector3 popupPosition = transform.position;

            if (keyboard.f1Key.wasPressedThisFrame)
            {
                gameManager.StartGame();
            }

            if (keyboard.f2Key.wasPressedThisFrame)
            {
                gameManager.RegisterHit(10, 1, popupPosition);
            }

            if (keyboard.f3Key.wasPressedThisFrame)
            {
                // Simulates one arrow piercing three fruits in the same frame.
                gameManager.RegisterHit(10, 1, popupPosition);
                gameManager.RegisterHit(10, 2, popupPosition);
                gameManager.RegisterHit(10, 3, popupPosition);
            }

            if (keyboard.f4Key.wasPressedThisFrame)
            {
                gameManager.RegisterMiss();
            }

            if (keyboard.f5Key.wasPressedThisFrame)
            {
                gameManager.RegisterBomb(popupPosition);
            }

            if (keyboard.f6Key.wasPressedThisFrame)
            {
                gameManager.AddTime(5f, popupPosition);
            }

            if (keyboard.f7Key.wasPressedThisFrame)
            {
                gameManager.EndGame();
            }
#endif
        }

        private void HandleStateChanged(GameState state)
        {
            Log($"STATE -> {state} | Score {gameManager.Score} | Best {gameManager.BestScore} | NewBest {gameManager.IsNewBest}");
        }

        private void HandleScoreChanged(int score)
        {
            Log($"Score: {score}");
        }

        private void HandleComboChanged(int combo, int multiplier)
        {
            Log($"Combo: {combo} (x{multiplier})");
        }

        private void HandleMissesChanged(int misses, int max)
        {
            Log($"Misses: {misses}/{max}");
        }

        private void HandleFeedback(ScoreFeedback feedback)
        {
            Log($"Feedback: {feedback.Type} pts={feedback.Points} combo=x{feedback.ComboMultiplier} " +
                $"pierce=x{feedback.PierceCount} secs={feedback.Seconds}");
        }

        private void Log(string message)
        {
            if (logEvents)
            {
                Debug.Log($"[DebugInput] {message}", this);
            }
        }
    }
}
