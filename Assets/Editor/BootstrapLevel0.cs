using System.Collections.Generic;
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
    /// При открытии проекта гарантирует URP-ассет, сцену Level 0, настройки импорта
    /// текстур (Repeat/Trilinear; NormalGL — как Normal Map) и шейдер URP Lit
    /// в Always Included (материалы создаются в рантайме через Shader.Find —
    /// без этого билдер мог бы вырезать шейдер из плеера).
    /// Сама сцена намеренно пустая: весь рантайм собирает Level0Bootstrap в Play.
    /// </summary>
    [InitializeOnLoad]
    public static class BootstrapLevel0
    {
        private const string ScenePath = "Assets/Scenes/Level0.unity";
        private const string UrpAssetPath = "Assets/Settings/URPAsset.asset";
        private const string TexturesFolder = "Assets/Resources/Textures";

        static BootstrapLevel0()
        {
            EditorApplication.delayCall += () => EnsureScene(false);
        }

        [MenuItem("BAKroom/Создать/Сцена Level 0")]
        public static void CreateSceneMenu()
        {
            EnsureScene(true);
        }

        [MenuItem("BAKroom/Настроить текстуры Level 0")]
        public static void ConfigureTexturesMenu()
        {
            ConfigureTextureImports();
        }

        private static void EnsureScene(bool force)
        {
            EnsureUrpAsset();
            EnsureLitShaderIncluded();
            ConfigureTextureImports();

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

        private static void EnsureLitShaderIncluded()
        {
            // В Unity 6.7 у GraphicsSettings нет публичного свойства alwaysIncludedShaders —
            // список Always Included Shaders правится только через SerializedObject
            // на ProjectSettings/GraphicsSettings.asset (свойство m_AlwaysIncludedShaders).
            // Материалы создаются в рантайме через Shader.Find, поэтому без этого
            // билдер может вырезать URP Lit из плеера.
            try
            {
                Shader lit = Shader.Find("Universal Render Pipeline/Lit");
                if (lit == null) return;

                const string graphicsSettingsPath = "ProjectSettings/GraphicsSettings.asset";
                Object[] all = AssetDatabase.LoadAllAssetsAtPath(graphicsSettingsPath);
                if (all == null || all.Length == 0)
                {
                    Debug.LogWarning("[BAKroom] GraphicsSettings.asset не найден через AssetDatabase — пропускаю Always Included.");
                    return;
                }

                var serialized = new SerializedObject(all[0]);
                SerializedProperty shadersProp = serialized.FindProperty("m_AlwaysIncludedShaders");
                if (shadersProp == null)
                {
                    Debug.LogWarning("[BAKroom] В GraphicsSettings.asset нет m_AlwaysIncludedShaders — пропускаю.");
                    return;
                }

                for (int i = 0; i < shadersProp.arraySize; i++)
                {
                    if (shadersProp.GetArrayElementAtIndex(i).objectReferenceValue == lit)
                        return; // уже включён
                }

                shadersProp.InsertArrayElementAtIndex(shadersProp.arraySize);
                shadersProp.GetArrayElementAtIndex(shadersProp.arraySize - 1).objectReferenceValue = lit;
                serialized.ApplyModifiedProperties();
                Debug.Log("[BAKroom] URP Lit добавлен в Always Included Shaders.");
            }
            catch (System.Exception ex)
            {
                // Редактор-скрипт не должен ронять открытие проекта ни при каких обстоятельствах.
                Debug.LogWarning("[BAKroom] EnsureLitShaderIncluded пропущен: " + ex.Message);
            }
        }

        /// <summary>
        /// Текстуры ambientCG приходят как Color + NormalGL JPG. Цвет — sRGB Default,
        /// нормали — Normal Map, обе группы: Wrap=Repeat (бесшовный тайлинг по миру),
        /// Trilinear, анизотропия 8 (дальше её режет графический пресет в рантайме).
        /// </summary>
        private static void ConfigureTextureImports()
        {
            if (!AssetDatabase.IsValidFolder(TexturesFolder)) return;

            string[] guids = AssetDatabase.FindAssets("t:Texture2D", new[] { TexturesFolder });
            bool anyChanged = false;
            for (int i = 0; i < guids.Length; i++)
            {
                string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                var importer = AssetImporter.GetAtPath(path) as TextureImporter;
                if (importer == null) continue;

                bool isNormal = path.Contains("NormalGL") || path.Contains("NormalDX");
                TextureImporterType wantedType = isNormal ? TextureImporterType.NormalMap : TextureImporterType.Default;
                bool changed = false;

                if (importer.textureType != wantedType) { importer.textureType = wantedType; changed = true; }
                if (importer.wrapMode != TextureWrapMode.Repeat) { importer.wrapMode = TextureWrapMode.Repeat; changed = true; }
                if (importer.filterMode != FilterMode.Trilinear) { importer.filterMode = FilterMode.Trilinear; changed = true; }
                if (importer.sRGBTexture != !isNormal) { importer.sRGBTexture = !isNormal; changed = true; }
                if (importer.anisoLevel != 8) { importer.anisoLevel = 8; changed = true; }
                // Без этого Unity по умолчанию урезает импорт до 2048 — будущие 4K-текстуры
                // (Tools/download_cc0_textures.py) молча даунскейлились бы.
                if (importer.maxTextureSize != 8192) { importer.maxTextureSize = 8192; changed = true; }
                if (importer.textureCompression != TextureImporterCompression.Compressed)
                {
                    importer.textureCompression = TextureImporterCompression.Compressed;
                    changed = true;
                }

                if (changed)
                {
                    anyChanged = true;
                    importer.SaveAndReimport();
                }
            }
            if (anyChanged) Debug.Log("[BAKroom] Импорт текстур Level 0 настроен (Repeat/Trilinear/Normal Map).");
        }
    }
}
