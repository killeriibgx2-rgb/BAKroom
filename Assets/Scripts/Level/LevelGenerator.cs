using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using BAKroom.Core;
using BAKroom.Player;

namespace BAKroom.Level
{
    /// <summary>
    /// Процедурный Level 0: бесконечная сетка помещений с дверными проёмами,
    /// жёлтые стены, мигающие света, лужи (отражения), давление по глубине —
    /// чем дальше от старта, тем темнее, больше плесени и жути, меньше света.
    /// Уровни бесконечны, генерация по требованию вокруг игрока.
    /// </summary>
    public class LevelGenerator : MonoBehaviour
    {
        [Header("Разметка")]
        public float CellSize = 24f;
        public float WallHeight = 5f;
        public float DoorWidth = 4f;

        [Header("Цвета и атмосфера")]
        public Color SurfaceColor = new Color(0.86f, 0.72f, 0.38f);
        public Color DeepSurfaceColor = new Color(0.30f, 0.34f, 0.20f);
        public Color FloorColor = new Color(0.55f, 0.50f, 0.36f);
        public Color DeepFloorColor = new Color(0.18f, 0.20f, 0.14f);
        public Color CeilingColor = new Color(0.72f, 0.64f, 0.32f);
        public Color DeepCeilingColor = new Color(0.16f, 0.18f, 0.10f);

        [Header("Глубина (давление)")]
        public float DepthScale = 60f;

        private PlayerController _player;
        private Material _wallMat, _floorMat, _ceilMat, _doorMat, _puddleMat;
        private GameObject _root;
        private Dictionary<Vector2Int, GameObject> _cells = new Dictionary<Vector2Int, GameObject>();
        private Dictionary<Vector2Int, ReflectionProbe> _probes = new Dictionary<Vector2Int, ReflectionProbe>();
        private HashSet<Vector2Int> _active = new HashSet<Vector2Int>();
        private Vector2Int _lastProbeCell = new Vector2Int(int.MinValue, int.MinValue);

        public float Depth => _player != null
            ? Mathf.Clamp(Vector3.Distance(_player.transform.position, Vector3.zero) / DepthScale, 0f, 1f)
            : 0f;

        private void Awake()
        {
            _root = new GameObject("LevelRoot");
            transform.SetParent(_root.transform);

            _wallMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _floorMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _ceilMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _doorMat = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _puddleMat = new Material(Shader.Find("BAKroom/Puddle"));

            // Прозрачная вода без теней, чтобы лужи читались как отражения.
            _puddleMat.SetFloat("_Metallic", 0f);
            _puddleMat.SetFloat("_Smoothness", 0.1f);
        }

        public void Init(PlayerController player)
        {
            _player = player;
            GenerateAround(Vector2Int.Zero, 1);
        }

        private void Update()
        {
            if (_player == null) return;
            Vector2Int center = CellOf(_player.transform.position);
            GenerateAround(center, 2);
            CullFar(center);

            // Обновляем отражения проб в клетке игрока (и соседних), чтобы лужи читались
            if (QualityTier.ReflectionsEnabled && center != _lastProbeCell)
            {
                _lastProbeCell = center;
                RefreshProbes(center, 1);
            }
        }

        private void RefreshProbes(Vector2Int center, int radius)
        {
            for (int dx = -radius; dx <= radius; dx++)
                for (int dz = -radius; dz <= radius; dz++)
                {
                    Vector2Int key = center + new Vector2Int(dx, dz);
                    if (_probes.TryGetValue(key, out var probe) && probe != null)
                        probe.RenderProbe();
                }
        }

        private Vector2Int CellOf(Vector3 pos) =>
            new Vector2Int(Mathf.FloorToInt(pos.x / CellSize), Mathf.FloorToInt(pos.z / CellSize));

        private void GenerateAround(Vector2Int center, int radius)
        {
            for (int dx = -radius; dx <= radius; dx++)
                for (int dz = -radius; dz <= radius; dz++)
                {
                    Vector2Int key = center + new Vector2Int(dx, dz);
                    if (_cells.ContainsKey(key)) continue;
                    BuildCell(key);
                }
        }

        private void CullFar(Vector2Int center)
        {
            List<Vector2Int> toRemove = null;
            foreach (var key in _active)
            {
                if (Vector2Int.Distance(key, center) > 3)
                {
                    toRemove ??= new List<Vector2Int>();
                    toRemove.Add(key);
                }
            }
            if (toRemove != null)
            {
                foreach (var key in toRemove)
                {
                    _active.Remove(key);
                    _probes.Remove(key);
                    if (_cells.TryGetValue(key, out var go)) Destroy(go);
                    _cells.Remove(key);
                }
            }
        }

        private void BuildCell(Vector2Int key)
        {
            float depth = Mathf.Clamp(Mathf.Max(Mathf.Abs(key.x), Mathf.Abs(key.z)) * CellSize / DepthScale, 0f, 1f);
            Vector3 center = new Vector3(key.x * CellSize + CellSize / 2f, 0f, key.z * CellSize + CellSize / 2f);

            var go = new GameObject($"Cell_{key.x}_{key.z}");
            go.transform.SetParent(_root.transform);
            go.transform.position = center;

            Color wall = Color.Lerp(SurfaceColor, DeepSurfaceColor, depth);
            Color floor = Color.Lerp(FloorColor, DeepFloorColor, depth);
            Color ceil = Color.Lerp(CeilingColor, DeepCeilingColor, depth);

            // Клонируем матerialы на клетку — иначе общий матerial перекрашивал бы все ячейки
            var wallMat = new Material(_wallMat) { color = wall };
            wallMat.SetFloat("_Metallic", 0f);
            wallMat.SetFloat("_Smoothness", 0.7f);
            var floorMat = new Material(_floorMat) { color = floor };
            floorMat.SetFloat("_Metallic", 0f);
            floorMat.SetFloat("_Smoothness", 0.5f);
            var ceilMat = new Material(_ceilMat) { color = ceil };
            ceilMat.SetFloat("_Metallic", 0f);
            ceilMat.SetFloat("_Smoothness", 0.7f);
            var doorMat = new Material(_doorMat) { color = Color.Lerp(new Color(0.4f, 0.35f, 0.2f), new Color(0.12f, 0.14f, 0.08f), depth) };
            doorMat.SetFloat("_Metallic", 0f);
            doorMat.SetFloat("_Smoothness", 0.5f);

            // Пол и потолок
            AddQuad(go, Vector3.zero, new Vector3(CellSize, 1f, CellSize), Vector3.up, floorMat, 0.05f);
            AddQuad(go, new Vector3(0f, WallHeight, 0f), new Vector3(CellSize, 1f, CellSize), Vector3.down, ceilMat, 0.05f);

            // Стены с дверными проёмами на всех 4 сторонах
            float half = CellSize / 2f;
            float seg = (CellSize - DoorWidth) / 2f;

            // +X / -X стены (длина по Z)
            AddWall(go, new Vector3(half, WallHeight / 2f, -half + seg / 2f + DoorWidth / 2f),
                new Vector3(0.4f, WallHeight, seg), wallMat);
            AddWall(go, new Vector3(half, WallHeight / 2f, half - seg / 2f - DoorWidth / 2f),
                new Vector3(0.4f, WallHeight, seg), wallMat);
            AddWall(go, new Vector3(-half, WallHeight / 2f, -half + seg / 2f + DoorWidth / 2f),
                new Vector3(0.4f, WallHeight, seg), wallMat);
            AddWall(go, new Vector3(-half, WallHeight / 2f, half - seg / 2f - DoorWidth / 2f),
                new Vector3(0.4f, WallHeight, seg), wallMat);

            // +Z / -Z стены (длина по X)
            AddWall(go, new Vector3(-half + seg / 2f + DoorWidth / 2f, WallHeight / 2f, half),
                new Vector3(seg, WallHeight, 0.4f), wallMat);
            AddWall(go, new Vector3(half - seg / 2f - DoorWidth / 2f, WallHeight / 2f, half),
                new Vector3(seg, WallHeight, 0.4f), wallMat);
            AddWall(go, new Vector3(-half + seg / 2f + DoorWidth / 2f, WallHeight / 2f, -half),
                new Vector3(seg, WallHeight, 0.4f), wallMat);
            AddWall(go, new Vector3(half - seg / 2f - DoorWidth / 2f, WallHeight / 2f, -half),
                new Vector3(seg, WallHeight, 0.4f), wallMat);

            // Двери-заглушки (визуально закрытые проёмы в deeper зоне)
            if (depth > 0.55f && UnityEngine.Random.value < 0.5f)
            {
                AddWall(go, new Vector3(0f, WallHeight / 2f, half),
                    new Vector3(DoorWidth, WallHeight, 0.2f), doorMat);
            }

            // Освещение: потолочная лампа, интенсивность по глубине, мигание
            var lightGo = new GameObject("Lamp");
            lightGo.transform.SetParent(go.transform);
            lightGo.transform.position = new Vector3(0f, WallHeight - 0.2f, 0f);
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Point;
            light.range = CellSize * 0.9f * QualityTier.LightRangeMultiplier;
            light.intensity = Mathf.Lerp(2.2f, 0.45f, depth);
            light.shadows = LightShadows.None;
            lightGo.AddComponent<FlickerLight>().Init(light, Mathf.Lerp(QualityTier.FlickerBase, 0.8f, depth));

            // Лужи (отражения) — влажный пол, плотность по качеству и глубине
            if (UnityEngine.Random.value < QualityTier.PuddleDensity * (0.4f + depth))
            {
                float ps = UnityEngine.Random.Range(2f, 5f);
                var puddle = AddQuad(go,
                    new Vector3(UnityEngine.Random.Range(-3f, 3f), 0.04f, UnityEngine.Random.Range(-3f, 3f)),
                    new Vector3(ps, 1f, ps), Vector3.up, _puddleMat, 0.02f, true);
                puddle.name = "Puddle";
            }

            // Отражение для луж и металлических поверхностей (ультра/высокие)
            if (QualityTier.ReflectionsEnabled)
            {
                var probe = go.AddComponent<ReflectionProbe>();
                probe.size = CellSize;
                probe.refreshMode = ReflectionProbeRefreshMode.ViaScripting;
                probe.mode = ReflectionProbeMode.Realtime;
                _probes[key] = probe;
            }

            // Аккумуляторы — разбросаны по клетке, чтобы было что находить
            if (UnityEngine.Random.value < 0.18f)
            {
                var bat = new GameObject("Battery");
                bat.transform.SetParent(go.transform);
                bat.transform.localPosition = new Vector3(
                    UnityEngine.Random.Range(-3.5f, 3.5f), 0.8f,
                    UnityEngine.Random.Range(-3.5f, 3.5f));
                var batCollider = bat.AddComponent<BoxCollider>();
                batCollider.size = new Vector3(1.4f, 1.4f, 1.4f);
                batCollider.isTrigger = true;
                var batComp = bat.AddComponent<BatteryPickup>();
                batComp.RefillAmount = UnityEngine.Random.Range(35f, 60f);
                var batLight = bat.AddComponent<Light>();
                batLight.type = LightType.Point;
                batLight.range = 5f;
                batLight.intensity = 1.2f;
                batLight.color = new Color(0.7f, 0.85f, 0.4f);
                var rend = bat.AddComponent<MeshRenderer>();
                rend.material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { color = new Color(0.5f, 0.6f, 0.2f) };
            }

            _cells[key] = go;
            _active.Add(key);
        }

        private GameObject AddQuad(GameObject parent, Vector3 localPos, Vector3 size, Vector3 up, Material mat, float y, bool noCollider = false)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Quad);
            go.name = "Quad";
            go.transform.SetParent(parent.transform);
            go.transform.localPosition = localPos;
            go.transform.localScale = new Vector3(size.x, size.y, size.z);
            go.transform.rotation = Quaternion.FromToRotation(Vector3.forward, up);
            var r = go.GetComponent<Renderer>();
            r.material = mat;
            if (noCollider) go.GetComponent<Collider>().enabled = false;
            return go;
        }

        private void AddWall(GameObject parent, Vector3 localPos, Vector3 size, Material mat)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = "Wall";
            go.transform.SetParent(parent.transform);
            go.transform.localPosition = localPos;
            go.transform.localScale = size;
            var r = go.GetComponent<Renderer>();
            r.material = mat;
        }
    }
}
