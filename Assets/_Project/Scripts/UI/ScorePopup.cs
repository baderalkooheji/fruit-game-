using TMPro;
using UnityEngine;

namespace FruitArcher
{
    /// <summary>
    /// World-space floating text ("+30 x3", "MULTI-HIT!", "-50").
    /// Pops in with overshoot, rises with ease-out, stays upright facing the camera, fades out, destroys itself.
    /// </summary>
    [DisallowMultipleComponent]
    public class ScorePopup : MonoBehaviour
    {
        [SerializeField] private TMP_Text text;
        [SerializeField, Min(0.1f)] private float lifetime = 1.1f;
        [SerializeField] private float riseDistance = 0.6f;
        [SerializeField, Min(0.01f)] private float popDuration = 0.18f;
        [SerializeField, Min(1f)] private float popOvershoot = 1.35f;

        [Tooltip("Normalized time (0..1) at which fading begins.")]
        [SerializeField, Range(0f, 0.99f)] private float fadeStart = 0.6f;

        private Transform viewer;
        private Vector3 startPosition;
        private Vector3 baseScale;
        private float age;
        private bool isShowing;

        private void Awake()
        {
            if (text == null)
            {
                text = GetComponent<TMP_Text>();
            }

            baseScale = transform.localScale;
        }

        /// <summary>Starts the popup. Call right after Instantiate.</summary>
        public void Show(string message, Color color, Transform cameraTransform, float sizeMultiplier)
        {
            viewer = cameraTransform;
            startPosition = transform.position;
            baseScale *= Mathf.Max(0.1f, sizeMultiplier);
            age = 0f;
            isShowing = true;

            if (text != null)
            {
                text.text = message;
                text.color = color;
                text.alpha = 1f;
            }

            transform.localScale = Vector3.zero;
            FaceViewer();
        }

        private void Update()
        {
            if (!isShowing)
            {
                return;
            }

            age += Time.deltaTime;
            float t = age / lifetime;
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }

            // Rise with ease-out.
            float rise = 1f - (1f - t) * (1f - t);
            transform.position = startPosition + Vector3.up * (riseDistance * rise);

            // Pop: 0 -> overshoot -> 1.
            float scale = age < popDuration
                ? Mathf.Lerp(0f, popOvershoot, age / popDuration)
                : Mathf.Lerp(popOvershoot, 1f, Mathf.Clamp01((age - popDuration) / popDuration));
            transform.localScale = baseScale * scale;

            // Fade.
            if (text != null)
            {
                text.alpha = t < fadeStart ? 1f : 1f - (t - fadeStart) / (1f - fadeStart);
            }

            FaceViewer();
        }

        private void FaceViewer()
        {
            if (viewer == null)
            {
                return;
            }

            // Horizontal only, so text stays upright (more comfortable to read in VR).
            Vector3 away = transform.position - viewer.position;
            away.y = 0f;
            if (away.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(away);
            }
        }
    }
}
