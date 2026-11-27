using System.Collections.Generic;
using UnityEngine;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactors;

namespace FruitArcher
{
    /// <summary>
    /// Data the arrow passes to every target it pierces.
    /// </summary>
    public readonly struct ArrowHitInfo
    {
        /// <summary>World-space point where the arrow's sweep entered the target.</summary>
        public readonly Vector3 Point;

        /// <summary>Surface normal at the hit point.</summary>
        public readonly Vector3 Normal;

        /// <summary>Normalized flight direction of the arrow at the moment of impact.</summary>
        public readonly Vector3 Direction;

        /// <summary>Arrow speed in m/s at the moment of impact.</summary>
        public readonly float Speed;

        /// <summary>How many targets this arrow has pierced INCLUDING this one (1 = first target).</summary>
        public readonly int PierceCount;

        /// <summary>Normalized draw power the arrow was fired with (0..1).</summary>
        public readonly float Power01;

        public ArrowHitInfo(Vector3 point, Vector3 normal, Vector3 direction, float speed, int pierceCount, float power01)
        {
            Point = point;
            Normal = normal;
            Direction = direction;
            Speed = speed;
            PierceCount = pierceCount;
            Power01 = power01;
        }
    }

    /// <summary>
    /// Anything an arrow can pierce: fruit, bombs, the start melon.
    /// The arrow keeps flying after hitting an IArrowTarget, which lets one shot hit several fruits.
    /// </summary>
    public interface IArrowTarget
    {
        /// <summary>
        /// False once the target has already been hit (e.g. a sliced fruit) or is hidden.
        /// The arrow ignores targets that cannot be hit and does not count them toward the pierce multiplier.
        /// </summary>
        bool CanBeHit { get; }

        /// <summary>Called once by the arrow when its sweep passes through this target.</summary>
        void OnArrowHit(ArrowHitInfo hit);
    }

    /// <summary>
    /// Haptic helper built on XRI 3's HapticImpulsePlayer.
    /// Looks up the player above an interactor once and caches it.
    /// </summary>
    public static class XRHaptics
    {
        // Key: instance ID of the interactor's Transform. Destroyed entries are detected and replaced.
        private static readonly Dictionary<int, HapticImpulsePlayer> PlayerCache = new Dictionary<int, HapticImpulsePlayer>();

        /// <summary>
        /// Finds the HapticImpulsePlayer that drives the controller holding this interactor.
        /// In the Starter Assets rig it lives on the "Left Controller" / "Right Controller" GameObject.
        /// </summary>
        public static HapticImpulsePlayer GetPlayer(IXRInteractor interactor)
        {
            if (interactor == null)
            {
                return null;
            }

            Transform interactorTransform = interactor.transform;
            if (interactorTransform == null)
            {
                return null;
            }

            int key = interactorTransform.GetInstanceID();
            if (PlayerCache.TryGetValue(key, out HapticImpulsePlayer cached) && cached != null)
            {
                return cached;
            }

            HapticImpulsePlayer found = interactorTransform.GetComponentInParent<HapticImpulsePlayer>(true);
            PlayerCache[key] = found;
            return found;
        }

        /// <summary>Sends a haptic pulse to the controller that owns the given interactor.</summary>
        public static bool Send(IXRInteractor interactor, float amplitude, float duration)
        {
            return Send(GetPlayer(interactor), amplitude, duration);
        }

        /// <summary>Sends a haptic pulse through a specific HapticImpulsePlayer.</summary>
        public static bool Send(HapticImpulsePlayer player, float amplitude, float duration)
        {
            if (player == null || duration <= 0f)
            {
                return false;
            }

            return player.SendHapticImpulse(Mathf.Clamp01(amplitude), duration);
        }

        /// <summary>Sends the same pulse to two controllers (e.g. bow release or bomb rumble).</summary>
        public static void SendBoth(HapticImpulsePlayer left, HapticImpulsePlayer right, float amplitude, float duration)
        {
            Send(left, amplitude, duration);
            Send(right, amplitude, duration);
        }

        /// <summary>Clears the lookup cache (e.g. after rebuilding the rig at runtime).</summary>
        public static void ClearCache()
        {
            PlayerCache.Clear();
        }
    }

    /// <summary>
    /// Rigidbody helpers that compile on Unity 2022 (velocity / drag)
    /// and Unity 6 (linearVelocity / linearDamping) without obsolete warnings.
    /// </summary>
    public static class RigidbodyCompat
    {
        public static Vector3 GetLinearVelocity(this Rigidbody body)
        {
#if UNITY_6000_0_OR_NEWER
            return body.linearVelocity;
#else
            return body.velocity;
#endif
        }

        public static void SetLinearVelocity(this Rigidbody body, Vector3 velocity)
        {
#if UNITY_6000_0_OR_NEWER
            body.linearVelocity = velocity;
#else
            body.velocity = velocity;
#endif
        }

        public static void SetLinearDamping(this Rigidbody body, float damping)
        {
#if UNITY_6000_0_OR_NEWER
            body.linearDamping = damping;
#else
            body.drag = damping;
#endif
        }

        /// <summary>Stops all motion. angularVelocity has the same name in both versions.</summary>
        public static void StopMotion(this Rigidbody body)
        {
            SetLinearVelocity(body, Vector3.zero);
            body.angularVelocity = Vector3.zero;
        }
    }
}
