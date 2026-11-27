using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR;

namespace FruitArcher
{
    /// <summary>
    /// Applies Quest-friendly XR display settings at startup.
    /// Unity 6+: enables foveated rendering through XRDisplaySubsystem.
    /// Requires the OpenXR "Foveated Rendering" feature enabled for Android, URP and Vulkan.
    /// </summary>
    public class QuestPerformance : MonoBehaviour
    {
        [Tooltip("0 = off, ~0.33 low, ~0.66 medium, 1 = high. Higher saves more GPU but blurs the periphery more.")]
        [SerializeField, Range(0f, 1f)] private float foveationLevel = 0.66f;

        [Tooltip("Seconds to wait for the XR display to start.")]
        [SerializeField, Min(0.5f)] private float searchTimeout = 5f;

        private IEnumerator Start()
        {
#if UNITY_6000_0_OR_NEWER
            List<XRDisplaySubsystem> displays = new List<XRDisplaySubsystem>();
            float waited = 0f;

            while (waited < searchTimeout)
            {
                SubsystemManager.GetSubsystems(displays);
                for (int i = 0; i < displays.Count; i++)
                {
                    if (displays[i].running)
                    {
                        displays[i].foveatedRenderingLevel = foveationLevel;
                        displays[i].foveatedRenderingFlags = XRDisplaySubsystem.FoveatedRenderingFlags.GazeAllowed;
                        Debug.Log($"[QuestPerformance] Foveated rendering level set to {foveationLevel:F2}.");
                        yield break;
                    }
                }

                waited += Time.unscaledDeltaTime;
                yield return null;
            }

            Debug.LogWarning("[QuestPerformance] No running XR display found; foveation not applied.");
#else
            Debug.Log("[QuestPerformance] Foveated rendering via XRDisplaySubsystem needs Unity 6. Skipped.");
            yield break;
#endif
        }
    }
}
