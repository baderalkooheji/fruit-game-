using UnityEngine;

namespace FruitArcher
{
    /// <summary>Kind of launched object.</summary>
    public enum FruitKind
    {
        Normal,
        Bomb
    }

    /// <summary>
    /// A launched fruit or bomb. Pierceable by arrows (IArrowTarget).
    /// On hit: hides the whole mesh, releases two pre-made halves perpendicular to the arrow,
    /// plays a particle burst and a sound, and reports to the GameManager.
    /// A normal fruit falling below missHeight without being hit counts as a miss.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(Rigidbody))]
    public class Fruit : MonoBehaviour, IArrowTarget
    {
        [Header("Type")]
        [SerializeField] private FruitKind kind = FruitKind.Normal;
        [SerializeField, Min(0)] private int points = 10;

        [Header("References")]
        [SerializeField] private Rigidbody body;
        [SerializeField] private Collider hitCollider;

        [Tooltip("The intact fruit mesh (child, without collider).")]
        [SerializeField] private GameObject wholeVisual;

        [Tooltip("INACTIVE child holding the two halves. Halves split along this object's local X axis.")]
        [SerializeField] private Transform halvesRoot;

        [SerializeField] private Rigidbody halfA;
        [SerializeField] private Rigidbody halfB;

        [Tooltip("Child ParticleSystem (Play On Awake OFF): juice for fruit, explosion for bombs.")]
        [SerializeField] private ParticleSystem burstEffect;

        [Header("Audio")]
        [SerializeField] private AudioClip hitClip;
        [SerializeField, Range(0f, 1f)] private float hitVolume = 0.9f;

        [Header("Slicing")]
        [SerializeField, Min(0f)] private float separationSpeed = 1.5f;
        [SerializeField, Range(0f, 1f)] private float inheritVelocity = 0.4f;
        [SerializeField, Min(0f)] private float maxHalfSpin = 15f;
        [SerializeField, Min(0.1f)] private float debrisLifetime = 3f;

        [Header("Lifetime")]
        [SerializeField] private float missHeight = 0.2f;
        [SerializeField, Min(1f)] private float maxLifetime = 10f;
        [SerializeField, Min(0f)] private float maxLaunchSpin = 6f;

        private FruitLauncher owner;
        private bool isSliced;
        private bool isDespawning;
        private float age;

        public FruitKind Kind => kind;
        public bool CanBeHit => !isSliced && !isDespawning;

        private void Reset()
        {
            body = GetComponent<Rigidbody>();
            hitCollider = GetComponent<Collider>();
        }

        /// <summary>Called by the launcher right after Instantiate.</summary>
        public void Launch(Vector3 velocity, FruitLauncher launcher)
        {
            owner = launcher;
            isSliced = false;
            isDespawning = false;
            age = 0f;

            body.SetLinearVelocity(velocity);
            body.angularVelocity = Random.insideUnitSphere * maxLaunchSpin;
        }

        private void Update()
        {
            if (isSliced || isDespawning)
            {
                return;
            }

            age += Time.deltaTime;

            // Missed: falling (past the apex) and below the miss height.
            if (body.GetLinearVelocity().y < 0f && transform.position.y < missHeight)
            {
                if (kind == FruitKind.Normal && GameManager.Instance != null)
                {
                    GameManager.Instance.RegisterMiss();
                }

                Despawn();
                return;
            }

            if (age >= maxLifetime)
            {
                Despawn();
            }
        }

        /// <summary>IArrowTarget: the arrow pierced this fruit.</summary>
        public void OnArrowHit(ArrowHitInfo hit)
        {
            if (!CanBeHit)
            {
                return;
            }

            isSliced = true;
            Vector3 position = transform.position;

            GameManager gameManager = GameManager.Instance;
            if (gameManager != null)
            {
                if (kind == FruitKind.Bomb)
                {
                    gameManager.RegisterBomb(position);
                }
                else
                {
                    gameManager.RegisterHit(points, hit.PierceCount, position);
                }
            }

            if (hitCollider != null)
            {
                hitCollider.enabled = false;
            }

            if (wholeVisual != null)
            {
                wholeVisual.SetActive(false);
            }

            ReleaseHalves(hit.Direction);
            PlayBurst();

            if (hitClip != null)
            {
                AudioSource.PlayClipAtPoint(hitClip, position, hitVolume);
            }

            Despawn();
        }

        /// <summary>Removes the fruit silently (no miss, no score). Used by the launcher on game over.</summary>
        public void Despawn()
        {
            if (isDespawning)
            {
                return;
            }

            isDespawning = true;
            Destroy(gameObject);
        }

        private void OnDestroy()
        {
            if (owner != null)
            {
                owner.Unregister(this);
            }
        }

        private void ReleaseHalves(Vector3 arrowDirection)
        {
            if (halvesRoot == null)
            {
                return; // Bombs have no halves.
            }

            Vector3 direction = arrowDirection.sqrMagnitude > 0.0001f ? arrowDirection.normalized : transform.forward;

            // A direction perpendicular to the arrow, preferably horizontal.
            Vector3 perpendicular = Vector3.Cross(direction, Vector3.up);
            if (perpendicular.sqrMagnitude < 0.0001f)
            {
                perpendicular = Vector3.Cross(direction, Vector3.right);
            }

            perpendicular.Normalize();

            // Rotate the halves so their split axis (local X) is the perpendicular direction.
            halvesRoot.SetParent(null, true);
            halvesRoot.rotation = Quaternion.LookRotation(direction, Vector3.Cross(direction, perpendicular));
            halvesRoot.gameObject.SetActive(true);

            Vector3 baseVelocity = body.GetLinearVelocity() * inheritVelocity;
            LaunchHalf(halfA, baseVelocity + perpendicular * separationSpeed);
            LaunchHalf(halfB, baseVelocity - perpendicular * separationSpeed);

            Destroy(halvesRoot.gameObject, debrisLifetime);
        }

        private void LaunchHalf(Rigidbody half, Vector3 velocity)
        {
            if (half == null)
            {
                return;
            }

            half.SetLinearVelocity(velocity);
            half.angularVelocity = Random.insideUnitSphere * maxHalfSpin;
        }

        private void PlayBurst()
        {
            if (burstEffect == null)
            {
                return;
            }

            burstEffect.transform.SetParent(null, true);
            burstEffect.Play();

            ParticleSystem.MainModule main = burstEffect.main;
            Destroy(burstEffect.gameObject, main.duration + main.startLifetime.constantMax);
        }
    }
}
