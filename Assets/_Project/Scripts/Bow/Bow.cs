using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Filtering;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FruitArcher
{
    /// <summary>
    /// Two-handed VR bow.
    /// - XRGrabInteractable on this GameObject holds the bow.
    /// - XRSimpleInteractable on a child is the string/nock grab point.
    /// - This component is a select/hover filter for both, so:
    ///     * once the bow is held, no other hand can take it,
    ///     * the string only accepts the OTHER hand, within maxGrabDistance, never a ray.
    /// Draw distance is measured in NockRest space along -Z (NockRest.forward = shooting direction).
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(XRGrabInteractable))]
    public class Bow : MonoBehaviour, IXRSelectFilter, IXRHoverFilter
    {
        [Header("Interactables")]
        [SerializeField] private XRGrabInteractable bowGrab;
        [SerializeField] private XRSimpleInteractable stringGrab;

        [Header("String Geometry (children of the bow)")]
        [Tooltip("Top end of the string (tip of the upper limb).")]
        [SerializeField] private Transform stringTopAnchor;

        [Tooltip("Bottom end of the string (tip of the lower limb).")]
        [SerializeField] private Transform stringBottomAnchor;

        [Tooltip("Centre of the string at rest. Its blue (Z) axis must point in the shooting direction.")]
        [SerializeField] private Transform nockRest;

        [Tooltip("World-space LineRenderer with 3 positions: top, nock, bottom.")]
        [SerializeField] private LineRenderer stringLine;

        [Header("Draw")]
        [SerializeField, Min(0.1f)] private float maxDrawDistance = 0.55f;
        [SerializeField, Min(0f)] private float minDrawToFire = 0.08f;
        [SerializeField, Min(0.05f)] private float maxGrabDistance = 0.3f;

        [Header("String Spring (after release)")]
        [SerializeField, Min(1f)] private float springStiffness = 900f;
        [SerializeField, Min(0f)] private float springDamping = 18f;

        [Header("Arrow")]
        [SerializeField] private Arrow arrowPrefab;
        [SerializeField, Min(0f)] private float minArrowSpeed = 8f;
        [SerializeField, Min(0f)] private float maxArrowSpeed = 38f;

        [Tooltip("Maps draw (0..1) to power (0..1). Speed = Lerp(min, max, power).")]
        [SerializeField] private AnimationCurve powerCurve = AnimationCurve.EaseInOut(0f, 0f, 1f, 1f);

        [Header("Haptics")]
        [SerializeField, Range(1, 16)] private int drawClickSteps = 8;
        [SerializeField, Range(0f, 1f)] private float clickAmplitudeMin = 0.08f;
        [SerializeField, Range(0f, 1f)] private float clickAmplitudeMax = 0.35f;
        [SerializeField, Min(0f)] private float clickDuration = 0.02f;
        [SerializeField, Range(0f, 1f)] private float releaseAmplitudeMin = 0.25f;
        [SerializeField, Range(0f, 1f)] private float releaseAmplitudeMax = 1f;
        [SerializeField, Min(0f)] private float releaseDurationMin = 0.05f;
        [SerializeField, Min(0f)] private float releaseDurationMax = 0.15f;
        [SerializeField, Range(0f, 1f)] private float grabAmplitude = 0.3f;
        [SerializeField, Min(0f)] private float grabDuration = 0.05f;
        [SerializeField, Range(0f, 1f)] private float hitConfirmAmplitude = 0.2f;
        [SerializeField, Min(0f)] private float hitConfirmDuration = 0.03f;

        [Header("Audio")]
        [Tooltip("Looping 3D source with the creak clip assigned. Play On Awake OFF.")]
        [SerializeField] private AudioSource creakSource;

        [Tooltip("3D source for one-shots (nock, twang, cancel).")]
        [SerializeField] private AudioSource sfxSource;

        [SerializeField] private AudioClip nockClip;
        [SerializeField] private AudioClip twangClip;
        [SerializeField] private AudioClip cancelClip;
        [SerializeField] private Vector2 creakPitchRange = new Vector2(0.8f, 1.35f);
        [SerializeField, Range(0f, 1f)] private float creakMaxVolume = 0.7f;

        [Tooltip("Draw speed (m/s) that gives full creak volume.")]
        [SerializeField, Min(0.01f)] private float creakFullVolumeSpeed = 0.5f;

        [Header("Debug")]
        [SerializeField] private bool logShots;

        // ---------- Runtime state ----------
        private IXRSelectInteractor bowHand;
        private IXRSelectInteractor stringHand;
        private HapticImpulsePlayer bowHaptics;
        private HapticImpulsePlayer stringHaptics;
        private Arrow nockedArrow;
        private float drawDistance;
        private int lastClickStep;
        private float springOffset;
        private float springVelocity;
        private float creakVolume;

        public bool IsHeld => bowHand != null;
        public bool IsDrawing => stringHand != null;
        public float Draw01 => Mathf.Clamp01(drawDistance / maxDrawDistance);

        /// <summary>IXRSelectFilter / IXRHoverFilter: only filter while enabled.</summary>
        public bool canProcess => isActiveAndEnabled;

        private void Reset()
        {
            bowGrab = GetComponent<XRGrabInteractable>();
        }

        private void OnValidate()
        {
            minDrawToFire = Mathf.Min(minDrawToFire, maxDrawDistance);
            maxArrowSpeed = Mathf.Max(maxArrowSpeed, minArrowSpeed);
        }

        private void OnEnable()
        {
            if (bowGrab == null || stringGrab == null || nockRest == null)
            {
                Debug.LogError("[Bow] Assign Bow Grab, String Grab and Nock Rest.", this);
                enabled = false;
                return;
            }

            bowGrab.selectEntered.AddListener(OnBowGrabbed);
            bowGrab.selectExited.AddListener(OnBowReleased);
            stringGrab.selectEntered.AddListener(OnStringGrabbed);
            stringGrab.selectExited.AddListener(OnStringReleased);

            bowGrab.selectFilters.Add(this);
            bowGrab.hoverFilters.Add(this);
            stringGrab.selectFilters.Add(this);
            stringGrab.hoverFilters.Add(this);

            Application.onBeforeRender += OnBeforeRender;

            if (stringLine != null)
            {
                stringLine.useWorldSpace = true;
                stringLine.positionCount = 3;
            }

            UpdateStringVisuals();
        }

        private void OnDisable()
        {
            Application.onBeforeRender -= OnBeforeRender;

            if (bowGrab != null)
            {
                bowGrab.selectEntered.RemoveListener(OnBowGrabbed);
                bowGrab.selectExited.RemoveListener(OnBowReleased);
                bowGrab.selectFilters.Remove(this);
                bowGrab.hoverFilters.Remove(this);
            }

            if (stringGrab != null)
            {
                stringGrab.selectEntered.RemoveListener(OnStringGrabbed);
                stringGrab.selectExited.RemoveListener(OnStringReleased);
                stringGrab.selectFilters.Remove(this);
                stringGrab.hoverFilters.Remove(this);
            }

            if (stringHand != null)
            {
                EndDraw(false);
            }
        }

        // =====================================================================
        // Filters (who may hover/select the bow and the string)
        // =====================================================================

        public bool Process(IXRSelectInteractor interactor, IXRSelectInteractable interactable)
        {
            return IsInteractionAllowed(interactor, interactable);
        }

        public bool Process(IXRHoverInteractor interactor, IXRHoverInteractable interactable)
        {
            return IsInteractionAllowed(interactor, interactable);
        }

        private bool IsInteractionAllowed(IXRInteractor interactor, IXRInteractable interactable)
        {
            if (ReferenceEquals(interactable, bowGrab))
            {
                // Free bow: anyone may grab it. Held bow: only the holding hand.
                return bowHand == null || ReferenceEquals(interactor, bowHand);
            }

            if (ReferenceEquals(interactable, stringGrab))
            {
                return IsAllowedOnString(interactor);
            }

            return true;
        }

        private bool IsAllowedOnString(IXRInteractor interactor)
        {
            // The string only works while the bow is held.
            if (bowHand == null)
            {
                return false;
            }

            // Filters are re-checked every frame for existing selections,
            // so the hand already drawing must stay valid at any distance.
            if (stringHand != null)
            {
                return ReferenceEquals(interactor, stringHand);
            }

            // Never the hand holding the bow.
            if (ReferenceEquals(interactor, bowHand))
            {
                return false;
            }

            // Never a ray.
            if (interactor is XRRayInteractor)
            {
                return false;
            }

            // Not another interactor on the same hand (e.g. a second interactor on the bow-hand controller).
            InteractorHandedness handedness = interactor.handedness;
            if (handedness != InteractorHandedness.None && handedness == bowHand.handedness)
            {
                return false;
            }

            // Must physically reach the nock.
            Vector3 toNock = GetHandPosition(interactor) - nockRest.position;
            return toNock.sqrMagnitude <= maxGrabDistance * maxGrabDistance;
        }

        // =====================================================================
        // XRI events
        // =====================================================================

        private void OnBowGrabbed(SelectEnterEventArgs args)
        {
            bowHand = args.interactorObject;
            bowHaptics = XRHaptics.GetPlayer(bowHand);
            XRHaptics.Send(bowHaptics, grabAmplitude, grabDuration);
        }

        private void OnBowReleased(SelectExitEventArgs args)
        {
            if (!ReferenceEquals(args.interactorObject, bowHand))
            {
                return;
            }

            // Clear the bow hand FIRST so the string release below cancels instead of firing.
            bowHand = null;
            bowHaptics = null;

            if (stringHand != null)
            {
                XRInteractionManager manager = stringGrab.interactionManager;
                if (manager != null && stringGrab.isSelected)
                {
                    // Triggers OnStringReleased, which cancels because bowHand is null.
                    manager.SelectExit(stringHand, (IXRSelectInteractable)stringGrab);
                }

                // Safety net in case the callback didn't run.
                if (stringHand != null)
                {
                    EndDraw(false);
                }
            }
        }

        private void OnStringGrabbed(SelectEnterEventArgs args)
        {
            stringHand = args.interactorObject;
            stringHaptics = XRHaptics.GetPlayer(stringHand);
            drawDistance = 0f;
            lastClickStep = 0;
            springOffset = 0f;
            springVelocity = 0f;

            SpawnNockedArrow();
            PlayOneShot(nockClip, 1f, 1f);
            XRHaptics.Send(stringHaptics, grabAmplitude, grabDuration);

            if (creakSource != null)
            {
                creakVolume = 0f;
                creakSource.volume = 0f;
                creakSource.pitch = creakPitchRange.x;
                creakSource.Play();
            }
        }

        private void OnStringReleased(SelectExitEventArgs args)
        {
            if (!ReferenceEquals(args.interactorObject, stringHand))
            {
                return;
            }

            EndDraw(true);
        }

        // =====================================================================
        // Update loop
        // =====================================================================

        private void LateUpdate()
        {
            float deltaTime = Mathf.Min(Time.deltaTime, 1f / 30f);

            if (stringHand != null)
            {
                UpdateDraw(deltaTime);
            }
            else
            {
                UpdateSpring(deltaTime);
            }

            UpdateStringVisuals();
        }

        private void OnBeforeRender()
        {
            // Controller and grab poses update right before rendering; refresh so the string never lags.
            if (stringHand != null)
            {
                drawDistance = MeasureDraw(stringHand);
            }

            UpdateStringVisuals();
        }

        private void UpdateDraw(float deltaTime)
        {
            float newDraw = MeasureDraw(stringHand);
            float drawSpeed = deltaTime > 0f ? Mathf.Abs(newDraw - drawDistance) / deltaTime : 0f;
            drawDistance = newDraw;

            float draw01 = Draw01;

            // Haptic click each time the draw crosses a 1/N step (both directions).
            int step = Mathf.FloorToInt(draw01 * drawClickSteps);
            if (step != lastClickStep)
            {
                lastClickStep = step;
                float amplitude = Mathf.Lerp(clickAmplitudeMin, clickAmplitudeMax, draw01);
                XRHaptics.Send(stringHaptics, amplitude, clickDuration);
                XRHaptics.Send(bowHaptics, amplitude * 0.5f, clickDuration);
            }

            // Creak: pitch follows draw, volume follows draw speed (silent when held still).
            if (creakSource != null)
            {
                float targetVolume = Mathf.Clamp01(drawSpeed / creakFullVolumeSpeed) * creakMaxVolume;
                creakVolume = Mathf.Lerp(creakVolume, targetVolume, 1f - Mathf.Exp(-15f * deltaTime));
                creakSource.volume = creakVolume;
                creakSource.pitch = Mathf.Lerp(creakPitchRange.x, creakPitchRange.y, draw01);
            }
        }

        private void UpdateSpring(float deltaTime)
        {
            if (Mathf.Abs(springOffset) < 0.0001f && Mathf.Abs(springVelocity) < 0.001f)
            {
                springOffset = 0f;
                springVelocity = 0f;
                return;
            }

            // Damped spring, semi-implicit Euler (stable at VR frame rates).
            float acceleration = -springStiffness * springOffset - springDamping * springVelocity;
            springVelocity += acceleration * deltaTime;
            springOffset += springVelocity * deltaTime;
        }

        private void UpdateStringVisuals()
        {
            if (nockRest == null)
            {
                return;
            }

            float offset = stringHand != null ? drawDistance : springOffset;
            Vector3 nockPoint = nockRest.position - nockRest.forward * offset;

            if (stringLine != null && stringTopAnchor != null && stringBottomAnchor != null)
            {
                stringLine.SetPosition(0, stringTopAnchor.position);
                stringLine.SetPosition(1, nockPoint);
                stringLine.SetPosition(2, stringBottomAnchor.position);
            }

            if (nockedArrow != null)
            {
                nockedArrow.transform.SetPositionAndRotation(nockPoint, nockRest.rotation);
            }
        }

        // =====================================================================
        // Draw, fire, cancel
        // =====================================================================

        /// <summary>Hand position in NockRest space, ignoring scale. Draw = -Z, clamped.</summary>
        private float MeasureDraw(IXRInteractor hand)
        {
            Vector3 local = Quaternion.Inverse(nockRest.rotation) * (GetHandPosition(hand) - nockRest.position);
            return Mathf.Clamp(-local.z, 0f, maxDrawDistance);
        }

        private Vector3 GetHandPosition(IXRInteractor interactor)
        {
            Transform attach = interactor.GetAttachTransform(stringGrab);
            return attach != null ? attach.position : interactor.transform.position;
        }

        private void SpawnNockedArrow()
        {
            if (arrowPrefab == null)
            {
                Debug.LogError("[Bow] Arrow Prefab is not assigned.", this);
                return;
            }

            if (nockedArrow != null)
            {
                Destroy(nockedArrow.gameObject);
            }

            nockedArrow = Instantiate(arrowPrefab, nockRest.position, nockRest.rotation, transform);
            nockedArrow.Nock();
        }

        private void EndDraw(bool tryFire)
        {
            bool canFire = tryFire
                           && bowHand != null
                           && nockedArrow != null
                           && drawDistance >= minDrawToFire;

            if (canFire)
            {
                FireArrow();
            }
            else
            {
                CancelArrow();
            }

            // The string springs back from wherever it was released.
            springOffset = drawDistance;
            springVelocity = 0f;
            drawDistance = 0f;
            lastClickStep = 0;
            stringHand = null;
            stringHaptics = null;

            if (creakSource != null)
            {
                creakSource.Stop();
            }
        }

        private void FireArrow()
        {
            float draw01 = Draw01;
            float power = Mathf.Clamp01(powerCurve.Evaluate(draw01));
            float speed = Mathf.Lerp(minArrowSpeed, maxArrowSpeed, power);

            Arrow arrow = nockedArrow;
            nockedArrow = null;

            arrow.TargetHit += HandleArrowTargetHit;
            arrow.Launch(nockRest.forward * speed, power);

            float amplitude = Mathf.Lerp(releaseAmplitudeMin, releaseAmplitudeMax, power);
            float duration = Mathf.Lerp(releaseDurationMin, releaseDurationMax, power);
            XRHaptics.SendBoth(bowHaptics, stringHaptics, amplitude, duration);

            PlayOneShot(twangClip, Mathf.Lerp(0.5f, 1f, power), Mathf.Lerp(1.1f, 0.9f, power));

            if (logShots)
            {
                Debug.Log($"[Bow] Fired: draw {drawDistance:F2} m ({draw01:P0}), power {power:F2}, speed {speed:F1} m/s", this);
            }
        }

        private void CancelArrow()
        {
            if (nockedArrow != null)
            {
                Destroy(nockedArrow.gameObject);
                nockedArrow = null;
                PlayOneShot(cancelClip, 0.6f, 1f);
                XRHaptics.Send(stringHaptics, clickAmplitudeMin, clickDuration);
            }

            if (logShots)
            {
                Debug.Log($"[Bow] Shot cancelled (draw {drawDistance:F2} m, bow held: {bowHand != null})", this);
            }
        }

        private void HandleArrowTargetHit(ArrowHitInfo hit)
        {
            // A small "confirm" tick in the bow hand for every fruit pierced.
            if (bowHand != null)
            {
                XRHaptics.Send(bowHaptics, hitConfirmAmplitude, hitConfirmDuration);
            }
        }

        private void PlayOneShot(AudioClip clip, float volume, float pitch)
        {
            if (sfxSource == null || clip == null)
            {
                return;
            }

            sfxSource.pitch = pitch;
            sfxSource.PlayOneShot(clip, volume);
        }
    }
}
