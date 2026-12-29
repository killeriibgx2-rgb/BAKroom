using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using BAKroom.Core;

namespace BAKroom.Editor
{
    /// <summary>
    /// При открытии проекта гарантирует URP-ассет и сцену Level 0.
    /// Сама сцена намеренно пустая: весь рантайм собирает Level0Bootstrap в Play.
    /// </summary>
    [InitializeOnLoad]
    public static class BootstrapLevel0
    {
        private const string ScenePath = "Assets/Scenes/Level0.unity";
        private const string UrpAssetPath = "Assets/Settings/URPAsset.asset";

        static BootstrapLevel0()
        {
            EditorApplication.delayCall += () => EnsureScene(false);
        }

        [MenuItem("BAKroom/Создать/Сцена Level 0")]
        public static void CreateSceneMenu()
        {
            EnsureScene(true);
        }

        private static void EnsureScene(bool force)
        {
            EnsureUrpAsset();

            if (!force && File.Exists(ScenePath))
            {
                if (string.IsNullOrEmpty(SceneManager.GetActiveScene().path))
                {
                    EditorSceneManager.OpenScene(ScenePath, OpenSceneMode.Single);
                }
                return;
            }

            if (!Directory.Exists("Assets/Scenes")) Directory.CreateDirectory("Assets/Scenes");

            var scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var go = new GameObject("Level0Bootstrap");
            go.AddComponent<Level0Bootstrap>();
            scene.name = "Level0";
            EditorSceneManager.SaveScene(scene, ScenePath);
            SceneManager.SetActiveScene(scene);
            Debug.Log("[BAKroom] Сцена Level 0 создана: " + ScenePath);
        }

        private static void EnsureUrpAsset()
        {
            if (GraphicsSettings.defaultRenderPipeline is UniversalRenderPipelineAsset) return;

            UniversalRenderPipelineAsset asset = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
            if (asset == null)
            {
                if (!AssetDatabase.IsValidFolder("Assets/Settings"))
                {
                    AssetDatabase.CreateFolder("Assets", "Settings");
                }

                // Рендерер должен быть настоящим ассетом на диске (Assets/UniversalRenderer.asset),
                // иначе после перезапуска Unity теряет Default Renderer у этого URP-ассета.
                UniversalRendererData existingRenderer =
                    AssetDatabase.LoadAssetAtPath<UniversalRendererData>("Assets/UniversalRenderer.asset");
                asset = existingRenderer != null
                    ? UniversalRenderPipelineAsset.Create(existingRenderer)
                    : UniversalRenderPipelineAsset.Create();
                if (existingRenderer == null) asset.LoadBuiltinRendererData();

                asset.name = "URPAsset";
                asset.supportsHDR = true;
                asset.renderScale = 1f;
                asset.shadowDistance = 70f;
                AssetDatabase.CreateAsset(asset, UrpAssetPath);
                AssetDatabase.SaveAssets();
            }

            GraphicsSettings.defaultRenderPipeline = asset;
        }
    }
}
