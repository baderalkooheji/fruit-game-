using UnityEngine;

namespace FruitArcher.DebugTools
{
    /// <summary>
    /// Debug IArrowTarget: changes colour by pierce index (1 green, 2 yellow, 3+ magenta)
    /// and logs hit data. Resets after a cooldown. Used to verify piercing before Fruit exists.
    /// </summary>
    [RequireComponent(typeof(Collider))]
    public class TestTarget : MonoBehaviour, IArrowTarget
    {
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        [SerializeField] private Renderer targetRenderer;
        [SerializeField, Min(0.1f)] private float cooldown = 1f;
        [SerializeField] private Color firstHitColor = Color.green;
        [SerializeField] private Color secondHitColor = Color.yellow;
        [SerializeField] private Color multiHitColor = Color.magenta;

        private MaterialPropertyBlock propertyBlock;
        private float lastHitTime = float.NegativeInfinity;
        private bool isTinted;

        public bool CanBeHit => Time.time - lastHitTime >= cooldown;

        private void Awake()
        {
            propertyBlock = new MaterialPropertyBlock();
            if (targetRenderer == null)
            {
                targetRenderer = GetComponent<Renderer>();
            }
        }

        public void OnArrowHit(ArrowHitInfo hit)
        {
            lastHitTime = Time.time;

            Color color = hit.PierceCount == 1 ? firstHitColor
                : hit.PierceCount == 2 ? secondHitColor
                : multiHitColor;

            if (targetRenderer != null)
            {
                propertyBlock.SetColor(BaseColorId, color);
                targetRenderer.SetPropertyBlock(propertyBlock);
                isTinted = true;
            }

            Debug.Log($"[TestTarget] {name} hit | pierce #{hit.PierceCount} | speed {hit.Speed:F1} m/s | power {hit.Power01:F2}", this);
        }

        private void Update()
        {
            if (isTinted && CanBeHit && targetRenderer != null)
            {
                propertyBlock.Clear();
                targetRenderer.SetPropertyBlock(propertyBlock);
                isTinted = false;
            }
        }
    }
}
