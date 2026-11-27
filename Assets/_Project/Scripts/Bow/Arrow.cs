using System;
using System.Collections.Generic;
using UnityEngine;

namespace FruitArcher
{
    /// <summary>
    /// Physics-free arrow.
    /// - Custom gravity integration; always faces its velocity.
    /// - Each frame sweeps from the previous tip position to the new one (no tunnelling at 38 m/s).
    /// - IArrowTarget hits are pierced and counted (multi-hit); anything else makes the arrow stick.
    /// - Destroyed after maxFlightTime in flight or stuckLifetime once stuck.
    /// Prefab convention: pivot at the NOCK (back end), +Z forward, a "Tip" child at the point.
    /// The prefab must have NO colliders.
    /// </summary>
    [DisallowMultipleComponent]
    public class Arrow : MonoBehaviour
    {
        private enum ArrowState
        {
            Nocked,
            Flying,
            Stuck
        }

        [Header("Geometry")]
        [Tooltip("Child transform at the arrow tip.")]
        [SerializeField] private Transform tip;

        [Header("Flight")]
        [SerializeField] private float gravityScale = 1f;
        [SerializeField, Min(0.1f)] private float maxFlightTime = 6f;
        [SerializeField, Min(0f)] private float stuckLifetime = 3f;
        [SerializeField, Min(0f)] private float buryDepth = 0.05f;

        [Header("Hit Detection")]
        [Tooltip("Layers the arrow can hit. Exclude Player, Bow and Debris.")]
        [SerializeField] private LayerMask hitMask = ~0;

        [Tooltip("0 = thin raycast. A few cm makes hitting fruit a bit more forgiving.")]
        [SerializeField, Min(0f)] private float hitRadius = 0.02f;

        [Tooltip("Max colliders examined per frame.")]
        [SerializeField, Range(4, 32)] private int hitBufferSize = 12;

        [Header("Visuals and Audio")]
        [SerializeField] private TrailRenderer trail;
        [SerializeField] private AudioSource audioSource;
        [SerializeField] private AudioClip whooshClip;
        [SerializeField] private AudioClip thunkClip;
        [SerializeField] private Vector2 whooshPitchRange = new Vector2(0.85f, 1.25f);

        /// <summary>Raised once for every target this arrow pierces.</summary>
        public event Action<ArrowHitInfo> TargetHit;

        public int PierceCount { get; private set; }
        public bool IsFlying => state == ArrowState.Flying;

        private ArrowState state = ArrowState.Nocked;
        private Vector3 velocity;
        private float power01;
        private float stateTimer;
        private Vector3 tipLocalOffset;
        private RaycastHit[] hitBuffer;
        private readonly HashSet<IArrowTarget> hitTargets = new HashSet<IArrowTarget>();

        private void Awake()
        {
            hitBuffer = new RaycastHit[hitBufferSize];

            // Scale-independent tip offset in local space.
            tipLocalOffset = tip != null
                ? Quaternion.Inverse(transform.rotation) * (tip.position - transform.position)
                : new Vector3(0f, 0f, 0.75f);

            if (trail != null)
            {
                trail.emitting = false;
            }
        }

        /// <summary>Puts the arrow on the string. The bow drives its position.</summary>
        public void Nock()
        {
            state = ArrowState.Nocked;
            stateTimer = 0f;

            if (trail != null)
            {
                trail.emitting = false;
                trail.Clear();
            }
        }

        /// <summary>Releases the arrow with the given world velocity.</summary>
        public void Launch(Vector3 initialVelocity, float power)
        {
            transform.SetParent(null, true);

            velocity = initialVelocity;
            power01 = Mathf.Clamp01(power);
            stateTimer = 0f;
            PierceCount = 0;
            hitTargets.Clear();

            if (velocity.sqrMagnitude > 0.0001f)
            {
                transform.rotation = Quaternion.LookRotation(velocity);
            }

            state = ArrowState.Flying;

            if (trail != null)
            {
                trail.Clear();
                trail.emitting = true;
            }

            if (audioSource != null && whooshClip != null)
            {
                audioSource.pitch = Mathf.Lerp(whooshPitchRange.x, whooshPitchRange.y, power01);
                audioSource.PlayOneShot(whooshClip, Mathf.Lerp(0.4f, 1f, power01));
            }
        }

        private void Update()
        {
            float deltaTime = Time.deltaTime;

            switch (state)
            {
                case ArrowState.Flying:
                    Fly(deltaTime);
                    break;

                case ArrowState.Stuck:
                    stateTimer += deltaTime;
                    if (stateTimer >= stuckLifetime)
                    {
                        Destroy(gameObject);
                    }

                    break;
            }
        }

        private void Fly(float deltaTime)
        {
            stateTimer += deltaTime;
            if (stateTimer >= maxFlightTime)
            {
                Destroy(gameObject);
                return;
            }

            Vector3 startTip = transform.position + transform.rotation * tipLocalOffset;

            // Semi-implicit Euler: update velocity, then position.
            velocity += Physics.gravity * (gravityScale * deltaTime);
            Vector3 newPosition = transform.position + velocity * deltaTime;
            Quaternion newRotation = velocity.sqrMagnitude > 0.0001f
                ? Quaternion.LookRotation(velocity)
                : transform.rotation;
            Vector3 endTip = newPosition + newRotation * tipLocalOffset;

            if (SweepAndResolve(startTip, endTip))
            {
                return; // Stuck this frame; position already set.
            }

            transform.SetPositionAndRotation(newPosition, newRotation);
        }

        /// <summary>
        /// Sweeps startTip -> endTip. Pierces targets in distance order and stops at the first non-target.
        /// Returns true if the arrow stuck.
        /// </summary>
        private bool SweepAndResolve(Vector3 startTip, Vector3 endTip)
        {
            Vector3 delta = endTip - startTip;
            float distance = delta.magnitude;
            if (distance < 0.00001f)
            {
                return false;
            }

            Vector3 direction = delta / distance;

            int count = hitRadius > 0f
                ? Physics.SphereCastNonAlloc(startTip, hitRadius, direction, hitBuffer, distance, hitMask, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(startTip, direction, hitBuffer, distance, hitMask, QueryTriggerInteraction.Ignore);

            if (count == 0)
            {
                return false;
            }

            SortHitsByDistance(count);

            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = hitBuffer[i];
                if (hit.collider == null)
                {
                    continue;
                }

                // Casts report overlaps at the start with distance 0 and point (0,0,0).
                Vector3 hitPoint = hit.distance <= 0f && hit.point == Vector3.zero ? startTip : hit.point;

                IArrowTarget target = hit.collider.GetComponentInParent<IArrowTarget>();
                if (target != null)
                {
                    if (!target.CanBeHit || hitTargets.Contains(target))
                    {
                        continue; // Already sliced or hit by this arrow: fly through.
                    }

                    hitTargets.Add(target);
                    PierceCount++;

                    ArrowHitInfo info = new ArrowHitInfo(
                        hitPoint, hit.normal, velocity.normalized, velocity.magnitude, PierceCount, power01);

                    target.OnArrowHit(info);
                    TargetHit?.Invoke(info);
                    continue; // Pierce: keep flying.
                }

                StickInto(hit, hitPoint, direction);
                return true;
            }

            return false;
        }

        private void StickInto(RaycastHit hit, Vector3 hitPoint, Vector3 direction)
        {
            state = ArrowState.Stuck;
            stateTimer = 0f;
            velocity = Vector3.zero;

            if (trail != null)
            {
                trail.emitting = false;
            }

            // Place the arrow so the tip sits buryDepth past the surface.
            Quaternion rotation = Quaternion.LookRotation(direction);
            Vector3 buriedTip = hitPoint + direction * buryDepth;
            transform.SetPositionAndRotation(buriedTip - rotation * tipLocalOffset, rotation);

            // Parent so the arrow moves with what it hit. Non-uniform scale would shear the arrow, so skip those.
            Transform hitTransform = hit.collider.transform;
            if (IsUniformScale(hitTransform.lossyScale))
            {
                transform.SetParent(hitTransform, true);
            }

            if (audioSource != null && thunkClip != null)
            {
                audioSource.pitch = UnityEngine.Random.Range(0.9f, 1.1f);
                audioSource.PlayOneShot(thunkClip);
            }
        }

        private void SortHitsByDistance(int count)
        {
            // Insertion sort: count is tiny, and this avoids allocations.
            for (int i = 1; i < count; i++)
            {
                RaycastHit key = hitBuffer[i];
                int j = i - 1;
                while (j >= 0 && hitBuffer[j].distance > key.distance)
                {
                    hitBuffer[j + 1] = hitBuffer[j];
                    j--;
                }

                hitBuffer[j + 1] = key;
            }
        }

        private static bool IsUniformScale(Vector3 scale)
        {
            const float tolerance = 0.001f;
            return Mathf.Abs(scale.x - scale.y) < tolerance && Mathf.Abs(scale.y - scale.z) < tolerance;
        }
    }
}
