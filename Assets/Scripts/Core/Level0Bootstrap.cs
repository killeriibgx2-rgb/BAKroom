using UnityEngine;
using UnityEngine.EventSystems;
#if ENABLE_INPUT_SYSTEM
using UnityEngine.InputSystem.UI;
#endif
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;
using BAKroom.Audio;
using BAKroom.Level;
using BAKroom.Player;
using BAKroom.UI;

namespace BAKroom.Core
{
    /// <summary>
    /// Рантайм-сборка сцены Level 0: игрок, генератор, пул света, звук, постобработка и UI
    /// создаются кодом. В редакторе достаточно пустой сцены с этим компонентом —
    /// её создаёт Assets/Editor/BootstrapLevel0.cs.
    /// </summary>
    public class Level0Bootstrap : MonoBehaviour
    {
        private void Awake()
        {
            QualityTier.Apply(QualityTier.Current);
            EnsureEventSystem();
            CreatePostProcessing();

            PlayerController player = CreatePlayer();

            var worldGo = new GameObject("Level0World");
            var level = worldGo.AddComponent<LevelGenerator>();
            level.Init(player.transform);

            var lighting = worldGo.AddComponent<Level0LightingRig>();
            lighting.Init(level, player.transform);

            var audioGo = new GameObject("AmbientAudio");
            var audio = audioGo.AddComponent<AudioManager>();

            Canvas canvas = CreateCanvas();

            var menuGo = new GameObject("StartMenu", typeof(RectTransform));
            menuGo.transform.SetParent(canvas.transform, false);
            var menu = menuGo.AddComponent<StartMenu>();

            var adminGo = new GameObject("AdminPanel");
            adminGo.transform.SetParent(canvas.transform, false);
            var admin = adminGo.AddComponent<AdminPanel>();

            var gmGo = new GameObject("GameManager");
            var game = gmGo.AddComponent<GameManager>();
            game.Bind(player, level, lighting, audio, menu, admin);
        }

        private PlayerController CreatePlayer()
        {
            var root = new GameObject("Player");
            var cc = root.AddComponent<CharacterController>();
            cc.height = 1.8f;
            cc.radius = 0.35f;
            cc.center = new Vector3(0f, 0.9f, 0f);
            cc.slopeLimit = 45f;
            cc.stepOffset = 0.35f;
            cc.skinWidth = 0.08f;

            var controller = root.AddComponent<PlayerController>();

            var headGo = new GameObject("Head");
            headGo.transform.SetParent(root.transform, false);
            headGo.transform.localPosition = new Vector3(0f, 1.58f, 0.08f);

            var cam = headGo.AddComponent<Camera>();
            cam.fieldOfView = 72f;
            cam.nearClipPlane = 0.05f;
            cam.farClipPlane = 260f;
            cam.clearFlags = CameraClearFlags.SolidColor;
            cam.backgroundColor = new Color(0.035f, 0.033f, 0.025f, 1f);

            var additional = headGo.AddComponent<UniversalAdditionalCameraData>();
            additional.renderPostProcessing = true;

            headGo.AddComponent<AudioListener>();

            controller.Head = headGo.transform;
            root.transform.position = new Vector3(0f, 0.02f, 0f);
            controller.SetLookYaw(0f, 0f);
            return controller;
        }

        private void CreatePostProcessing()
        {
            var go = new GameObject("PostProcessingVolume");
            var volume = go.AddComponent<Volume>();
            volume.isGlobal = true;
            volume.priority = 10f;

            var profile = ScriptableObject.CreateInstance<VolumeProfile>();

            var tone = profile.Add<Tonemapping>(true);
            tone.mode.overrideState = true;
            tone.mode.value = TonemappingMode.ACES;

            var bloom = profile.Add<Bloom>(true);
            bloom.threshold.overrideState = true;
            bloom.threshold.value = 0.85f;
            bloom.intensity.overrideState = true;
            bloom.intensity.value = 0.32f;
            bloom.scatter.overrideState = true;
            bloom.scatter.value = 0.55f;

            var vignette = profile.Add<Vignette>(true);
            vignette.intensity.overrideState = true;
            vignette.intensity.value = 0.34f;
            vignette.smoothness.overrideState = true;
            vignette.smoothness.value = 0.78f;

            var color = profile.Add<ColorAdjustments>(true);
            color.contrast.overrideState = true;
            color.contrast.value = 6f;
            color.saturation.overrideState = true;
            color.saturation.value = -8f;

            volume.sharedProfile = profile;
        }

        private Canvas CreateCanvas()
        {
            var go = new GameObject("UICanvas");
            var canvas = go.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            var scaler = go.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);
            go.AddComponent<GraphicRaycaster>();
            return canvas;
        }

        private static void EnsureEventSystem()
        {
            if (FindAnyObjectByType<EventSystem>() != null) return;
            var go = new GameObject("EventSystem");
            go.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
            go.AddComponent<InputSystemUIInputModule>();
#else
            go.AddComponent<StandaloneInputModule>();
#endif
        }
    }
}
