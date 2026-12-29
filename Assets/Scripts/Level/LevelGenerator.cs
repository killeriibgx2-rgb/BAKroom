using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using BAKroom.Audio;
using BAKroom.Core;

namespace BAKroom.Level
{
    /// <summary>
    /// Процедурный бесконечный Level 0.
    ///
    /// Ключевое правило атмосферы: есть центр мира, и чем дальше от него, тем сильнее
    /// деградация — больше плесени и влаги, больше мёртвых/мигающих панелей, больше
    /// тёмных мест, протекающих потолков и луж. Границы заданы чанками 12×12 м, но
    /// сама деградация считается по мировой позиции, поэтому кольца не читаются как зоны.
    ///
    /// Генерация детерминированная: один и тот же чанк всегда выглядит одинаково,
    /// независимо от того, с какой стороны подошёл игрок.
    /// </summary>
    public class LevelGenerator : MonoBehaviour
    {
        public static LevelGenerator Instance { get; private set; }

        public enum PanelState { Stable, Flicker, Dead }

        public sealed class PanelRecord
        {
            public Vector3 Position;
            public Vector2Int ChunkKey;
            public PanelState State;
            public int Seed;
            public float Phase;
            public float BaseIntensity;
        }

        public sealed class LeakRecord
        {
            public Vector2Int ChunkKey;
            public Vector3 FloorPosition;
            public Vector3 LocalPosition;
            public float Radius;
            public float Period;
            public float PhaseOffset;
            public float PreviousPhase;
            public GameObject Droplet;
        }

        public const float ChunkSize = 12f;
        public const float SubCell = 3f;
        public const float CeilingHeight = 3.1f;

        public int WorldSeed = 20261229;

        public IReadOnlyList<PanelRecord> Panels => _panels;
        public IReadOnlyList<LeakRecord> Leaks => _leaks;
        public int LoadedChunkCount => _chunks.Count;
        public int PanelsVersion { get; private set; }

        private sealed class FlickerPanel
        {
            public Material Material;
            public int Seed;
            public float Phase;
        }

        private sealed class ChunkData
        {
            public GameObject Root;
            public readonly List<Mesh> Meshes = new List<Mesh>();
            public readonly List<Material> ClonedMaterials = new List<Material>();
            public readonly List<FlickerPanel> FlickerPanels = new List<FlickerPanel>();
            public readonly List<LeakRecord> Leaks = new List<LeakRecord>();
        }

        private struct WallSegment
        {
            public Vector3 CenterWorld;
            public bool Horizontal;
        }

        private readonly Dictionary<Vector2Int, ChunkData> _chunks = new Dictionary<Vector2Int, ChunkData>();
        private readonly List<PanelRecord> _panels = new List<PanelRecord>();
        private readonly List<LeakRecord> _leaks = new List<LeakRecord>();
        private readonly List<FlickerPanel> _flickerPanels = new List<FlickerPanel>();

        private Transform _player;
        private Level0Assets _assets;
        private Mesh _unitBoxMesh;
        private GameObject _root;
        private ReflectionProbe _probe;
        private Color _flickerEmission = new Color(1.9f, 1.62f, 1.02f, 1f);

        private bool _initialized;
        private bool _hasLastCenter;
        private Vector2Int _lastCenter;
        private float _streamTimer;
        private float _probeTimer;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            // Текстуры всегда собираем в полном размере: на слабом железе их вес режет
            // globalTextureMipmapLimit графического режима, а на мощном не придётся пересобирать мир.
            _assets = Level0TextureFactory.Build(true);
            var ub = new MeshBuilder();
            ub.AddBox(Vector3.zero, Vector3.one, 1f);
            _unitBoxMesh = ub.Build("Level0_UnitBox");

            _root = new GameObject("Level0Chunks");
            _root.transform.SetParent(transform, false);

            QualityTier.Changed += OnQualityChanged;
        }

        private void OnDestroy()
        {
            QualityTier.Changed -= OnQualityChanged;
            ClearAllChunks();
            if (_unitBoxMesh != null) Destroy(_unitBoxMesh);
            if (_assets != null) _assets.Dispose();
            if (Instance == this) Instance = null;
        }

        public void Init(Transform player)
        {
            _player = player;
            EnsureReflectionProbe();
            _initialized = true;
            RefreshReflectionProbe();
            StreamAroundPlayer(true);
        }

        private void Update()
        {
            if (!_initialized) return;

            _streamTimer -= Time.deltaTime;
            if (_streamTimer <= 0f)
            {
                _streamTimer = 0.2f;
                StreamAroundPlayer(false);
            }

            UpdateFlickerMaterials();
            UpdateDroplets();
            UpdateReflectionProbe();
        }

        /// <summary>Деградация мира в точке: 0 — целый центр, 1 — глубокие недра Level 0.</summary>
        public float DegradationAt(Vector3 pos)
        {
            float r = Mathf.Sqrt(pos.x * pos.x + pos.z * pos.z);
            float radial = 1f - Mathf.Exp(-r / 95f);
            float noise = Mathf.PerlinNoise((pos.x + WorldSeed * 0.131f) * 0.014f,
                                            (pos.z - WorldSeed * 0.171f) * 0.014f);
            float d = Mathf.Clamp01(radial * 0.92f + (noise - 0.5f) * 0.24f);
            float centerFade = Mathf.SmoothStep(0f, 14f, r);
            return d * centerFade;
        }

        public bool TryGetRandomLeakNear(Vector3 center, float radius, out Vector3 position)
        {
            position = Vector3.zero;
            if (_leaks.Count == 0) return false;
            for (int i = 0; i < 16; i++)
            {
                LeakRecord leak = _leaks[UnityEngine.Random.Range(0, _leaks.Count)];
                if ((leak.FloorPosition - center).sqrMagnitude <= radius * radius)
                {
                    position = leak.FloorPosition;
                    return true;
                }
            }
            return false;
        }

        public void RebuildAll(int seed)
        {
            WorldSeed = seed;
            RefreshForQuality();
        }

        public void RefreshForQuality()
        {
            ClearAllChunks();
            _hasLastCenter = false;
            RefreshReflectionProbe();
            if (_initialized) StreamAroundPlayer(true);
        }

        private void OnQualityChanged(QualityTier.Tier tier)
        {
            RefreshForQuality();
        }

        private void StreamAroundPlayer(bool force)
        {
            if (_player == null) return;
            Vector2Int center = ChunkOf(_player.position);
            if (!force && _hasLastCenter && center == _lastCenter) return;

            int radius = QualityTier.ChunkRadius;
            for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                Vector2Int key = new Vector2Int(center.x + dx, center.y + dz);
                if (!_chunks.ContainsKey(key)) BuildChunk(key);
            }

            var toRemove = new List<Vector2Int>();
            foreach (Vector2Int key in _chunks.Keys)
            {
                int cheb = Mathf.Max(Mathf.Abs(key.x - center.x), Mathf.Abs(key.y - center.y));
                if (cheb > radius + 1) toRemove.Add(key);
            }
            for (int i = 0; i < toRemove.Count; i++) DestroyChunk(toRemove[i]);

            _lastCenter = center;
            _hasLastCenter = true;
            PanelsVersion++;
            if (QualityTier.ReflectionProbesEnabled && _probe != null) _probe.RenderProbe();
        }

        private static Vector2Int ChunkOf(Vector3 pos)
        {
            return new Vector2Int(Mathf.FloorToInt(pos.x / ChunkSize), Mathf.FloorToInt(pos.z / ChunkSize));
        }

        private void ClearAllChunks()
        {
            if (_chunks.Count == 0) return;
            var keys = new List<Vector2Int>(_chunks.Keys);
            for (int i = 0; i < keys.Count; i++) DestroyChunk(keys[i]);
            _hasLastCenter = false;
        }

        private void DestroyChunk(Vector2Int key)
        {
            if (!_chunks.TryGetValue(key, out ChunkData data)) return;
            _chunks.Remove(key);
            _panels.RemoveAll(p => p.ChunkKey == key);
            _leaks.RemoveAll(l => l.ChunkKey == key);
            for (int i = 0; i < data.FlickerPanels.Count; i++) _flickerPanels.Remove(data.FlickerPanels[i]);
            for (int i = 0; i < data.Meshes.Count; i++) if (data.Meshes[i] != null) Destroy(data.Meshes[i]);
            for (int i = 0; i < data.ClonedMaterials.Count; i++) if (data.ClonedMaterials[i] != null) Destroy(data.ClonedMaterials[i]);
            if (data.Root != null) Destroy(data.Root);
            PanelsVersion++;
        }

        private void BuildChunk(Vector2Int key)
        {
            Vector3 centerWorld = new Vector3(key.x * ChunkSize + ChunkSize * 0.5f, 0f, key.y * ChunkSize + ChunkSize * 0.5f);
            float minX = key.x * ChunkSize;
            float minZ = key.y * ChunkSize;
            float degradation = DegradationAt(centerWorld);

            var rng = new System.Random(unchecked((int)HashCoords(key.x, key.y, WorldSeed)));
            var data = new ChunkData();
            var root = new GameObject($"Chunk_{key.x}_{key.y}");
            root.transform.SetParent(_root.transform, false);
            root.transform.position = centerWorld;
            data.Root = root;

            var wall = new MeshBuilder();
            var trim = new MeshBuilder();
            var floor = new MeshBuilder();
            var ceil = new MeshBuilder();
            var panelFrame = new MeshBuilder();
            var panelOn = new MeshBuilder();
            var panelDead = new MeshBuilder();
            var mold = new MeshBuilder();
            var stain = new MeshBuilder();
            var puddle = new MeshBuilder();
            var debris = new MeshBuilder();

            // Пол и потолок. UV привязаны к мировым координатам: швы на границах чанков не видны.
            floor.AddQuad(Vector3.zero, Vector3.right, Vector3.back, ChunkSize, ChunkSize, 2f, 2f,
                new Vector2(minX / 2f, (minZ + ChunkSize) / 2f));
            ceil.AddQuad(new Vector3(0f, CeilingHeight, 0f), Vector3.right, Vector3.forward, ChunkSize, ChunkSize, 1.2f, 1.2f,
                new Vector2(minX / 1.2f, minZ / 1.2f));

            // Freestanding-сегменты стен и колонны. Границы чанка принадлежат западной/южной стороне,
            // поэтому соседние чанки никогда не дублируют одну и ту же стену.
            float wallProbability = 0.19f + degradation * 0.07f;
            var segments = new List<WallSegment>();

            for (int line = 0; line < 4; line++)
            {
                float lineZ = minZ + line * SubCell;
                for (int seg = 0; seg < 4; seg++)
                {
                    if (rng.NextDouble() >= wallProbability) continue;
                    var mid = new Vector3(minX + seg * SubCell + SubCell * 0.5f, 0f, lineZ);
                    if (HorizontalDistance(mid, Vector3.zero) < 4f) continue;
                    segments.Add(new WallSegment { CenterWorld = mid, Horizontal = true });
                }
            }
            for (int line = 0; line < 4; line++)
            {
                float lineX = minX + line * SubCell;
                for (int seg = 0; seg < 4; seg++)
                {
                    if (rng.NextDouble() >= wallProbability) continue;
                    var mid = new Vector3(lineX, 0f, minZ + seg * SubCell + SubCell * 0.5f);
                    if (HorizontalDistance(mid, Vector3.zero) < 4f) continue;
                    segments.Add(new WallSegment { CenterWorld = mid, Horizontal = false });
                }
            }

            for (int i = 0; i < segments.Count; i++)
            {
                WallSegment s = segments[i];
                Vector3 local = s.CenterWorld - centerWorld;
                if (s.Horizontal)
                {
                    wall.AddBox(new Vector3(local.x, CeilingHeight * 0.5f, local.z), new Vector3(SubCell, CeilingHeight, 0.18f), 3f);
                    trim.AddBox(new Vector3(local.x, 0.07f, local.z), new Vector3(SubCell, 0.14f, 0.24f), 1f);
                }
                else
                {
                    wall.AddBox(new Vector3(local.x, CeilingHeight * 0.5f, local.z), new Vector3(0.18f, CeilingHeight, SubCell), 3f);
                    trim.AddBox(new Vector3(local.x, 0.07f, local.z), new Vector3(0.24f, 0.14f, SubCell), 1f);
                }
                AddWallMold(s, mold, rng, degradation, centerWorld);
            }

            // Колонны на пересечениях сетки (только запад/юг — без дублей на границах).
            for (int ix = 0; ix < 4; ix++)
            for (int iz = 0; iz < 4; iz++)
            {
                if (rng.NextDouble() >= 0.55) continue;
                var world = new Vector3(minX + ix * SubCell, 0f, minZ + iz * SubCell);
                if (HorizontalDistance(world, Vector3.zero) < 3f) continue;
                Vector3 local = world - centerWorld;
                wall.AddBox(new Vector3(local.x, CeilingHeight * 0.5f, local.z), new Vector3(0.48f, CeilingHeight, 0.48f), 3f);
                AddPillarMold(local, mold, rng, degradation);
            }

            BuildPanels(key, centerWorld, minX, minZ, degradation, rng, data, panelFrame, panelOn, panelDead);
            BuildMoisture(key, centerWorld, minX, minZ, degradation, rng, data, stain, puddle, debris);

            CreatePart(data, floor, _assets.Carpet, "Floor", false, true, true);
            CreatePart(data, ceil, _assets.Ceiling, "Ceiling", false, true, false);
            CreatePart(data, wall, _assets.Wallpaper, "Walls", true, true, true);
            CreatePart(data, trim, _assets.Trim, "Baseboards", false, true, false);
            CreatePart(data, panelFrame, _assets.PanelFrame, "PanelFrames", false, true, false);
            CreatePart(data, panelOn, _assets.PanelOn, "PanelDiffusersOn", false, false, false);
            CreatePart(data, panelDead, _assets.PanelDead, "PanelDiffusersDead", false, false, false);
            CreatePart(data, mold, _assets.Mold, "Mold", false, false, false);
            CreatePart(data, stain, _assets.Stain, "Stains", false, false, false);
            CreatePart(data, puddle, _assets.Puddle, "Puddles", false, false, false);
            CreatePart(data, debris, _assets.Ceiling, "Debris", true, true, false);

            _chunks[key] = data;
            PanelsVersion++;
        }

        private void BuildPanels(Vector2Int key, Vector3 centerWorld, float minX, float minZ, float degradation,
            System.Random rng, ChunkData data, MeshBuilder frames, MeshBuilder onMesh, MeshBuilder deadMesh)
        {
            float deadP = Mathf.Lerp(0.03f, 0.50f, degradation);
            float flickerP = Mathf.Lerp(0.10f, 0.36f, degradation);
            if (deadP + flickerP > 0.88f) flickerP = 0.88f - deadP;

            for (int ix = 0; ix < 4; ix++)
            for (int iz = 0; iz < 4; iz++)
            {
                float worldX = minX + 1.5f + ix * SubCell;
                float worldZ = minZ + 1.5f + iz * SubCell;
                Vector3 local = new Vector3(worldX - centerWorld.x, 0f, worldZ - centerWorld.z);
                bool longX = ((ix + iz) & 1) == 0;
                Vector3 frameSize = longX ? new Vector3(1.28f, 0.055f, 0.68f) : new Vector3(0.68f, 0.055f, 1.28f);
                Vector3 diffuserSize = longX ? new Vector3(1.14f, 0.028f, 0.54f) : new Vector3(0.54f, 0.028f, 1.14f);

                frames.AddBox(new Vector3(local.x, CeilingHeight - 0.035f, local.z), frameSize, 1f);

                double roll = rng.NextDouble();
                PanelState state = roll < deadP ? PanelState.Dead : roll < deadP + flickerP ? PanelState.Flicker : PanelState.Stable;
                int seed = unchecked((int)HashCoords(key.x * 4 + ix, key.y * 4 + iz, WorldSeed ^ 0x51AB));
                var record = new PanelRecord
                {
                    Position = new Vector3(worldX, CeilingHeight - 0.16f, worldZ),
                    ChunkKey = key,
                    State = state,
                    Seed = seed,
                    Phase = (float)rng.NextDouble(),
                    BaseIntensity = state == PanelState.Dead ? 0f : Mathf.Lerp(1.05f, 0.32f, degradation)
                };
                _panels.Add(record);

                Vector3 diffuserCenter = new Vector3(local.x, CeilingHeight - 0.09f, local.z);
                if (state == PanelState.Stable)
                {
                    onMesh.AddBox(diffuserCenter, diffuserSize, 1f);
                }
                else if (state == PanelState.Dead)
                {
                    deadMesh.AddBox(diffuserCenter, diffuserSize, 1f);
                }
                else
                {
                    var mat = new Material(_assets.PanelOn);
                    data.ClonedMaterials.Add(mat);
                    var flicker = new FlickerPanel { Material = mat, Seed = seed, Phase = record.Phase };
                    data.FlickerPanels.Add(flicker);
                    _flickerPanels.Add(flicker);

                    var go = new GameObject("PanelFlicker");
                    go.transform.SetParent(data.Root.transform, false);
                    go.transform.localPosition = diffuserCenter;
                    go.transform.localScale = diffuserSize;
                    var filter = go.AddComponent<MeshFilter>();
                    filter.sharedMesh = _unitBoxMesh;
                    var renderer = go.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial = mat;
                    renderer.shadowCastingMode = ShadowCastingMode.Off;
                    renderer.receiveShadows = false;
                }
            }
        }

        private void BuildMoisture(Vector2Int key, Vector3 centerWorld, float minX, float minZ, float degradation,
            System.Random rng, ChunkData data, MeshBuilder stain, MeshBuilder puddle, MeshBuilder debris)
        {
            // Влажное прожатие ковра.
            for (int i = 0; i < 3; i++)
            {
                if (rng.NextDouble() > 0.25f + degradation * 0.55f) continue;
                float lx = (float)(rng.NextDouble() * 10.0 - 5.0);
                float lz = (float)(rng.NextDouble() * 10.0 - 5.0);
                float w = 1.2f + (float)rng.NextDouble() * 2.4f;
                float h = 0.9f + (float)rng.NextDouble() * 1.8f;
                stain.AddQuad(new Vector3(lx, 0.01f, lz), Vector3.right, Vector3.back, w, h, w, h);
            }

            // Протечки: пятно на потолке — и лужа строго под ним.
            int leaks = 0;
            if (degradation > 0.2f && rng.NextDouble() < 0.35f + degradation * 0.65f) leaks++;
            if (degradation > 0.52f && rng.NextDouble() < degradation * 0.6f) leaks++;
            if (degradation > 0.78f && rng.NextDouble() < 0.45f) leaks++;

            for (int i = 0; i < leaks; i++)
            {
                int ix = rng.Next(4);
                int iz = rng.Next(4);
                float worldX = minX + 1.5f + ix * SubCell + (float)(rng.NextDouble() - 0.5) * 1.1f;
                float worldZ = minZ + 1.5f + iz * SubCell + (float)(rng.NextDouble() - 0.5) * 1.1f;
                Vector3 local = new Vector3(worldX - centerWorld.x, 0f, worldZ - centerWorld.z);

                float stainSize = 1.15f + degradation * 1.5f + (float)rng.NextDouble() * 0.6f;
                float radius = 0.65f + degradation * 1.3f + (float)rng.NextDouble() * 0.55f;
                float puddleRot = (float)rng.NextDouble() * Mathf.PI;
                float elong = 1.3f + (float)rng.NextDouble() * 0.65f;
                float cosR = Mathf.Cos(puddleRot);
                float sinR = Mathf.Sin(puddleRot);
                Vector3 stainRight = new Vector3(cosR, 0f, -sinR);
                Vector3 stainFwd = new Vector3(sinR, 0f, cosR);
                stain.AddQuad(new Vector3(local.x, CeilingHeight - 0.02f, local.z),
                    stainRight, stainFwd, stainSize * elong * 0.85f, stainSize * 0.85f,
                    stainSize * elong * 0.85f, stainSize * 0.85f);

                var points = new List<Vector2>();
                int sides = 16;
                float ph1 = (float)rng.NextDouble() * 6.283f;
                float ph2 = (float)rng.NextDouble() * 6.283f;
                float ph3 = (float)rng.NextDouble() * 6.283f;
                for (int s = 0; s < sides; s++)
                {
                    float a = s / (float)sides * Mathf.PI * 2f;
                    float wobble = 0.82f + 0.15f * Mathf.Sin(3f * a + ph1) + 0.09f * Mathf.Sin(5f * a + ph2)
                        + 0.05f * Mathf.Sin(8f * a + ph3);
                    float px = Mathf.Cos(a) * radius * wobble * elong;
                    float pz = Mathf.Sin(a) * radius * wobble;
                    points.Add(new Vector2(px * cosR + pz * sinR, -px * sinR + pz * cosR));
                }
                puddle.AddPolygonXZ(new Vector3(local.x, 0.015f, local.z), points, 1.4f,
                    new Vector2(centerWorld.x, centerWorld.z));

                var droplet = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                droplet.name = "Droplet";
                droplet.transform.SetParent(data.Root.transform, false);
                droplet.transform.localPosition = new Vector3(local.x, CeilingHeight - 0.12f, local.z);
                droplet.transform.localScale = new Vector3(0.035f, 0.09f, 0.035f);
                var col = droplet.GetComponent<Collider>();
                if (col != null) col.enabled = false;
                var rend = droplet.GetComponent<MeshRenderer>();
                if (rend != null) rend.sharedMaterial = _assets.Puddle;

                var record = new LeakRecord
                {
                    ChunkKey = key,
                    FloorPosition = new Vector3(worldX, 0f, worldZ),
                    LocalPosition = new Vector3(local.x, 0f, local.z),
                    Radius = radius,
                    Period = 1.5f + (float)rng.NextDouble() * 2.3f,
                    PhaseOffset = (float)rng.NextDouble() * 10f,
                    PreviousPhase = 0f,
                    Droplet = droplet
                };
                data.Leaks.Add(record);
                _leaks.Add(record);
            }

            // Упавшая плитка с потолка глубже в уровень.
            if (degradation > 0.42f && rng.NextDouble() < (degradation - 0.35f) * 1.7f)
            {
                float lx = (float)(rng.NextDouble() * 9.0 - 4.5);
                float lz = (float)(rng.NextDouble() * 9.0 - 4.5);
                debris.AddBox(new Vector3(lx, 0.025f, lz), new Vector3(0.58f, 0.05f, 0.58f), 1.2f);
            }
        }

        private void AddWallMold(WallSegment segment, MeshBuilder mold, System.Random rng, float degradation, Vector3 chunkCenter)
        {
            if (rng.NextDouble() > 0.12f + degradation * 0.55f) return;
            bool positiveSide = rng.NextDouble() < 0.5;
            float width = 0.9f + (float)rng.NextDouble() * 1.5f;
            float height = 0.55f + (float)rng.NextDouble() * 1.15f;
            float centerY = 0.10f + height * 0.5f + (float)rng.NextDouble() * 0.30f; // плесень тянется от пола
            Vector3 c = segment.CenterWorld - chunkCenter;

            if (segment.Horizontal)
            {
                float faceZ = c.z + (positiveSide ? 0.105f : -0.105f);
                mold.AddQuad(new Vector3(c.x, centerY, faceZ), positiveSide ? Vector3.right : Vector3.left,
                    Vector3.up, width, height, width, height);
            }
            else
            {
                float faceX = c.x + (positiveSide ? 0.112f : -0.112f);
                mold.AddQuad(new Vector3(faceX, centerY, c.z), positiveSide ? Vector3.back : Vector3.forward,
                    Vector3.up, width, height, width, height);
            }
        }

        private void AddPillarMold(Vector3 localCenter, MeshBuilder mold, System.Random rng, float degradation)
        {
            if (rng.NextDouble() > 0.08f + degradation * 0.38f) return;
            int face = rng.Next(4);
            float width = 0.28f + (float)rng.NextDouble() * 0.16f;
            float height = 0.7f + (float)rng.NextDouble() * 1.3f;
            float centerY = 0.3f + height * 0.5f + (float)rng.NextDouble() * 0.6f;
            const float off = 0.255f;
            switch (face)
            {
                case 0:
                    mold.AddQuad(new Vector3(localCenter.x, centerY, localCenter.z + off), Vector3.right, Vector3.up, width, height, width, height);
                    break;
                case 1:
                    mold.AddQuad(new Vector3(localCenter.x, centerY, localCenter.z - off), Vector3.left, Vector3.up, width, height, width, height);
                    break;
                case 2:
                    mold.AddQuad(new Vector3(localCenter.x + off, centerY, localCenter.z), Vector3.back, Vector3.up, width, height, width, height);
                    break;
                default:
                    mold.AddQuad(new Vector3(localCenter.x - off, centerY, localCenter.z), Vector3.forward, Vector3.up, width, height, width, height);
                    break;
            }
        }

        private GameObject CreatePart(ChunkData data, MeshBuilder builder, Material material, string name,
            bool castShadow, bool receiveShadow, bool collider)
        {
            if (builder.VertexCount == 0 || material == null) return null;
            Mesh mesh = builder.Build(name);
            data.Meshes.Add(mesh);
            var go = new GameObject(name);
            go.transform.SetParent(data.Root.transform, false);
            var filter = go.AddComponent<MeshFilter>();
            filter.sharedMesh = mesh;
            var renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = castShadow ? ShadowCastingMode.On : ShadowCastingMode.Off;
            renderer.receiveShadows = receiveShadow;
            if (collider)
            {
                var mc = go.AddComponent<MeshCollider>();
                mc.sharedMesh = mesh;
            }
            return go;
        }

        private void UpdateFlickerMaterials()
        {
            for (int i = 0; i < _flickerPanels.Count; i++)
            {
                FlickerPanel f = _flickerPanels[i];
                if (f.Material == null) continue;
                float v = FlickerCurve.Evaluate(f.Seed, f.Phase, Time.time);
                f.Material.SetColor("_EmissionColor",
                    new Color(_flickerEmission.r * v, _flickerEmission.g * v, _flickerEmission.b * v, 1f));
            }
        }

        private void UpdateDroplets()
        {
            if (_player == null) return;
            for (int i = 0; i < _leaks.Count; i++)
            {
                LeakRecord leak = _leaks[i];
                if (leak.Droplet == null) continue;
                float phase01 = Mathf.Repeat(Time.time + leak.PhaseOffset, leak.Period) / leak.Period;
                Vector3 local = leak.LocalPosition;
                Transform t = leak.Droplet.transform;

                if (phase01 < 0.55f)
                {
                    float grow = 0.55f + 0.45f * (phase01 / 0.55f);
                    t.localPosition = new Vector3(local.x, CeilingHeight - 0.12f, local.z);
                    t.localScale = new Vector3(0.035f * grow, 0.08f * grow, 0.035f * grow);
                }
                else if (phase01 < 0.73f)
                {
                    float fall = (phase01 - 0.55f) / 0.18f;
                    float y = Mathf.Lerp(CeilingHeight - 0.12f, 0.04f, fall * fall);
                    t.localPosition = new Vector3(local.x, y, local.z);
                    t.localScale = new Vector3(0.03f, 0.13f, 0.03f);
                }
                else
                {
                    t.localPosition = new Vector3(local.x, -10f, local.z);
                }

                if (leak.PreviousPhase < 0.73f && phase01 >= 0.73f)
                {
                    float dist = Vector3.Distance(_player.position, leak.FloorPosition);
                    if (dist < 38f)
                    {
                        float vol = Mathf.Clamp01(1f - dist / 38f) * 0.85f + 0.08f;
                        AudioManager.Instance?.PlayDripAt(leak.FloorPosition, vol);
                    }
                }
                leak.PreviousPhase = phase01;
            }
        }

        private void EnsureReflectionProbe()
        {
            if (_probe != null || _player == null) return;
            var go = new GameObject("Level0ReflectionProbe");
            go.transform.SetParent(_player, false);
            go.transform.localPosition = new Vector3(0f, 1.5f, 0f);
            _probe = go.AddComponent<ReflectionProbe>();
            _probe.size = Vector3.one * 26f;
            _probe.nearClipPlane = 0.1f;
            _probe.farClipPlane = 70f;
            _probe.boxProjection = true;
            _probe.blendDistance = 5f;
            _probe.intensity = 1f;
            _probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
            _probe.mode = ReflectionProbeMode.Realtime;
        }

        private void RefreshReflectionProbe()
        {
            bool enabled = QualityTier.ReflectionProbesEnabled;
            if (_probe != null)
            {
                _probe.enabled = enabled;
                if (enabled) _probe.RenderProbe();
            }
            if (_assets != null) _assets.SetReflectionIntensity(enabled ? 1.3f : 0.14f);
        }

        private void UpdateReflectionProbe()
        {
            if (_probe == null || !QualityTier.ReflectionProbesEnabled || !_probe.enabled) return;
            _probeTimer -= Time.deltaTime;
            if (_probeTimer <= 0f)
            {
                _probeTimer = QualityTier.ReflectionRefreshSeconds;
                _probe.RenderProbe();
            }
        }

        private static float HorizontalDistance(Vector3 a, Vector3 b)
        {
            float dx = a.x - b.x;
            float dz = a.z - b.z;
            return Mathf.Sqrt(dx * dx + dz * dz);
        }

        private static uint HashCoords(int x, int z, int seed)
        {
            unchecked
            {
                uint h = (uint)seed;
                h ^= (uint)x * 374761393u;
                h ^= (uint)z * 668265263u;
                h = (h ^ (h >> 13)) * 1274126177u;
                h ^= h >> 16;
                return h;
            }
        }

        private static float Hash01(int a, int b)
        {
            return (HashCoords(a, b, 974711) & 0xFFFFFFu) * (1f / 16777216f);
        }
    }
}
