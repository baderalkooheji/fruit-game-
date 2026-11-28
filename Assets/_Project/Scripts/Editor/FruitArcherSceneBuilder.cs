using System.IO;
using FruitArcher.DebugTools;
using TMPro;
using Unity.XR.CoreUtils;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEngine.XR.Interaction.Toolkit;
using UnityEngine.XR.Interaction.Toolkit.Inputs.Haptics;
using UnityEngine.XR.Interaction.Toolkit.Interactables;

namespace FruitArcher.EditorTools
{
    /// <summary>
    /// One-click builder for the Fruit Archer VR prototype.
    /// Creates layers, materials, prefabs (arrow, bow, fruit, bomb, score popup),
    /// the Main scene (rig, environment, launcher, start melon, scoreboard) with every
    /// Inspector reference wired, adds the scene to the build and applies Quest player settings.
    ///
    /// Prerequisites (Step 1 of the guide): URP project, XR Interaction Toolkit 3.x with the
    /// Starter Assets sample imported, OpenXR enabled, TMP Essential Resources imported.
    ///
    /// Menu: Tools > Fruit Archer > Build Prototype Scene
    /// </summary>
    public static class FruitArcherSceneBuilder
    {
        private const string ProjectRoot = "Assets/_Project";
        private const string MaterialsDir = ProjectRoot + "/Materials";
        private const string PrefabsDir = ProjectRoot + "/Prefabs";
        private const string FruitDir = PrefabsDir + "/Fruit";
        private const string UiDir = PrefabsDir + "/UI";
        private const string ScenesDir = ProjectRoot + "/Scenes";
        private const string ScenePath = ScenesDir + "/Main.unity";
        private const string RigPrefabName = "XR Origin (XR Rig)";
        private const string AppIdentifier = "com.fruitarcher.prototype";

        private static readonly float[] LaneX = { -4f, -2f, 0f, 2f, 4f };

        /// <summary>Layer indices resolved after the layer setup runs.</summary>
        private struct Layers
        {
            public int Player;
            public int Bow;
            public int Fruit;
            public int Debris;
            public int Environment;
        }

        /// <summary>All materials the builder creates.</summary>
        private sealed class Mats
        {
            public Material Wood;
            public Material DarkWood;
            public Material Metal;
            public Material Fletch;
            public Material Grass;
            public Material Bush;
            public Material Apple;
            public Material Orange;
            public Material Lime;
            public Material Inside;
            public Material Bomb;
            public Material Red;
            public Material Melon;
            public Material MelonStripe;
            public Material Board;
            public Material String;
            public Material Particle;
            public Material TextOutline;
        }

        // =====================================================================
        // Menu entries
        // =====================================================================

        [MenuItem("Tools/Fruit Archer/Build Prototype Scene", priority = 0)]
        public static void BuildPrototypeScene()
        {
            Build(true);
        }

        /// <summary>
        /// Same as the menu item, but never opens a dialog (for automation and command-line use).
        /// Returns true when the scene was built. Problems are written to the Console.
        /// </summary>
        public static bool BuildPrototypeSceneSilent()
        {
            return Build(false);
        }

        private static bool interactiveBuild = true;

        private static bool Build(bool interactive)
        {
            interactiveBuild = interactive;

            if (!CheckPrerequisites(out GameObject rigPrefab, out TMP_FontAsset font))
            {
                return false;
            }

            if (interactive && !EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
            {
                return false;
            }

            if (interactive && File.Exists(ScenePath) &&
                !EditorUtility.DisplayDialog("Fruit Archer",
                    $"{ScenePath} already exists and will be replaced. Prefabs and materials will also be rebuilt.",
                    "Rebuild", "Cancel"))
            {
                return false;
            }

            try
            {
                ShowProgress("Layers and physics", 0.05f);
                FruitArcherProjectSetup.SetupLayersAndPhysics();
                if (!ResolveLayers(out Layers layers))
                {
                    return false;
                }

                ShowProgress("Folders", 0.1f);
                EnsureFolder(MaterialsDir);
                EnsureFolder(FruitDir);
                EnsureFolder(UiDir);
                EnsureFolder(ScenesDir);

                // Open the new scene FIRST: opening a scene unloads unused assets, which would
                // invalidate references to prefabs and materials created before it.
                Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
                if (!CheckPrerequisites(out rigPrefab, out font))
                {
                    return false;
                }

                ShowProgress("Materials", 0.15f);
                Mats mats = CreateMaterials(font);

                ShowProgress("Arrow prefab", 0.25f);
                Arrow arrowPrefab = BuildArrowPrefab(mats, layers);

                ShowProgress("Bow prefab", 0.35f);
                Bow bowPrefab = BuildBowPrefab(mats, layers, arrowPrefab);

                ShowProgress("Fruit prefabs", 0.5f);
                Fruit[] fruitPrefabs =
                {
                    BuildFruitPrefab("Fruit_Apple", FruitKind.Normal, 10, 0.22f, mats.Apple, mats, layers,
                        new Color(0.9f, 0.2f, 0.18f), new Color(1f, 0.45f, 0.35f)),
                    BuildFruitPrefab("Fruit_Orange", FruitKind.Normal, 12, 0.22f, mats.Orange, mats, layers,
                        new Color(1f, 0.6f, 0.12f), new Color(1f, 0.8f, 0.3f)),
                    BuildFruitPrefab("Fruit_Lime", FruitKind.Normal, 15, 0.18f, mats.Lime, mats, layers,
                        new Color(0.5f, 0.85f, 0.15f), new Color(0.8f, 1f, 0.4f))
                };
                Fruit bombPrefab = BuildFruitPrefab("Fruit_Bomb", FruitKind.Bomb, 0, 0.24f, mats.Bomb, mats, layers,
                    new Color(1f, 0.48f, 0f), new Color(0.25f, 0.25f, 0.25f));

                ShowProgress("Score popup prefab", 0.6f);
                ScorePopup popupPrefab = BuildScorePopupPrefab(mats, font);

                ShowProgress("Main scene", 0.75f);
                BuildScene(scene, rigPrefab, mats, font, layers, bowPrefab, fruitPrefabs, bombPrefab, popupPrefab);

                ShowProgress("Player settings", 0.95f);
                ApplyQuestPlayerSettings();

                AssetDatabase.SaveAssets();
            }
            finally
            {
                EditorUtility.ClearProgressBar();
            }

            Debug.Log("[Fruit Archer] Prototype scene built at " + ScenePath);
            if (interactive)
            {
                EditorUtility.DisplayDialog("Fruit Archer",
                    "Prototype scene built.\n\n" +
                    "1. Connect your Quest with Link.\n" +
                    "2. Press Play.\n" +
                    "3. Grab the bow on the table, draw with your other hand and shoot the melon.\n\n" +
                    "Check the Console for any warnings.",
                    "OK");
            }

            return true;
        }

        [MenuItem("Tools/Fruit Archer/Apply Quest Player Settings", priority = 20)]
        public static void ApplyQuestPlayerSettings()
        {
            PlayerSettings.productName = "Fruit Archer VR";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.SetApplicationIdentifier(NamedBuildTarget.Android, AppIdentifier);
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel29;
            PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.Android, false);
            PlayerSettings.SetGraphicsAPIs(BuildTarget.Android, new[] { GraphicsDeviceType.Vulkan });
            Debug.Log("[Fruit Archer] Quest player settings applied (Linear, IL2CPP, ARM64, Vulkan, API 29+).");
        }

        // =====================================================================
        // Prerequisites
        // =====================================================================

        private static bool CheckPrerequisites(out GameObject rigPrefab, out TMP_FontAsset font)
        {
            rigPrefab = null;
            font = null;

            if (Shader.Find("Universal Render Pipeline/Lit") == null || GraphicsSettings.currentRenderPipeline == null)
            {
                Fail("This project is not using URP. Create the project with the 'Universal 3D' template.");
                return false;
            }

            if (Resources.Load<TMP_Settings>("TMP Settings") == null || TMP_Settings.defaultFontAsset == null)
            {
                Fail("TextMeshPro resources are missing.\nRun Window > TextMeshPro > Import TMP Essential Resources, then try again.");
                return false;
            }

            font = TMP_Settings.defaultFontAsset;

            rigPrefab = FindRigPrefab();
            if (rigPrefab == null)
            {
                Fail($"Could not find the '{RigPrefabName}' prefab.\n" +
                     "Import it from Package Manager > XR Interaction Toolkit > Samples > Starter Assets, then try again.");
                return false;
            }

            return true;
        }

        private static GameObject FindRigPrefab()
        {
            GameObject fallback = null;
            foreach (string guid in AssetDatabase.FindAssets("XR Origin t:Prefab"))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (Path.GetFileNameWithoutExtension(path) != RigPrefabName)
                {
                    continue;
                }

                GameObject prefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (path.Contains("Starter Assets"))
                {
                    return prefab;
                }

                fallback = prefab;
            }

            return fallback;
        }

        private static bool ResolveLayers(out Layers layers)
        {
            layers = new Layers
            {
                Player = LayerMask.NameToLayer(FruitArcherProjectSetup.PlayerLayer),
                Bow = LayerMask.NameToLayer(FruitArcherProjectSetup.BowLayer),
                Fruit = LayerMask.NameToLayer(FruitArcherProjectSetup.FruitLayer),
                Debris = LayerMask.NameToLayer(FruitArcherProjectSetup.DebrisLayer),
                Environment = LayerMask.NameToLayer(FruitArcherProjectSetup.EnvironmentLayer)
            };

            if (layers.Player < 0 || layers.Bow < 0 || layers.Fruit < 0 || layers.Debris < 0 || layers.Environment < 0)
            {
                Fail("Layer setup failed. See the Console for details.");
                return false;
            }

            return true;
        }

        // =====================================================================
        // Materials
        // =====================================================================

        private static Mats CreateMaterials(TMP_FontAsset font)
        {
            Shader lit = Shader.Find("Universal Render Pipeline/Lit");
            Shader unlit = Shader.Find("Universal Render Pipeline/Unlit");
            Shader particles = Shader.Find("Universal Render Pipeline/Particles/Unlit");

            Mats mats = new Mats
            {
                Wood = Lit(lit, "M_Wood", Hex(0x8B5A2B)),
                DarkWood = Lit(lit, "M_DarkWood", Hex(0x5C3A1A)),
                Metal = Lit(lit, "M_Metal", Hex(0x9AA0A6)),
                Fletch = Lit(lit, "M_Fletching", Hex(0xE53935)),
                Grass = Lit(lit, "M_Grass", Hex(0x6DBE45)),
                Bush = Lit(lit, "M_Bush", Hex(0x2E8B3A)),
                Apple = Lit(lit, "M_Apple", Hex(0xE5322D)),
                Orange = Lit(lit, "M_Orange", Hex(0xFF9A1F)),
                Lime = Lit(lit, "M_Lime", Hex(0x7ED321)),
                Inside = Lit(lit, "M_FruitInside", Hex(0xFFF2B3)),
                Bomb = Lit(lit, "M_Bomb", Hex(0x1E1E24)),
                Red = Lit(lit, "M_Red", Hex(0xE8414D)),
                Melon = Lit(lit, "M_Melon", Hex(0x3FA34D)),
                MelonStripe = Lit(lit, "M_MelonStripe", Hex(0x1F6B2A)),
                Board = Lit(lit, "M_Board", Hex(0x7A4E26)),
                String = GetOrCreateMaterial("M_String", unlit),
                Particle = GetOrCreateMaterial("M_Particle", particles),
                TextOutline = CreateOutlineMaterial(font)
            };

            SetColor(mats.String, Hex(0xF2EBD9));
            MakeTransparent(mats.Particle);

            foreach (Material fruitMaterial in new[] { mats.Apple, mats.Orange, mats.Lime, mats.Inside, mats.Bomb })
            {
                fruitMaterial.enableInstancing = true;
            }

            AssetDatabase.SaveAssets();
            return mats;
        }

        private static Material Lit(Shader shader, string name, Color color)
        {
            Material material = GetOrCreateMaterial(name, shader);
            SetColor(material, color);
            return material;
        }

        private static Material GetOrCreateMaterial(string name, Shader shader)
        {
            string path = $"{MaterialsDir}/{name}.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(shader);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.shader = shader;
            }

            return material;
        }

        private static void SetColor(Material material, Color color)
        {
            if (material.HasProperty("_BaseColor"))
            {
                material.SetColor("_BaseColor", color);
            }

            material.color = color;
            EditorUtility.SetDirty(material);
        }

        private static void MakeTransparent(Material material)
        {
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            SetColor(material, Color.white);
        }

        private static Material CreateOutlineMaterial(TMP_FontAsset font)
        {
            string path = $"{MaterialsDir}/M_TextOutline.mat";
            Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
            {
                material = new Material(font.material);
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.CopyPropertiesFromMaterial(font.material);
            }

            material.SetFloat("_OutlineWidth", 0.2f);
            material.SetColor("_OutlineColor", Color.black);
            material.EnableKeyword("OUTLINE_ON");
            EditorUtility.SetDirty(material);
            return material;
        }

        // =====================================================================
        // Prefabs
        // =====================================================================

        private static Arrow BuildArrowPrefab(Mats mats, Layers layers)
        {
            GameObject root = new GameObject("Arrow");

            Transform visuals = Empty("Visuals", root.transform, Vector3.zero).transform;
            Primitive(PrimitiveType.Cylinder, "Shaft", visuals, new Vector3(0f, 0f, 0.375f), new Vector3(90f, 0f, 0f),
                new Vector3(0.008f, 0.375f, 0.008f), mats.Wood, false);
            Primitive(PrimitiveType.Cube, "Head", visuals, new Vector3(0f, 0f, 0.76f), new Vector3(0f, 0f, 45f),
                new Vector3(0.018f, 0.018f, 0.04f), mats.Metal, false);
            Primitive(PrimitiveType.Cube, "FletchA", visuals, new Vector3(0f, 0f, 0.06f), Vector3.zero,
                new Vector3(0.002f, 0.03f, 0.08f), mats.Fletch, false);
            Primitive(PrimitiveType.Cube, "FletchB", visuals, new Vector3(0f, 0f, 0.06f), new Vector3(0f, 0f, 90f),
                new Vector3(0.002f, 0.03f, 0.08f), mats.Fletch, false);

            GameObject tip = Empty("Tip", root.transform, new Vector3(0f, 0f, 0.78f));

            GameObject trailObject = Empty("Trail", root.transform, new Vector3(0f, 0f, 0.05f));
            TrailRenderer trail = trailObject.AddComponent<TrailRenderer>();
            trail.time = 0.25f;
            trail.widthMultiplier = 0.02f;
            trail.widthCurve = AnimationCurve.Linear(0f, 1f, 1f, 0f);
            trail.colorGradient = FadeGradient(Color.white, 0.6f);
            trail.minVertexDistance = 0.05f;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
            trail.sharedMaterial = mats.Particle;

            AudioSource audio = AddAudio(root, false, 1f, 1f, 30f, 1f);

            Arrow arrow = root.AddComponent<Arrow>();
            Wire(arrow, ("tip", tip.transform), ("trail", trail), ("audioSource", audio));
            SetInt(arrow, "hitMask", (1 << 0) | (1 << layers.Fruit) | (1 << layers.Environment));
            SetFloat(arrow, "hitRadius", 0.02f);

            SetLayerRecursively(root, layers.Bow);
            return SavePrefab<Arrow>(root, $"{PrefabsDir}/Arrow.prefab");
        }

        private static Bow BuildBowPrefab(Mats mats, Layers layers, Arrow arrowPrefab)
        {
            GameObject root = new GameObject("Bow");

            Rigidbody body = root.AddComponent<Rigidbody>();
            body.mass = 0.8f;
            body.interpolation = RigidbodyInterpolation.None;

            Transform visuals = Empty("Visuals", root.transform, Vector3.zero).transform;
            GameObject grip = Primitive(PrimitiveType.Cylinder, "Grip", visuals, new Vector3(0f, -0.05f, 0f), Vector3.zero,
                new Vector3(0.035f, 0.07f, 0.035f), mats.DarkWood, true);
            Primitive(PrimitiveType.Cube, "UpperLimb", visuals, new Vector3(0f, 0.32f, -0.05f), new Vector3(-10f, 0f, 0f),
                new Vector3(0.025f, 0.55f, 0.035f), mats.Wood, true);
            Primitive(PrimitiveType.Cube, "LowerLimb", visuals, new Vector3(0f, -0.32f, -0.05f), new Vector3(10f, 0f, 0f),
                new Vector3(0.025f, 0.55f, 0.035f), mats.Wood, true);

            GameObject gripAttach = Empty("GripAttach", root.transform, new Vector3(0f, -0.05f, 0f));
            GameObject top = Empty("StringTopAnchor", root.transform, new Vector3(0f, 0.59f, -0.1f));
            GameObject bottom = Empty("StringBottomAnchor", root.transform, new Vector3(0f, -0.59f, -0.1f));
            GameObject nockRest = Empty("NockRest", root.transform, new Vector3(0f, 0.03f, -0.1f));

            GameObject stringGrabObject = Empty("StringGrab", root.transform, new Vector3(0f, 0.03f, -0.1f));
            SphereCollider stringCollider = stringGrabObject.AddComponent<SphereCollider>();
            stringCollider.radius = 0.07f;
            XRSimpleInteractable stringGrab = stringGrabObject.AddComponent<XRSimpleInteractable>();

            GameObject lineObject = Empty("StringLine", root.transform, Vector3.zero);
            LineRenderer line = lineObject.AddComponent<LineRenderer>();
            line.useWorldSpace = true;
            line.positionCount = 3;
            line.SetPosition(0, new Vector3(0f, 0.59f, -0.1f));
            line.SetPosition(1, new Vector3(0f, 0.03f, -0.1f));
            line.SetPosition(2, new Vector3(0f, -0.59f, -0.1f));
            line.widthMultiplier = 0.004f;
            line.alignment = LineAlignment.View;
            line.shadowCastingMode = ShadowCastingMode.Off;
            line.receiveShadows = false;
            line.sharedMaterial = mats.String;

            AudioSource creak = AddAudio(Empty("CreakAudio", root.transform, Vector3.zero), true, 1f, 0.5f, 5f, 0f);
            AudioSource sfx = AddAudio(Empty("SfxAudio", root.transform, Vector3.zero), false, 1f, 0.5f, 8f, 1f);

            XRGrabInteractable grab = root.AddComponent<XRGrabInteractable>();
            grab.movementType = XRBaseInteractable.MovementType.Instantaneous;
            grab.throwOnDetach = false;
            grab.attachTransform = gripAttach.transform;
            grab.useDynamicAttach = false;
            grab.trackPosition = true;
            grab.trackRotation = true;
            grab.smoothPosition = false;
            grab.smoothRotation = false;
            grab.colliders.Clear();
            grab.colliders.Add(grip.GetComponent<Collider>());

            Bow bow = root.AddComponent<Bow>();
            Wire(bow,
                ("bowGrab", grab),
                ("stringGrab", stringGrab),
                ("stringTopAnchor", top.transform),
                ("stringBottomAnchor", bottom.transform),
                ("nockRest", nockRest.transform),
                ("stringLine", line),
                ("arrowPrefab", arrowPrefab),
                ("creakSource", creak),
                ("sfxSource", sfx));

            SetLayerRecursively(root, layers.Bow);
            return SavePrefab<Bow>(root, $"{PrefabsDir}/Bow.prefab");
        }

        private static Fruit BuildFruitPrefab(string name, FruitKind kind, int points, float diameter, Material skin,
            Mats mats, Layers layers, Color burstColorA, Color burstColorB)
        {
            GameObject root = new GameObject(name);

            Rigidbody body = root.AddComponent<Rigidbody>();
            body.mass = 0.3f;
            body.useGravity = true;
            body.interpolation = RigidbodyInterpolation.Interpolate;

            SphereCollider hitCollider = root.AddComponent<SphereCollider>();
            hitCollider.radius = diameter * 0.5f;

            GameObject whole = Primitive(PrimitiveType.Sphere, "Whole", root.transform, Vector3.zero, Vector3.zero,
                Vector3.one * diameter, skin, false);

            GameObject halves = null;
            Rigidbody halfA = null;
            Rigidbody halfB = null;
            ParticleSystem burst;

            if (kind == FruitKind.Bomb)
            {
                Primitive(PrimitiveType.Cube, "Fuse", root.transform, new Vector3(0f, diameter * 0.55f, 0f), Vector3.zero,
                    new Vector3(0.03f, 0.06f, 0.03f), mats.Red, false);
                burst = CreateBurst(root.transform, "Explosion", burstColorA, burstColorB, 40, 3f, 7f, 0.08f, 0.18f, -0.2f,
                    mats.Particle);
            }
            else
            {
                halves = Empty("Halves", root.transform, Vector3.zero);
                halfA = CreateHalf(halves.transform, "HalfA", diameter, 1f, mats.Inside);
                halfB = CreateHalf(halves.transform, "HalfB", diameter, -1f, mats.Inside);
                burst = CreateBurst(root.transform, "Juice", burstColorA, burstColorB, 20, 2f, 4f, 0.03f, 0.06f, 1f,
                    mats.Particle);
            }

            Fruit fruit = root.AddComponent<Fruit>();
            Wire(fruit,
                ("body", body),
                ("hitCollider", hitCollider),
                ("wholeVisual", whole),
                ("halvesRoot", halves != null ? halves.transform : null),
                ("halfA", halfA),
                ("halfB", halfB),
                ("burstEffect", burst));
            SetEnum(fruit, "kind", (int)kind);
            SetInt(fruit, "points", points);

            SetLayerRecursively(root, layers.Fruit);
            if (halves != null)
            {
                SetLayerRecursively(halves, layers.Debris);
                halves.SetActive(false);
            }

            return SavePrefab<Fruit>(root, $"{FruitDir}/{name}.prefab");
        }

        private static Rigidbody CreateHalf(Transform parent, string name, float diameter, float side, Material material)
        {
            GameObject half = Primitive(PrimitiveType.Sphere, name, parent, new Vector3(diameter * 0.18f * side, 0f, 0f),
                Vector3.zero, new Vector3(diameter * 0.45f, diameter, diameter), material, true);
            Rigidbody body = half.AddComponent<Rigidbody>();
            body.mass = 0.15f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            return body;
        }

        private static ScorePopup BuildScorePopupPrefab(Mats mats, TMP_FontAsset font)
        {
            GameObject root = new GameObject("ScorePopup");
            TextMeshPro text = root.AddComponent<TextMeshPro>();
            SetupText(text, "+10", 4f, Color.white, font, mats.TextOutline, new Vector2(4f, 1.5f));

            ScorePopup popup = root.AddComponent<ScorePopup>();
            Wire(popup, ("text", text));

            return SavePrefab<ScorePopup>(root, $"{UiDir}/ScorePopup.prefab");
        }

        // =====================================================================
        // Scene
        // =====================================================================

        private static void BuildScene(Scene scene, GameObject rigPrefab, Mats mats, TMP_FontAsset font, Layers layers,
            Bow bowPrefab, Fruit[] fruitPrefabs, Fruit bombPrefab, ScorePopup popupPrefab)
        {

            // ---------- Lighting ----------
            RenderSettings.skybox = AssetDatabase.GetBuiltinExtraResource<Material>("Default-Skybox.mat");
            RenderSettings.ambientMode = AmbientMode.Flat;
            RenderSettings.ambientLight = new Color(0.62f, 0.68f, 0.78f);

            GameObject lightObject = new GameObject("Directional Light");
            Light sun = lightObject.AddComponent<Light>();
            sun.type = LightType.Directional;
            sun.color = Hex(0xFFF1D6);
            sun.intensity = 1.1f;
            sun.shadows = LightShadows.Hard;
            lightObject.transform.rotation = Quaternion.Euler(50f, -30f, 0f);

            // ---------- Systems ----------
            GameObject systems = new GameObject("--- SYSTEMS ---");
            new GameObject("XR Interaction Manager").AddComponent<XRInteractionManager>().transform.SetParent(systems.transform);

            // ---------- Player rig ----------
            GameObject rig = (GameObject)PrefabUtility.InstantiatePrefab(rigPrefab);
            PrefabUtility.UnpackPrefabInstance(rig, PrefabUnpackMode.Completely, InteractionMode.AutomatedAction);
            rig.name = "PlayerRig";
            rig.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            SetLayerRecursively(rig, layers.Player);
            ConfigureRig(rig, out Transform cameraTransform, out HapticImpulsePlayer leftHaptics,
                out HapticImpulsePlayer rightHaptics);

            // ---------- Game manager ----------
            GameObject managerObject = new GameObject("GameManager");
            managerObject.transform.SetParent(systems.transform);
            managerObject.transform.position = new Vector3(0f, 1.6f, 4f);
            AudioSource jingle = AddAudio(Empty("JingleAudio", managerObject.transform, Vector3.zero), false, 0f, 1f, 50f, 0.8f);
            AudioSource comboAudio = AddAudio(Empty("ComboAudio", managerObject.transform, Vector3.zero), false, 0f, 1f, 50f, 0.6f);
            GameManager gameManager = managerObject.AddComponent<GameManager>();
            Wire(gameManager,
                ("leftHandHaptics", leftHaptics),
                ("rightHandHaptics", rightHaptics),
                ("jingleSource", jingle),
                ("comboSource", comboAudio));
            managerObject.AddComponent<QuestPerformance>();

            // ---------- Environment ----------
            GameObject environment = new GameObject("--- ENVIRONMENT ---");
            Transform env = environment.transform;

            MakeStatic(Primitive(PrimitiveType.Plane, "Ground", env, new Vector3(0f, -0.3f, 6f), Vector3.zero,
                new Vector3(4f, 1f, 4f), mats.Grass, true));
            MakeStatic(Primitive(PrimitiveType.Cylinder, "Platform", env, new Vector3(0f, -0.05f, 0f), Vector3.zero,
                new Vector3(2.4f, 0.05f, 2.4f), mats.Wood, true));
            MakeStatic(Primitive(PrimitiveType.Cube, "Table", env, new Vector3(0.5f, 0.4f, 0.45f), Vector3.zero,
                new Vector3(0.8f, 0.8f, 0.5f), mats.DarkWood, true));

            Transform bushes = Empty("Bushes", env, Vector3.zero).transform;
            Transform spawnRoot = Empty("SpawnPoints", env, Vector3.zero).transform;
            Transform[] spawnPoints = new Transform[LaneX.Length];
            for (int i = 0; i < LaneX.Length; i++)
            {
                MakeStatic(Primitive(PrimitiveType.Sphere, $"Bush_{i + 1}", bushes, new Vector3(LaneX[i], 0.1f, 9f),
                    Vector3.zero, new Vector3(1.4f, 1f, 1.2f), mats.Bush, true));
                spawnPoints[i] = Empty($"SP_{i + 1}", spawnRoot, new Vector3(LaneX[i], 0.4f, 9.6f)).transform;
            }

            SetLayerRecursively(environment, layers.Environment);

            // Bow on the table (a prefab instance, so later prefab edits still apply).
            GameObject bowInstance = (GameObject)PrefabUtility.InstantiatePrefab(bowPrefab.gameObject, env);
            bowInstance.transform.SetPositionAndRotation(new Vector3(0.5f, 0.9f, 0.45f), Quaternion.Euler(0f, 0f, 90f));
            PrefabUtility.RecordPrefabInstancePropertyModifications(bowInstance.transform);

            // ---------- Fruit launcher ----------
            GameObject launcherObject = new GameObject("FruitLauncher");
            launcherObject.transform.SetParent(systems.transform);
            FruitLauncher launcher = launcherObject.AddComponent<FruitLauncher>();
            Wire(launcher, ("gameManager", gameManager), ("bombPrefab", bombPrefab));
            WireArray(launcher, "spawnPoints", spawnPoints);
            WireArray(launcher, "fruitPrefabs", fruitPrefabs);

            // ---------- Start melon ----------
            BuildStartTarget(mats, font, layers, gameManager);

            // ---------- Scoreboard ----------
            BuildScoreboard(mats, font, layers, gameManager, cameraTransform, popupPrefab);

            // ---------- Save and add to build ----------
            EditorSceneManager.SaveScene(scene, ScenePath);
            EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        }

        private static void ConfigureRig(GameObject rig, out Transform cameraTransform,
            out HapticImpulsePlayer leftHaptics, out HapticImpulsePlayer rightHaptics)
        {
            // Stationary game: no locomotion, no teleport.
            bool foundLocomotion = false;
            foreach (Transform child in rig.GetComponentsInChildren<Transform>(true))
            {
                if (child == rig.transform)
                {
                    continue;
                }

                if (child.name == "Locomotion")
                {
                    child.gameObject.SetActive(false);
                    foundLocomotion = true;
                }
                else if (child.name.Contains("Teleport") && child.name.Contains("Interactor"))
                {
                    child.gameObject.SetActive(false);
                }
            }

            if (!foundLocomotion)
            {
                Debug.LogWarning("[Fruit Archer] No 'Locomotion' object found on the rig. Disable movement manually if the thumbsticks move you.");
            }

            // No ray grabs: turn off far casting on every Near-Far Interactor (found by serialized field name).
            int farCastingDisabled = 0;
            foreach (MonoBehaviour behaviour in rig.GetComponentsInChildren<MonoBehaviour>(true))
            {
                if (behaviour == null)
                {
                    continue;
                }

                SerializedObject serialized = new SerializedObject(behaviour);
                SerializedProperty farCasting = serialized.FindProperty("m_EnableFarCasting");
                if (farCasting != null)
                {
                    farCasting.boolValue = false;
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    farCastingDisabled++;
                }
            }

            if (farCastingDisabled == 0)
            {
                Debug.LogWarning("[Fruit Archer] No Near-Far Interactor found. Disable far/ray grabbing manually.");
            }

            // Floor tracking so heights match the real world.
            XROrigin origin = rig.GetComponent<XROrigin>();
            cameraTransform = null;
            if (origin != null)
            {
                origin.RequestedTrackingOriginMode = XROrigin.TrackingOriginMode.Floor;
                if (origin.Camera != null)
                {
                    cameraTransform = origin.Camera.transform;
                }
            }

            if (cameraTransform == null)
            {
                Camera camera = rig.GetComponentInChildren<Camera>(true);
                cameraTransform = camera != null ? camera.transform : null;
            }

            // Haptics for the bomb rumble.
            leftHaptics = null;
            rightHaptics = null;
            foreach (HapticImpulsePlayer player in rig.GetComponentsInChildren<HapticImpulsePlayer>(true))
            {
                if (leftHaptics == null && HierarchyNameContains(player.transform, rig.transform, "Left"))
                {
                    leftHaptics = player;
                }
                else if (rightHaptics == null && HierarchyNameContains(player.transform, rig.transform, "Right"))
                {
                    rightHaptics = player;
                }
            }

            if (leftHaptics == null || rightHaptics == null)
            {
                Debug.LogWarning("[Fruit Archer] Haptic Impulse Player not found on both controllers. " +
                                 "Bow haptics still work through the interactors; assign the GameManager haptics manually for bomb rumble.");
            }
        }

        private static void BuildStartTarget(Mats mats, TMP_FontAsset font, Layers layers, GameManager gameManager)
        {
            GameObject root = new GameObject("StartTarget");
            root.transform.position = new Vector3(0f, 1.6f, 5f);

            SphereCollider hitCollider = root.AddComponent<SphereCollider>();
            hitCollider.radius = 0.35f;

            Rigidbody body = root.AddComponent<Rigidbody>();
            body.isKinematic = true;
            body.useGravity = false;

            AudioSource audio = AddAudio(root, false, 1f, 1f, 20f, 1f);

            GameObject visual = Primitive(PrimitiveType.Sphere, "Visual", root.transform, Vector3.zero, Vector3.zero,
                new Vector3(0.7f, 0.5f, 0.5f), mats.Melon, false);
            Primitive(PrimitiveType.Sphere, "Stripe", visual.transform, Vector3.zero, Vector3.zero,
                new Vector3(1.02f, 0.3f, 1.02f), mats.MelonStripe, false);

            GameObject label = Empty("Label", root.transform, new Vector3(0f, 0.55f, 0f));
            SetupText(label.AddComponent<TextMeshPro>(), "SHOOT TO START", 2.5f, Hex(0xFFE14D), font, mats.TextOutline,
                new Vector2(3f, 0.6f));

            ParticleSystem burst = CreateBurst(root.transform, "Burst", Hex(0xE8414D), Hex(0xFF8A8A), 30, 2f, 5f, 0.04f,
                0.08f, 1f, mats.Particle);

            StartTarget startTarget = root.AddComponent<StartTarget>();
            Wire(startTarget,
                ("gameManager", gameManager),
                ("visual", visual.transform),
                ("hitCollider", hitCollider),
                ("label", label),
                ("hitBurst", burst),
                ("audioSource", audio));

            SetLayerRecursively(root, layers.Fruit);
        }

        private static void BuildScoreboard(Mats mats, TMP_FontAsset font, Layers layers, GameManager gameManager,
            Transform cameraTransform, ScorePopup popupPrefab)
        {
            GameObject root = new GameObject("Scoreboard");
            root.transform.SetPositionAndRotation(new Vector3(-3.2f, 1.8f, 3f), Quaternion.Euler(0f, -47f, 0f));

            MakeStatic(Primitive(PrimitiveType.Cube, "Board", root.transform, Vector3.zero, Vector3.zero,
                new Vector3(1.6f, 1f, 0.05f), mats.Board, true));

            Vector3 front = new Vector3(0f, 0f, -0.04f);
            Color yellow = Hex(0xFFE14D);

            // Menu panel.
            GameObject menuPanel = Empty("MenuPanel", root.transform, front);
            Text(menuPanel.transform, "Title", new Vector3(0f, 0.25f, 0f), "FRUIT ARCHER", 2.4f, Color.white, font, mats);
            Text(menuPanel.transform, "Hint", new Vector3(0f, -0.02f, 0f), "Shoot the melon to start", 1.2f, Color.white, font, mats);
            TMP_Text menuBest = Text(menuPanel.transform, "Best", new Vector3(0f, -0.3f, 0f), "BEST 0", 1.4f, yellow, font, mats);

            // Playing panel.
            GameObject playingPanel = Empty("PlayingPanel", root.transform, front);
            Transform lives = Empty("Lives", playingPanel.transform, new Vector3(0f, 0.38f, 0f)).transform;
            GameObject[] lifeDots = new GameObject[5];
            for (int i = 0; i < lifeDots.Length; i++)
            {
                lifeDots[i] = Primitive(PrimitiveType.Sphere, $"Dot_{i + 1}", lives, new Vector3(-0.24f + 0.12f * i, 0f, 0f),
                    Vector3.zero, Vector3.one * 0.07f, mats.Red, false);
            }

            TMP_Text score = Text(playingPanel.transform, "Score", new Vector3(0f, 0.13f, 0f), "0", 3f, Color.white, font, mats);
            TMP_Text time = Text(playingPanel.transform, "Time", new Vector3(-0.4f, -0.25f, 0f), "60", 2f, Color.white, font, mats);
            TMP_Text combo = Text(playingPanel.transform, "Combo", new Vector3(0.4f, -0.25f, 0f), "COMBO x2", 1.6f, yellow, font, mats);

            // Game over panel.
            GameObject gameOverPanel = Empty("GameOverPanel", root.transform, front);
            Text(gameOverPanel.transform, "Title", new Vector3(0f, 0.3f, 0f), "GAME OVER", 2.4f, Color.white, font, mats);
            TMP_Text finalScore = Text(gameOverPanel.transform, "FinalScore", new Vector3(0f, 0.05f, 0f), "0", 3f, Color.white, font, mats);
            TMP_Text newBest = Text(gameOverPanel.transform, "NewBest", new Vector3(0f, -0.2f, 0f), "NEW BEST!", 1.8f, yellow, font, mats);
            TMP_Text gameOverBest = Text(gameOverPanel.transform, "Best", new Vector3(0f, -0.38f, 0f), "BEST 0", 1.2f, Color.white, font, mats);

            playingPanel.SetActive(false);
            gameOverPanel.SetActive(false);

            // FPS readout under the board (disable the object before recording if you don't want it in the video).
            TMP_Text fpsText = Text(root.transform, "FpsText", new Vector3(0f, -0.6f, -0.04f), "-- FPS", 1f, Color.white, font, mats);
            FpsCounter fpsCounter = fpsText.gameObject.AddComponent<FpsCounter>();
            Wire(fpsCounter, ("text", fpsText));

            GameHUD hud = root.AddComponent<GameHUD>();
            Wire(hud,
                ("gameManager", gameManager),
                ("cameraTransform", cameraTransform),
                ("menuPanel", menuPanel),
                ("playingPanel", playingPanel),
                ("gameOverPanel", gameOverPanel),
                ("menuBestText", menuBest),
                ("scoreText", score),
                ("timeText", time),
                ("comboText", combo),
                ("finalScoreText", finalScore),
                ("gameOverBestText", gameOverBest),
                ("newBestLabel", newBest.gameObject),
                ("popupPrefab", popupPrefab));
            WireArray(hud, "lifeDots", lifeDots);

            SetLayerRecursively(root, layers.Environment);
        }

        // =====================================================================
        // Building helpers
        // =====================================================================

        private static GameObject Empty(string name, Transform parent, Vector3 localPosition)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            return go;
        }

        private static GameObject Primitive(PrimitiveType type, string name, Transform parent, Vector3 localPosition,
            Vector3 localEuler, Vector3 localScale, Material material, bool keepCollider)
        {
            GameObject go = GameObject.CreatePrimitive(type);
            go.name = name;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = localPosition;
            go.transform.localRotation = Quaternion.Euler(localEuler);
            go.transform.localScale = localScale;
            go.GetComponent<Renderer>().sharedMaterial = material;

            if (!keepCollider)
            {
                Object.DestroyImmediate(go.GetComponent<Collider>());
            }

            return go;
        }

        private static TMP_Text Text(Transform parent, string name, Vector3 localPosition, string content, float size,
            Color color, TMP_FontAsset font, Mats mats)
        {
            GameObject go = Empty(name, parent, localPosition);
            TextMeshPro text = go.AddComponent<TextMeshPro>();
            SetupText(text, content, size, color, font, mats.TextOutline, new Vector2(1.55f, 0.3f));
            return text;
        }

        private static void SetupText(TextMeshPro text, string content, float size, Color color, TMP_FontAsset font,
            Material material, Vector2 rectSize)
        {
            text.font = font;
            text.fontSharedMaterial = material;
            text.text = content;
            text.fontSize = size;
            text.fontStyle = FontStyles.Bold;
            text.alignment = TextAlignmentOptions.Center;
            text.color = color;
            text.rectTransform.sizeDelta = rectSize;
        }

        private static AudioSource AddAudio(GameObject go, bool loop, float spatialBlend, float minDistance,
            float maxDistance, float volume)
        {
            AudioSource source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = loop;
            source.spatialBlend = spatialBlend;
            source.minDistance = minDistance;
            source.maxDistance = maxDistance;
            source.rolloffMode = AudioRolloffMode.Logarithmic;
            source.volume = volume;
            return source;
        }

        private static ParticleSystem CreateBurst(Transform parent, string name, Color colorA, Color colorB, int count,
            float speedMin, float speedMax, float sizeMin, float sizeMax, float gravity, Material material)
        {
            GameObject go = Empty(name, parent, Vector3.zero);
            ParticleSystem particles = go.AddComponent<ParticleSystem>();
            particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            ParticleSystem.MainModule main = particles.main;
            main.duration = 0.5f;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.4f, 0.7f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(speedMin, speedMax);
            main.startSize = new ParticleSystem.MinMaxCurve(sizeMin, sizeMax);
            main.startColor = new ParticleSystem.MinMaxGradient(colorA, colorB);
            main.gravityModifier = gravity;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.playOnAwake = false;
            main.maxParticles = count + 10;

            ParticleSystem.EmissionModule emission = particles.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

            ParticleSystem.ShapeModule shape = particles.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.05f;

            ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = particles.sizeOverLifetime;
            sizeOverLifetime.enabled = true;
            sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));

            ParticleSystemRenderer particleRenderer = go.GetComponent<ParticleSystemRenderer>();
            particleRenderer.sharedMaterial = material;
            particleRenderer.shadowCastingMode = ShadowCastingMode.Off;
            particleRenderer.receiveShadows = false;

            return particles;
        }

        private static Gradient FadeGradient(Color color, float startAlpha)
        {
            Gradient gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(startAlpha, 0f), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        private static T SavePrefab<T>(GameObject root, string path) where T : Component
        {
            GameObject asset = PrefabUtility.SaveAsPrefabAsset(root, path, out bool success);
            Object.DestroyImmediate(root);

            if (!success || asset == null)
            {
                throw new System.InvalidOperationException($"[Fruit Archer] Failed to save prefab at {path}.");
            }

            return asset.GetComponent<T>();
        }

        private static void SetLayerRecursively(GameObject go, int layer)
        {
            foreach (Transform child in go.GetComponentsInChildren<Transform>(true))
            {
                child.gameObject.layer = layer;
            }
        }

        private static void MakeStatic(GameObject go)
        {
            GameObjectUtility.SetStaticEditorFlags(go, StaticEditorFlags.BatchingStatic);
        }

        private static bool HierarchyNameContains(Transform transform, Transform stopAt, string token)
        {
            for (Transform current = transform; current != null && current != stopAt; current = current.parent)
            {
                if (current.name.Contains(token))
                {
                    return true;
                }
            }

            return false;
        }

        private static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path))
            {
                return;
            }

            string parent = Path.GetDirectoryName(path)?.Replace('\\', '/');
            if (!string.IsNullOrEmpty(parent))
            {
                EnsureFolder(parent);
            }

            AssetDatabase.CreateFolder(parent, Path.GetFileName(path));
        }

        // =====================================================================
        // Serialized field helpers (private [SerializeField] fields are set by name)
        // =====================================================================

        private static void Wire(Object target, params (string property, Object value)[] pairs)
        {
            SerializedObject serialized = new SerializedObject(target);
            foreach ((string property, Object value) in pairs)
            {
                SerializedProperty field = serialized.FindProperty(property);
                if (field == null)
                {
                    Debug.LogError($"[Fruit Archer] {target.GetType().Name} has no serialized field '{property}'.", target);
                    continue;
                }

                field.objectReferenceValue = value;
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void WireArray(Object target, string property, Object[] values)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty field = serialized.FindProperty(property);
            if (field == null || !field.isArray)
            {
                Debug.LogError($"[Fruit Archer] {target.GetType().Name} has no array field '{property}'.", target);
                return;
            }

            field.arraySize = values.Length;
            for (int i = 0; i < values.Length; i++)
            {
                field.GetArrayElementAtIndex(i).objectReferenceValue = values[i];
            }

            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetInt(Object target, string property, int value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty field = serialized.FindProperty(property);
            if (field == null)
            {
                Debug.LogError($"[Fruit Archer] {target.GetType().Name} has no serialized field '{property}'.", target);
                return;
            }

            field.intValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetFloat(Object target, string property, float value)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty field = serialized.FindProperty(property);
            if (field == null)
            {
                Debug.LogError($"[Fruit Archer] {target.GetType().Name} has no serialized field '{property}'.", target);
                return;
            }

            field.floatValue = value;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        private static void SetEnum(Object target, string property, int index)
        {
            SerializedObject serialized = new SerializedObject(target);
            SerializedProperty field = serialized.FindProperty(property);
            if (field == null)
            {
                Debug.LogError($"[Fruit Archer] {target.GetType().Name} has no serialized field '{property}'.", target);
                return;
            }

            field.enumValueIndex = index;
            serialized.ApplyModifiedPropertiesWithoutUndo();
        }

        // =====================================================================
        // Misc
        // =====================================================================

        private static Color Hex(int rgb)
        {
            return new Color(((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);
        }

        private static void ShowProgress(string step, float amount)
        {
            EditorUtility.DisplayProgressBar("Fruit Archer: building prototype", step, amount);
        }

        private static void Fail(string message)
        {
            EditorUtility.ClearProgressBar();
            if (interactiveBuild)
            {
                EditorUtility.DisplayDialog("Fruit Archer", message, "OK");
            }

            Debug.LogError($"[Fruit Archer] {message}");
        }
    }
}
