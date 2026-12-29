using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Rendering;
using BAKroom;
using BAKroom.Player;
using BAKroom.Level;
using BAKroom.Entity;
using BAKroom.Audio;
using BAKroom.UI;

namespace BAKroom.Editor
{
    /// <summary>
    /// Bootstrap: при открытии проекта в Unity создаёт сцену "Level0" с полной
    /// связкой Level 0 (игрок-визор, генератор, сущность, звук, HUD, F1-панель, меню).
    /// Если сцена существует — ничего не трогает.
    /// </summary>
    [InitializeOnLoad]
    public static class BootstrapLevel0
    {
        private const string SceneName = "Level0";

        static BootstrapLevel0()
        {
            EditorApplication.delayCall += EnsureScene;
        }

        [MenuItem("BAKroom/Создать/Сцена Level 0")]
        public static void CreateSceneMenu() => EnsureScene(true);

        private static void EnsureScene(bool force = false)
        {
            EnsureURPAsset();

            if (!force && SceneManager.GetSceneByName(SceneName).isLoaded) return;

            var scene = SceneManager.NewScene(NewSceneCreationMode.Empty, SceneInitializationMode.DontNotify);
            scene.name = SceneName;
            BuildScene(scene);
            EditorSceneManager.SaveScene(scene);
            SceneManager.SetActiveScene(scene);
            Debug.Log("[BAKroom] Сцена Level 0 создана. Нажмите Play.");
        }

        /// <summary>Создаёт URP Render Pipeline Asset и назначает его, иначе шейдеры URP не работают.</summary>
        private static void EnsureURPAsset()
        {
            if (GraphicsSettings.renderPipelineAsset is UniversalRenderPipelineAsset) return;

            var asset = ScriptableObject.CreateInstance<UniversalRenderPipelineAsset>();
            asset.shadowDistance = 50f;
            asset.supportsHDR = true;
            asset.name = "URPAsset";

            if (AssetDatabase.IsValidFolder("Assets/Settings"))
                AssetDatabase.CreateAsset(asset, "Assets/Settings/URPAsset.asset");
            else
            {
                AssetDatabase.CreateFolder("Assets", "Settings");
                AssetDatabase.CreateAsset(asset, "Assets/Settings/URPAsset.asset");
            }
            AssetDatabase.SaveAssets();
            GraphicsSettings.renderPipelineAsset = asset;
        }

        private static void BuildScene(Scene scene)
        {
            // ----- Игрок: bodycam-визор (голова + руки с отставанием) -----
            var playerGo = new GameObject("Player");
            playerGo.AddComponent<CharacterController>().height = 1.8f;
            playerGo.AddComponent<PlayerController>();

            var head = new GameObject("Head");
            head.transform.SetParent(playerGo.transform);
            head.transform.localPosition = new Vector3(0f, 0.9f, 0.1f);
            head.AddComponent<Camera>().fieldOfView = 75f;
            head.AddComponent<AudioListener>();

            var armsPivot = new GameObject("ArmsPivot");
            armsPivot.transform.SetParent(playerGo.transform);
            armsPivot.transform.localPosition = new Vector3(0f, 0.85f, 0.25f);

            // Простые руки-трубки для bodycam-эффекта
            var armMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.25f, 0.22f, 0.18f) };
            for (int i = 0; i < 2; i++)
            {
                var arm = GameObject.CreatePrimitive(PrimitiveType.Capsule);
                arm.name = "Arm";
                arm.transform.SetParent(armsPivot.transform);
                arm.transform.localPosition = new Vector3(i == 0 ? -0.28f : 0.28f, -0.35f, 0.1f);
                arm.transform.localRotation = Quaternion.Euler(0f, 0f, i == 0 ? 25f : -25f);
                arm.transform.localScale = new Vector3(0.1f, 0.45f, 0.1f);
                arm.GetComponent<Renderer>().material = armMat;
                arm.GetComponent<Collider>().enabled = false;
            }

            var pCtrl = playerGo.GetComponent<PlayerController>();
            pCtrl.Head = head.transform;
            pCtrl.ArmsPivot = armsPivot.transform;

            // Фонарик на голове — смотрит туда же, куда голова
            var flashGo = new GameObject("Flashlight");
            flashGo.transform.SetParent(head.transform);
            flashGo.transform.localPosition = new Vector3(0f, 0.12f, 0.3f);
            var flashlight = flashGo.AddComponent<Flashlight>();
            pCtrl.Flashlight = flashlight;

            // ----- Level 0 -----
            var levelGo = new GameObject("Level0");
            levelGo.AddComponent<LevelGenerator>();

            // ----- Сущность (одна, по канону) -----
            var entityGo = new GameObject("Entity");
            entityGo.AddComponent<CharacterController>().height = 1.7f;
            var entity = entityGo.AddComponent<Entity>();
            entityGo.transform.position = new Vector3(36f, 0f, 36f); // подальше от старта игрока
            var body = GameObject.CreatePrimitive(PrimitiveType.Capsule);
            body.name = "Body";
            body.transform.SetParent(entityGo.transform);
            body.transform.localPosition = new Vector3(0f, 0.85f, 0f);
            body.transform.localScale = new Vector3(0.45f, 0.85f, 0.45f);
            var bodyMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.06f, 0.06f, 0.07f) };
            bodyMat.SetFloat("_Metallic", 0f);
            bodyMat.SetFloat("_Smoothness", 0.4f);
            body.GetComponent<Renderer>().material = bodyMat;
            body.GetComponent<Collider>().enabled = false;
            var eyeGo = new GameObject("Eyes");
            eyeGo.transform.SetParent(entityGo.transform);
            eyeGo.transform.localPosition = new Vector3(0f, 0.75f, 0.3f);
            var eye1 = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye1.name = "Eye";
            eye1.transform.SetParent(eyeGo.transform);
            eye1.transform.localPosition = new Vector3(-0.12f, 0f, 0f);
            eye1.transform.localScale = Vector3.one * 0.06f;
            eye1.GetComponent<Collider>().enabled = false;
            var eye2 = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            eye2.name = "Eye";
            eye2.transform.SetParent(eyeGo.transform);
            eye2.transform.localPosition = new Vector3(0.12f, 0f, 0f);
            eye2.transform.localScale = Vector3.one * 0.06f;
            eye2.GetComponent<Collider>().enabled = false;
            var eyeMat = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.1f, 0.05f, 0.05f) };
            eyeMat.SetFloat("_Metallic", 0f);
            eyeMat.SetFloat("_Smoothness", 0.3f);
            eye1.GetComponent<Renderer>().material = eyeMat;
            eye2.GetComponent<Renderer>().material = eyeMat;

            // ----- Звук -----
            var audioGo = new GameObject("AudioManager");
            audioGo.AddComponent<AudioManager>();

            // ----- UI -----
            var uiCanvas = CreateCanvas(scene, "UICanvas");
            BuildHUD(uiCanvas, pCtrl, entity);
            BuildAdminPanel(uiCanvas, pCtrl, entity);
            BuildStartMenu(uiCanvas);

            // ----- Главный контроллер -----
            var gmGo = new GameObject("GameManager");
            var gm = gmGo.AddComponent<GameManager>();
            gm.Player = pCtrl;
            gm.Level = levelGo.GetComponent<LevelGenerator>();
            gm.Entity = entity;
            gm.HUD = FindObjectOfType<HUD>();
            gm.Admin = FindObjectOfType<AdminPanel>();
            gm.StartMenu = FindObjectOfType<StartMenu>();

            // Позиция старта
            playerGo.transform.position = new Vector3(0f, 0f, 0f);
        }

        private static Canvas CreateCanvas(Scene scene, string name)
        {
            var go = new GameObject(name);
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            go.AddComponent<CanvasScaler>();
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private static void BuildHUD(Canvas canvas, PlayerController player, Entity entity)
        {
            var go = new GameObject("HUD");
            go.transform.SetParent(canvas.transform);
            var hud = go.AddComponent<HUD>();

            // Радиальная индикатор батареи — минимализм
            var batteryBg = new GameObject("BatteryBg").AddComponent<Image>();
            batteryBg.transform.SetParent(go.transform);
            batteryBg.rectTransform.anchorMin = new Vector2(0.85f, 0.08f);
            batteryBg.rectTransform.anchorMax = new Vector2(0.99f, 0.18f);
            batteryBg.rectTransform.offsetMin = Vector2.zero;
            batteryBg.rectTransform.offsetMax = Vector2.zero;
            batteryBg.color = new Color(0.2f, 0.2f, 0.2f, 0.8f);

            var batteryFill = new GameObject("BatteryFill").AddComponent<Image>();
            batteryFill.transform.SetParent(batteryBg.transform);
            batteryFill.rectTransform.anchorMin = Vector2.zero;
            batteryFill.rectTransform.anchorMax = Vector2.one;
            batteryFill.rectTransform.offsetMin = new Vector2(2f, 2f);
            batteryFill.rectTransform.offsetMax = new Vector2(-2f, -2f);
            batteryFill.color = new Color(0.5f, 0.8f, 0.4f, 1f);

            var batteryText = go.AddComponent<Text>();
            batteryText.text = "100%";
            batteryText.fontSize = 12;
            batteryText.alignment = TextAnchor.MiddleCenter;
            batteryText.rectTransform.anchorMin = new Vector2(0.85f, 0.2f);
            batteryText.rectTransform.anchorMax = new Vector2(0.99f, 0.26f);

            var warning = new GameObject("EntityWarning").AddComponent<Image>();
            warning.transform.SetParent(go.transform);
            warning.rectTransform.anchorMin = new Vector2(0.4f, 0.05f);
            warning.rectTransform.anchorMax = new Vector2(0.6f, 0.12f);
            warning.color = new Color(1f, 0.2f, 0.2f, 0f);

            var flash = new GameObject("DamageFlash").AddComponent<Image>();
            flash.transform.SetParent(go.transform);
            flash.rectTransform.anchorMin = Vector2.zero;
            flash.rectTransform.anchorMax = Vector2.one;
            flash.color = new Color(0.7f, 0.05f, 0.05f, 0f);

            hud.BatteryFill = batteryFill;
            hud.BatteryText = batteryText;
            hud.EntityWarning = warning;
            hud.DamageFlash = flash;
        }

        private static void BuildAdminPanel(Canvas canvas, PlayerController player, Entity entity)
        {
            var go = new GameObject("AdminPanel");
            go.transform.SetParent(canvas.transform);
            var panel = go.AddComponent<AdminPanel>();

            var panelBg = new GameObject("Panel");
            panelBg.transform.SetParent(go.transform);
            var panelBgImg = panelBg.AddComponent<Image>();
            panelBgImg.rectTransform.anchorMin = new Vector2(0.3f, 0.3f);
            panelBgImg.rectTransform.anchorMax = new Vector2(0.7f, 0.7f);
            panelBgImg.color = new Color(0.08f, 0.08f, 0.08f, 0.95f);
            panel.Panel = panelBg;
            panelBg.SetActive(false);

            panel.GodToggle = MakeToggle(panelBg.transform, "God", "Год-мод", 0.80f);
            panel.GhostToggle = MakeToggle(panelBg.transform, "Ghost", "Призрак", 0.66f);
            panel.EntityToggle = MakeToggle(panelBg.transform, "Entity", "Сущности", 0.52f);
            panel.SoundToggle = MakeToggle(panelBg.transform, "Sound", "Звук", 0.38f);
            panel.HudToggle = MakeToggle(panelBg.transform, "Hud", "HUD", 0.24f);
            panel.RefillButton = MakeButton(panelBg.transform, "Refill", "Аккумулятор (R)", 0.10f);

            panel.GodToggle.isOn = false;
            panel.GhostToggle.isOn = false;
            panel.EntityToggle.isOn = true;
            panel.SoundToggle.isOn = true;
            panel.HudToggle.isOn = true;
        }

        private static void BuildStartMenu(Canvas canvas)
        {
            var go = new GameObject("StartMenu");
            go.transform.SetParent(canvas.transform);
            var menu = go.AddComponent<StartMenu>();

            var panel = new GameObject("Panel");
            panel.transform.SetParent(go.transform);
            var panelImg = panel.AddComponent<Image>();
            panelImg.rectTransform.anchorMin = new Vector2(0.25f, 0.25f);
            panelImg.rectTransform.anchorMax = new Vector2(0.75f, 0.75f);
            panelImg.color = new Color(0.07f, 0.07f, 0.07f, 0.95f);
            menu.Panel = panel;

            MakeText(panel.transform, "BAKroom — Level 0", new Vector2(0.5f, 0.92f), new Vector2(-0.15f, 0.02f), 28f);
            MakeText(panel.transform, "WASD — движение | F — фонарик | F1 — админ-панель",
                new Vector2(0.5f, 0.82f), new Vector2(-0.2f, 0.02f), 14f);

            menu.TierButtons = new Button[5];
            var tierNames = new[] { "Ультра", "Высокие", "Средние", "Низкие", "Карточные" };
            for (int i = 0; i < 5; i++)
            {
                menu.TierButtons[i] = MakeButton(panel.transform, "Tier" + i, tierNames[i], 0.72f - i * 0.06f);
            }

            menu.RespawnAtStartToggle = MakeToggle(panel.transform, "RespawnStart", "Респаун: начало Level 0", 0.36f);
            menu.RespawnAtDamageToggle = MakeToggle(panel.transform, "RespawnDamage", "Респаун: начало урона", 0.26f);

            menu.StartButton = MakeButton(panel.transform, "Start", "Старт", 0.14f);
        }

        /// <summary>Toggle внутри родительского RectTransform: y — позиция по вертикали в долях (0..1).</summary>
        private static Toggle MakeToggle(Transform parent, string name, string label, float y)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.08f, y);
            rt.anchorMax = new Vector2(0.92f, y);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(0f, -0.045f);
            rt.offsetMax = new Vector2(0f, 0.045f);

            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.2f, 0.2f, 0.2f, 0.8f);
            var t = go.AddComponent<Toggle>();
            t.targetGraphic = bg;

            var labelObj = new GameObject("Label");
            labelObj.transform.SetParent(go.transform);
            labelObj.rectTransform.anchorMin = Vector2.zero;
            labelObj.rectTransform.anchorMax = Vector2.one;
            labelObj.rectTransform.offsetMin = Vector2.zero;
            labelObj.rectTransform.offsetMax = Vector2.zero;
            var txt = labelObj.AddComponent<Text>();
            txt.text = label;
            txt.fontSize = 14;
            txt.alignment = TextAnchor.MiddleLeft;
            return t;
        }

        /// <summary>Button внутри родительского RectTransform: y — позиция по вертикали в долях (0..1).</summary>
        private static Button MakeButton(Transform parent, string name, string label, float y)
        {
            var go = new GameObject(name);
            go.transform.SetParent(parent);
            var rt = go.GetComponent<RectTransform>();
            rt.anchorMin = new Vector2(0.5f, y);
            rt.anchorMax = new Vector2(0.5f, y);
            rt.pivot = new Vector2(0.5f, 0.5f);
            rt.offsetMin = new Vector2(-0.22f, -0.05f);
            rt.offsetMax = new Vector2(0.22f, 0.05f);

            var bg = go.AddComponent<Image>();
            bg.color = new Color(0.3f, 0.3f, 0.3f, 0.9f);
            var b = go.AddComponent<Button>();
            b.targetGraphic = bg;

            var txt = go.AddComponent<Text>();
            txt.text = label;
            txt.fontSize = 16;
            txt.alignment = TextAnchor.MiddleCenter;
            return b;
        }

        private static Text MakeText(Transform parent, string text, Vector2 anchor, Vector2 offset, int size)
        {
            var go = new GameObject("Text");
            go.transform.SetParent(parent);
            go.rectTransform.anchorMin = anchor;
            go.rectTransform.anchorMax = anchor;
            go.rectTransform.offsetMin = offset;
            go.rectTransform.offsetMax = offset;
            var t = go.AddComponent<Text>();
            t.text = text;
            t.fontSize = size;
            t.alignment = TextAnchor.MiddleCenter;
            return t;
        }
    }
}
