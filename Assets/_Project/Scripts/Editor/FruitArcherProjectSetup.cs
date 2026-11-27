using UnityEditor;
using UnityEngine;

namespace FruitArcher.EditorTools
{
    /// <summary>
    /// One-click project setup for Fruit Archer VR.
    /// Creates the project's physics layers and configures the Layer Collision Matrix
    /// by editing ProjectSettings directly, so the result is saved to disk and goes into version control.
    /// Menu: Tools > Fruit Archer > Setup Layers And Physics
    /// </summary>
    public static class FruitArcherProjectSetup
    {
        // Layer names used by every script in the project. Keep these in sync with the README.
        public const string PlayerLayer = "Player";
        public const string BowLayer = "Bow";
        public const string FruitLayer = "Fruit";
        public const string DebrisLayer = "Debris";
        public const string EnvironmentLayer = "Environment";

        // The first user layer index. Indices 0-5 are Unity's built-in layers.
        private const int FirstUserLayer = 6;
        private const int MaxLayers = 32;

        private static readonly string[] RequiredLayers =
        {
            PlayerLayer, BowLayer, FruitLayer, DebrisLayer, EnvironmentLayer
        };

        // Pairs of layers that must NOT collide.
        private static readonly string[,] IgnoredPairs =
        {
            { PlayerLayer, BowLayer },          // The rig's colliders never shove the held bow.
            { PlayerLayer, FruitLayer },        // Fruit never physically hits the player.
            { PlayerLayer, DebrisLayer },       // Sliced halves never hit the player.
            { BowLayer, FruitLayer },           // Fruit can't knock the bow around.
            { BowLayer, DebrisLayer },          // Halves can't knock the bow around.
            { FruitLayer, FruitLayer },         // Fruit in the same burst pass through each other.
            { FruitLayer, DebrisLayer },        // Halves don't deflect live fruit.
            { FruitLayer, EnvironmentLayer },   // Fruit passes through bushes; misses are detected by height.
            { DebrisLayer, DebrisLayer }        // Halves don't collide with each other (cheaper on Quest).
        };

        // Pairs that MUST collide (set explicitly so re-running the tool fixes manual mistakes).
        private static readonly string[,] CollidingPairs =
        {
            { DebrisLayer, EnvironmentLayer },  // Halves bounce on the ground.
            { BowLayer, EnvironmentLayer },     // A dropped bow lands on the table or ground.
            { PlayerLayer, EnvironmentLayer },  // The rig stands on the platform.
            { EnvironmentLayer, EnvironmentLayer }
        };

        [MenuItem("Tools/Fruit Archer/Setup Layers And Physics")]
        public static void SetupLayersAndPhysics()
        {
            if (!CreateLayers())
            {
                return;
            }

            if (!ConfigureCollisionMatrix())
            {
                return;
            }

            AssetDatabase.SaveAssets();
            Debug.Log("[Fruit Archer] Layers and physics matrix configured. " +
                      "Check them under Edit > Project Settings > Tags and Layers / Physics.");
        }

        /// <summary>
        /// Adds each required layer to the first free user slot, unless it already exists.
        /// </summary>
        private static bool CreateLayers()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogError("[Fruit Archer] Could not load ProjectSettings/TagManager.asset.");
                return false;
            }

            SerializedObject tagManager = new SerializedObject(assets[0]);
            SerializedProperty layers = tagManager.FindProperty("layers");
            if (layers == null || !layers.isArray)
            {
                Debug.LogError("[Fruit Archer] TagManager has no 'layers' array.");
                return false;
            }

            foreach (string layerName in RequiredLayers)
            {
                if (FindLayerIndex(layers, layerName) >= 0)
                {
                    continue;
                }

                int freeIndex = FindFreeUserLayer(layers);
                if (freeIndex < 0)
                {
                    Debug.LogError($"[Fruit Archer] No free layer slot for '{layerName}'.");
                    return false;
                }

                layers.GetArrayElementAtIndex(freeIndex).stringValue = layerName;
                Debug.Log($"[Fruit Archer] Created layer '{layerName}' at index {freeIndex}.");
            }

            tagManager.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        /// <summary>
        /// Edits m_LayerCollisionMatrix in DynamicsManager.asset.
        /// Each row is a 32-bit mask: bit j of row i set means layers i and j collide.
        /// </summary>
        private static bool ConfigureCollisionMatrix()
        {
            Object[] assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/DynamicsManager.asset");
            if (assets == null || assets.Length == 0)
            {
                Debug.LogError("[Fruit Archer] Could not load ProjectSettings/DynamicsManager.asset.");
                return false;
            }

            SerializedObject dynamics = new SerializedObject(assets[0]);
            SerializedProperty matrix = dynamics.FindProperty("m_LayerCollisionMatrix");
            if (matrix == null || !matrix.isArray || matrix.arraySize < MaxLayers)
            {
                Debug.LogError("[Fruit Archer] DynamicsManager has no valid 'm_LayerCollisionMatrix'.");
                return false;
            }

            if (!ApplyPairs(matrix, IgnoredPairs, false))
            {
                return false;
            }

            if (!ApplyPairs(matrix, CollidingPairs, true))
            {
                return false;
            }

            dynamics.ApplyModifiedPropertiesWithoutUndo();
            return true;
        }

        private static bool ApplyPairs(SerializedProperty matrix, string[,] pairs, bool collide)
        {
            for (int i = 0; i < pairs.GetLength(0); i++)
            {
                int a = LayerMask.NameToLayer(pairs[i, 0]);
                int b = LayerMask.NameToLayer(pairs[i, 1]);
                if (a < 0 || b < 0)
                {
                    Debug.LogError($"[Fruit Archer] Layer missing: '{pairs[i, 0]}' or '{pairs[i, 1]}'.");
                    return false;
                }

                SetBit(matrix.GetArrayElementAtIndex(a), b, collide);
                SetBit(matrix.GetArrayElementAtIndex(b), a, collide);
            }

            return true;
        }

        private static void SetBit(SerializedProperty row, int bit, bool value)
        {
            uint mask = row.uintValue;
            uint flag = 1u << bit;
            row.uintValue = value ? (mask | flag) : (mask & ~flag);
        }

        private static int FindLayerIndex(SerializedProperty layers, string layerName)
        {
            for (int i = 0; i < layers.arraySize; i++)
            {
                if (layers.GetArrayElementAtIndex(i).stringValue == layerName)
                {
                    return i;
                }
            }

            return -1;
        }

        private static int FindFreeUserLayer(SerializedProperty layers)
        {
            for (int i = FirstUserLayer; i < Mathf.Min(layers.arraySize, MaxLayers); i++)
            {
                if (string.IsNullOrEmpty(layers.GetArrayElementAtIndex(i).stringValue))
                {
                    return i;
                }
            }

            return -1;
        }
    }
}
