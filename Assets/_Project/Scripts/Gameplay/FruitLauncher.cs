using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace FruitArcher
{
    /// <summary>
    /// Launches fruit and bombs from spawn points so each one passes through a random point
    /// in the aim zone after a random flight time, using v = (target - start) / t - 0.5 * g * t.
    /// Difficulty (interval, burst size, bomb chance) follows AnimationCurves over round progress.
    /// Listens to the GameManager: spawns while Playing, clears all fruit on GameOver.
    /// </summary>
    public class FruitLauncher : MonoBehaviour
    {
        [Header("References")]
        [SerializeField] private GameManager gameManager;
        [SerializeField] private Transform[] spawnPoints;
        [SerializeField] private Fruit[] fruitPrefabs;
        [SerializeField] private Fruit bombPrefab;

        [Header("Aim Zone (world space)")]
        [SerializeField] private Vector3 aimZoneCenter = new Vector3(0f, 1.6f, 6f);

        [Tooltip("Half width (X) and half height (Y) of the aim zone.")]
        [SerializeField] private Vector2 aimZoneHalfExtents = new Vector2(3f, 0.8f);

        [Header("Flight")]
        [Tooltip("Random time (s) for a fruit to reach its aim point.")]
        [SerializeField] private Vector2 flightTimeRange = new Vector2(1.3f, 1.9f);

        [Header("Difficulty over round progress (0..1)")]
        [SerializeField] private AnimationCurve spawnIntervalCurve = AnimationCurve.Linear(0f, 1.6f, 1f, 0.6f);
        [SerializeField] private AnimationCurve burstSizeCurve = AnimationCurve.Linear(0f, 1f, 1f, 3f);
        [SerializeField] private AnimationCurve bombChanceCurve = AnimationCurve.Linear(0f, 0f, 1f, 0.25f);
        [SerializeField, Min(0f)] private float burstSpacing = 0.18f;
        [SerializeField, Min(0f)] private float firstSpawnDelay = 1f;

        [Header("Gizmos")]
        [SerializeField] private bool drawArcs = true;
        [SerializeField, Range(4, 60)] private int arcSegments = 24;

        private readonly List<Fruit> liveFruit = new List<Fruit>();
        private Coroutine spawnRoutine;

        public int LiveCount => liveFruit.Count;

        private void OnEnable()
        {
            if (gameManager == null)
            {
                gameManager = GameManager.Instance;
            }

            if (gameManager == null)
            {
                Debug.LogError("[FruitLauncher] No GameManager assigned or found.", this);
                return;
            }

            gameManager.StateChanged += HandleStateChanged;

            // In case the round is already running when this is enabled.
            if (gameManager.IsPlaying)
            {
                StartSpawning();
            }
        }

        private void OnDisable()
        {
            if (gameManager != null)
            {
                gameManager.StateChanged -= HandleStateChanged;
            }

            StopSpawning();
        }

        private void HandleStateChanged(GameState state)
        {
            switch (state)
            {
                case GameState.Playing:
                    StartSpawning();
                    break;

                case GameState.GameOver:
                    StopSpawning();
                    ClearAllFruit();
                    break;

                case GameState.Menu:
                    StopSpawning();
                    break;
            }
        }

        private void StartSpawning()
        {
            StopSpawning();
            spawnRoutine = StartCoroutine(SpawnLoop());
        }

        private void StopSpawning()
        {
            if (spawnRoutine != null)
            {
                StopCoroutine(spawnRoutine);
                spawnRoutine = null;
            }
        }

        private IEnumerator SpawnLoop()
        {
            yield return new WaitForSeconds(firstSpawnDelay);

            while (gameManager != null && gameManager.IsPlaying)
            {
                float progress = gameManager.RoundProgress;
                int burstSize = Mathf.Max(1, Mathf.RoundToInt(burstSizeCurve.Evaluate(progress)));
                float bombChance = Mathf.Clamp01(bombChanceCurve.Evaluate(progress));

                for (int i = 0; i < burstSize; i++)
                {
                    if (!gameManager.IsPlaying)
                    {
                        yield break;
                    }

                    SpawnOne(Random.value < bombChance);

                    if (i < burstSize - 1)
                    {
                        yield return new WaitForSeconds(burstSpacing);
                    }
                }

                yield return new WaitForSeconds(Mathf.Max(0.1f, spawnIntervalCurve.Evaluate(progress)));
            }

            spawnRoutine = null;
        }

        private void SpawnOne(bool spawnBomb)
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
            {
                Debug.LogError("[FruitLauncher] No spawn points assigned.", this);
                return;
            }

            Fruit prefab = spawnBomb && bombPrefab != null ? bombPrefab : PickFruitPrefab();
            if (prefab == null)
            {
                Debug.LogError("[FruitLauncher] No fruit prefabs assigned.", this);
                return;
            }

            Transform spawnPoint = spawnPoints[Random.Range(0, spawnPoints.Length)];
            Vector3 start = spawnPoint.position;
            Vector3 target = RandomAimPoint();
            float flightTime = Random.Range(flightTimeRange.x, flightTimeRange.y);

            Fruit fruit = Instantiate(prefab, start, Random.rotation);
            liveFruit.Add(fruit);
            fruit.Launch(SolveLaunchVelocity(start, target, flightTime), this);
        }

        private Fruit PickFruitPrefab()
        {
            if (fruitPrefabs == null || fruitPrefabs.Length == 0)
            {
                return null;
            }

            return fruitPrefabs[Random.Range(0, fruitPrefabs.Length)];
        }

        private Vector3 RandomAimPoint()
        {
            return aimZoneCenter + new Vector3(
                Random.Range(-aimZoneHalfExtents.x, aimZoneHalfExtents.x),
                Random.Range(-aimZoneHalfExtents.y, aimZoneHalfExtents.y),
                0f);
        }

        /// <summary>
        /// Initial velocity so a projectile under Physics.gravity goes from start to target in exactly t seconds.
        /// From target = start + v*t + 0.5*g*t^2  =>  v = (target - start)/t - 0.5*g*t
        /// </summary>
        public static Vector3 SolveLaunchVelocity(Vector3 start, Vector3 target, float t)
        {
            t = Mathf.Max(0.01f, t);
            return (target - start) / t - 0.5f * t * Physics.gravity;
        }

        /// <summary>Called by Fruit.OnDestroy.</summary>
        public void Unregister(Fruit fruit)
        {
            liveFruit.Remove(fruit);
        }

        /// <summary>Removes every live fruit without scoring or counting misses.</summary>
        public void ClearAllFruit()
        {
            for (int i = liveFruit.Count - 1; i >= 0; i--)
            {
                Fruit fruit = liveFruit[i];
                if (fruit != null)
                {
                    fruit.Despawn();
                }
            }

            liveFruit.Clear();
        }

        // =====================================================================
        // Gizmos
        // =====================================================================

        private void OnDrawGizmos()
        {
            // Aim zone.
            Gizmos.color = new Color(1f, 0.85f, 0f, 0.9f);
            Gizmos.DrawWireCube(aimZoneCenter, new Vector3(aimZoneHalfExtents.x * 2f, aimZoneHalfExtents.y * 2f, 0.05f));
            Gizmos.color = new Color(1f, 0.85f, 0f, 0.15f);
            Gizmos.DrawCube(aimZoneCenter, new Vector3(aimZoneHalfExtents.x * 2f, aimZoneHalfExtents.y * 2f, 0.01f));

            if (spawnPoints == null)
            {
                return;
            }

            float midTime = (flightTimeRange.x + flightTimeRange.y) * 0.5f;

            foreach (Transform spawnPoint in spawnPoints)
            {
                if (spawnPoint == null)
                {
                    continue;
                }

                Gizmos.color = Color.red;
                Gizmos.DrawSphere(spawnPoint.position, 0.1f);

                if (drawArcs)
                {
                    DrawArc(spawnPoint.position, aimZoneCenter, midTime);
                }
            }
        }

        private void DrawArc(Vector3 start, Vector3 target, float flightTime)
        {
            Vector3 velocity = SolveLaunchVelocity(start, target, flightTime);
            Vector3 gravity = Physics.gravity;
            Vector3 previous = start;

            Gizmos.color = new Color(0.3f, 1f, 0.3f, 0.8f);

            // Draw slightly past the aim point to show where fruit falls.
            float totalTime = flightTime * 1.25f;
            for (int i = 1; i <= arcSegments; i++)
            {
                float t = totalTime * i / arcSegments;
                Vector3 point = start + velocity * t + 0.5f * t * t * gravity;
                Gizmos.DrawLine(previous, point);
                previous = point;
            }
        }
    }
}
