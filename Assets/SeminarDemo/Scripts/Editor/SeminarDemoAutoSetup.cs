using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.Rendering;
using UnityEngine.UI;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif

namespace SeminarDemo.Optimization.EditorTools
{
    /// <summary>
    /// Công cụ tự động khởi tạo trọn bộ Scene, Mesh, Shared Materials, Prefabs và UI
    /// cho bài thực hành Live Demo Seminar Tối Ưu Game 3D trên Unity 6 (URP).
    /// </summary>
    [InitializeOnLoad]
    public static class SeminarDemoAutoSetup
    {
        private const string DemoRootFolder = "Assets/SeminarDemo";
        private const string GeneratedMeshesFolder = DemoRootFolder + "/Meshes";
        private const string GeneratedMaterialsFolder = DemoRootFolder + "/Materials";
        private const string GeneratedPrefabsFolder = DemoRootFolder + "/Prefabs";
        private const string DemoScenePath = "Assets/Scenes/SeminarOptimizationDemo.unity";
        private const string DoTweenDefine = "SEMINAR_DOTWEEN_READY";

        static SeminarDemoAutoSetup()
        {
            EditorApplication.delayCall += EnsureInitializedOnEditorLoad;
        }

        private static void EnsureInitializedOnEditorLoad()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
            {
                return;
            }

            SyncDoTweenScriptingDefineIfPresent();

            if (!File.Exists(DemoScenePath))
            {
                BuildCompleteDemoScene();
            }
        }

        [MenuItem("Seminar Demo/1. Build Complete Optimization Demo Scene", priority = 10)]
        public static string BuildCompleteDemoScene()
        {
            EnsureFoldersExist();

            // 1. Khởi tạo 2 Mesh đối chứng: Mesh nặng không LOD (~2.048 tam giác) vs Mesh tối ưu (~128 tam giác)
            Mesh heavyMesh = CreateOrLoadUvSphereMesh(
                GeneratedMeshesFolder + "/Mesh_HeavyGem_2048Tris.asset",
                longitudeSegments: 32,
                latitudeSegments: 32,
                radius: 0.36f);

            Mesh cleanMesh = CreateOrLoadUvSphereMesh(
                GeneratedMeshesFolder + "/Mesh_CleanGem_128Tris.asset",
                longitudeSegments: 8,
                latitudeSegments: 8,
                radius: 0.36f);

            // 2. Khởi tạo Material sàn đấu trường & 4 Shared Materials chuẩn URP SRP Batcher + GPU Instancing
            Material arenaFloorMat = CreateOrLoadUrpMaterial(
                GeneratedMaterialsFolder + "/Mat_ArenaFloor.mat",
                new Color(0.11f, 0.14f, 0.20f, 1f),
                smoothness: 0.35f,
                enableInstancing: true);

            Material arenaWallMat = CreateOrLoadUrpMaterial(
                GeneratedMaterialsFolder + "/Mat_ArenaWall.mat",
                new Color(0.17f, 0.22f, 0.31f, 1f),
                smoothness: 0.45f,
                enableInstancing: true);

            Material[] propSharedMaterials =
            {
                CreateOrLoadUrpMaterial(GeneratedMaterialsFolder + "/Mat_Prop_Coral.mat", new Color(0.96f, 0.32f, 0.36f, 1f), 0.72f, true),
                CreateOrLoadUrpMaterial(GeneratedMaterialsFolder + "/Mat_Prop_Amber.mat", new Color(0.98f, 0.72f, 0.18f, 1f), 0.72f, true),
                CreateOrLoadUrpMaterial(GeneratedMaterialsFolder + "/Mat_Prop_Emerald.mat", new Color(0.14f, 0.82f, 0.54f, 1f), 0.72f, true),
                CreateOrLoadUrpMaterial(GeneratedMaterialsFolder + "/Mat_Prop_Azure.mat", new Color(0.22f, 0.58f, 0.98f, 1f), 0.72f, true)
            };

            // 3. Khởi tạo 2 Prefab đối chứng: NaiveProp (MeshCollider Convex) vs OptimizedProp (SphereCollider)
            NaiveProp3D naivePrefab = CreateOrUpdateNaivePrefab(
                GeneratedPrefabsFolder + "/Prefab_NaiveProp3D.prefab",
                heavyMesh,
                propSharedMaterials[0]);

            OptimizedProp3D optimizedPrefab = CreateOrUpdateOptimizedPrefab(
                GeneratedPrefabsFolder + "/Prefab_OptimizedProp3D.prefab",
                cleanMesh,
                propSharedMaterials[2]);

            // 4. Dựng mới hoàn toàn Scene SeminarOptimizationDemo.unity
            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

            BuildCameraAndLighting();
            BuildArenaTrayGeometry(arenaFloorMat, arenaWallMat);
            OptimizationHudView hudView = BuildHudCanvasAndEventSystem();

            GameObject managerGo = new GameObject("SeminarArenaBenchmarkManager");
            SeminarArenaBenchmarkController controller = managerGo.AddComponent<SeminarArenaBenchmarkController>();
            controller.WireSceneReferences(
                naivePrefab,
                optimizedPrefab,
                heavyMesh,
                cleanMesh,
                propSharedMaterials,
                hudView);

            EditorSceneManager.MarkSceneDirty(scene);
            EditorSceneManager.SaveScene(scene, DemoScenePath);
            RegisterSceneInBuildSettings(DemoScenePath);
            AssetDatabase.SaveAssets();

            return DemoScenePath;
        }

        [MenuItem("Seminar Demo/2. Import DOTween From Local Asset Store Cache", priority = 25)]
        public static void ImportDoTweenFromLocalCache()
        {
            string appData = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
            string cacheRoot = Path.Combine(appData, "Unity", "Asset Store-5.x");
            if (!Directory.Exists(cacheRoot))
            {
                Debug.LogWarning("[SeminarDemo] Không tìm thấy thư mục bộ nhớ đệm Asset Store cục bộ.");
                return;
            }

            string[] matches = Directory.GetFiles(cacheRoot, "*DOTween*.unitypackage", SearchOption.AllDirectories);
            if (matches.Length == 0)
            {
                Debug.LogWarning("[SeminarDemo] Chưa tải gói DOTween trong Asset Store cache.");
                return;
            }

            UnityEditor.AssetPackage.Package.Import(matches[0], interactive: false);
            AssetDatabase.Refresh();
            SyncDoTweenScriptingDefineIfPresent();
        }

        private static void SyncDoTweenScriptingDefineIfPresent()
        {
            bool hasDoTweenAssembly = false;
            foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
            {
                string asmName = assembly.GetName().Name;
                if (string.Equals(asmName, "DOTween", StringComparison.OrdinalIgnoreCase))
                {
                    hasDoTweenAssembly = true;
                    break;
                }
            }

            NamedBuildTarget buildTarget = NamedBuildTarget.FromBuildTargetGroup(EditorUserBuildSettings.selectedBuildTargetGroup);
            PlayerSettings.GetScriptingDefineSymbols(buildTarget, out string[] defines);
            List<string> defineList = new List<string>(defines);
            bool alreadyDefined = defineList.Contains(DoTweenDefine);

            if (hasDoTweenAssembly && !alreadyDefined)
            {
                defineList.Add(DoTweenDefine);
                PlayerSettings.SetScriptingDefineSymbols(buildTarget, defineList.ToArray());
            }
            else if (!hasDoTweenAssembly && alreadyDefined)
            {
                defineList.Remove(DoTweenDefine);
                PlayerSettings.SetScriptingDefineSymbols(buildTarget, defineList.ToArray());
            }
        }

        private static void EnsureFoldersExist()
        {
            CreateFolderIfMissing("Assets", "SeminarDemo");
            CreateFolderIfMissing(DemoRootFolder, "Meshes");
            CreateFolderIfMissing(DemoRootFolder, "Materials");
            CreateFolderIfMissing(DemoRootFolder, "Prefabs");
            CreateFolderIfMissing("Assets", "Scenes");
        }

        private static void CreateFolderIfMissing(string parent, string folderName)
        {
            string full = parent + "/" + folderName;
            if (!AssetDatabase.IsValidFolder(full))
            {
                AssetDatabase.CreateFolder(parent, folderName);
            }
        }

        private static Mesh CreateOrLoadUvSphereMesh(string assetPath, int longitudeSegments, int latitudeSegments, float radius)
        {
            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                return existing;
            }

            Mesh mesh = new Mesh
            {
                name = Path.GetFileNameWithoutExtension(assetPath)
            };

            List<Vector3> vertices = new List<Vector3>();
            List<Vector3> normals = new List<Vector3>();
            List<Vector2> uvs = new List<Vector2>();
            List<int> triangles = new List<int>();

            for (int lat = 0; lat <= latitudeSegments; lat++)
            {
                float theta = lat * Mathf.PI / latitudeSegments;
                float sinTheta = Mathf.Sin(theta);
                float cosTheta = Mathf.Cos(theta);

                for (int lon = 0; lon <= longitudeSegments; lon++)
                {
                    float phi = lon * 2f * Mathf.PI / longitudeSegments;
                    float sinPhi = Mathf.Sin(phi);
                    float cosPhi = Mathf.Cos(phi);

                    // Tạo hình khối viên ngọc đa diện nhẹ ở xích đạo để thấy rõ phản xạ ánh sáng 3D
                    Vector3 normal = new Vector3(cosPhi * sinTheta, cosTheta * 0.92f, sinPhi * sinTheta).normalized;
                    vertices.Add(normal * radius);
                    normals.Add(normal);
                    uvs.Add(new Vector2((float)lon / longitudeSegments, 1f - (float)lat / latitudeSegments));
                }
            }

            for (int lat = 0; lat < latitudeSegments; lat++)
            {
                for (int lon = 0; lon < longitudeSegments; lon++)
                {
                    int first = lat * (longitudeSegments + 1) + lon;
                    int second = first + longitudeSegments + 1;

                    triangles.Add(first);
                    triangles.Add(first + 1);
                    triangles.Add(second);

                    triangles.Add(second);
                    triangles.Add(first + 1);
                    triangles.Add(second + 1);
                }
            }

            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetUVs(0, uvs);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            // Tắt Read/Write khi đẩy lên GPU bằng uploadMeshData(false) lúc runtime, giữ asset sạch trong Editor
            AssetDatabase.CreateAsset(mesh, assetPath);
            return mesh;
        }

        private static Material CreateOrLoadUrpMaterial(string assetPath, Color baseColor, float smoothness, bool enableInstancing)
        {
            Material mat = AssetDatabase.LoadAssetAtPath<Material>(assetPath);
            Shader shader = Shader.Find("Universal Render Pipeline/Simple Lit");
            if (shader == null)
            {
                shader = Shader.Find("Universal Render Pipeline/Lit");
            }

            if (mat == null)
            {
                mat = new Material(shader);
                AssetDatabase.CreateAsset(mat, assetPath);
            }
            else if (shader != null)
            {
                mat.shader = shader;
            }

            mat.SetColor("_BaseColor", baseColor);
            mat.SetFloat("_Smoothness", smoothness);
            mat.enableInstancing = enableInstancing;
            EditorUtility.SetDirty(mat);
            return mat;
        }

        private static NaiveProp3D CreateOrUpdateNaivePrefab(string prefabPath, Mesh heavyMesh, Material defaultMat)
        {
            GameObject tempGo = new GameObject("NaiveProp3D");
            MeshFilter mf = tempGo.AddComponent<MeshFilter>();
            mf.sharedMesh = heavyMesh;

            MeshRenderer mr = tempGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = defaultMat;
            mr.shadowCastingMode = ShadowCastingMode.On;

            Rigidbody rb = tempGo.AddComponent<Rigidbody>();
            rb.mass = 1.35f;
            rb.linearDamping = 0.35f;
            rb.angularDamping = 0.45f;

            // [CỐ TÌNH GẮN MESH COLLIDER PHỨC TẠP ĐỂ ĐỐI CHỨNG TRÊN PROFILER]:
            MeshCollider mc = tempGo.AddComponent<MeshCollider>();
            mc.sharedMesh = heavyMesh;
            mc.convex = true;

            tempGo.AddComponent<NaiveProp3D>();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempGo, prefabPath);
            UnityEngine.Object.DestroyImmediate(tempGo);
            return savedPrefab.GetComponent<NaiveProp3D>();
        }

        private static OptimizedProp3D CreateOrUpdateOptimizedPrefab(string prefabPath, Mesh cleanMesh, Material sharedMat)
        {
            GameObject tempGo = new GameObject("OptimizedProp3D");
            MeshFilter mf = tempGo.AddComponent<MeshFilter>();
            mf.sharedMesh = cleanMesh;

            MeshRenderer mr = tempGo.AddComponent<MeshRenderer>();
            mr.sharedMaterial = sharedMat;
            mr.shadowCastingMode = ShadowCastingMode.Off;

            Rigidbody rb = tempGo.AddComponent<Rigidbody>();
            rb.mass = 1.35f;
            rb.linearDamping = 0.35f;
            rb.angularDamping = 0.45f;

            SphereCollider sc = tempGo.AddComponent<SphereCollider>();
            sc.radius = 0.35f;

            tempGo.AddComponent<OptimizedProp3D>();

            GameObject savedPrefab = PrefabUtility.SaveAsPrefabAsset(tempGo, prefabPath);
            UnityEngine.Object.DestroyImmediate(tempGo);
            return savedPrefab.GetComponent<OptimizedProp3D>();
        }

        private static void BuildCameraAndLighting()
        {
            GameObject camGo = new GameObject("Main Camera");
            camGo.tag = "MainCamera";
            Camera cam = camGo.AddComponent<Camera>();
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.06f, 0.08f, 0.13f, 1f);
            cam.fieldOfView = 48f;
            cam.nearClipPlane = 0.3f;
            cam.farClipPlane = 65f;
            camGo.transform.position = new Vector3(0f, 14.5f, -15.5f);
            camGo.transform.rotation = Quaternion.Euler(44f, 0f, 0f);
            camGo.AddComponent<AudioListener>();

            // Thêm UniversalAdditionalCameraData nếu có trong assembly URP
            Type urpCamDataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalCameraData, Unity.RenderPipelines.Universal.Runtime");
            if (urpCamDataType != null && camGo.GetComponent(urpCamDataType) == null)
            {
                camGo.AddComponent(urpCamDataType);
            }

            GameObject lightGo = new GameObject("Directional Light");
            Light dirLight = lightGo.AddComponent<Light>();
            dirLight.type = LightType.Directional;
            dirLight.color = new Color(1f, 0.97f, 0.91f, 1f);
            dirLight.intensity = 1.35f;
            dirLight.shadows = LightShadows.Soft;
            lightGo.transform.rotation = Quaternion.Euler(52f, -35f, 0f);

            Type urpLightDataType = Type.GetType("UnityEngine.Rendering.Universal.UniversalAdditionalLightData, Unity.RenderPipelines.Universal.Runtime");
            if (urpLightDataType != null && lightGo.GetComponent(urpLightDataType) == null)
            {
                lightGo.AddComponent(urpLightDataType);
            }
        }

        private static void BuildArenaTrayGeometry(Material floorMat, Material wallMat)
        {
            GameObject arenaRoot = new GameObject("ArenaEnvironment_Static");
            arenaRoot.isStatic = true;

            CreateBoxBlock("ArenaFloor", arenaRoot.transform, new Vector3(0f, -0.5f, 0f), new Vector3(18f, 1f, 18f), floorMat);
            CreateBoxBlock("Wall_North", arenaRoot.transform, new Vector3(0f, 1.0f, 9.25f), new Vector3(19f, 2.2f, 0.5f), wallMat);
            CreateBoxBlock("Wall_South", arenaRoot.transform, new Vector3(0f, 1.0f, -9.25f), new Vector3(19f, 2.2f, 0.5f), wallMat);
            CreateBoxBlock("Wall_East", arenaRoot.transform, new Vector3(9.25f, 1.0f, 0f), new Vector3(0.5f, 2.2f, 18f), wallMat);
            CreateBoxBlock("Wall_West", arenaRoot.transform, new Vector3(-9.25f, 1.0f, 0f), new Vector3(0.5f, 2.2f, 18f), wallMat);

            // Gờ vát giữa sân giúp các viên ngọc nảy tản đều đẹp mắt
            GameObject bumper = CreateBoxBlock("CenterBumper", arenaRoot.transform, new Vector3(0f, 0.3f, 0f), new Vector3(2.4f, 0.7f, 2.4f), wallMat);
            bumper.transform.rotation = Quaternion.Euler(0f, 45f, 0f);
        }

        private static GameObject CreateBoxBlock(string blockName, Transform parent, Vector3 pos, Vector3 scale, Material mat)
        {
            GameObject go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = blockName;
            go.isStatic = true;
            go.transform.SetParent(parent, false);
            go.transform.localPosition = pos;
            go.transform.localScale = scale;

            MeshRenderer mr = go.GetComponent<MeshRenderer>();
            mr.sharedMaterial = mat;
            return go;
        }

        private static OptimizationHudView BuildHudCanvasAndEventSystem()
        {
            GameObject eventSystemGo = new GameObject("EventSystem");
            eventSystemGo.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            eventSystemGo.AddComponent<InputSystemUIInputModule>();
#else
            eventSystemGo.AddComponent<StandaloneInputModule>();
#endif

            GameObject canvasGo = new GameObject("SeminarHudCanvas");
            Canvas canvas = canvasGo.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            CanvasScaler scaler = canvasGo.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            scaler.matchWidthOrHeight = 0.5f;
            canvasGo.AddComponent<GraphicRaycaster>();

            Font uiFont = Font.CreateDynamicFontFromOSFont("Segoe UI", 22);
            if (uiFont == null)
            {
                uiFont = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            }

            // Thẻ thông số HUD góc trên trái
            GameObject cardGo = new GameObject("HudCardPanel");
            cardGo.transform.SetParent(canvasGo.transform, false);
            RectTransform cardRect = cardGo.AddComponent<RectTransform>();
            cardRect.anchorMin = new Vector2(0f, 1f);
            cardRect.anchorMax = new Vector2(0f, 1f);
            cardRect.pivot = new Vector2(0f, 1f);
            cardRect.anchoredPosition = new Vector2(28f, -24f);
            cardRect.sizeDelta = new Vector2(880f, 175f);

            Image cardBg = cardGo.AddComponent<Image>();
            cardBg.color = new Color(0.05f, 0.08f, 0.14f, 0.88f);

            GameObject statsTextGo = new GameObject("StatsText");
            statsTextGo.transform.SetParent(cardGo.transform, false);
            RectTransform textRect = statsTextGo.AddComponent<RectTransform>();
            textRect.anchorMin = Vector2.zero;
            textRect.anchorMax = Vector2.one;
            textRect.offsetMin = new Vector2(22f, 14f);
            textRect.offsetMax = new Vector2(-22f, -14f);

            Text statsText = statsTextGo.AddComponent<Text>();
            statsText.font = uiFont;
            statsText.fontSize = 18;
            statsText.lineSpacing = 1.25f;
            statsText.supportRichText = true;
            statsText.color = new Color(0.95f, 0.97f, 1f, 1f);
            statsText.alignment = TextAnchor.MiddleLeft;

            // Thanh 3 nút chuyển đổi trực tiếp bên dưới thẻ HUD
            GameObject buttonBarGo = new GameObject("ModeButtonsBar");
            buttonBarGo.transform.SetParent(canvasGo.transform, false);
            RectTransform barRect = buttonBarGo.AddComponent<RectTransform>();
            barRect.anchorMin = new Vector2(0f, 1f);
            barRect.anchorMax = new Vector2(0f, 1f);
            barRect.pivot = new Vector2(0f, 1f);
            barRect.anchoredPosition = new Vector2(28f, -210f);
            barRect.sizeDelta = new Vector2(880f, 54f);

            HorizontalLayoutGroup layout = buttonBarGo.AddComponent<HorizontalLayoutGroup>();
            layout.spacing = 12f;
            layout.childControlWidth = true;
            layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = true;

            (Button btn1, Image bg1) = CreateModeButton(buttonBarGo.transform, uiFont, "[Phím 1] Chưa Tối Ưu");
            (Button btn2, Image bg2) = CreateModeButton(buttonBarGo.transform, uiFont, "[Phím 2] Object Pool + 0 GC");
            (Button btn3, Image bg3) = CreateModeButton(buttonBarGo.transform, uiFont, "[Phím 3] Chuẩn Tối Ưu URP");

            OptimizationHudView hudView = canvasGo.AddComponent<OptimizationHudView>();
            hudView.WireReferences(statsText, cardRect, btn1, btn2, btn3, bg1, bg2, bg3);
            return hudView;
        }

        private static (Button, Image) CreateModeButton(Transform parent, Font font, string label)
        {
            GameObject btnGo = new GameObject("Btn_" + label);
            btnGo.transform.SetParent(parent, false);
            Image bg = btnGo.AddComponent<Image>();
            bg.color = new Color(0.16f, 0.20f, 0.28f, 0.9f);

            Button btn = btnGo.AddComponent<Button>();
            btn.targetGraphic = bg;

            GameObject lblGo = new GameObject("Label");
            lblGo.transform.SetParent(btnGo.transform, false);
            RectTransform rect = lblGo.AddComponent<RectTransform>();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.offsetMin = Vector2.zero;
            rect.offsetMax = Vector2.zero;

            Text txt = lblGo.AddComponent<Text>();
            txt.font = font;
            txt.fontSize = 16;
            txt.fontStyle = FontStyle.Bold;
            txt.color = Color.white;
            txt.alignment = TextAnchor.MiddleCenter;
            txt.text = label;

            return (btn, bg);
        }

        private static void RegisterSceneInBuildSettings(string scenePath)
        {
            List<EditorBuildSettingsScene> scenes = new List<EditorBuildSettingsScene>(EditorBuildSettings.scenes);
            bool found = false;
            for (int i = 0; i < scenes.Count; i++)
            {
                if (scenes[i].path == scenePath)
                {
                    scenes[i].enabled = true;
                    found = true;
                    break;
                }
            }

            if (!found)
            {
                scenes.Insert(0, new EditorBuildSettingsScene(scenePath, true));
            }

            EditorBuildSettings.scenes = scenes.ToArray();
        }
    }
}
