using UnityEngine;

namespace FruitArcher
{
    /// <summary>
    /// "SHOOT TO START" melon. Bobs and spins while the game is in the Menu state.
    /// An arrow hit starts the round and hides it; it pops back when the GameManager returns to Menu.
    /// Put the collider and a kinematic Rigidbody on this root; the spinning mesh is the 'visual' child.
    /// </summary>
    [DisallowMultipleComponent]
    public class StartTarget : MonoBehaviour, IArrowTarget
    {
        [Header("References")]
        [SerializeField] private GameManager gameManager;

        [Tooltip("Child mesh that spins and scales (no collider).")]
        [SerializeField] private Transform visual;

        [Tooltip("Collider on this root used for arrow hits.")]
        [SerializeField] private Collider hitCollider;

        [Tooltip("\"SHOOT TO START\" text (does not spin).")]
        [SerializeField] private GameObject label;

        [Tooltip("Optional juice burst. Must NOT be under 'visual' (that gets hidden).")]
        [SerializeField] private ParticleSystem hitBurst;

        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip hitClip;

        [Header("Motion")]
        [SerializeField, Min(0f)] private float bobAmplitude = 0.12f;
        [SerializeField, Min(0f)] private float bobFrequency = 0.6f;
        [SerializeField] private float spinSpeed = 30f;
        [SerializeField, Min(0.01f)] private float appearDuration = 0.45f;

        private Vector3 basePosition;
        private Vector3 visualBaseScale = Vector3.one;
        private bool isVisible;
        private float appearTimer;

        public bool CanBeHit => isVisible && gameManager != null && gameManager.State == GameState.Menu;

        private void Awake()
        {
            basePosition = transform.position;

            if (visual != null)
            {
                visualBaseScale = visual.localScale;
            }
        }

        private void OnEnable()
        {
            if (gameManager == null)
            {
                gameManager = GameManager.Instance;
            }

            if (gameManager == null)
            {
                Debug.LogError("[StartTarget] No GameManager assigned or found.", this);
                return;
            }

            gameManager.StateChanged += HandleStateChanged;
            SetVisible(gameManager.State == GameState.Menu, true);
        }

        private void OnDisable()
        {
            if (gameManager != null)
            {
                gameManager.StateChanged -= HandleStateChanged;
            }
        }

        private void Update()
        {
            if (!isVisible)
            {
                return;
            }

            float deltaTime = Time.deltaTime;

            // Bob up and down.
            float bob = Mathf.Sin(Time.time * Mathf.PI * 2f * bobFrequency) * bobAmplitude;
            transform.position = basePosition + Vector3.up * bob;

            if (visual == null)
            {
                return;
            }

            // Spin the mesh only, so the label stays readable.
            visual.Rotate(0f, spinSpeed * deltaTime, 0f, Space.Self);

            // Pop-in animation.
            if (appearTimer < appearDuration)
            {
                appearTimer += deltaTime;
                float t = Mathf.Clamp01(appearTimer / appearDuration);
                visual.localScale = visualBaseScale * EaseOutBack(t);
            }
        }

        public void OnArrowHit(ArrowHitInfo hit)
        {
            if (!CanBeHit)
            {
                return;
            }

            if (hitBurst != null)
            {
                hitBurst.transform.position = hit.Point;
                hitBurst.Play();
            }

            if (audioSource != null && hitClip != null)
            {
                audioSource.PlayOneShot(hitClip);
            }

            SetVisible(false, true);
            gameManager.StartGame();
        }

        private void HandleStateChanged(GameState state)
        {
            if (state == GameState.Menu)
            {
                SetVisible(true, false);
            }
        }

        private void SetVisible(bool visible, bool instant)
        {
            isVisible = visible;

            if (visual != null)
            {
                visual.gameObject.SetActive(visible);
                visual.localScale = visible && !instant ? Vector3.zero : visualBaseScale;
            }

            if (label != null)
            {
                label.SetActive(visible);
            }

            if (hitCollider != null)
            {
                hitCollider.enabled = visible;
            }

            appearTimer = instant ? appearDuration : 0f;
            transform.position = basePosition;
        }

        private static float EaseOutBack(float t)
        {
            const float c1 = 1.70158f;
            const float c3 = c1 + 1f;
            float x = t - 1f;
            return 1f + c3 * x * x * x + c1 * x * x;
        }
    }
}
