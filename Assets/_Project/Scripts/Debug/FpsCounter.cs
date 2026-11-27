using TMPro;
using UnityEngine;

namespace FruitArcher.DebugTools
{
    /// <summary>
    /// Lightweight FPS readout for testing on the headset.
    /// Shows average FPS and the worst frame time over each refresh interval.
    /// Green = on target, yellow = slightly under, red = dropping frames.
    /// </summary>
    public class FpsCounter : MonoBehaviour
    {
        [SerializeField] private TMP_Text text;
        [SerializeField, Min(0.1f)] private float refreshInterval = 0.5f;
        [SerializeField, Min(1f)] private float targetFps = 72f;
        [SerializeField] private Color goodColor = new Color(0.4f, 1f, 0.4f);
        [SerializeField] private Color warnColor = new Color(1f, 0.85f, 0.2f);
        [SerializeField] private Color badColor = new Color(1f, 0.3f, 0.25f);

        private int frameCount;
        private float elapsed;
        private float worstFrame;

        private void Update()
        {
            if (text == null)
            {
                return;
            }

            float deltaTime = Time.unscaledDeltaTime;
            frameCount++;
            elapsed += deltaTime;
            worstFrame = Mathf.Max(worstFrame, deltaTime);

            if (elapsed < refreshInterval)
            {
                return;
            }

            float fps = frameCount / elapsed;

            // TMP format {index:decimals} formats without allocating.
            text.SetText("{0:0} FPS  max {1:1} ms", fps, worstFrame * 1000f);
            text.color = fps >= targetFps * 0.97f ? goodColor
                : fps >= targetFps * 0.85f ? warnColor
                : badColor;

            frameCount = 0;
            elapsed = 0f;
            worstFrame = 0f;
        }
    }
}
