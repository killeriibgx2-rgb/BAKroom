using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BAKroom.Level
{
    /// <summary>
    /// Builder merged-геометрии чанков: собирает объёмные примитивы (стены-боксы,
    /// плинтусы профилем, трубы ламп-цилиндры, плоскости пола/потолка) в несколько
    /// мешей по материалам вместо сотен GameObject'ов. Это резко снижает draw calls
    /// и убирает случайные пересечения плоскостей (z-fighting), потому что размеры
    /// задаются точно.
    ///
    /// UV боксов привязываются к мировым координатам (uvWorldOffset), поэтому
    /// текстуры стен/пола не «прыгают» на границах чанков.
    /// </summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<int> _indices = new List<int>();

        public int VertexCount => _vertices.Count;

        /// <summary>Четырёхугольник: center — центр, axisU/axisV — направления сторон (нормаль = U×V).</summary>
        public void AddQuad(Vector3 center, Vector3 axisU, Vector3 axisV, float width, float height,
            float uvScaleU = 1f, float uvScaleV = 1f, Vector2 uvOrigin = default)
        {
            Vector3 u = axisU.normalized;
            Vector3 v = axisV.normalized;
            Vector3 n = Vector3.Cross(u, v).normalized;
            Vector3 du = u * (width * 0.5f);
            Vector3 dv = v * (height * 0.5f);

            int start = _vertices.Count;
            _vertices.Add(center - du - dv);
            _vertices.Add(center + du - dv);
            _vertices.Add(center + du + dv);
            _vertices.Add(center - du + dv);

            for (int i = 0; i < 4; i++) _normals.Add(n);

            float uw = width / Mathf.Max(0.0001f, uvScaleU);
            float vh = height / Mathf.Max(0.0001f, uvScaleV);
            _uvs.Add(uvOrigin + new Vector2(0f, 0f));
            _uvs.Add(uvOrigin + new Vector2(uw, 0f));
            _uvs.Add(uvOrigin + new Vector2(uw, vh));
            _uvs.Add(uvOrigin + new Vector2(0f, vh));

            _indices.Add(start);
            _indices.Add(start + 1);
            _indices.Add(start + 2);
            _indices.Add(start);
            _indices.Add(start + 2);
            _indices.Add(start + 3);
        }

        /// <summary>
        /// Объёмный бокс (стена, плинтус, корпус светильника, плитка). Размер — полный,
        /// центр — геометрический. uvWorldOffset (мировой минимум чанка) нужен,
        /// чтобы UV стыковались между соседними чанками.
        /// </summary>
        public void AddBox(Vector3 center, Vector3 size, float uvScale = 3f, Vector2 uvWorldOffset = default)
        {
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;
            float inv = 1f / Mathf.Max(0.0001f, uvScale);
            Vector3 w = center + new Vector3(uvWorldOffset.x, 0f, uvWorldOffset.y);

            // +Z
            AddQuad(center + new Vector3(0f, 0f, hz), Vector3.right, Vector3.up, size.x, size.y,
                uvScale, uvScale, new Vector2((w.x - hx) * inv, (center.y - hy) * inv));
            // -Z
            AddQuad(center + new Vector3(0f, 0f, -hz), Vector3.left, Vector3.up, size.x, size.y,
                uvScale, uvScale, new Vector2((w.x + hx) * inv, (center.y - hy) * inv));
            // +X
            AddQuad(center + new Vector3(hx, 0f, 0f), Vector3.back, Vector3.up, size.z, size.y,
                uvScale, uvScale, new Vector2((w.z + hz) * inv, (center.y - hy) * inv));
            // -X
            AddQuad(center + new Vector3(-hx, 0f, 0f), Vector3.forward, Vector3.up, size.z, size.y,
                uvScale, uvScale, new Vector2((w.z - hz) * inv, (center.y - hy) * inv));
            // +Y
            AddQuad(center + new Vector3(0f, hy, 0f), Vector3.right, Vector3.back, size.x, size.z,
                uvScale, uvScale, new Vector2((w.x - hx) * inv, (w.z + hz) * inv));
            // -Y
            AddQuad(center + new Vector3(0f, -hy, 0f), Vector3.right, Vector3.forward, size.x, size.z,
                uvScale, uvScale, new Vector2((w.x - hx) * inv, (w.z - hz) * inv));
        }

        /// <summary>
        /// Цилиндр вдоль оси axis (люминисцентная трубка): боковая поверхность + торцевые крышки.
        /// Концы трубки обычно закрыты держателями, но крышки стоят на случай вида сбоку.
        /// </summary>
        public void AddCylinder(Vector3 center, Vector3 axis, float length, float radius,
            int radialSegments = 12, float uvScale = 0.5f)
        {
            if (radialSegments < 6) radialSegments = 6;
            Vector3 a = axis.normalized;
            Vector3 helper = Mathf.Abs(a.y) > 0.9f ? Vector3.right : Vector3.up;
            Vector3 u = Vector3.Cross(a, helper).normalized;
            Vector3 v = Vector3.Cross(u, a).normalized;
            Vector3 half = a * (length * 0.5f);
            float inv = 1f / Mathf.Max(0.0001f, uvScale);

            var ringStart = center - half;
            var ringEnd = center + half;

            int sideStart = _vertices.Count;
            for (int i = 0; i <= radialSegments; i++)
            {
                float ang = i / (float)radialSegments * Mathf.PI * 2f;
                Vector3 dir = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
                _vertices.Add(ringStart + dir * radius);
                _normals.Add(dir);
                _uvs.Add(new Vector2(ang * radius * inv, 0f));
                _vertices.Add(ringEnd + dir * radius);
                _normals.Add(dir);
                _uvs.Add(new Vector2(ang * radius * inv, length * inv));
            }
            for (int i = 0; i < radialSegments; i++)
            {
                int b0 = sideStart + i * 2;
                int b1 = sideStart + i * 2 + 1;
                int b2 = sideStart + i * 2 + 2;
                int b3 = sideStart + i * 2 + 3;
                _indices.Add(b0);
                _indices.Add(b1);
                _indices.Add(b2);
                _indices.Add(b1);
                _indices.Add(b3);
                _indices.Add(b2);
            }

            AddCap(ringStart, -a, u, v, radius, radialSegments, inv);
            AddCap(ringEnd, a, u, v, radius, radialSegments, inv);
        }

        private void AddCap(Vector3 capCenter, Vector3 capNormal, Vector3 u, Vector3 v,
            float radius, int radialSegments, float inv)
        {
            int centerIndex = _vertices.Count;
            _vertices.Add(capCenter);
            _normals.Add(capNormal);
            _uvs.Add(new Vector2(capCenter.x * inv, capCenter.z * inv));

            int ringStart = _vertices.Count;
            for (int i = 0; i < radialSegments; i++)
            {
                float ang = i / (float)radialSegments * Mathf.PI * 2f;
                Vector3 dir = u * Mathf.Cos(ang) + v * Mathf.Sin(ang);
                _vertices.Add(capCenter + dir * radius);
                _normals.Add(capNormal);
                _uvs.Add(new Vector2((capCenter.x + dir.x * radius) * inv,
                                     (capCenter.z + dir.z * radius) * inv));
            }
            for (int i = 0; i < radialSegments; i++)
            {
                int cur = ringStart + i;
                int next = ringStart + (i + 1) % radialSegments;
                // Порядок зависит от направления нормали крышки; крышки трубок мелкие,
                // допустима любая ориентация — главное, что нормаль честная.
                if (capNormal == Vector3.Cross(u, v) || Vector3.Dot(capNormal, Vector3.Cross(u, v)) > 0f)
                {
                    _indices.Add(centerIndex);
                    _indices.Add(next);
                    _indices.Add(cur);
                }
                else
                {
                    _indices.Add(centerIndex);
                    _indices.Add(cur);
                    _indices.Add(next);
                }
            }
        }

        /// <summary>
        /// Плоский многоугольник (лужи, влажные пятна, пятна на потолке). Точки — XZ.
        /// facingUp=false разворачивает нормаль вниз (потолочные пятна).
        /// </summary>
        public void AddPolygonXZ(Vector3 center, IList<Vector2> points, float uvScale,
            Vector2 uvWorldOffset, bool facingUp = true)
        {
            if (points == null || points.Count < 3) return;
            int start = _vertices.Count;
            float inv = 1f / Mathf.Max(0.0001f, uvScale);
            Vector3 n = facingUp ? Vector3.up : Vector3.down;
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = center + new Vector3(points[i].x, 0f, points[i].y);
                _vertices.Add(p);
                _normals.Add(n);
                _uvs.Add(new Vector2((uvWorldOffset.x + p.x) * inv, (uvWorldOffset.y + p.z) * inv));
            }
            for (int i = 1; i < points.Count - 1; i++)
            {
                if (facingUp)
                {
                    _indices.Add(start);
                    _indices.Add(start + i + 1);
                    _indices.Add(start + i);
                }
                else
                {
                    _indices.Add(start);
                    _indices.Add(start + i);
                    _indices.Add(start + i + 1);
                }
            }
        }

        public Mesh Build(string meshName)
        {
            var mesh = new Mesh { name = meshName };
            if (_vertices.Count == 0) return mesh;
            mesh.indexFormat = IndexFormat.UInt32;
            mesh.SetVertices(_vertices);
            mesh.SetNormals(_normals);
            mesh.SetUVs(0, _uvs);
            mesh.SetIndices(_indices, MeshTopology.Triangles, 0);
            // Касательные нужны URP Lit для normal maps (ковёр/обои/плитка — с сайтов, с нормалями).
            mesh.RecalculateTangents();
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
