using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using BAKroom.Core;

namespace BAKroom.Level
{
    /// <summary>
    /// Процедурный бесконечный Level 0.
    ///
    /// Мир — сетка ячеек 3×3 м. Стены стоят на рёбрах ячеек и всегда объёмные:
    /// бокс 0.18 м с дверным проёмом (притолока сверху), отдельным профильным
    /// плинтусом с двух сторон и колоннами 0.5×0.5 на узлах сетки.
    ///
    /// Меньше тупиков, чем у чистой случайной генерации: сырые рёбра кидаются хешем,
    /// но дальше детерминированное правило следит за обеими соседними ячейками —
    /// если у ячейки набралось 3+ стены, самая){hash} её стена принудительно открывается
    /// (при 4 — две). Итог: тупиковых ячеек нет вообще, пространство читается как
    /// открытые залы с перегородками, как на исходном фото, а не как лабиринт.
    ///
    /// Есть центр мира (0,0): чем дальше от него, тем сильнее деградация —
    /// больше мёртвых/мигающих ламп, протечек, влажных пятен и упавшей плитки.
    ///
    /// Генерация детерминированная и потоковая: один и тот же чанк всегда выглядит
    /// одинаково, чанки строятся вокруг игрока по бюджету кадров (очередь), чтобы
    /// ходьба не дёргалась на границах.
    /// </summary>
    public class LevelGenerator : MonoBehaviour
    {
        public static LevelGenerator Instance { get; private set; }

        public enum PanelState { Stable, Flicker, Dead, Partial }

        public sealed class PanelRecord
        {
            public Vector3 Position;
            public Vector2Int ChunkKey;
            public PanelState State;
            public int Seed;
            public float Phase;
            public float BaseIntensity;
        }

        public const float ChunkSize = 12f;
        public const float SubCell = 3f;
        public const int CellsPerChunk = 4;
        public const float CeilingHeight = 3.0f;
        public const float WallThickness = 0.18f;
        public const float DoorHeight = 2.15f;
        public const float DoorWidth = 1.15f;

        public int WorldSeed = 20261229;

        public IReadOnlyList<PanelRecord> Panels => _panels;
        public int LoadedChunkCount => _chunks.Count;
        public int PendingChunkCount => _pending.Count;
        public int PanelsVersion { get; private set; }

        private sealed class FlickerLamp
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
            public readonly List<FlickerLamp> FlickerLamps = new List<FlickerLamp>();
        }

        private enum EdgeKind { Horizontal, Vertical }

        private struct EdgeInfo
        {
            public EdgeKind Kind;
            public int A;
            public int B;
            public float Hash;
            public bool Walled;
        }

        private readonly Dictionary<Vector2Int, ChunkData> _chunks = new Dictionary<Vector2Int, ChunkData>();
        private readonly List<Vector2Int> _pending = new List<Vector2Int>();
        private readonly List<PanelRecord> _panels = new List<PanelRecord>();
        private readonly List<FlickerLamp> _flickerLamps = new List<FlickerLamp>();

        private Transform _player;
        private Level0Materials _materials;
        private Mesh _unitBoxMesh;
        private GameObject _root;
        private ReflectionProbe _probe;

        private bool _initialized;
        private bool _hasLastCenter;
        private Vector2Int _lastCenter;
        private float _streamTimer;
        private float _probeTimer;

        private static readonly Color FlickerEmission = new Color(1.0f, 0.93f, 0.76f, 1f);
        private const float FlickerEmissionIntensity = 2.8f;

        private void Awake()
        {
            if (Instance != null && Instance != this) { Destroy(gameObject); return; }
            Instance = this;

            _materials = Level0Materials.Load();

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
            if (_materials != null) _materials.Dispose();
            if (Instance == this) Instance = null;
        }

        public void Init(Transform player)
        {
            _player = player;
            EnsureReflectionProbe();
            _initialized = true;
            RefreshReflectionProbe();

            // Центральный чанк и соседи строим синхронно: игрок не должен провалиться
            // в пол и увидеть пустой мир при спауне. Остальное — потоком по кадрам.
            Vector2Int center = ChunkOf(player.position);
            int immediate = Mathf.Min(1, QualityTier.ChunkRadius);
            for (int dx = -immediate; dx <= immediate; dx++)
            for (int dz = -immediate; dz <= immediate; dz++)
            {
                Vector2Int key = new Vector2Int(center.x + dx, center.y + dz);
                if (!_chunks.ContainsKey(key)) BuildChunk(key);
            }
            _lastCenter = center;
            _hasLastCenter = true;
            RecomputePending(center);
        }

        private void Update()
        {
            if (!_initialized) return;

            _streamTimer -= Time.deltaTime;
            if (_streamTimer <= 0f)
            {
                _streamTimer = 0.25f;
                if (_player != null)
                {
                    Vector2Int center = ChunkOf(_player.position);
                    if (!_hasLastCenter || center != _lastCenter)
                    {
                        _lastCenter = center;
                        _hasLastCenter = true;
                        RecomputePending(center);
                    }
                }
            }

            // Бюджет: не больше одного нового чанка за кадр — ходьба не спотыкается.
            if (_pending.Count > 0)
            {
                Vector2Int next = _pending[0];
                _pending.RemoveAt(0);
                if (!_chunks.ContainsKey(next)) BuildChunk(next);
            }

            UpdateFlickerMaterials();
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

        public void RebuildAll(int seed)
        {
            WorldSeed = seed;
            ClearAllChunks();
            _hasLastCenter = false;
            if (_initialized && _player != null)
            {
                Vector2Int center = ChunkOf(_player.position);
                BuildChunk(center);
                _lastCenter = center;
                _hasLastCenter = true;
                RecomputePending(center);
            }
        }

        private void OnQualityChanged(QualityTier.Tier tier)
        {
            if (_materials != null)
            {
                _materials.SetReflectionIntensity(QualityTier.ReflectionProbesEnabled ? 1f : 0.14f);
                _materials.ApplyAnisotropy(QualityTier.AnisotropyLevel);
            }
            RefreshReflectionProbe();
            if (_initialized && _player != null)
            {
                Vector2Int center = ChunkOf(_player.position);
                RemoveFarChunks(center);
                RecomputePending(center);
            }
        }

        private void RecomputePending(Vector2Int center)
        {
            _pending.Clear();
            int radius = QualityTier.ChunkRadius;
            for (int dx = -radius; dx <= radius; dx++)
            for (int dz = -radius; dz <= radius; dz++)
            {
                Vector2Int key = new Vector2Int(center.x + dx, center.y + dz);
                if (!_chunks.ContainsKey(key)) _pending.Add(key);
            }
            _pending.Sort((a, b) =>
            {
                int da = Mathf.Max(Mathf.Abs(a.x - center.x), Mathf.Abs(a.y - center.y));
                int db = Mathf.Max(Mathf.Abs(b.x - center.x), Mathf.Abs(b.y - center.y));
                return da.CompareTo(db);
            });
            RemoveFarChunks(center);
        }

        private void RemoveFarChunks(Vector2Int center)
        {
            int keep = QualityTier.ChunkRadius + 1;
            var toRemove = new List<Vector2Int>();
            foreach (Vector2Int key in _chunks.Keys)
            {
                int cheb = Mathf.Max(Mathf.Abs(key.x - center.x), Mathf.Abs(key.y - center.y));
                if (cheb > keep) toRemove.Add(key);
            }
            for (int i = 0; i < toRemove.Count; i++) DestroyChunk(toRemove[i]);
        }

        private static Vector2Int ChunkOf(Vector3 pos)
        {
            return new Vector2Int(Mathf.FloorToInt(pos.x / ChunkSize), Mathf.FloorToInt(pos.z / ChunkSize));
        }

        private void ClearAllChunks()
        {
            if (_chunks.Count == 0) { _pending.Clear(); return; }
            var keys = new List<Vector2Int>(_chunks.Keys);
            for (int i = 0; i < keys.Count; i++) DestroyChunk(keys[i]);
            _pending.Clear();
            _hasLastCenter = false;
        }

        private void DestroyChunk(Vector2Int key)
        {
            if (!_chunks.TryGetValue(key, out ChunkData data)) return;
            _chunks.Remove(key);
            _pending.Remove(key);
            _panels.RemoveAll(p => p.ChunkKey == key);
            for (int i = 0; i < data.FlickerLamps.Count; i++) _flickerLamps.Remove(data.FlickerLamps[i]);
            for (int i = 0; i < data.Meshes.Count; i++) if (data.Meshes[i] != null) Destroy(data.Meshes[i]);
            for (int i = 0; i < data.ClonedMaterials.Count; i++) if (data.ClonedMaterials[i] != null) Destroy(data.ClonedMaterials[i]);
            if (data.Root != null) Destroy(data.Root);
            PanelsVersion++;
        }

        // ------------------------------------------------------------------ стены: правила

        private bool RawH(int x, int zLine)
        {
            var c = new Vector3(x * SubCell + SubCell * 0.5f, 0f, zLine * SubCell);
            if (HorizontalDist(c, 0f, 0f) < 4.5f) return false;
            float density = 0.40f + DegradationAt(c) * 0.08f;
            return Hash01(x, zLine, 101) < density;
        }

        private bool RawV(int xLine, int z)
        {
            var c = new Vector3(xLine * SubCell, 0f, z * SubCell + SubCell * 0.5f);
            if (HorizontalDist(c, 0f, 0f) < 4.5f) return false;
            float density = 0.40f + DegradationAt(c) * 0.08f;
            return Hash01(xLine, z, 202) < density;
        }

        private float EdgeHash(EdgeKind kind, int a, int b)
        {
            return kind == EdgeKind.Horizontal ? Hash01(a, b, 101) : Hash01(a, b, 202);
        }

        /// <summary>
        /// Принудительно ли ячейка (cx,cz) открывает ребро target?
        /// Считается только по сырым хешам всех четырёх рёбер ячейки, без рекурсии.
        /// </summary>
        private bool CellForcesOpen(int cx, int cz, EdgeKind targetKind, int targetA, int targetB)
        {
            var infos = new EdgeInfo[4];
            infos[0] = new EdgeInfo { Kind = EdgeKind.Horizontal, A = cx, B = cz + 1, Hash = EdgeHash(EdgeKind.Horizontal, cx, cz + 1), Walled = RawH(cx, cz + 1) };
            infos[1] = new EdgeInfo { Kind = EdgeKind.Horizontal, A = cx, B = cz, Hash = EdgeHash(EdgeKind.Horizontal, cx, cz), Walled = RawH(cx, cz) };
            infos[2] = new EdgeInfo { Kind = EdgeKind.Vertical, A = cx + 1, B = cz, Hash = EdgeHash(EdgeKind.Vertical, cx + 1, cz), Walled = RawV(cx + 1, cz) };
            infos[3] = new EdgeInfo { Kind = EdgeKind.Vertical, A = cx, B = cz, Hash = EdgeHash(EdgeKind.Vertical, cx, cz), Walled = RawV(cx, cz) };

            int count = 0;
            for (int i = 0; i < 4; i++) if (infos[i].Walled) count++;
            if (count < 3) return false;

            // Сортировка по убыванию хеша (пузырём на 4 элементах — без аллокаций).
            for (int i = 0; i < 4; i++)
            for (int j = i + 1; j < 4; j++)
            {
                if (infos[j].Hash > infos[i].Hash)
                {
                    EdgeInfo tmp = infos[i];
                    infos[i] = infos[j];
                    infos[j] = tmp;
                }
            }

            int opens = count - 2; // 3 стены → открыть 1, 4 стены → открыть 2
            for (int i = 0; i < opens; i++)
            {
                if (infos[i].Kind == targetKind && infos[i].A == targetA && infos[i].B == targetB)
                    return true;
            }
            return false;
        }

        private bool IsWalledH(int x, int zLine)
        {
            if (!RawH(x, zLine)) return false;
            if (CellForcesOpen(x, zLine - 1, EdgeKind.Horizontal, x, zLine)) return false;
            if (CellForcesOpen(x, zLine, EdgeKind.Horizontal, x, zLine)) return false;
            return true;
        }

        private bool IsWalledV(int xLine, int z)
        {
            if (!RawV(xLine, z)) return false;
            if (CellForcesOpen(xLine - 1, z, EdgeKind.Vertical, xLine, z)) return false;
            if (CellForcesOpen(xLine, z, EdgeKind.Vertical, xLine, z)) return false;
            return true;
        }

        // ------------------------------------------------------------------ построение чанка

        private void BuildChunk(Vector2Int key)
        {
            Vector3 centerWorld = new Vector3(key.x * ChunkSize + ChunkSize * 0.5f, 0f, key.y * ChunkSize + ChunkSize * 0.5f);
            float minX = key.x * ChunkSize;
            float minZ = key.y * ChunkSize;
            float degradation = DegradationAt(centerWorld);
            var uvOffset = new Vector2(minX, minZ);

            var rng = new System.Random(unchecked((int)HashCoords(key.x, key.y, WorldSeed)));
            var data = new ChunkData();
            var root = new GameObject($"Chunk_{key.x}_{key.y}");
            root.transform.SetParent(_root.transform, false);
            root.transform.position = centerWorld;
            data.Root = root;

            var floor = new MeshBuilder();
            var wetFloor = new MeshBuilder();
            var ceiling = new MeshBuilder();
            var rails = new MeshBuilder();
            var walls = new MeshBuilder();
            var baseboards = new MeshBuilder();
            var housing = new MeshBuilder();
            var tubesOn = new MeshBuilder();
            var tubesDead = new MeshBuilder();
            var outlets = new MeshBuilder();
            var slots = new MeshBuilder();
            var ceilingStain = new MeshBuilder();
            var puddles = new MeshBuilder();
            var debris = new MeshBuilder();
            var hangingTiles = new List<Vector3>();

            // Пол (ковёр Carpet011, тайл 1.5 м) — UV по миру, швов на границах чанков нет.
            floor.AddQuad(Vector3.zero, Vector3.right, Vector3.back, ChunkSize, ChunkSize, 1.5f, 1.5f,
                new Vector2(minX / 1.5f, (minZ + ChunkSize) / 1.5f));

            // Потолок: плоскость с текстурой OfficeCeiling001 (6×6 плиток в тайле → тайл 0.6 м при UV 3.6 м)
            // плюс настоящие объёмные Т-рейки поверх сетки.
            ceiling.AddQuad(new Vector3(0f, CeilingHeight, 0f), Vector3.right, Vector3.forward, ChunkSize, ChunkSize, 3.6f, 3.6f,
                new Vector2(minX / 3.6f, minZ / 3.6f));

            for (int i = 0; i < 20; i++)
            {
                float off = -ChunkSize * 0.5f + i * 0.6f;
                rails.AddBox(new Vector3(0f, CeilingHeight - 0.008f, off), new Vector3(ChunkSize, 0.016f, 0.05f), 1f, uvOffset);
                rails.AddBox(new Vector3(off, CeilingHeight - 0.008f, 0f), new Vector3(0.05f, 0.016f, ChunkSize), 1f, uvOffset);
            }

            // Стены: северные и восточные рёбра ячеек чанка (каждое ребро строит ровно один чанк).
            for (int ix = 0; ix < CellsPerChunk; ix++)
            for (int iz = 0; iz < CellsPerChunk; iz++)
            {
                int gx = key.x * CellsPerChunk + ix;
                int gz = key.y * CellsPerChunk + iz;

                if (IsWalledH(gx, gz + 1))
                {
                    var c = new Vector2(gx * SubCell + SubCell * 0.5f - centerWorld.x, (gz + 1) * SubCell - centerWorld.z);
                    BuildWallRun(true, c, gx, gz + 1, degradation, walls, baseboards, outlets, slots, uvOffset);
                }
                if (IsWalledV(gx + 1, gz))
                {
                    var c = new Vector2((gx + 1) * SubCell - centerWorld.x, gz * SubCell + SubCell * 0.5f - centerWorld.z);
                    BuildWallRun(false, c, gx + 1, gz, degradation, walls, baseboards, outlets, slots, uvOffset);
                }
            }

            // Колонны на узлах сетки (юго-западный узел каждой ячейки — без дублей).
            for (int ix = 0; ix < CellsPerChunk; ix++)
            for (int iz = 0; iz < CellsPerChunk; iz++)
            {
                int nx = key.x * CellsPerChunk + ix;
                int nz = key.y * CellsPerChunk + iz;
                var world = new Vector3(nx * SubCell, 0f, nz * SubCell);
                if (HorizontalDist(world, 0f, 0f) < 3.5f) continue;
                if (Hash01(nx, nz, 606) >= 0.34f) continue;

                Vector3 local = world - centerWorld;
                walls.AddBox(new Vector3(local.x, CeilingHeight * 0.5f, local.z), new Vector3(0.5f, CeilingHeight, 0.5f), 2f, uvOffset);
                // Плинтус по всем четырём граням колонны.
                baseboards.AddBox(new Vector3(local.x, 0.055f, local.z + 0.27f), new Vector3(0.58f, 0.11f, 0.04f), 1f, uvOffset);
                baseboards.AddBox(new Vector3(local.x, 0.055f, local.z - 0.27f), new Vector3(0.58f, 0.11f, 0.04f), 1f, uvOffset);
                baseboards.AddBox(new Vector3(local.x + 0.27f, 0.055f, local.z), new Vector3(0.04f, 0.11f, 0.58f), 1f, uvOffset);
                baseboards.AddBox(new Vector3(local.x - 0.27f, 0.055f, local.z), new Vector3(0.04f, 0.11f, 0.58f), 1f, uvOffset);
                baseboards.AddBox(new Vector3(local.x, 0.125f, local.z + 0.28f), new Vector3(0.6f, 0.03f, 0.055f), 1f, uvOffset);
                baseboards.AddBox(new Vector3(local.x, 0.125f, local.z - 0.28f), new Vector3(0.6f, 0.03f, 0.055f), 1f, uvOffset);
                baseboards.AddBox(new Vector3(local.x + 0.28f, 0.125f, local.z), new Vector3(0.055f, 0.03f, 0.6f), 1f, uvOffset);
                baseboards.AddBox(new Vector3(local.x - 0.28f, 0.125f, local.z), new Vector3(0.055f, 0.03f, 0.6f), 1f, uvOffset);
            }

            BuildLamps(key, centerWorld, minX, minZ, degradation, rng, data, housing, tubesOn, tubesDead);
            BuildMoisture(key, centerWorld, minX, minZ, degradation, rng, wetFloor, ceilingStain, puddles, debris, hangingTiles, uvOffset);

            CreatePart(data, floor, _materials.Carpet, "Floor", false, true, true);
            CreatePart(data, wetFloor, _materials.WetCarpet, "WetCarpet", false, false, false);
            CreatePart(data, ceiling, _materials.CeilingTile, "Ceiling", false, true, false);
            CreatePart(data, rails, _materials.CeilingRail, "CeilingRails", false, false, false);
            CreatePart(data, walls, _materials.Wallpaper, "Walls", true, true, true);
            CreatePart(data, baseboards, _materials.Baseboard, "Baseboards", false, true, false);
            CreatePart(data, housing, _materials.LampHousing, "LampHousings", false, false, false);
            CreatePart(data, tubesOn, _materials.TubeOn, "LampTubesOn", false, false, false);
            CreatePart(data, tubesDead, _materials.TubeDead, "LampTubesDead", false, false, false);
            CreatePart(data, outlets, _materials.OutletPlastic, "Outlets", false, false, false);
            CreatePart(data, slots, _materials.DarkSlot, "OutletSlots", false, false, false);
            CreatePart(data, ceilingStain, _materials.CeilingStain, "CeilingStains", false, false, false);
            CreatePart(data, puddles, _materials.Puddle, "Puddles", false, false, false);
            CreatePart(data, debris, _materials.CeilingTile, "Debris", true, true, false);

            // Редкие провисшие плитки — отдельными вращающимися объектами на общем unit-box меше.
            for (int i = 0; i < hangingTiles.Count; i++)
            {
                var go = new GameObject("HangingTile");
                go.transform.SetParent(data.Root.transform, false);
                go.transform.localPosition = hangingTiles[i] + new Vector3(0.29f, -0.02f, 0.29f);
                go.transform.localRotation = Quaternion.Euler(7f + i * 3f, i * 23f, 5f);
                go.transform.localScale = new Vector3(0.58f, 0.018f, 0.58f);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = _unitBoxMesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = _materials.CeilingTile;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = true;
            }

            _chunks[key] = data;
            PanelsVersion++;
        }

        /// <summary>Одна стена 3 м по ребру сетки: цельная или с дверным проёмом + притолока, плинтусы, розетка.</summary>
        private void BuildWallRun(bool horizontal, Vector2 localCenter, int edgeA, int edgeB, float degradation,
            MeshBuilder walls, MeshBuilder baseboards, MeshBuilder outlets, MeshBuilder slots, Vector2 uvOffset)
        {
            float doorwayP = 0.30f - degradation * 0.06f;
            bool hasDoor = Hash01(edgeA, edgeB, 707) < doorwayP;
            float gapOffset = hasDoor ? Mathf.Lerp(-0.55f, 0.55f, Hash01(edgeA, edgeB, 808)) : 0f;

            // Куски стены вдоль оси: [start..end] в локальной координате ребра [-1.5..1.5].
            float a0, a1, b0, b1;
            if (hasDoor)
            {
                float g0 = gapOffset - DoorWidth * 0.5f;
                float g1 = gapOffset + DoorWidth * 0.5f;
                a0 = -SubCell * 0.5f; a1 = g0;
                b0 = g1; b1 = SubCell * 0.5f;
            }
            else
            {
                a0 = -SubCell * 0.5f; a1 = SubCell * 0.5f;
                b0 = b1 = 0f;
            }

            AddWallPiece(horizontal, localCenter, a0, a1, walls, baseboards, uvOffset);
            if (hasDoor)
            {
                AddWallPiece(horizontal, localCenter, b0, b1, walls, baseboards, uvOffset);

                // Притолока над проёмом: дверь читается объёмом, а не дыркой в плоскости.
                float lintelH = CeilingHeight - DoorHeight;
                Vector3 lintelCenter = horizontal
                    ? new Vector3(localCenter.x + gapOffset, DoorHeight + lintelH * 0.5f, localCenter.y)
                    : new Vector3(localCenter.x, DoorHeight + lintelH * 0.5f, localCenter.y + gapOffset);
                Vector3 lintelSize = horizontal
                    ? new Vector3(DoorWidth, lintelH, WallThickness)
                    : new Vector3(WallThickness, lintelH, DoorWidth);
                walls.AddBox(lintelCenter, lintelSize, 2f, uvOffset);
            }

            // Розетка: примерно на трети стен, высота 0.30 м, сторона и место — по хешу ребра.
            if (Hash01(edgeA, edgeB, 909) < 0.34f)
            {
                float side = Hash01(edgeA, edgeB, 1010) < 0.5f ? -1f : 1f;
                float along = Mathf.Lerp(-1.1f, 1.1f, Hash01(edgeA, edgeB, 1111));
                if (hasDoor && Mathf.Abs(along - gapOffset) < DoorWidth * 0.5f + 0.15f)
                    along = gapOffset > 0f ? gapOffset - DoorWidth * 0.5f - 0.4f : gapOffset + DoorWidth * 0.5f + 0.4f;

                along = Mathf.Clamp(along, -1.35f, 1.35f);
                Vector2 alongVec = horizontal ? new Vector2(1f, 0f) : new Vector2(0f, 1f);
                // Центр стены по перпендикуляру; конкретное смещение от грани добавляет Perp3D ниже.
                Vector2 outletXZ = localCenter + alongVec * along;

                Vector3 plateSize = horizontal ? new Vector3(0.12f, 0.12f, 0.018f) : new Vector3(0.018f, 0.12f, 0.12f);
                outlets.AddBox(new Vector3(outletXZ.x, 0.30f, outletXZ.y) + Perp3D(horizontal, side, WallThickness * 0.5f + 0.009f),
                    plateSize, 1f, uvOffset);

                for (int s = -1; s <= 1; s += 2)
                {
                    Vector2 slotXZ = outletXZ + alongVec * (s * 0.018f);
                    Vector3 slotSize = horizontal ? new Vector3(0.014f, 0.035f, 0.006f) : new Vector3(0.006f, 0.035f, 0.014f);
                    slots.AddBox(new Vector3(slotXZ.x, 0.30f, slotXZ.y) + Perp3D(horizontal, side, WallThickness * 0.5f + 0.021f),
                        slotSize, 1f, uvOffset);
                }
            }
        }

        private static Vector3 Perp3D(bool horizontalWall, float side, float distance)
        {
            return horizontalWall
                ? new Vector3(0f, 0f, side * distance)
                : new Vector3(side * distance, 0f, 0f);
        }

        /// <summary>Кусок стены между a0..a1 (вдоль ребра) + плинтус-профиль с обеих сторон.</summary>
        private void AddWallPiece(bool horizontal, Vector2 localCenter, float a0, float a1,
            MeshBuilder walls, MeshBuilder baseboards, Vector2 uvOffset)
        {
            float len = a1 - a0;
            if (len <= 0.01f) return;
            float mid = (a0 + a1) * 0.5f;

            Vector3 wallCenter = horizontal
                ? new Vector3(localCenter.x + mid, CeilingHeight * 0.5f, localCenter.y)
                : new Vector3(localCenter.x, CeilingHeight * 0.5f, localCenter.y + mid);
            Vector3 wallSize = horizontal
                ? new Vector3(len, CeilingHeight, WallThickness)
                : new Vector3(WallThickness, CeilingHeight, len);
            walls.AddBox(wallCenter, wallSize, 2f, uvOffset);

            for (int s = -1; s <= 1; s += 2)
            {
                float side = s;
                // Основной плинтус: высота 0.11, выступает на ~2 см от грани стены.
                Vector3 mainCenter = horizontal
                    ? new Vector3(localCenter.x + mid, 0.055f, localCenter.y + side * (WallThickness * 0.5f + 0.011f))
                    : new Vector3(localCenter.x + side * (WallThickness * 0.5f + 0.011f), 0.055f, localCenter.y + mid);
                Vector3 mainSize = horizontal ? new Vector3(len, 0.11f, 0.042f) : new Vector3(0.042f, 0.11f, len);
                baseboards.AddBox(mainCenter, mainSize, 1f, uvOffset);

                // Верхняя полка профиля: уже и выступает чуть сильнее — на плинтусе ложится свет/тень.
                Vector3 beadCenter = horizontal
                    ? new Vector3(localCenter.x + mid, 0.125f, localCenter.y + side * (WallThickness * 0.5f + 0.017f))
                    : new Vector3(localCenter.x + side * (WallThickness * 0.5f + 0.017f), 0.125f, localCenter.y + mid);
                Vector3 beadSize = horizontal ? new Vector3(len, 0.03f, 0.056f) : new Vector3(0.056f, 0.03f, len);
                baseboards.AddBox(beadCenter, beadSize, 1f, uvOffset);
            }
        }

        // ------------------------------------------------------------------ лампы

        private void BuildLamps(Vector2Int key, Vector3 centerWorld, float minX, float minZ, float degradation,
            System.Random rng, ChunkData data, MeshBuilder housing, MeshBuilder tubesOn, MeshBuilder tubesDead)
        {
            float deadP = Mathf.Lerp(0.04f, 0.36f, degradation);
            float flickerP = Mathf.Lerp(0.08f, 0.28f, degradation);
            float partialP = 0.10f;
            if (deadP + flickerP + partialP > 0.85f) flickerP = Mathf.Max(0f, 0.85f - deadP - partialP);

            for (int ix = 0; ix < CellsPerChunk; ix++)
            for (int iz = 0; iz < CellsPerChunk; iz++)
            {
                int gx = key.x * CellsPerChunk + ix;
                int gz = key.y * CellsPerChunk + iz;
                float worldX = minX + SubCell * 0.5f + ix * SubCell;
                float worldZ = minZ + SubCell * 0.5f + iz * SubCell;
                var local = new Vector3(worldX - centerWorld.x, 0f, worldZ - centerWorld.z);
                bool longX = Hash01(gx, gz, 1212) < 0.5f;

                double roll = rng.NextDouble();
                PanelState state =
                    roll < deadP ? PanelState.Dead :
                    roll < deadP + flickerP ? PanelState.Flicker :
                    roll < deadP + flickerP + partialP ? PanelState.Partial :
                    PanelState.Stable;

                int seed = unchecked((int)HashCoords(gx, gz, WorldSeed ^ 0x51AB));
                var record = new PanelRecord
                {
                    Position = new Vector3(worldX, CeilingHeight - 0.12f, worldZ),
                    ChunkKey = key,
                    State = state,
                    Seed = seed,
                    Phase = (float)rng.NextDouble(),
                    BaseIntensity = state == PanelState.Dead ? 0f :
                        state == PanelState.Partial ? 0.65f :
                        Mathf.Lerp(1.05f, 0.4f, degradation)
                };
                _panels.Add(record);

                BuildFixture(local, longX, state, seed, record.Phase, data, housing, tubesOn, tubesDead);
            }
        }

        /// <summary>
        /// Объёмный светильник-лоток вместо плоской «белой панели»: корпус-трей с бортами,
        /// кромка по морде, торцевые держатели и три настоящие трубки-цилиндра внутри.
        /// Мигающие трубки — отдельный меш с клоном материала (эмиссия анимируется ригом).
        /// </summary>
        private void BuildFixture(Vector3 localCenter, bool longX, PanelState state, int seed, float phase,
            ChunkData data, MeshBuilder housing, MeshBuilder tubesOn, MeshBuilder tubesDead)
        {
            const float L = 1.3f;
            const float W = 0.36f;
            Vector3 A = longX ? Vector3.right : Vector3.forward;
            Vector3 P = longX ? Vector3.forward : Vector3.right;

            void Box(MeshBuilder b, float along, float perp, float y, float sizeAlong, float sizePerp, float sizeY)
            {
                Vector3 c = localCenter + A * along + P * perp + Vector3.up * y;
                Vector3 size = longX
                    ? new Vector3(sizeAlong, sizeY, sizePerp)
                    : new Vector3(sizePerp, sizeY, sizeAlong);
                b.AddBox(c, size, 1f);
            }

            float rimY = CeilingHeight - 0.048f;
            // Боковые и торцевые стенки лотка (уходят вверх в запотолочное пространство).
            Box(housing, 0f, -(W * 0.5f - 0.013f), CeilingHeight + 0.008f, L, 0.026f, 0.115f);
            Box(housing, 0f, +(W * 0.5f - 0.013f), CeilingHeight + 0.008f, L, 0.026f, 0.115f);
            Box(housing, -(L * 0.5f - 0.013f), 0f, CeilingHeight + 0.008f, 0.026f, W, 0.115f);
            Box(housing, +(L * 0.5f - 0.013f), 0f, CeilingHeight + 0.008f, 0.026f, W, 0.115f);
            // Верхняя крышка лотка.
            Box(housing, 0f, 0f, CeilingHeight + 0.068f, L, W, 0.02f);
            // Нижняя кромка-ободок по морде — даёт светильнику «рамку», ловит тень.
            Box(housing, 0f, -(W * 0.5f - 0.023f), rimY, L, 0.046f, 0.018f);
            Box(housing, 0f, +(W * 0.5f - 0.023f), rimY, L, 0.046f, 0.018f);
            Box(housing, -(L * 0.5f - 0.023f), 0f, rimY, 0.046f, W, 0.018f);
            Box(housing, +(L * 0.5f - 0.023f), 0f, rimY, 0.046f, W, 0.018f);

            float[] tubePerps = { -0.105f, 0f, 0.105f };
            float tubeY = CeilingHeight - 0.03f;
            float tubeLen = L - 0.16f;

            // Держатели трубок на концах.
            for (int t = 0; t < tubePerps.Length; t++)
            {
                Box(housing, -(L * 0.5f - 0.085f), tubePerps[t], CeilingHeight - 0.012f, 0.045f, 0.045f, 0.055f);
                Box(housing, +(L * 0.5f - 0.085f), tubePerps[t], CeilingHeight - 0.012f, 0.045f, 0.045f, 0.055f);
            }

            MeshBuilder flickerBuilder = null;
            Material flickerMaterial = null;
            if (state == PanelState.Flicker)
            {
                flickerMaterial = new Material(_materials.TubeOn) { name = "Level0_TubeFlicker" };
                data.ClonedMaterials.Add(flickerMaterial);
                flickerBuilder = new MeshBuilder();
                var lamp = new FlickerLamp { Material = flickerMaterial, Seed = seed, Phase = phase };
                data.FlickerLamps.Add(lamp);
                _flickerLamps.Add(lamp);
            }

            for (int t = 0; t < tubePerps.Length; t++)
            {
                Vector3 tubeCenter = localCenter + P * tubePerps[t] + Vector3.up * tubeY;
                bool dead = state == PanelState.Dead || (state == PanelState.Partial && t == 1);
                if (state == PanelState.Flicker)
                {
                    flickerBuilder.AddCylinder(tubeCenter, A, tubeLen, 0.016f, 12, 0.4f);
                }
                else if (dead)
                {
                    tubesDead.AddCylinder(tubeCenter, A, tubeLen, 0.016f, 12, 0.4f);
                }
                else
                {
                    tubesOn.AddCylinder(tubeCenter, A, tubeLen, 0.016f, 12, 0.4f);
                }
            }

            if (flickerBuilder != null && flickerBuilder.VertexCount > 0)
            {
                Mesh mesh = flickerBuilder.Build("LampTubesFlicker");
                data.Meshes.Add(mesh);
                var go = new GameObject("LampFlicker");
                go.transform.SetParent(data.Root.transform, false);
                var filter = go.AddComponent<MeshFilter>();
                filter.sharedMesh = mesh;
                var renderer = go.AddComponent<MeshRenderer>();
                renderer.sharedMaterial = flickerMaterial;
                renderer.shadowCastingMode = ShadowCastingMode.Off;
                renderer.receiveShadows = false;
            }
        }

        // ------------------------------------------------------------------ влага и повреждения

        private void BuildMoisture(Vector2Int key, Vector3 centerWorld, float minX, float minZ, float degradation,
            System.Random rng, MeshBuilder wetFloor, MeshBuilder ceilingStain, MeshBuilder puddles,
            MeshBuilder debris, List<Vector3> hangingTiles, Vector2 uvOffset)
        {
            // Влажное прожатие ковра вокруг протечек и просто сырые пятна.
            for (int i = 0; i < 3; i++)
            {
                if (rng.NextDouble() > 0.22f + degradation * 0.5f) continue;
                float lx = (float)(rng.NextDouble() * 10.0 - 5.0);
                float lz = (float)(rng.NextDouble() * 10.0 - 5.0);
                float radius = 0.8f + (float)rng.NextDouble() * 1.6f;
                float rot = (float)rng.NextDouble() * Mathf.PI;
                var pts = MakeBlobPoints(radius, 1.25f, rot, rng);
                wetFloor.AddPolygonXZ(new Vector3(lx, 0.006f, lz), pts, 1.5f, uvOffset, true);
            }

            // Протечки: пятно/повреждённая плитка на потолке и лужа строго под ней.
            int leaks = 0;
            if (degradation > 0.2f && rng.NextDouble() < 0.35f + degradation * 0.6f) leaks++;
            if (degradation > 0.52f && rng.NextDouble() < degradation * 0.55f) leaks++;
            if (degradation > 0.78f && rng.NextDouble() < 0.4f) leaks++;

            for (int i = 0; i < leaks; i++)
            {
                float lx = (float)(rng.NextDouble() * 10.4 - 5.2);
                float lz = (float)(rng.NextDouble() * 10.4 - 5.2);
                float stainR = 0.55f + degradation * 0.8f + (float)rng.NextDouble() * 0.4f;
                float rot = (float)rng.NextDouble() * Mathf.PI;

                var stainPts = MakeBlobPoints(stainR, 1.2f, rot, rng);
                ceilingStain.AddPolygonXZ(new Vector3(lx, CeilingHeight - 0.013f, lz), stainPts, 3.6f, uvOffset, false);

                float puddleR = stainR * (0.75f + (float)rng.NextDouble() * 0.35f);
                var puddlePts = MakeBlobPoints(puddleR, 1.35f, rot, rng);
                puddles.AddPolygonXZ(new Vector3(lx, 0.012f, lz), puddlePts, 1.2f, uvOffset, true);

                // Упавшая плитка часто лежит рядом с лужей.
                if (rng.NextDouble() < 0.55f)
                {
                    float tx = lx + (float)(rng.NextDouble() - 0.5) * 1.6f;
                    float tz = lz + (float)(rng.NextDouble() - 0.5) * 1.6f;
                    debris.AddBox(new Vector3(tx, 0.011f, tz), new Vector3(0.58f, 0.022f, 0.58f), 3.6f, uvOffset);
                }
                if (rng.NextDouble() < 0.4f) hangingTiles.Add(new Vector3(lx, CeilingHeight - 0.06f, lz));
            }

            // Провисшие/залитые плитки без протечки — пятна глубже в уровень.
            if (rng.NextDouble() < degradation * 0.7f)
            {
                int tileX = rng.Next(20);
                int tileZ = rng.Next(20);
                float tx = -ChunkSize * 0.5f + tileX * 0.6f + 0.3f;
                float tz = -ChunkSize * 0.5f + tileZ * 0.6f + 0.3f;
                ceilingStain.AddBox(new Vector3(tx, CeilingHeight - 0.014f, tz), new Vector3(0.58f, 0.028f, 0.58f), 3.6f, uvOffset);
                if (rng.NextDouble() < 0.35f) hangingTiles.Add(new Vector3(tx, CeilingHeight - 0.06f, tz));
            }
        }

        private static List<Vector2> MakeBlobPoints(float radius, float elong, float rot, System.Random rng)
        {
            var pts = new List<Vector2>();
            int sides = 14;
            float ph1 = (float)rng.NextDouble() * 6.283f;
            float ph2 = (float)rng.NextDouble() * 6.283f;
            float ph3 = (float)rng.NextDouble() * 6.283f;
            float cosR = Mathf.Cos(rot);
            float sinR = Mathf.Sin(rot);
            for (int s = 0; s < sides; s++)
            {
                float a = s / (float)sides * Mathf.PI * 2f;
                float wobble = 0.82f + 0.15f * Mathf.Sin(3f * a + ph1) + 0.09f * Mathf.Sin(5f * a + ph2)
                             + 0.05f * Mathf.Sin(8f * a + ph3);
                float px = Mathf.Cos(a) * radius * wobble * elong;
                float pz = Mathf.Sin(a) * radius * wobble;
                pts.Add(new Vector2(px * cosR + pz * sinR, -px * sinR + pz * cosR));
            }
            return pts;
        }

        // ------------------------------------------------------------------ служебное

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
            for (int i = 0; i < _flickerLamps.Count; i++)
            {
                FlickerLamp f = _flickerLamps[i];
                if (f.Material == null) continue;
                float v = FlickerCurve.Evaluate(f.Seed, f.Phase, Time.time);
                f.Material.SetColor("_EmissionColor",
                    new Color(FlickerEmission.r * FlickerEmissionIntensity * v,
                              FlickerEmission.g * FlickerEmissionIntensity * v,
                              FlickerEmission.b * FlickerEmissionIntensity * v, 1f));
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

        private static float HorizontalDist(Vector3 a, float x, float z)
        {
            float dx = a.x - x;
            float dz = a.z - z;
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

        private float Hash01(int a, int b, int salt)
        {
            unchecked
            {
                int seed = WorldSeed ^ (salt * 0x27d4eb2d);
                return (HashCoords(a, b, seed) & 0xFFFFFFu) * (1f / 16777216f);
            }
        }
    }
}
