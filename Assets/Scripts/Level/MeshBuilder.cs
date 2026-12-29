using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace BAKroom.Level
{
    /// <summary>
    /// Маленький builder для процедурных чанков: собирает геометрию чанка в несколько
    /// мешей по материалам вместо сотен примитивов. Это резко снижает draw calls и убирает
    /// случайные пересечения плоскостей (z-fighting), потому что размеры задаются точно.
    /// </summary>
    public sealed class MeshBuilder
    {
        private readonly List<Vector3> _vertices = new List<Vector3>();
        private readonly List<Vector3> _normals = new List<Vector3>();
        private readonly List<Vector2> _uvs = new List<Vector2>();
        private readonly List<int> _indices = new List<int>();

        public int VertexCount => _vertices.Count;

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

        public void AddBox(Vector3 center, Vector3 size, float uvScale = 3f)
        {
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;
            float inv = 1f / Mathf.Max(0.0001f, uvScale);

            // +Z
            AddQuad(center + new Vector3(0f, 0f, hz), Vector3.right, Vector3.up, size.x, size.y,
                uvScale, uvScale, new Vector2((center.x - hx) * inv, (center.y - hy) * inv));
            // -Z
            AddQuad(center + new Vector3(0f, 0f, -hz), Vector3.left, Vector3.up, size.x, size.y,
                uvScale, uvScale, new Vector2((center.x + hx) * inv, (center.y - hy) * inv));
            // +X
            AddQuad(center + new Vector3(hx, 0f, 0f), Vector3.back, Vector3.up, size.z, size.y,
                uvScale, uvScale, new Vector2((center.z + hz) * inv, (center.y - hy) * inv));
            // -X
            AddQuad(center + new Vector3(-hx, 0f, 0f), Vector3.forward, Vector3.up, size.z, size.y,
                uvScale, uvScale, new Vector2((center.z - hz) * inv, (center.y - hy) * inv));
            // +Y
            AddQuad(center + new Vector3(0f, hy, 0f), Vector3.right, Vector3.back, size.x, size.z,
                uvScale, uvScale, new Vector2((center.x - hx) * inv, (center.z + hz) * inv));
            // -Y
            AddQuad(center + new Vector3(0f, -hy, 0f), Vector3.right, Vector3.forward, size.x, size.z,
                uvScale, uvScale, new Vector2((center.x - hx) * inv, (center.z - hz) * inv));
        }

        /// <summary>Плоский многоугольник на полу (лужи). Точки — относительные XZ, порядок любой: нормаль принудительно вверх.</summary>
        public void AddPolygonXZ(Vector3 center, IList<Vector2> points, float uvScale, Vector2 uvWorldOffset)
        {
            if (points == null || points.Count < 3) return;
            int start = _vertices.Count;
            float inv = 1f / Mathf.Max(0.0001f, uvScale);
            for (int i = 0; i < points.Count; i++)
            {
                Vector3 p = center + new Vector3(points[i].x, 0f, points[i].y);
                _vertices.Add(p);
                _normals.Add(Vector3.up);
                _uvs.Add(new Vector2((uvWorldOffset.x + p.x) * inv, (uvWorldOffset.y + p.z) * inv));
            }
            for (int i = 1; i < points.Count - 1; i++)
            {
                _indices.Add(start);
                _indices.Add(start + i + 1);
                _indices.Add(start + i);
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
            mesh.RecalculateBounds();
            return mesh;
        }
    }
}
