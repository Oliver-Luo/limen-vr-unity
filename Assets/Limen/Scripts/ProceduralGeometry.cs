using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Limen
{
    /// <summary>
    /// Procedural chamfered/beveled geometry & procedural Texture2D generator for LIMEN Director's Cut.
    /// Zero bare Unity cubes: every solid uses beveled prisms or continuous lofted anatomy (>48 verts)
    /// with baked vertex-color AO. Also synthesizes crisp bilingual sticky notes, ruler ticks,
    /// skyscraper architectural window-grid emission maps, and the finale title plaque.
    /// </summary>
    public static class ProceduralGeometry
    {
        // Exact index-fingertip local anchor for Hero_ColossusSkyHand.lmesh (palm -Z, thumb -X, pinky +X, fingers -Y)
        public static readonly Vector3 HeroSkyHandIndexTipLocal = new Vector3(-6.18f, -24.22f, -4.36f);
        public static readonly Vector3 FallbackSkyHandIndexTipLocal = new Vector3(-8.80f, -22.20f, -2.00f);

        private class MeshBuilder
        {
            public readonly List<Vector3> Verts = new List<Vector3>(256);
            public readonly List<Vector3> Norms = new List<Vector3>(256);
            public readonly List<Color> Colors = new List<Color>(256);
            public readonly List<Vector2> UVs = new List<Vector2>(256);
            public readonly List<int> Tris = new List<int>(512);

            /// <summary>Appends a vertically mirrored reflection copy of src around mirrorY with reversed winding & flipped normals.</summary>
            public void AppendMirroredCopy(MeshBuilder src, float mirrorY, float colorR, float colorA = 1.0f)
            {
                int baseIdx = Verts.Count;
                for (int i = 0; i < src.Verts.Count; i++)
                {
                    Vector3 v = src.Verts[i];
                    v.y = 2.0f * mirrorY - v.y;
                    Verts.Add(v);

                    Vector3 n = src.Norms[i];
                    n.y = -n.y;
                    Norms.Add(n.normalized);

                    Color c = src.Colors[i];
                    float r = Mathf.Clamp01(c.r * colorR);
                    Colors.Add(new Color(r, r, r, Mathf.Clamp01(colorA)));
                    UVs.Add(src.UVs[i]);
                }
                for (int i = 0; i < src.Tris.Count; i += 3)
                {
                    Tris.Add(baseIdx + src.Tris[i]);
                    Tris.Add(baseIdx + src.Tris[i + 2]);
                    Tris.Add(baseIdx + src.Tris[i + 1]);
                }
            }

            /// <summary>Adds a rotated chamfered box around center using a local MeshBuilder transform.</summary>
            public void AddRotatedChamferedBox(Vector3 center, Vector3 size, Quaternion rot, float chamferRatio = 0.04f, float bottomAo = 0.74f, float edgeAo = 0.88f, float topAo = 1.0f)
            {
                var tmp = new MeshBuilder();
                tmp.AddChamferedBox(Vector3.zero, size, chamferRatio, bottomAo, edgeAo, topAo);
                int baseIdx = Verts.Count;
                for (int i = 0; i < tmp.Verts.Count; i++)
                {
                    Verts.Add(center + rot * tmp.Verts[i]);
                    Norms.Add((rot * tmp.Norms[i]).normalized);
                    Colors.Add(tmp.Colors[i]);
                    UVs.Add(tmp.UVs[i]);
                }
                for (int i = 0; i < tmp.Tris.Count; i++)
                {
                    Tris.Add(baseIdx + tmp.Tris[i]);
                }
            }

            /// <summary>Lofts a continuous smooth-shaded tubular mesh with shared ring vertices & averaged smooth normals.</summary>
            public void AddSmoothLoftedLimb(Vector3[] centers, Vector2[] radiiXZ, Vector3[] xAxes, Vector3[] zAxes, int sides = 18, bool capStart = true, bool capEnd = true, float palmHollowDepth = 0f)
            {
                int rings = centers.Length;
                if (rings < 2) return;

                int baseVert = Verts.Count;
                var accumNorms = new Vector3[rings * sides];

                for (int r = 0; r < rings; r++)
                {
                    Vector3 xAx = xAxes[r];
                    Vector3 zAx = zAxes[r];
                    float rx = radiiXZ[r].x;
                    float rz = radiiXZ[r].y;
                    float ringT = (float)r / Mathf.Max(1, rings - 1);
                    for (int s = 0; s < sides; s++)
                    {
                        float a = (float)s / sides * Mathf.PI * 2f;
                        float ca = Mathf.Cos(a);
                        float sa = Mathf.Sin(a);
                        // Optional anatomical palm cupping concavity on front (-Z) side
                        float hollow = 0f;
                        if (palmHollowDepth > 0.001f && sa < 0f)
                        {
                            float palmBand = Mathf.Sin(Mathf.Clamp01((ringT - 0.45f) / 0.45f) * Mathf.PI);
                            float centerX = Mathf.Exp(-ca * ca * 2.8f);
                            hollow = (-sa) * palmBand * centerX * palmHollowDepth;
                        }
                        Vector3 p = centers[r] + xAx * (ca * rx) + zAx * (sa * rz + hollow);
                        Verts.Add(p);
                        Norms.Add(Vector3.up);
                        Colors.Add(Color.white);
                        UVs.Add(new Vector2((float)s / sides, ringT));
                    }
                }

                void AddSmoothTri(int i0, int i1, int i2, Vector3 refOut)
                {
                    Vector3 v0 = Verts[i0];
                    Vector3 v1 = Verts[i1];
                    Vector3 v2 = Verts[i2];
                    Vector3 fn = Vector3.Cross(v1 - v0, v2 - v0);
                    if (fn.sqrMagnitude < 1e-12f) return;
                    if (Vector3.Dot(fn, refOut) < 0f)
                    {
                        (i1, i2) = (i2, i1);
                        fn = -fn;
                    }
                    Tris.Add(i0);
                    Tris.Add(i1);
                    Tris.Add(i2);
                    int l0 = i0 - baseVert, l1 = i1 - baseVert, l2 = i2 - baseVert;
                    if (l0 >= 0 && l0 < accumNorms.Length) accumNorms[l0] += fn;
                    if (l1 >= 0 && l1 < accumNorms.Length) accumNorms[l1] += fn;
                    if (l2 >= 0 && l2 < accumNorms.Length) accumNorms[l2] += fn;
                }

                for (int r = 0; r < rings - 1; r++)
                {
                    Vector3 midAxis = (centers[r] + centers[r + 1]) * 0.5f;
                    for (int s = 0; s < sides; s++)
                    {
                        int next = (s + 1) % sides;
                        int i00 = baseVert + r * sides + s;
                        int i01 = baseVert + r * sides + next;
                        int i10 = baseVert + (r + 1) * sides + s;
                        int i11 = baseVert + (r + 1) * sides + next;
                        Vector3 quadCenter = (Verts[i00] + Verts[i01] + Verts[i10] + Verts[i11]) * 0.25f;
                        Vector3 refOut = (quadCenter - midAxis).normalized;
                        AddSmoothTri(i00, i10, i11, refOut);
                        AddSmoothTri(i00, i11, i01, refOut);
                    }
                }

                for (int k = 0; k < accumNorms.Length; k++)
                {
                    Vector3 n = accumNorms[k];
                    Norms[baseVert + k] = (n.sqrMagnitude > 1e-10f) ? n.normalized : Vector3.up;
                }

                if (capStart)
                {
                    Vector3 capDir = (centers[0] - centers[1]).normalized;
                    int cIdx = Verts.Count;
                    Verts.Add(centers[0]);
                    Norms.Add(capDir);
                    Colors.Add(Color.white);
                    UVs.Add(Vector2.zero);
                    for (int s = 0; s < sides; s++)
                    {
                        int next = (s + 1) % sides;
                        int iA = baseVert + next;
                        int iB = baseVert + s;
                        Vector3 fn = Vector3.Cross(Verts[iA] - centers[0], Verts[iB] - centers[0]);
                        if (Vector3.Dot(fn, capDir) < 0f) (iA, iB) = (iB, iA);
                        Tris.Add(cIdx); Tris.Add(iA); Tris.Add(iB);
                    }
                }

                if (capEnd)
                {
                    Vector3 capDir = (centers[rings - 1] - centers[rings - 2]).normalized;
                    int cIdx = Verts.Count;
                    Verts.Add(centers[rings - 1]);
                    Norms.Add(capDir);
                    Colors.Add(Color.white);
                    UVs.Add(Vector2.one);
                    int lastRing = baseVert + (rings - 1) * sides;
                    for (int s = 0; s < sides; s++)
                    {
                        int next = (s + 1) % sides;
                        int iA = lastRing + s;
                        int iB = lastRing + next;
                        Vector3 fn = Vector3.Cross(Verts[iA] - centers[rings - 1], Verts[iB] - centers[rings - 1]);
                        if (Vector3.Dot(fn, capDir) < 0f) (iA, iB) = (iB, iA);
                        Tris.Add(cIdx); Tris.Add(iA); Tris.Add(iB);
                    }
                }
            }

            public void AddOutwardTri(Vector3 a, Vector3 b, Vector3 c, Vector3 refOutward, Color ca, Color cb, Color cc,
                Vector2? uva = null, Vector2? uvb = null, Vector2? uvc = null)
            {
                Vector3 n = Vector3.Cross(b - a, c - a);
                if (n.sqrMagnitude < 1e-12f) return;
                n.Normalize();
                Vector2 ta = uva ?? Vector2.zero;
                Vector2 tb = uvb ?? Vector2.up;
                Vector2 tc = uvc ?? Vector2.one;
                if (Vector3.Dot(n, refOutward) < 0f)
                {
                    (b, c) = (c, b);
                    (cb, cc) = (cc, cb);
                    (tb, tc) = (tc, tb);
                    n = -n;
                }

                int idx = Verts.Count;
                Verts.Add(a); Verts.Add(b); Verts.Add(c);
                Norms.Add(n); Norms.Add(n); Norms.Add(n);
                Colors.Add(ca); Colors.Add(cb); Colors.Add(cc);
                UVs.Add(ta); UVs.Add(tb); UVs.Add(tc);
                Tris.Add(idx); Tris.Add(idx + 1); Tris.Add(idx + 2);
            }

            public void AddOutwardQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 refOutward, Color ca, Color cb, Color cc, Color cd,
                Vector2? uva = null, Vector2? uvb = null, Vector2? uvc = null, Vector2? uvd = null)
            {
                AddOutwardTri(a, b, c, refOutward, ca, cb, cc, uva, uvb, uvc);
                AddOutwardTri(a, c, d, refOutward, ca, cc, cd, uva, uvc, uvd);
            }

            /// <summary>Lofts a closed, seamless, outward-wound tubular sculpture across elliptical rings (zero internal faces).</summary>
            public void AddLoftedLimb(Vector3[] centers, Vector2[] radiiXZ, Vector3[] xAxes, Vector3[] zAxes, int sides = 10, bool capStart = true, bool capEnd = true)
            {
                int rings = centers.Length;
                if (rings < 2) return;

                Vector3[,] ringPts = new Vector3[rings, sides];
                for (int r = 0; r < rings; r++)
                {
                    Vector3 xAx = xAxes[r];
                    Vector3 zAx = zAxes[r];
                    float rx = radiiXZ[r].x;
                    float rz = radiiXZ[r].y;
                    for (int s = 0; s < sides; s++)
                    {
                        float a = (float)s / sides * Mathf.PI * 2f;
                        ringPts[r, s] = centers[r] + xAx * (Mathf.Cos(a) * rx) + zAx * (Mathf.Sin(a) * rz);
                    }
                }

                Color cWhite = Color.white;
                for (int r = 0; r < rings - 1; r++)
                {
                    Vector3 midAxis = (centers[r] + centers[r + 1]) * 0.5f;
                    for (int s = 0; s < sides; s++)
                    {
                        int next = (s + 1) % sides;
                        Vector3 p00 = ringPts[r, s];
                        Vector3 p01 = ringPts[r, next];
                        Vector3 p10 = ringPts[r + 1, s];
                        Vector3 p11 = ringPts[r + 1, next];
                        Vector3 quadCenter = (p00 + p01 + p10 + p11) * 0.25f;
                        Vector3 refOut = (quadCenter - midAxis).normalized;
                        AddOutwardQuad(p00, p10, p11, p01, refOut, cWhite, cWhite, cWhite, cWhite);
                    }
                }

                if (capStart)
                {
                    Vector3 capDir = (centers[0] - centers[1]).normalized;
                    for (int s = 0; s < sides; s++)
                    {
                        int next = (s + 1) % sides;
                        AddOutwardTri(centers[0], ringPts[0, next], ringPts[0, s], capDir, cWhite, cWhite, cWhite);
                    }
                }

                if (capEnd)
                {
                    Vector3 capDir = (centers[rings - 1] - centers[rings - 2]).normalized;
                    for (int s = 0; s < sides; s++)
                    {
                        int next = (s + 1) % sides;
                        AddOutwardTri(centers[rings - 1], ringPts[rings - 1, s], ringPts[rings - 1, next], capDir, cWhite, cWhite, cWhite);
                    }
                }
            }

            public void AddChamferedBox(Vector3 center, Vector3 size, float chamferRatio = 0.035f, float bottomAo = 0.74f, float edgeAo = 0.88f, float topAo = 1.0f, bool planarFrontBackUV = false, bool planarTopUV = false)
            {
                float hx = size.x * 0.5f;
                float hy = size.y * 0.5f;
                float hz = size.z * 0.5f;

                float minHalf = Mathf.Min(hx, Mathf.Min(hy, hz));
                float maxDim = Mathf.Max(size.x, Mathf.Max(size.y, size.z));
                float c = Mathf.Clamp(maxDim * chamferRatio, minHalf * 0.08f, minHalf * 0.34f);

                float ix = Mathf.Max(hx - c, 0.0005f);
                float iy = Mathf.Max(hy - c, 0.0005f);
                float iz = Mathf.Max(hz - c, 0.0005f);

                Color AoAt(float localY, bool isBevel)
                {
                    float yT = Mathf.Clamp01((localY + hy) / Mathf.Max(size.y, 0.0001f));
                    float v = Mathf.Lerp(bottomAo, topAo, Mathf.Pow(yT, 0.65f));
                    if (isBevel) v *= edgeAo;
                    return new Color(v, v, v, 1f);
                }

                Vector3 P(float x, float y, float z) => center + new Vector3(x, y, z);

                Vector3 py0 = P(-ix, hy, -iz), py1 = P(-ix, hy, iz), py2 = P(ix, hy, iz), py3 = P(ix, hy, -iz);
                Vector3 ny0 = P(-ix, -hy, -iz), ny1 = P(-ix, -hy, iz), ny2 = P(ix, -hy, iz), ny3 = P(ix, -hy, -iz);
                Vector3 px0 = P(hx, -iy, -iz), px1 = P(hx, iy, -iz), px2 = P(hx, iy, iz), px3 = P(hx, -iy, iz);
                Vector3 nx0 = P(-hx, -iy, -iz), nx1 = P(-hx, iy, -iz), nx2 = P(-hx, iy, iz), nx3 = P(-hx, -iy, iz);
                Vector3 pz0 = P(-ix, -iy, hz), pz1 = P(-ix, iy, hz), pz2 = P(ix, iy, hz), pz3 = P(ix, -iy, hz);
                Vector3 nz0 = P(-ix, -iy, -hz), nz1 = P(-ix, iy, -hz), nz2 = P(ix, iy, -hz), nz3 = P(ix, -iy, -hz);

                if (planarTopUV)
                {
                    AddOutwardQuad(py0, py1, py2, py3, Vector3.up,
                        AoAt(hy, false), AoAt(hy, false), AoAt(hy, false), AoAt(hy, false),
                        new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                }
                else
                {
                    AddOutwardQuad(py0, py1, py2, py3, Vector3.up, AoAt(hy, false), AoAt(hy, false), AoAt(hy, false), AoAt(hy, false));
                }

                AddOutwardQuad(ny0, ny3, ny2, ny1, Vector3.down, AoAt(-hy, false), AoAt(-hy, false), AoAt(-hy, false), AoAt(-hy, false));
                AddOutwardQuad(px0, px1, px2, px3, Vector3.right, AoAt(-iy, false), AoAt(iy, false), AoAt(iy, false), AoAt(-iy, false));
                AddOutwardQuad(nx0, nx3, nx2, nx1, Vector3.left, AoAt(-iy, false), AoAt(-iy, false), AoAt(iy, false), AoAt(iy, false));

                if (planarFrontBackUV)
                {
                    AddOutwardQuad(nz0, nz1, nz2, nz3, Vector3.back,
                        AoAt(-iy, false), AoAt(iy, false), AoAt(iy, false), AoAt(-iy, false),
                        new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                    AddOutwardQuad(pz3, pz2, pz1, pz0, Vector3.forward,
                        AoAt(-iy, false), AoAt(iy, false), AoAt(iy, false), AoAt(-iy, false),
                        new Vector2(0, 0), new Vector2(0, 1), new Vector2(1, 1), new Vector2(1, 0));
                }
                else
                {
                    AddOutwardQuad(pz0, pz3, pz2, pz1, Vector3.forward, AoAt(-iy, false), AoAt(-iy, false), AoAt(iy, false), AoAt(iy, false));
                    AddOutwardQuad(nz0, nz1, nz2, nz3, Vector3.back, AoAt(-iy, false), AoAt(iy, false), AoAt(iy, false), AoAt(-iy, false));
                }

                // 12 edge bevels
                AddOutwardQuad(py0, py3, nz2, nz1, new Vector3(0, 1, -1).normalized, AoAt(hy, true), AoAt(hy, true), AoAt(iy, true), AoAt(iy, true));
                AddOutwardQuad(py1, py2, pz2, pz1, new Vector3(0, 1, 1).normalized, AoAt(hy, true), AoAt(hy, true), AoAt(iy, true), AoAt(iy, true));
                AddOutwardQuad(py3, py2, px2, px1, new Vector3(1, 1, 0).normalized, AoAt(hy, true), AoAt(hy, true), AoAt(iy, true), AoAt(iy, true));
                AddOutwardQuad(py0, py1, nx2, nx1, new Vector3(-1, 1, 0).normalized, AoAt(hy, true), AoAt(hy, true), AoAt(iy, true), AoAt(iy, true));

                AddOutwardQuad(ny0, ny3, nz3, nz0, new Vector3(0, -1, -1).normalized, AoAt(-hy, true), AoAt(-hy, true), AoAt(-iy, true), AoAt(-iy, true));
                AddOutwardQuad(ny1, ny2, pz3, pz0, new Vector3(0, -1, 1).normalized, AoAt(-hy, true), AoAt(-hy, true), AoAt(-iy, true), AoAt(-iy, true));
                AddOutwardQuad(ny3, ny2, px3, px0, new Vector3(1, -1, 0).normalized, AoAt(-hy, true), AoAt(-hy, true), AoAt(-iy, true), AoAt(-iy, true));
                AddOutwardQuad(ny0, ny1, nx3, nx0, new Vector3(-1, -1, 0).normalized, AoAt(-hy, true), AoAt(-hy, true), AoAt(-iy, true), AoAt(-iy, true));

                AddOutwardQuad(nz0, nz1, nx1, nx0, new Vector3(-1, 0, -1).normalized, AoAt(-iy, true), AoAt(iy, true), AoAt(iy, true), AoAt(-iy, true));
                AddOutwardQuad(nz3, nz2, px1, px0, new Vector3(1, 0, -1).normalized, AoAt(-iy, true), AoAt(iy, true), AoAt(iy, true), AoAt(-iy, true));
                AddOutwardQuad(pz0, pz1, nx2, nx3, new Vector3(-1, 0, 1).normalized, AoAt(-iy, true), AoAt(iy, true), AoAt(iy, true), AoAt(-iy, true));
                AddOutwardQuad(pz3, pz2, px2, px3, new Vector3(1, 0, 1).normalized, AoAt(-iy, true), AoAt(iy, true), AoAt(iy, true), AoAt(-iy, true));

                // 8 corner triangles
                AddOutwardTri(py0, nz1, nx1, new Vector3(-1, 1, -1).normalized, AoAt(hy, true), AoAt(iy, true), AoAt(iy, true));
                AddOutwardTri(py3, px1, nz2, new Vector3(1, 1, -1).normalized, AoAt(hy, true), AoAt(iy, true), AoAt(iy, true));
                AddOutwardTri(py1, nx2, pz1, new Vector3(-1, 1, 1).normalized, AoAt(hy, true), AoAt(iy, true), AoAt(iy, true));
                AddOutwardTri(py2, pz2, px2, new Vector3(1, 1, 1).normalized, AoAt(hy, true), AoAt(iy, true), AoAt(iy, true));

                AddOutwardTri(ny0, nx0, nz0, new Vector3(-1, -1, -1).normalized, AoAt(-hy, true), AoAt(-iy, true), AoAt(-iy, true));
                AddOutwardTri(ny3, nz3, px0, new Vector3(1, -1, -1).normalized, AoAt(-hy, true), AoAt(-iy, true), AoAt(-iy, true));
                AddOutwardTri(ny1, pz0, nx3, new Vector3(-1, -1, 1).normalized, AoAt(-hy, true), AoAt(-iy, true), AoAt(-iy, true));
                AddOutwardTri(ny2, px3, pz3, new Vector3(1, -1, 1).normalized, AoAt(-hy, true), AoAt(-iy, true), AoAt(-iy, true));
            }

            public Mesh Build(string name)
            {
                Mesh m = new Mesh { name = name };
                if (Verts.Count > 65000) m.indexFormat = IndexFormat.UInt32;
                m.SetVertices(Verts);
                m.SetNormals(Norms);
                m.SetColors(Colors);
                m.SetUVs(0, UVs);
                m.SetTriangles(Tris, 0);
                m.RecalculateBounds();
                return m;
            }
        }

        public static Mesh CreateChamferedBox(Vector3 size, float chamferRatio = 0.035f, float bottomAo = 0.72f, float edgeAo = 0.88f, string name = "ChamferedBox")
        {
            var mb = new MeshBuilder();
            mb.AddChamferedBox(Vector3.zero, size, chamferRatio, bottomAo, edgeAo);
            return mb.Build(name);
        }

        /// <summary>
        /// Beveled woven floor rug with continuous planar top-projected [0..1] UVs across both
        /// the flat pile face and chamfered selvedge edges (non-tiled, 1:1 UV-mapped).
        /// </summary>
        public static Mesh CreateAtticRugMesh(Vector3 size, float chamferRatio = 0.04f, float bottomAo = 0.78f, float edgeAo = 0.88f, string name = "Mesh_AtticRug")
        {
            var mb = new MeshBuilder();
            mb.AddChamferedBox(Vector3.zero, size, chamferRatio, bottomAo, edgeAo, 1.0f, planarTopUV: true);
            float invX = 1.0f / Mathf.Max(size.x, 0.0001f);
            float invZ = 1.0f / Mathf.Max(size.z, 0.0001f);
            for (int i = 0; i < mb.Verts.Count; i++)
            {
                Vector3 p = mb.Verts[i];
                float u = Mathf.Clamp(p.x * invX + 0.5f, 0.003f, 0.997f);
                float v = Mathf.Clamp(p.z * invZ + 0.5f, 0.003f, 0.997f);
                mb.UVs[i] = new Vector2(u, v);
            }
            return mb.Build(name);
        }

        public static Mesh CreateStickyNoteSlab(float width, float height, float thickness, string name = "StickyNoteSlab")
        {
            var mb = new MeshBuilder();
            mb.AddChamferedBox(Vector3.zero, new Vector3(width, height, thickness), 0.045f, 0.86f, 0.92f, 1.0f, planarFrontBackUV: true);
            return mb.Build(name);
        }

        /// <summary>Colossal chamfered wooden ruler with exact top-face [0..1] UVs for painted centimeter ticks.</summary>
        public static Mesh CreateGiantRulerMesh(float length, float thickness, float width, string name = "GiantWoodenRuler")
        {
            var mb = new MeshBuilder();
            mb.AddChamferedBox(Vector3.zero, new Vector3(length, thickness, width), 0.04f, 0.72f, 0.88f, 1.0f, planarTopUV: true);
            return mb.Build(name);
        }

        /// <summary>Colossal hexagonal yellow-ochre drafting pencil shaft + ferrule + eraser (aligned along +X).</summary>
        public static Mesh CreateGiantPencilBody(float shaftLen, float radius, string name = "GiantPencilBody")
        {
            var mb = new MeshBuilder();
            Vector3[] centers =
            {
                new Vector3(-shaftLen * 0.5f - 1.35f, 0f, 0f), // Eraser tip
                new Vector3(-shaftLen * 0.5f - 1.15f, 0f, 0f), // Eraser cap
                new Vector3(-shaftLen * 0.5f - 0.15f, 0f, 0f), // Ferrule back
                new Vector3(-shaftLen * 0.5f + 0.55f, 0f, 0f), // Ferrule front
                new Vector3(-shaftLen * 0.5f + 0.65f, 0f, 0f), // Hex shaft start
                new Vector3(shaftLen * 0.35f, 0f, 0f)          // Hex shaft end (meets tapered wood cone)
            };
            Vector2[] radii =
            {
                new Vector2(radius * 0.72f, radius * 0.72f),
                new Vector2(radius * 0.96f, radius * 0.96f),
                new Vector2(radius * 1.05f, radius * 1.05f),
                new Vector2(radius * 1.05f, radius * 1.05f),
                new Vector2(radius, radius),
                new Vector2(radius, radius)
            };
            var xAx = new Vector3[centers.Length];
            var zAx = new Vector3[centers.Length];
            for (int i = 0; i < centers.Length; i++) { xAx[i] = Vector3.up; zAx[i] = Vector3.forward; }
            mb.AddLoftedLimb(centers, radii, xAx, zAx, sides: 6, capStart: true, capEnd: true);
            return mb.Build(name);
        }

        /// <summary>Tapered 6-sided wood cone + dark graphite tip of the colossal drafting pencil.</summary>
        public static Mesh CreateGiantPencilTip(float shaftLen, float radius, string name = "GiantPencilTip")
        {
            var mb = new MeshBuilder();
            Vector3[] centers =
            {
                new Vector3(shaftLen * 0.35f, 0f, 0f),
                new Vector3(shaftLen * 0.35f + 2.15f, 0f, 0f),
                new Vector3(shaftLen * 0.35f + 2.85f, 0f, 0f)
            };
            Vector2[] radii =
            {
                new Vector2(radius, radius),
                new Vector2(radius * 0.24f, radius * 0.24f),
                new Vector2(0.04f, 0.04f)
            };
            var xAx = new[] { Vector3.up, Vector3.up, Vector3.up };
            var zAx = new[] { Vector3.forward, Vector3.forward, Vector3.forward };
            mb.AddLoftedLimb(centers, radii, xAx, zAx, sides: 6, capStart: false, capEnd: true);
            return mb.Build(name);
        }

        /// <summary>
        /// Computes museum-sculpture vertex shading for the Alabaster SkyHand mesh (works on both
        /// Hero_ColossusSkyHand.lmesh and the procedural fallback):
        ///   R = subtle anatomical crease AO in [0.68, 1.0] (palm hollow, finger valleys, inward inter-finger normals)
        ///   G = translucency/thinness mask in [0.15, 1.0] for honey-amber backlit SSS (high on fingers/edges, low on wrist/palm)
        ///   B/A = 1.0
        /// </summary>
        public static void ApplySkyHandVertexShading(Mesh mesh)
        {
            if (mesh == null) return;
            Vector3[] verts = mesh.vertices;
            Vector3[] norms = mesh.normals;
            int[] tris = mesh.triangles;
            int vCount = verts != null ? verts.Length : 0;
            if (vCount == 0 || norms == null || norms.Length != vCount) return;

            // 1. O(V + T) 1-ring Laplacian concavity for natural sculptural crease occlusion
            var nbrSum = new Vector3[vCount];
            var edgeLenSum = new float[vCount];
            var nbrCount = new int[vCount];
            if (tris != null)
            {
                for (int i = 0; i + 2 < tris.Length; i += 3)
                {
                    int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                    if (a < 0 || a >= vCount || b < 0 || b >= vCount || c < 0 || c >= vCount) continue;
                    float dab = Vector3.Distance(verts[a], verts[b]);
                    float dbc = Vector3.Distance(verts[b], verts[c]);
                    float dca = Vector3.Distance(verts[c], verts[a]);

                    nbrSum[a] += verts[b] + verts[c]; edgeLenSum[a] += dab + dca; nbrCount[a] += 2;
                    nbrSum[b] += verts[a] + verts[c]; edgeLenSum[b] += dab + dbc; nbrCount[b] += 2;
                    nbrSum[c] += verts[a] + verts[b]; edgeLenSum[c] += dbc + dca; nbrCount[c] += 2;
                }
            }

            var conc = new float[vCount];
            for (int i = 0; i < vCount; i++)
            {
                if (nbrCount[i] > 0)
                {
                    Vector3 avgNbr = nbrSum[i] / nbrCount[i];
                    float avgLen = Mathf.Max(edgeLenSum[i] / nbrCount[i], 0.08f);
                    // Positive dot means concave valley/cleft; negative means convex ridge/knuckle
                    conc[i] = Mathf.Clamp(Vector3.Dot(avgNbr - verts[i], norms[i]) / avgLen, -0.5f, 1.0f);
                }
            }

            // 2 smoothing passes over mesh connectivity so finger-web & palm creases blend organically
            if (tris != null && tris.Length >= 3)
            {
                var smoothBuf = new float[vCount];
                for (int pass = 0; pass < 2; pass++)
                {
                    var cSum = new float[vCount];
                    for (int i = 0; i + 2 < tris.Length; i += 3)
                    {
                        int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                        if (a < 0 || a >= vCount || b < 0 || b >= vCount || c < 0 || c >= vCount) continue;
                        cSum[a] += conc[b] + conc[c];
                        cSum[b] += conc[a] + conc[c];
                        cSum[c] += conc[a] + conc[b];
                    }
                    for (int i = 0; i < vCount; i++)
                    {
                        smoothBuf[i] = nbrCount[i] > 0 ? Mathf.Lerp(conc[i], cSum[i] / nbrCount[i], 0.55f) : conc[i];
                    }
                    System.Array.Copy(smoothBuf, conc, vCount);
                }
            }

            var colors = new Color32[vCount];
            for (int i = 0; i < vCount; i++)
            {
                Vector3 p = verts[i];
                Vector3 n = norms[i];

                // Crease occlusion from Laplacian concavity
                float creaseDark = Mathf.Clamp01(conc[i] * 0.72f) * 0.16f;

                // Palm hollow concavity on front (-Z) face in lower-to-mid palm
                float palmY = 1.0f - Mathf.Clamp01(Mathf.Abs(p.y - 4.0f) / 7.5f);
                float palmX = 1.0f - Mathf.Clamp01(Mathf.Abs(p.x) / 9.5f);
                float palmFront = Mathf.Clamp01((-n.z - 0.15f) / 0.85f);
                float palmHollowDark = palmY * palmX * palmFront * 0.13f;

                // Finger-web valleys around y in [-6, +6] and inward-facing inter-finger flanks
                float webBand = 1.0f - Mathf.Clamp01(Mathf.Abs(p.y + 1.0f) / 6.5f);
                float insideFingerSpan = 1.0f - Mathf.Clamp01(Mathf.Abs(p.x) / 14.5f);
                float interFingerSide = Mathf.Clamp01((Mathf.Abs(n.x) - 0.42f) / 0.58f);
                float fingerZone = Mathf.Clamp01((2.5f - p.y) / 14.0f);
                float valleyDark = webBand * insideFingerSpan * 0.12f + fingerZone * insideFingerSpan * interFingerSide * 0.14f;

                // Outer silhouette, knuckles & fingertips stay luminous
                float tipLift = Mathf.Clamp01((-14.0f - p.y) / 10.0f) * 0.08f;
                float ao = Mathf.Clamp(1.0f - creaseDark - palmHollowDark - valleyDark + tipLift, 0.68f, 1.0f);

                // G channel: translucency / thinness mask for backlit honey-amber SSS
                // High (0.80..1.0) on fingers (y < -2) and outer thumb/pinky edges; lower (0.15..0.35) on thick wrist/forearm (y > +16) & palm center
                float fingerThin = Mathf.Clamp01((0.5f - p.y) / 16.0f); // 0 above y=+0.5, ramps to 1 by y=-15.5
                float digitBaseBoost = Mathf.Clamp01((-2.0f - p.y) / 4.5f) * 0.82f;
                float outerEdgeThin = Mathf.Clamp01((Mathf.Abs(p.x) - 8.5f) / 7.5f) * Mathf.Clamp01((12.0f - p.y) / 14.0f) * 0.78f;
                float wristThickMask = Mathf.Clamp01((p.y - 12.0f) / 14.0f);
                float palmCoreThickness = palmY * palmX * 0.35f;
                float thin = Mathf.Max(Mathf.Lerp(0.24f, 0.96f, fingerThin), Mathf.Max(digitBaseBoost, outerEdgeThin));
                thin = Mathf.Lerp(thin, 0.18f, wristThickMask * 0.85f);
                thin = Mathf.Clamp(thin - palmCoreThickness * 0.22f, 0.15f, 1.0f);

                colors[i] = new Color32(
                    (byte)Mathf.RoundToInt(ao * 255f),
                    (byte)Mathf.RoundToInt(thin * 255f),
                    255,
                    255);
            }

            mesh.colors32 = colors;
        }

        /// <summary>
        /// High-resolution smooth-shaded procedural fallback Sky-Hand mesh (~4,000 tris, continuous normals,
        /// palm hollow, phalanx joints, vertex AO + backlight thinness) matching Hero_ColossusSkyHand.lmesh bounds & orientation.
        /// Used automatically if Hero_ColossusSkyHand.lmesh is absent on disk.
        /// </summary>
        public static Mesh CreateSculptedSkyHand(string name = "ColossalSkyHand")
        {
            var mb = new MeshBuilder();

            // 1. Continuous smooth 26-sided lofted forearm -> sculpted wrist -> contoured cupped palm -> arched knuckles
            Vector3[] palmCenters =
            {
                new Vector3(0f, 43.5f, 4.6f),
                new Vector3(0f, 35.0f, 4.0f),
                new Vector3(0f, 26.5f, 3.3f),
                new Vector3(0f, 20.5f, 2.7f),
                new Vector3(0f, 16.5f, 2.3f),  // Slender wrist crease
                new Vector3(0f, 12.5f, 2.0f),  // Palm heel & thenar swell
                new Vector3(0f,  8.5f, 1.7f),  // Lower palm
                new Vector3(0f,  4.5f, 1.3f),  // Broad cupped palm
                new Vector3(0f,  0.8f, 0.9f),  // Upper palm
                new Vector3(0f, -1.6f, 0.6f),  // Metacarpal knuckle arch
                new Vector3(0f, -2.9f, 0.4f)   // Rounded knuckle ridge closure
            };
            Vector2[] palmRadii =
            {
                new Vector2(6.1f, 4.7f),
                new Vector2(5.9f, 4.5f),
                new Vector2(5.7f, 4.3f),
                new Vector2(5.8f, 4.1f),
                new Vector2(6.3f, 4.1f),
                new Vector2(9.6f, 4.5f),
                new Vector2(11.6f, 4.4f),
                new Vector2(12.3f, 4.1f),
                new Vector2(11.9f, 3.6f),
                new Vector2(10.8f, 3.0f),
                new Vector2(8.8f, 1.8f)
            };
            var pX = new Vector3[palmCenters.Length];
            var pZ = new Vector3[palmCenters.Length];
            for (int i = 0; i < palmCenters.Length; i++) { pX[i] = Vector3.right; pZ[i] = Vector3.forward; }
            mb.AddSmoothLoftedLimb(palmCenters, palmRadii, pX, pZ, sides: 26, capStart: true, capEnd: true, palmHollowDepth: 1.45f);

            // Smooth anatomical finger loft with Catmull-Rom subdivision, knuckle swells & rounded dome fingertips
            void AddSculptedFinger(Vector3[] ctrlPts, float baseRadius, float tipRadius, int sides = 16)
            {
                // Subdivide 5 control points into 11 smooth stations for fluid curvature & knuckle definition
                int subN = 11;
                var pts = new Vector3[subN];
                for (int i = 0; i < subN; i++)
                {
                    float u = (float)i / (subN - 1) * (ctrlPts.Length - 1);
                    int seg = Mathf.Clamp(Mathf.FloorToInt(u), 0, ctrlPts.Length - 2);
                    float lt = u - seg;
                    Vector3 p0 = ctrlPts[Mathf.Max(0, seg - 1)];
                    Vector3 p1 = ctrlPts[seg];
                    Vector3 p2 = ctrlPts[seg + 1];
                    Vector3 p3 = ctrlPts[Mathf.Min(ctrlPts.Length - 1, seg + 2)];
                    float lt2 = lt * lt;
                    float lt3 = lt2 * lt;
                    pts[i] = 0.5f * ((2f * p1) + (-p0 + p2) * lt + (2f * p0 - 5f * p1 + 4f * p2 - p3) * lt2 + (-p0 + 3f * p1 - 3f * p2 + p3) * lt3);
                }

                var rads = new Vector2[subN];
                var xAx = new Vector3[subN];
                var zAx = new Vector3[subN];
                for (int i = 0; i < subN; i++)
                {
                    float t = (float)i / Mathf.Max(1, subN - 1);
                    float r = Mathf.Lerp(baseRadius, tipRadius, Mathf.Pow(t, 0.85f));
                    // Subtle anatomical PIP & DIP knuckle swells + smooth rounded fingertip dome
                    float pipSwell = Mathf.Exp(-Mathf.Pow((t - 0.36f) / 0.11f, 2f)) * 0.08f;
                    float dipSwell = Mathf.Exp(-Mathf.Pow((t - 0.68f) / 0.10f, 2f)) * 0.06f;
                    r *= (1.0f + pipSwell + dipSwell);
                    if (i == subN - 2) r *= 0.86f;
                    if (i == subN - 1) r *= 0.42f;
                    rads[i] = new Vector2(r, r * 0.90f);

                    Vector3 tangent = (i == 0) ? (pts[1] - pts[0]).normalized
                                    : (i == subN - 1) ? (pts[subN - 1] - pts[subN - 2]).normalized
                                    : (pts[i + 1] - pts[i - 1]).normalized;
                    Vector3 upRef = (Mathf.Abs(Vector3.Dot(tangent, Vector3.right)) > 0.9f) ? Vector3.up : Vector3.right;
                    xAx[i] = Vector3.Cross(tangent, upRef).normalized;
                    zAx[i] = Vector3.Cross(xAx[i], tangent).normalized;
                }
                mb.AddSmoothLoftedLimb(pts, rads, xAx, zAx, sides, capStart: true, capEnd: true);
            }

            // 2. THUMB (-X, wide opposing negative-space V-gap from index finger)
            AddSculptedFinger(new[]
            {
                new Vector3(-9.6f, 6.4f, 0.6f),
                new Vector3(-15.8f, 1.4f, -1.6f),
                new Vector3(-19.2f, -4.8f, -3.4f),
                new Vector3(-17.6f, -10.8f, -4.4f),
                new Vector3(-14.8f, -13.8f, -4.6f)
            }, 3.25f, 1.75f, sides: 16);

            // 3. INDEX FINGER (-X, reaching gracefully downward toward lamp switch)
            AddSculptedFinger(new[]
            {
                new Vector3(-7.4f, -1.4f, 0.1f),
                new Vector3(-9.6f, -8.4f, -1.4f),
                new Vector3(-10.2f, -15.2f, -2.4f),
                new Vector3(-9.4f, -20.4f, -2.3f),
                new Vector3(-8.8f, -22.2f, -2.0f)
            }, 2.45f, 1.38f, sides: 16);

            // 4. MIDDLE FINGER (tallest central sculpted anchor finger)
            AddSculptedFinger(new[]
            {
                new Vector3(-1.2f, -2.0f, 0.2f),
                new Vector3(-1.3f, -9.8f, -0.8f),
                new Vector3(-1.0f, -17.2f, -1.6f),
                new Vector3(-0.7f, -22.6f, -1.5f),
                new Vector3(-0.5f, -24.2f, -1.2f)
            }, 2.52f, 1.42f, sides: 16);

            // 5. RING FINGER (+X splayed right with open sky gap)
            AddSculptedFinger(new[]
            {
                new Vector3(4.6f, -1.6f, 0.4f),
                new Vector3(6.6f, -8.8f, -0.3f),
                new Vector3(7.8f, -15.4f, -1.1f),
                new Vector3(8.2f, -20.2f, -1.0f),
                new Vector3(8.1f, -21.8f, -0.8f)
            }, 2.38f, 1.32f, sides: 16);

            // 6. PINKY FINGER (+X delicately fanned)
            AddSculptedFinger(new[]
            {
                new Vector3(9.6f, -0.4f, 0.6f),
                new Vector3(13.6f, -5.8f, 0.1f),
                new Vector3(16.0f, -10.8f, -0.4f),
                new Vector3(17.0f, -14.8f, -0.5f),
                new Vector3(17.1f, -16.4f, -0.4f)
            }, 2.02f, 1.12f, sides: 14);

            Mesh m = mb.Build(name);
            ApplySkyHandVertexShading(m);
            return m;
        }

        public static Mesh CreateBeveledGableTriangle(float baseWidth, float peakHeight, float thickness, string name = "BeveledGableTriangle")
        {
            var mb = new MeshBuilder();
            int steps = 10;
            float stepH = peakHeight / steps;
            for (int i = 0; i < steps; i++)
            {
                float t0 = (float)i / steps;
                float w = Mathf.Max(0.24f, baseWidth * (1f - t0 * 0.94f));
                float y = (i + 0.5f) * stepH;
                mb.AddChamferedBox(new Vector3(0f, y, 0f), new Vector3(w, stepH + 0.03f, thickness), 0.03f, 0.84f, 0.92f);
            }
            return mb.Build(name);
        }

        public static Mesh CreateWireframeCage(Vector3 size, float barThick, string name = "WireframeCage")
        {
            var mb = new MeshBuilder();
            float hx = size.x * 0.5f;
            float hy = size.y * 0.5f;
            float hz = size.z * 0.5f;

            mb.AddChamferedBox(new Vector3(-hx, 0f, -hz), new Vector3(barThick, size.y + barThick, barThick), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(hx, 0f, -hz), new Vector3(barThick, size.y + barThick, barThick), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(-hx, 0f, hz), new Vector3(barThick, size.y + barThick, barThick), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(hx, 0f, hz), new Vector3(barThick, size.y + barThick, barThick), 0.12f, 0.90f, 0.94f);

            mb.AddChamferedBox(new Vector3(0f, -hy, -hz), new Vector3(size.x, barThick, barThick), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(0f, hy, -hz), new Vector3(size.x, barThick, barThick), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(0f, -hy, hz), new Vector3(size.x, barThick, barThick), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(0f, hy, hz), new Vector3(size.x, barThick, barThick), 0.12f, 0.90f, 0.94f);

            mb.AddChamferedBox(new Vector3(-hx, -hy, 0f), new Vector3(barThick, barThick, size.z), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(hx, -hy, 0f), new Vector3(barThick, barThick, size.z), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(-hx, hy, 0f), new Vector3(barThick, barThick, size.z), 0.12f, 0.90f, 0.94f);
            mb.AddChamferedBox(new Vector3(hx, hy, 0f), new Vector3(barThick, barThick, size.z), 0.12f, 0.90f, 0.94f);

            return mb.Build(name);
        }

        /// <summary>3D Editor Transform Gizmo Arrow along +Y (rotate to form X/Y/Z axes).</summary>
        public static Mesh CreateGizmoArrowMesh(float shaftLen, float shaftRad, string name = "GizmoArrow")
        {
            var mb = new MeshBuilder();
            Vector3[] centers =
            {
                new Vector3(0f, 0f, 0f),
                new Vector3(0f, shaftLen * 0.78f, 0f),
                new Vector3(0f, shaftLen * 0.78f, 0f),
                new Vector3(0f, shaftLen, 0f)
            };
            Vector2[] radii =
            {
                new Vector2(shaftRad, shaftRad),
                new Vector2(shaftRad, shaftRad),
                new Vector2(shaftRad * 2.6f, shaftRad * 2.6f),
                new Vector2(0.004f, 0.004f)
            };
            var xAx = new[] { Vector3.right, Vector3.right, Vector3.right, Vector3.right };
            var zAx = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            mb.AddLoftedLimb(centers, radii, xAx, zAx, sides: 8, capStart: true, capEnd: true);
            return mb.Build(name);
        }

        public static Mesh CreateGiantBookCover(float thickness, float height, float depth, string name = "GiantBookCover")
        {
            var mb = new MeshBuilder();
            float boardT = thickness * 0.14f;
            // Left & right hardcover boards with deep spine hinge channels
            mb.AddChamferedBox(new Vector3(-thickness * 0.5f + boardT * 0.5f, height * 0.5f, 0f), new Vector3(boardT, height, depth), 0.04f, 0.74f, 0.88f);
            mb.AddChamferedBox(new Vector3(thickness * 0.5f - boardT * 0.5f, height * 0.5f, 0f), new Vector3(boardT, height, depth), 0.04f, 0.74f, 0.88f);
            // Slightly darker hinge crease fillets along spine flanks
            mb.AddChamferedBox(new Vector3(-thickness * 0.44f, height * 0.5f, -depth * 0.46f), new Vector3(boardT * 0.45f, height * 0.99f, boardT * 0.65f), 0.08f, 0.56f, 0.72f, 0.78f);
            mb.AddChamferedBox(new Vector3(thickness * 0.44f, height * 0.5f, -depth * 0.46f), new Vector3(boardT * 0.45f, height * 0.99f, boardT * 0.65f), 0.08f, 0.56f, 0.72f, 0.78f);
            // Rounded cloth-bound spine core
            mb.AddChamferedBox(new Vector3(0f, height * 0.5f, -depth * 0.5f + boardT * 0.6f), new Vector3(thickness, height, boardT * 1.35f), 0.06f, 0.72f, 0.88f);
            // Five classic double-tooled raised hardcover spine bands + embossed title panel
            float[] ribYs = { height * 0.12f, height * 0.19f, height * 0.66f, height * 0.79f, height * 0.86f };
            for (int r = 0; r < ribYs.Length; r++)
            {
                mb.AddChamferedBox(new Vector3(0f, ribYs[r], -depth * 0.5f - boardT * 0.16f), new Vector3(thickness * 1.035f, height * 0.020f, boardT * 0.48f), 0.10f, 0.80f, 0.90f);
            }
            // Subtle recessed spine label plate between upper bands
            mb.AddChamferedBox(new Vector3(0f, height * 0.725f, -depth * 0.5f - boardT * 0.10f), new Vector3(thickness * 0.78f, height * 0.085f, boardT * 0.28f), 0.08f, 0.68f, 0.82f, 0.88f);
            return mb.Build(name);
        }

        public static Mesh CreateGiantBookPages(float thickness, float height, float depth, string name = "GiantBookPages")
        {
            var mb = new MeshBuilder();
            // Three layered stepped page signatures for tactile paper-block depth
            mb.AddChamferedBox(new Vector3(0f, height * 0.5f, depth * 0.04f), new Vector3(thickness * 0.74f, height * 0.94f, depth * 0.88f), 0.025f, 0.82f, 0.90f, 0.96f);
            mb.AddChamferedBox(new Vector3(-thickness * 0.18f, height * 0.5f, depth * 0.055f), new Vector3(thickness * 0.24f, height * 0.935f, depth * 0.86f), 0.03f, 0.76f, 0.86f, 0.91f);
            mb.AddChamferedBox(new Vector3(thickness * 0.18f, height * 0.5f, depth * 0.050f), new Vector3(thickness * 0.24f, height * 0.935f, depth * 0.865f), 0.03f, 0.80f, 0.88f, 0.94f);
            return mb.Build(name);
        }

        public static Mesh CreateSteppedMonolith(float width, float depth, float totalHeight, int tiers, int seed, string name = "SteppedMonolith", bool isMiniature = false)
        {
            var rng = new System.Random(seed);
            var mb = new MeshBuilder();
            tiers = Mathf.Clamp(tiers, 2, 5);

            float curY = 0f;
            float w = width;
            float d = depth;
            float remaining = totalHeight;

            for (int t = 0; t < tiers; t++)
            {
                float frac = (t == tiers - 1) ? 1f : Mathf.Lerp(0.36f, 0.54f, (float)rng.NextDouble());
                float h = (t == tiers - 1) ? remaining : remaining * frac;
                remaining -= h;

                float offX = (t == 0) ? 0f : (float)(rng.NextDouble() - 0.5) * w * 0.14f;
                float offZ = (t == 0) ? 0f : (float)(rng.NextDouble() - 0.5) * d * 0.14f;

                mb.AddChamferedBox(
                    new Vector3(offX, curY + h * 0.5f, offZ),
                    new Vector3(w, h, d),
                    0.03f,
                    bottomAo: (t == 0) ? 0.74f : 0.80f,
                    edgeAo: 0.90f);

                if (t < tiers - 1)
                {
                    float ledgeH = isMiniature
                        ? Mathf.Clamp(h * 0.045f, totalHeight * 0.012f, totalHeight * 0.040f)
                        : Mathf.Clamp(h * 0.045f, 0.12f, 1.3f);
                    mb.AddChamferedBox(
                        new Vector3(offX, curY + h - ledgeH * 0.35f, offZ),
                        new Vector3(w * 1.05f, ledgeH, d * 1.05f),
                        0.04f,
                        bottomAo: 0.76f,
                        edgeAo: 0.88f);
                }

                curY += h;
                w *= Mathf.Lerp(0.70f, 0.83f, (float)rng.NextDouble());
                d *= Mathf.Lerp(0.70f, 0.83f, (float)rng.NextDouble());
            }

            float spireH = totalHeight * 0.08f;
            float spireW = isMiniature
                ? Mathf.Max(w * 0.28f, width * 0.06f)
                : Mathf.Max(w * 0.28f, 0.15f);
            mb.AddChamferedBox(
                new Vector3(0f, curY + spireH * 0.5f, 0f),
                new Vector3(spireW, spireH, spireW),
                0.04f,
                bottomAo: 0.82f,
                edgeAo: 0.92f);

            return mb.Build(name);
        }

        /// <summary>
        /// Four distinct architectural landmark silhouettes shared at full scale (scale=1.0) in the near-city canyon
        /// AND at miniature tabletop scale (scale~0.005) on the Colossus City pedestal so players read 1:1 scale causality:
        ///   0 = Archway Monolith, 1 = Cantilevered Terrace Tower, 2 = Twin Towers with Skybridge, 3 = Fluted Stepped Spire.
        /// </summary>
        public static Mesh CreateCityLandmark(int landmarkKind, float scale = 1.0f, string name = "CityLandmark")
        {
            var mb = new MeshBuilder();
            float s = Mathf.Max(scale, 0.001f);
            void Box(float cx, float cy, float cz, float sx, float sy, float sz, float ch = 0.035f, float bAo = 0.72f, float eAo = 0.88f)
            {
                mb.AddChamferedBox(new Vector3(cx * s, cy * s, cz * s), new Vector3(sx * s, sy * s, sz * s), ch, bAo, eAo);
            }

            switch (landmarkKind)
            {
                case 0: // Monumental Archway Monolith (Left-Front: soaring sky-portal cutout near crown)
                    Box(0f, 12.5f, 0f, 12.0f, 25.0f, 10.8f, 0.03f, 0.70f, 0.88f);
                    Box(-4.0f, 30.5f, 0f, 3.6f, 13.0f, 9.2f, 0.035f, 0.76f, 0.90f);
                    Box( 4.0f, 30.5f, 0f, 3.6f, 13.0f, 9.2f, 0.035f, 0.76f, 0.90f);
                    // Vertical recessed arch-reveal ribs
                    Box(-2.0f, 29.5f, 0f, 0.85f, 11.5f, 7.2f, 0.05f, 0.62f, 0.82f);
                    Box( 2.0f, 29.5f, 0f, 0.85f, 11.5f, 7.2f, 0.05f, 0.62f, 0.82f);
                    // Stepped archway bridge lintel + monumental cornice crown
                    Box(0f, 38.6f, 0f, 12.4f, 3.4f, 9.8f, 0.04f, 0.80f, 0.92f);
                    Box(0f, 41.6f, 0f, 9.4f, 2.8f, 8.0f, 0.04f, 0.84f, 0.94f);
                    Box(-3.6f, 44.5f, 0f, 1.4f, 3.4f, 1.8f, 0.06f, 0.86f, 0.95f);
                    Box( 3.6f, 44.5f, 0f, 1.4f, 3.4f, 1.8f, 0.06f, 0.86f, 0.95f);
                    break;

                case 1: // Cantilevered Terrace Tower (Right-Front: dramatic overhanging canyon observation deck)
                    Box(1.2f, 15.0f, 0f, 11.2f, 30.0f, 11.4f, 0.03f, 0.70f, 0.88f);
                    // Vertical fluted ribs on shaft front/side
                    Box(1.2f, 15.0f, -5.8f, 2.2f, 28.0f, 1.2f, 0.05f, 0.74f, 0.90f);
                    Box(-4.2f, 11.0f, 0f, 2.4f, 22.0f, 7.6f, 0.04f, 0.66f, 0.85f);
                    // Underside stepped corbel brackets bracing the cantilever toward -X
                    Box(-4.6f, 25.0f, 0f, 4.4f, 2.6f, 8.4f, 0.05f, 0.64f, 0.82f);
                    Box(-6.4f, 27.6f, 0f, 7.8f, 2.6f, 9.6f, 0.04f, 0.70f, 0.86f);
                    // Bold overhanging cantilevered observation terrace slab + parapet lip
                    Box(-2.2f, 30.4f, 0f, 17.6f, 3.0f, 11.6f, 0.04f, 0.80f, 0.92f);
                    Box(-9.8f, 32.5f, 0f, 1.6f, 1.4f, 11.2f, 0.06f, 0.86f, 0.94f);
                    // Asymmetric stepped upper tower & offset slender beacon
                    Box(2.4f, 39.2f, 0.8f, 7.8f, 14.8f, 8.2f, 0.035f, 0.80f, 0.92f);
                    Box(3.4f, 48.2f, 1.0f, 3.6f, 4.4f, 3.8f, 0.05f, 0.86f, 0.95f);
                    break;

                case 2: // Twin Towers with High-Altitude Skybridge (Left-Rear)
                    Box(0f, 6.0f, 0f, 14.8f, 12.0f, 9.6f, 0.03f, 0.68f, 0.86f);
                    // Left taller slender tower & right secondary tower
                    Box(-4.2f, 28.0f, -0.4f, 5.4f, 36.0f, 7.8f, 0.035f, 0.74f, 0.90f);
                    Box( 4.2f, 24.5f,  0.6f, 5.0f, 29.0f, 7.2f, 0.035f, 0.74f, 0.90f);
                    // High-altitude enclosed skybridge linking both towers with recessed shadow underside
                    Box(0f, 33.8f, 0.1f, 8.6f, 3.4f, 4.6f, 0.045f, 0.78f, 0.90f);
                    Box(0f, 31.8f, 0.1f, 6.4f, 1.2f, 3.4f, 0.06f, 0.62f, 0.82f);
                    // Uneven stepped crowns
                    Box(-4.2f, 48.4f, -0.4f, 3.4f, 5.2f, 4.8f, 0.045f, 0.84f, 0.94f);
                    Box(-4.2f, 52.4f, -0.4f, 1.4f, 3.2f, 1.6f, 0.06f, 0.88f, 0.96f);
                    Box( 4.2f, 40.8f,  0.6f, 3.0f, 4.0f, 4.2f, 0.045f, 0.84f, 0.94f);
                    break;

                default: // Fluted Stepped Spire (Right-Rear: vertical pilaster flutes + stepped crown + twin-fin finial)
                    Box(0f, 14.0f, 0f, 10.6f, 28.0f, 10.6f, 0.03f, 0.70f, 0.88f);
                    // 4 continuous vertical pilaster ribs creating deep sunlit/shadowed flutes
                    Box(-3.2f, 21.0f, -5.4f, 1.4f, 40.0f, 1.2f, 0.05f, 0.76f, 0.90f);
                    Box( 3.2f, 21.0f, -5.4f, 1.4f, 40.0f, 1.2f, 0.05f, 0.76f, 0.90f);
                    Box(-5.4f, 21.0f, -2.6f, 1.2f, 40.0f, 1.4f, 0.05f, 0.72f, 0.88f);
                    Box( 5.4f, 21.0f, -2.6f, 1.2f, 40.0f, 1.4f, 0.05f, 0.72f, 0.88f);
                    // Narrower upper fluted tiers
                    Box(0f, 34.0f, 0f, 8.2f, 14.0f, 8.2f, 0.035f, 0.78f, 0.91f);
                    Box(0f, 43.2f, 0f, 5.6f, 6.2f, 5.6f, 0.04f, 0.82f, 0.93f);
                    Box(0f, 47.8f, 0f, 3.2f, 4.0f, 3.2f, 0.05f, 0.86f, 0.95f);
                    // Slender twin-fin needle finial
                    Box(-0.7f, 52.4f, 0f, 0.75f, 5.8f, 1.4f, 0.06f, 0.90f, 0.96f);
                    Box( 0.7f, 51.6f, 0f, 0.75f, 4.2f, 1.4f, 0.06f, 0.88f, 0.96f);
                    break;
            }
            return mb.Build(name);
        }

        public static Mesh CreateThresholdDoorframe(float innerWidth, float innerHeight, float frameThick, float frameDepth, string name = "ThresholdDoorframe", int styleVariant = 0)
        {
            var mb = new MeshBuilder();
            float outerW = innerWidth + frameThick * 2f;
            float outerH = innerHeight + frameThick;

            // Main outer jambs, lintel & threshold sill
            mb.AddChamferedBox(new Vector3(-(innerWidth * 0.5f + frameThick * 0.5f), outerH * 0.5f, 0f), new Vector3(frameThick, outerH, frameDepth), 0.035f, 0.60f, 0.86f);
            mb.AddChamferedBox(new Vector3(innerWidth * 0.5f + frameThick * 0.5f, outerH * 0.5f, 0f), new Vector3(frameThick, outerH, frameDepth), 0.035f, 0.60f, 0.86f);
            mb.AddChamferedBox(new Vector3(0f, innerHeight + frameThick * 0.5f, 0f), new Vector3(outerW, frameThick, frameDepth * 1.08f), 0.035f, 0.76f, 0.88f);
            mb.AddChamferedBox(new Vector3(0f, 0.022f, 0f), new Vector3(outerW + 0.08f, 0.044f, frameDepth * 1.28f), 0.04f, 0.60f, 0.86f);

            // Two-tier recessed inner door reveals + stepped front architrave bevel & shadow groove (preserves exact inner aperture!)
            float stripT = frameThick * 0.24f;
            mb.AddChamferedBox(new Vector3(-(innerWidth * 0.5f - stripT * 0.2f), innerHeight * 0.5f, -frameDepth * 0.36f), new Vector3(stripT, innerHeight, frameDepth * 0.28f), 0.04f, 0.50f, 0.70f, 0.78f);
            mb.AddChamferedBox(new Vector3(innerWidth * 0.5f - stripT * 0.2f, innerHeight * 0.5f, -frameDepth * 0.36f), new Vector3(stripT, innerHeight, frameDepth * 0.28f), 0.04f, 0.50f, 0.70f, 0.78f);
            // Deep recessed inner shadow channel (tier 2) + crisp threshold step recess
            float grooveT = frameThick * 0.16f;
            mb.AddChamferedBox(new Vector3(-(innerWidth * 0.5f + grooveT * 0.12f), innerHeight * 0.5f, -frameDepth * 0.08f), new Vector3(grooveT, innerHeight, frameDepth * 0.30f), 0.05f, 0.36f, 0.48f, 0.54f);
            mb.AddChamferedBox(new Vector3(innerWidth * 0.5f + grooveT * 0.12f, innerHeight * 0.5f, -frameDepth * 0.08f), new Vector3(grooveT, innerHeight, frameDepth * 0.30f), 0.05f, 0.36f, 0.48f, 0.54f);
            mb.AddChamferedBox(new Vector3(0f, innerHeight + grooveT * 0.12f, -frameDepth * 0.08f), new Vector3(innerWidth + grooveT * 0.5f, grooveT, frameDepth * 0.30f), 0.05f, 0.36f, 0.48f, 0.54f);
            // Front stepped outer architrave molding for crisp architectural depth from Attic view
            float archT = frameThick * 0.42f;
            mb.AddChamferedBox(new Vector3(-(innerWidth * 0.5f + frameThick * 0.78f), outerH * 0.5f, -frameDepth * 0.46f), new Vector3(archT, outerH + 0.02f, frameDepth * 0.18f), 0.06f, 0.64f, 0.86f);
            mb.AddChamferedBox(new Vector3(innerWidth * 0.5f + frameThick * 0.78f, outerH * 0.5f, -frameDepth * 0.46f), new Vector3(archT, outerH + 0.02f, frameDepth * 0.18f), 0.06f, 0.64f, 0.86f);
            mb.AddChamferedBox(new Vector3(0f, innerHeight + frameThick * 0.78f, -frameDepth * 0.46f), new Vector3(outerW + archT * 0.6f, archT, frameDepth * 0.20f), 0.06f, 0.78f, 0.90f);

            if (styleVariant == 1)
            {
                // Door 1 (Colossus City): Stepped ziggurat golden architectural crown + carved pilaster plinths
                mb.AddChamferedBox(new Vector3(0f, outerH + frameThick * 0.26f, 0f), new Vector3(outerW + frameThick * 0.75f, frameThick * 0.52f, frameDepth * 1.28f), 0.04f, 0.80f, 0.90f);
                mb.AddChamferedBox(new Vector3(0f, outerH + frameThick * 0.66f, 0f), new Vector3(outerW * 0.78f, frameThick * 0.38f, frameDepth * 1.18f), 0.05f, 0.84f, 0.92f);
                mb.AddChamferedBox(new Vector3(0f, outerH + frameThick * 0.96f, 0f), new Vector3(outerW * 0.42f, frameThick * 0.30f, frameDepth * 1.08f), 0.06f, 0.88f, 0.95f);
                // Stepped pilaster plinths & capitals
                float px = innerWidth * 0.5f + frameThick * 0.5f;
                mb.AddChamferedBox(new Vector3(-px, 0.14f, 0f), new Vector3(frameThick * 1.32f, 0.24f, frameDepth * 1.20f), 0.06f, 0.64f, 0.84f);
                mb.AddChamferedBox(new Vector3( px, 0.14f, 0f), new Vector3(frameThick * 1.32f, 0.24f, frameDepth * 1.20f), 0.06f, 0.64f, 0.84f);
                mb.AddChamferedBox(new Vector3(-px, innerHeight - 0.02f, -frameDepth * 0.08f), new Vector3(frameThick * 1.22f, 0.10f, frameDepth * 1.14f), 0.06f, 0.78f, 0.90f);
                mb.AddChamferedBox(new Vector3( px, innerHeight - 0.02f, -frameDepth * 0.08f), new Vector3(frameThick * 1.22f, 0.10f, frameDepth * 1.14f), 0.06f, 0.78f, 0.90f);
            }
            else if (styleVariant == 2)
            {
                // Door 2 (Still Sea): Sleek dark obsidian architrave + celestial keystone & astrolabe horizon notches
                mb.AddChamferedBox(new Vector3(0f, outerH + frameThick * 0.20f, 0f), new Vector3(outerW + frameThick * 0.32f, frameThick * 0.40f, frameDepth * 1.16f), 0.04f, 0.54f, 0.72f, 0.78f);
                // Central celestial keystone & stepped horizon brow
                mb.AddChamferedBox(new Vector3(0f, outerH + frameThick * 0.54f, -frameDepth * 0.06f), new Vector3(0.28f, 0.18f, frameDepth * 1.22f), 0.14f, 0.62f, 0.80f, 0.88f);
                mb.AddChamferedBox(new Vector3(0f, outerH + frameThick * 0.22f, -frameDepth * 0.52f), new Vector3(innerWidth * 0.86f, 0.028f, 0.032f), 0.12f, 0.56f, 0.76f);
                // Side celestial scale ticks carved into outer jambs
                for (int t = 0; t < 4; t++)
                {
                    float ty = 0.55f + t * 0.44f;
                    float jx = innerWidth * 0.5f + frameThick * 0.5f;
                    mb.AddChamferedBox(new Vector3(-jx, ty, -frameDepth * 0.52f), new Vector3(frameThick * 0.70f, 0.024f, 0.028f), 0.12f, 0.52f, 0.72f);
                    mb.AddChamferedBox(new Vector3( jx, ty, -frameDepth * 0.52f), new Vector3(frameThick * 0.70f, 0.024f, 0.028f), 0.12f, 0.52f, 0.72f);
                }
            }
            else if (styleVariant == 3)
            {
                // Door 3 (The Backside): Raw theatrical casing with bolted corner gusset plates & rear batten overhang
                mb.AddChamferedBox(new Vector3(0f, outerH + frameThick * 0.22f, 0f), new Vector3(outerW + frameThick * 0.28f, frameThick * 0.42f, frameDepth * 1.12f), 0.04f, 0.72f, 0.86f);
                float gx = innerWidth * 0.5f + frameThick * 0.48f;
                // Bolted stage-flat corner gusset blocks on front (+Z) side facing the Attic
                mb.AddChamferedBox(new Vector3(-gx, innerHeight + 0.02f, frameDepth * 0.46f), new Vector3(0.22f, 0.22f, 0.045f), 0.08f, 0.68f, 0.86f);
                mb.AddChamferedBox(new Vector3( gx, innerHeight + 0.02f, frameDepth * 0.46f), new Vector3(0.22f, 0.22f, 0.045f), 0.08f, 0.68f, 0.86f);
                mb.AddChamferedBox(new Vector3(-gx, 0.18f, frameDepth * 0.46f), new Vector3(0.20f, 0.20f, 0.045f), 0.08f, 0.62f, 0.82f);
                mb.AddChamferedBox(new Vector3( gx, 0.18f, frameDepth * 0.46f), new Vector3(0.20f, 0.20f, 0.045f), 0.08f, 0.62f, 0.82f);
            }
            else
            {
                mb.AddChamferedBox(new Vector3(0f, outerH + frameThick * 0.28f, 0f), new Vector3(outerW + frameThick * 0.55f, frameThick * 0.55f, frameDepth * 1.24f), 0.04f, 0.82f, 0.88f);
            }

            return mb.Build(name);
        }

        /// <summary>Distinct metallic/brass trim overlay for each of the 3 Attic threshold doors (0 new renderers).</summary>
        public static Mesh CreateThresholdDoorTrim(float innerWidth, float innerHeight, float frameThick, float frameDepth, int styleVariant, string name = "ThresholdDoorTrim")
        {
            var mb = new MeshBuilder();
            float outerW = innerWidth + frameThick * 2f;
            float outerH = innerHeight + frameThick;

            // Slender glowing inner trim perimeter
            mb.AddChamferedBox(new Vector3(-(innerWidth * 0.5f + frameThick * 0.5f), outerH * 0.5f, 0f), new Vector3(frameThick, outerH, frameDepth), 0.08f, 0.80f, 0.92f);
            mb.AddChamferedBox(new Vector3(innerWidth * 0.5f + frameThick * 0.5f, outerH * 0.5f, 0f), new Vector3(frameThick, outerH, frameDepth), 0.08f, 0.80f, 0.92f);
            mb.AddChamferedBox(new Vector3(0f, innerHeight + frameThick * 0.5f, 0f), new Vector3(outerW, frameThick, frameDepth * 1.05f), 0.08f, 0.84f, 0.94f);

            if (styleVariant == 1)
            {
                // Door 1: Stepped golden crown inlay bar & recessed threshold brass strip
                mb.AddChamferedBox(new Vector3(0f, outerH + 0.18f, -0.02f), new Vector3(outerW * 0.72f, 0.026f, frameDepth * 1.35f), 0.12f, 0.88f, 0.96f);
                mb.AddChamferedBox(new Vector3(0f, 0.048f, -0.02f), new Vector3(innerWidth + 0.06f, 0.020f, frameDepth * 1.45f), 0.12f, 0.82f, 0.94f);
            }
            else if (styleVariant == 2)
            {
                // Door 2: Astrolabe brass index ticks + celestial crest diamond at top center
                mb.AddRotatedChamferedBox(new Vector3(0f, outerH + 0.14f, -0.03f), new Vector3(0.11f, 0.11f, 0.036f), Quaternion.Euler(0f, 0f, 45f), 0.16f, 0.88f, 0.96f);
                for (int t = -2; t <= 2; t++)
                {
                    if (t == 0) continue;
                    mb.AddChamferedBox(new Vector3(t * 0.24f, outerH + 0.06f, -0.02f), new Vector3(0.022f, 0.065f, 0.032f), 0.14f, 0.84f, 0.95f);
                }
            }
            else if (styleVariant == 3)
            {
                // Door 3: Three bold theatrical brass strap hinges & corner stage-bracket hardware visible on Attic (+Z) face!
                // Note: Door3_Trim is mounted at local z = -0.09f; shift hinges to +0.20f so they sit cleanly on the +0.11f closed panel face!
                float hingeZ = 0.205f;
                float[] hingeYs = { 0.42f, 1.12f, 1.82f };
                for (int h = 0; h < hingeYs.Length; h++)
                {
                    mb.AddChamferedBox(new Vector3(-innerWidth * 0.44f, hingeYs[h], hingeZ), new Vector3(0.24f, 0.065f, 0.028f), 0.12f, 0.84f, 0.95f);
                    mb.AddChamferedBox(new Vector3(-innerWidth * 0.56f, hingeYs[h], hingeZ + 0.006f), new Vector3(0.042f, 0.115f, 0.040f), 0.18f, 0.88f, 0.96f);
                }
                // Theatrical toggle latch on right stile
                mb.AddChamferedBox(new Vector3(innerWidth * 0.43f, 1.06f, hingeZ), new Vector3(0.10f, 0.16f, 0.035f), 0.14f, 0.86f, 0.96f);
            }

            return mb.Build(name);
        }

        /// <summary>
        /// Backstage theatrical wooden stage-flat panel for Door 3's Attic-facing front:
        /// horizontal battens, diagonal stage truss bracing, and corner gussets that signal "secret behind the set" in 2 seconds!
        /// </summary>
        public static Mesh CreateDoor3StageFlatPanel(string name = "Mesh_Door3ClosedSlab")
        {
            var mb = new MeshBuilder();
            // Slightly inset backing panel (leaves narrow theatrical edge seam at lower-right for subtle magenta leak)
            mb.AddChamferedBox(new Vector3(-0.008f, 1.10f, 0.072f), new Vector3(1.13f, 2.15f, 0.046f), 0.03f, 0.64f, 0.84f);

            // Exposed backstage timber perimeter battens + center transom rail on front (+Z) face
            mb.AddChamferedBox(new Vector3(-0.008f, 2.09f, 0.110f), new Vector3(1.11f, 0.095f, 0.042f), 0.06f, 0.78f, 0.90f);
            mb.AddChamferedBox(new Vector3(-0.008f, 1.12f, 0.110f), new Vector3(1.11f, 0.090f, 0.042f), 0.06f, 0.78f, 0.90f);
            mb.AddChamferedBox(new Vector3(-0.008f, 0.13f, 0.110f), new Vector3(1.11f, 0.095f, 0.042f), 0.06f, 0.72f, 0.88f);
            mb.AddChamferedBox(new Vector3(-0.525f, 1.10f, 0.110f), new Vector3(0.090f, 2.05f, 0.042f), 0.06f, 0.74f, 0.88f);
            mb.AddChamferedBox(new Vector3( 0.505f, 1.10f, 0.110f), new Vector3(0.090f, 2.05f, 0.042f), 0.06f, 0.74f, 0.88f);

            // Bold diagonal theatrical stage-flat Z-braces in upper and lower bays
            mb.AddRotatedChamferedBox(new Vector3(-0.010f, 1.605f, 0.112f), new Vector3(0.078f, 1.24f, 0.038f), Quaternion.Euler(0f, 0f, -44f), 0.08f, 0.76f, 0.90f);
            mb.AddRotatedChamferedBox(new Vector3(-0.010f, 0.625f, 0.112f), new Vector3(0.078f, 1.24f, 0.038f), Quaternion.Euler(0f, 0f,  44f), 0.08f, 0.74f, 0.88f);

            // Plywood bolted triangular/chamfered corner gusset plates
            mb.AddChamferedBox(new Vector3(-0.44f, 1.98f, 0.132f), new Vector3(0.17f, 0.17f, 0.018f), 0.10f, 0.82f, 0.92f);
            mb.AddChamferedBox(new Vector3( 0.42f, 1.98f, 0.132f), new Vector3(0.17f, 0.17f, 0.018f), 0.10f, 0.82f, 0.92f);
            mb.AddChamferedBox(new Vector3(-0.44f, 0.24f, 0.132f), new Vector3(0.17f, 0.17f, 0.018f), 0.10f, 0.78f, 0.90f);
            mb.AddChamferedBox(new Vector3( 0.42f, 0.24f, 0.132f), new Vector3(0.17f, 0.17f, 0.018f), 0.10f, 0.78f, 0.90f);

            return mb.Build(name);
        }

        /// <summary>
        /// Embossed museum silhouette relief plaque for the Attic Relic Shelf lower bay (~150 tris each, merged into Mesh_ShelfSockets):
        ///   0 = Tower Lantern, 1 = Star Astrolabe Ring, 2 = Bronze Amethyst Mechanical Cube.
        /// Front relief faces local -Z toward the player!
        /// </summary>
        public static Mesh CreateShelfRelicReliefPlaque(int relicIndex, string name = "ShelfRelicRelief")
        {
            var mb = new MeshBuilder();
            // Stepped museum display stand + beveled tablet backing (0.165 x 0.155 x 0.026m)
            mb.AddChamferedBox(new Vector3(0f, 0.012f, 0.008f), new Vector3(0.185f, 0.024f, 0.068f), 0.12f, 0.68f, 0.84f);
            mb.AddChamferedBox(new Vector3(0f, 0.095f, 0.004f), new Vector3(0.162f, 0.150f, 0.024f), 0.08f, 0.74f, 0.88f);
            // Thin recessed bezel border
            mb.AddChamferedBox(new Vector3(0f, 0.164f, -0.010f), new Vector3(0.166f, 0.014f, 0.012f), 0.14f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(0f, 0.028f, -0.010f), new Vector3(0.166f, 0.014f, 0.012f), 0.14f, 0.78f, 0.90f);

            const float rz = -0.013f;
            if (relicIndex == 0)
            {
                // Relic 1: Stepped Sandstone Tower Lantern embossed silhouette
                mb.AddChamferedBox(new Vector3(0f, 0.056f, rz), new Vector3(0.086f, 0.024f, 0.014f), 0.14f, 0.86f, 0.95f);
                mb.AddChamferedBox(new Vector3(0f, 0.088f, rz), new Vector3(0.062f, 0.044f, 0.016f), 0.14f, 0.90f, 0.97f);
                mb.AddChamferedBox(new Vector3(0f, 0.118f, rz), new Vector3(0.072f, 0.012f, 0.016f), 0.16f, 0.92f, 0.98f);
                mb.AddChamferedBox(new Vector3(0f, 0.138f, rz), new Vector3(0.032f, 0.028f, 0.016f), 0.16f, 0.94f, 0.99f);
            }
            else if (relicIndex == 1)
            {
                // Relic 2: Star Astrolabe ring + horizontal celestial bar + central diamond star
                mb.AddChamferedBox(new Vector3(0f, 0.138f, rz), new Vector3(0.094f, 0.014f, 0.014f), 0.16f, 0.88f, 0.96f);
                mb.AddChamferedBox(new Vector3(0f, 0.052f, rz), new Vector3(0.094f, 0.014f, 0.014f), 0.16f, 0.86f, 0.95f);
                mb.AddChamferedBox(new Vector3(-0.042f, 0.095f, rz), new Vector3(0.014f, 0.094f, 0.014f), 0.16f, 0.88f, 0.96f);
                mb.AddChamferedBox(new Vector3( 0.042f, 0.095f, rz), new Vector3(0.014f, 0.094f, 0.014f), 0.16f, 0.88f, 0.96f);
                mb.AddRotatedChamferedBox(new Vector3(0f, 0.095f, rz - 0.002f), new Vector3(0.034f, 0.034f, 0.016f), Quaternion.Euler(0f, 0f, 45f), 0.20f, 0.94f, 1.0f);
            }
            else
            {
                // Relic 3: Bronze Mechanical Cube embossed silhouette + porthole frame + faceted crystal core
                mb.AddChamferedBox(new Vector3(0f, 0.095f, rz), new Vector3(0.088f, 0.088f, 0.012f), 0.14f, 0.84f, 0.94f);
                mb.AddRotatedChamferedBox(new Vector3(0f, 0.095f, rz - 0.004f), new Vector3(0.044f, 0.044f, 0.014f), Quaternion.Euler(0f, 0f, 45f), 0.22f, 0.94f, 1.0f);
                mb.AddChamferedBox(new Vector3(-0.036f, 0.131f, rz - 0.003f), new Vector3(0.016f, 0.016f, 0.012f), 0.18f, 0.90f, 0.97f);
                mb.AddChamferedBox(new Vector3( 0.036f, 0.131f, rz - 0.003f), new Vector3(0.016f, 0.016f, 0.012f), 0.18f, 0.90f, 0.97f);
            }

            return mb.Build(name);
        }

        public static Mesh CreatePortalQuad(float width, float height, string name = "PortalQuad")
        {
            float hw = width * 0.5f;
            Mesh m = new Mesh { name = name };
            m.SetVertices(new[]
            {
                new Vector3(-hw, 0f, 0f),
                new Vector3(-hw, height, 0f),
                new Vector3(hw, height, 0f),
                new Vector3(hw, 0f, 0f)
            });
            m.SetNormals(new[] { Vector3.back, Vector3.back, Vector3.back, Vector3.back });
            m.SetColors(new[] { Color.white, Color.white, Color.white, Color.white });
            m.SetUVs(0, new[] { Vector2.zero, Vector2.up, Vector2.one, Vector2.right });
            m.SetTriangles(new[] { 0, 1, 2, 0, 2, 3 }, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh CreateSkySphere(float radius, int latSegments = 20, int lonSegments = 32, string name = "SkySphere")
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();

            for (int y = 0; y <= latSegments; y++)
            {
                float v = (float)y / latSegments;
                float phi = v * Mathf.PI;
                float sinPhi = Mathf.Sin(phi);
                float cosPhi = Mathf.Cos(phi);

                for (int x = 0; x <= lonSegments; x++)
                {
                    float u = (float)x / lonSegments;
                    float theta = u * Mathf.PI * 2f;
                    Vector3 dir = new Vector3(sinPhi * Mathf.Cos(theta), cosPhi, sinPhi * Mathf.Sin(theta));
                    verts.Add(dir * radius);
                    norms.Add(dir);
                    cols.Add(Color.white);
                }
            }

            int stride = lonSegments + 1;
            for (int y = 0; y < latSegments; y++)
            {
                for (int x = 0; x < lonSegments; x++)
                {
                    int i0 = y * stride + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i1); tris.Add(i2);
                    tris.Add(i1); tris.Add(i3); tris.Add(i2);
                }
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Soft feathered dark contact shadow patch (elliptical or rectangular) for grounding furniture.</summary>
        public static Mesh CreateContactShadowEllipse(float rx, float rz, float centerAlpha = 0.56f, int segments = 24, string name = "ContactShadowEllipse")
        {
            var verts = new List<Vector3>(segments * 2 + 1) { Vector3.zero };
            var norms = new List<Vector3>(segments * 2 + 1) { Vector3.up };
            var cols = new List<Color>(segments * 2 + 1) { new Color(0.10f, 0.13f, 0.19f, centerAlpha) };
            var tris = new List<int>(segments * 9);

            // Inner core ring (0.58 radius, still dark) + outer feathered fade to 0.0
            for (int i = 0; i < segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * rx * 0.58f, 0f, Mathf.Sin(a) * rz * 0.58f));
                norms.Add(Vector3.up);
                cols.Add(new Color(0.10f, 0.13f, 0.19f, centerAlpha * 0.72f));
            }
            for (int i = 0; i < segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * rx, 0f, Mathf.Sin(a) * rz));
                norms.Add(Vector3.up);
                cols.Add(new Color(0.10f, 0.13f, 0.19f, 0.0f));
            }

            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                int in0 = 1 + i, in1 = 1 + next;
                int out0 = 1 + segments + i, out1 = 1 + segments + next;
                tris.Add(0); tris.Add(in1); tris.Add(in0);
                tris.Add(in0); tris.Add(in1); tris.Add(out1);
                tris.Add(in0); tris.Add(out1); tris.Add(out0);
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Warm soft elliptical reading-light pool decal cast onto the giant oak shelf around the Attic.</summary>
        public static Mesh CreateWarmLightPoolDisc(float rx, float rz, int segments = 32, string name = "WarmLightPoolDisc")
        {
            var verts = new List<Vector3>(segments * 2 + 1) { Vector3.zero };
            var norms = new List<Vector3>(segments * 2 + 1) { Vector3.up };
            var cols = new List<Color>(segments * 2 + 1) { new Color(0.96f, 0.85f, 0.62f, 0.34f) };
            var tris = new List<int>(segments * 9);

            for (int i = 0; i < segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * rx * 0.55f, 0f, Mathf.Sin(a) * rz * 0.55f));
                norms.Add(Vector3.up);
                cols.Add(new Color(0.95f, 0.84f, 0.60f, 0.18f));
            }
            for (int i = 0; i < segments; i++)
            {
                float a = (float)i / segments * Mathf.PI * 2f;
                verts.Add(new Vector3(Mathf.Cos(a) * rx, 0f, Mathf.Sin(a) * rz));
                norms.Add(Vector3.up);
                cols.Add(new Color(0.95f, 0.84f, 0.60f, 0.0f));
            }

            for (int i = 0; i < segments; i++)
            {
                int next = (i + 1) % segments;
                int in0 = 1 + i, in1 = 1 + next;
                int out0 = 1 + segments + i, out1 = 1 + segments + next;
                tris.Add(0); tris.Add(in1); tris.Add(in0);
                tris.Add(in0); tris.Add(in1); tris.Add(out1);
                tris.Add(in0); tris.Add(out1); tris.Add(out0);
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh CreateSunbeamShaft(float topWidth, float bottomWidth, float length, int sides = 18, string name = "SunbeamShaft")
        {
            var verts = new List<Vector3>();
            var norms = new List<Vector3>();
            var cols = new List<Color>();
            var tris = new List<int>();

            float[] rings = { 0f, 0.14f, 0.72f, 1.0f };
            float[] alphas = { 0.0f, 0.90f, 0.62f, 0.0f };

            for (int r = 0; r < rings.Length; r++)
            {
                float t = rings[r];
                float rad = Mathf.Lerp(topWidth * 0.5f, bottomWidth * 0.5f, t);
                float y = -t * length;
                Color c = new Color(1f, 0.95f, 0.82f, alphas[r]);

                for (int s = 0; s <= sides; s++)
                {
                    float a = (float)s / sides * Mathf.PI * 2f;
                    Vector3 n = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                    verts.Add(new Vector3(n.x * rad, y, n.z * rad * 0.72f));
                    norms.Add(n);
                    cols.Add(c);
                }
            }

            int stride = sides + 1;
            for (int r = 0; r < rings.Length - 1; r++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int i0 = r * stride + s;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Subtle, small sunlit dust motes strictly confined inside the angled Attic sunbeam cylinder (70% fewer!).</summary>
        public static Mesh CreateFocusedSunbeamDust(int count, Vector3 startPos, Vector3 endPos, float radius, int seed, string name = "SunbeamDustMotes")
        {
            var rng = new System.Random(seed);
            var verts = new List<Vector3>(count * 4);
            var norms = new List<Vector3>(count * 4);
            var cols = new List<Color>(count * 4);
            var tris = new List<int>(count * 6);

            Vector3 axis = (endPos - startPos).normalized;
            Vector3 perpA = Vector3.Cross(axis, Vector3.forward).normalized;
            Vector3 perpB = Vector3.Cross(axis, perpA).normalized;

            for (int i = 0; i < count; i++)
            {
                float along = Mathf.Lerp(0.12f, 0.92f, (float)rng.NextDouble());
                float radial = Mathf.Sqrt((float)rng.NextDouble()) * radius * Mathf.Lerp(0.55f, 1.15f, along);
                float angle = (float)rng.NextDouble() * Mathf.PI * 2f;

                Vector3 pos = Vector3.Lerp(startPos, endPos, along)
                            + perpA * (Mathf.Cos(angle) * radial)
                            + perpB * (Mathf.Sin(angle) * radial * 0.72f);

                float sz = Mathf.Lerp(0.005f, 0.011f, (float)rng.NextDouble());
                float alpha = Mathf.Lerp(0.28f, 0.76f, (float)rng.NextDouble());
                Quaternion rot = Quaternion.Euler(
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 360f);

                Vector3 r = rot * Vector3.right * sz;
                Vector3 u = rot * Vector3.up * sz;
                Vector3 n = rot * Vector3.back;
                Color c = new Color(1f, 0.95f, 0.82f, alpha);

                int idx = verts.Count;
                verts.Add(pos + u);
                verts.Add(pos + r);
                verts.Add(pos - u);
                verts.Add(pos - r);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                cols.Add(c); cols.Add(c); cols.Add(c); cols.Add(c);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        /// <summary>Delicate constellation starfield (1/4 size stars with randomized scale & luminance 0.28..1.0).</summary>
        public static Mesh CreateStarfieldDome(float radius, int starCount, bool mirroredBelow, int seed, string name = "StarfieldDome")
        {
            var rng = new System.Random(seed);
            var verts = new List<Vector3>(starCount * 4);
            var norms = new List<Vector3>(starCount * 4);
            var cols = new List<Color>(starCount * 4);
            var tris = new List<int>(starCount * 6);

            for (int i = 0; i < starCount; i++)
            {
                float u = (float)rng.NextDouble();
                float v = (float)rng.NextDouble();
                float theta = u * Mathf.PI * 2f;
                float elev = Mathf.Lerp(0.05f, 0.96f, v * v * 0.42f + v * 0.58f);
                float cosE = Mathf.Sqrt(Mathf.Max(0f, 1f - elev * elev));

                Vector3 dir = new Vector3(cosE * Mathf.Cos(theta), elev, cosE * Mathf.Sin(theta));
                if (mirroredBelow) dir.y = -dir.y;

                Vector3 center = dir * radius + new Vector3(0f, mirroredBelow ? -0.36f : 0f, 0f);
                Vector3 toCam = (-dir).normalized;
                Vector3 tangent = Vector3.Cross(toCam, Mathf.Abs(toCam.y) > 0.95f ? Vector3.right : Vector3.up).normalized;
                Vector3 bitangent = Vector3.Cross(toCam, tangent).normalized;

                // 1/4 size delicate pinpoint stars with power-law constellation hierarchy
                float rSize = Mathf.Pow((float)rng.NextDouble(), 2.8f);
                float sz = Mathf.Lerp(0.20f, 0.68f, rSize);
                if (mirroredBelow) sz *= 1.08f;

                float lum = Mathf.Lerp(0.28f, 1.0f, Mathf.Pow((float)rng.NextDouble(), 1.4f));
                // Subtle warm-gold vs cool-blue star color variation
                float tintSeed = (float)rng.NextDouble();
                Color c = (tintSeed < 0.3f)
                    ? new Color(lum * 0.88f, lum * 0.94f, lum, lum)
                    : new Color(lum, lum * 0.95f, lum * 0.84f, lum);

                int idx = verts.Count;
                verts.Add(center + bitangent * sz);
                verts.Add(center + tangent * sz);
                verts.Add(center - bitangent * sz);
                verts.Add(center - tangent * sz);
                norms.Add(toCam); norms.Add(toCam); norms.Add(toCam); norms.Add(toCam);
                cols.Add(c); cols.Add(c); cols.Add(c); cols.Add(c);

                Vector3 triN = Vector3.Cross(verts[idx + 1] - verts[idx], verts[idx + 2] - verts[idx]);
                if (Vector3.Dot(triN, toCam) >= 0f)
                {
                    tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                    tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
                }
                else
                {
                    tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 1);
                    tris.Add(idx); tris.Add(idx + 3); tris.Add(idx + 2);
                }
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh CreateSubdividedWaterPlane(float width, float depth, int segX = 64, int segZ = 64, string name = "WaterPlane")
        {
            var verts = new List<Vector3>((segX + 1) * (segZ + 1));
            var norms = new List<Vector3>((segX + 1) * (segZ + 1));
            var cols = new List<Color>((segX + 1) * (segZ + 1));
            var tris = new List<int>(segX * segZ * 6);

            for (int z = 0; z <= segZ; z++)
            {
                float vz = (float)z / segZ;
                float pz = Mathf.Pow(vz, 1.55f) * depth;
                for (int x = 0; x <= segX; x++)
                {
                    float vx = (float)x / segX * 2f - 1f;
                    float px = Mathf.Sign(vx) * Mathf.Pow(Mathf.Abs(vx), 1.35f) * (width * 0.5f);
                    verts.Add(new Vector3(px, 0f, pz));
                    norms.Add(Vector3.up);
                    cols.Add(Color.white);
                }
            }

            int stride = segX + 1;
            for (int z = 0; z < segZ; z++)
            {
                for (int x = 0; x < segX; x++)
                {
                    int i0 = z * stride + x;
                    int i1 = i0 + 1;
                    int i2 = i0 + stride;
                    int i3 = i2 + 1;
                    tris.Add(i0); tris.Add(i2); tris.Add(i1);
                    tris.Add(i1); tris.Add(i2); tris.Add(i3);
                }
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        public static Mesh CreateRelicMesh(int kind, string name = "RelicMesh")
        {
            var mb = new MeshBuilder();
            if (kind == 1)
            {
                // Relic 1: Miniature Carved Sandstone Megalith Tower (stepped architectural silhouette + cornice bands)
                mb.AddChamferedBox(new Vector3(0f, 0.024f, 0f), new Vector3(0.118f, 0.048f, 0.118f), 0.09f, 0.76f, 0.88f);
                mb.AddChamferedBox(new Vector3(0f, 0.088f, 0f), new Vector3(0.088f, 0.086f, 0.088f), 0.08f, 0.80f, 0.90f);
                mb.AddChamferedBox(new Vector3(0f, 0.136f, 0f), new Vector3(0.098f, 0.016f, 0.098f), 0.12f, 0.86f, 0.93f);
                mb.AddChamferedBox(new Vector3(0f, 0.194f, 0f), new Vector3(0.060f, 0.104f, 0.060f), 0.09f, 0.85f, 0.93f);
                mb.AddChamferedBox(new Vector3(0f, 0.264f, 0f), new Vector3(0.030f, 0.048f, 0.030f), 0.12f, 0.90f, 0.96f);
            }
            else if (kind == 2)
            {
                // Relic 2: Miniature Obsidian Star-Tablet & Celestial Horizon Ring
                mb.AddChamferedBox(new Vector3(0f, 0.018f, 0f), new Vector3(0.122f, 0.036f, 0.092f), 0.12f, 0.78f, 0.88f);
                mb.AddChamferedBox(new Vector3(0f, 0.118f, 0f), new Vector3(0.108f, 0.156f, 0.034f), 0.14f, 0.84f, 0.93f);
                mb.AddChamferedBox(new Vector3(0f, 0.118f, 0f), new Vector3(0.148f, 0.020f, 0.112f), 0.12f, 0.86f, 0.94f);
                mb.AddChamferedBox(new Vector3(0f, 0.212f, 0f), new Vector3(0.042f, 0.042f, 0.042f), 0.28f, 0.90f, 0.96f);
            }
            else
            {
                // Relic 3: Miniature Weathered Granite Lighthouse-Threshold Arch & Faceted Lantern Core
                mb.AddChamferedBox(new Vector3(0f, 0.016f, 0f), new Vector3(0.132f, 0.032f, 0.092f), 0.10f, 0.76f, 0.88f);
                mb.AddChamferedBox(new Vector3(-0.046f, 0.114f, 0f), new Vector3(0.032f, 0.172f, 0.042f), 0.10f, 0.80f, 0.90f);
                mb.AddChamferedBox(new Vector3(0.046f, 0.114f, 0f), new Vector3(0.032f, 0.172f, 0.042f), 0.10f, 0.80f, 0.90f);
                mb.AddChamferedBox(new Vector3(0f, 0.208f, 0f), new Vector3(0.136f, 0.030f, 0.054f), 0.10f, 0.86f, 0.93f);
                mb.AddChamferedBox(new Vector3(0f, 0.236f, 0f), new Vector3(0.078f, 0.026f, 0.046f), 0.14f, 0.88f, 0.95f);
                mb.AddChamferedBox(new Vector3(0f, 0.108f, 0f), new Vector3(0.048f, 0.068f, 0.048f), 0.22f, 0.88f, 0.96f);
            }
            return mb.Build(name);
        }

        public static Mesh CreateHintGlyphMesh(int kind, string name = "HintGlyph")
        {
            var mb = new MeshBuilder();
            if (kind == 1)
            {
                mb.AddChamferedBox(new Vector3(-0.055f, 0.05f, 0f), new Vector3(0.11f, 0.024f, 0.024f), 0.10f);
                mb.AddChamferedBox(new Vector3(0.055f, 0.05f, 0f), new Vector3(0.11f, 0.024f, 0.024f), 0.10f);
                mb.AddChamferedBox(new Vector3(0f, 0.14f, 0f), new Vector3(0.03f, 0.16f, 0.024f), 0.10f);
                mb.AddChamferedBox(new Vector3(0f, 0.24f, 0f), new Vector3(0.11f, 0.03f, 0.028f), 0.12f);
            }
            else if (kind == 2)
            {
                mb.AddChamferedBox(new Vector3(0f, 0.12f, 0f), new Vector3(0.24f, 0.022f, 0.022f), 0.10f);
                mb.AddChamferedBox(new Vector3(0f, -0.12f, 0f), new Vector3(0.24f, 0.022f, 0.022f), 0.10f);
                mb.AddChamferedBox(new Vector3(-0.12f, 0f, 0f), new Vector3(0.022f, 0.24f, 0.022f), 0.10f);
                mb.AddChamferedBox(new Vector3(0.12f, 0f, 0f), new Vector3(0.022f, 0.24f, 0.022f), 0.10f);
                mb.AddChamferedBox(Vector3.zero, new Vector3(0.065f, 0.065f, 0.03f), 0.15f);
            }
            else
            {
                mb.AddChamferedBox(new Vector3(0f, 0f, 0f), new Vector3(0.22f, 0.026f, 0.026f), 0.10f);
                mb.AddChamferedBox(new Vector3(0.12f, 0f, 0f), new Vector3(0.065f, 0.065f, 0.035f), 0.15f);
            }
            return mb.Build(name);
        }

        public static Mesh CombineMeshes(List<CombineInstance> instances, string name)
        {
            Mesh combined = new Mesh { name = name };
            int totalVerts = 0;
            for (int i = 0; i < instances.Count; i++)
            {
                if (instances[i].mesh != null) totalVerts += instances[i].mesh.vertexCount;
            }
            if (totalVerts > 65000) combined.indexFormat = IndexFormat.UInt32;
            combined.CombineMeshes(instances.ToArray(), true, true, false);
            combined.RecalculateBounds();
            return combined;
        }

        // =========================================================================
        // V2.0 CROSS-VIGNETTE & GIANT TWILIGHT ATMOSPHERE PROCEDURAL MESHES
        // =========================================================================

        /// <summary>Luminous chamfered structural wireframe blueprint rib cage for Vignette 2.</summary>
        public static Mesh CreateBlueprintRibCage(float width, float height, int floors, string name = "BlueprintRibCage")
        {
            var mb = new MeshBuilder();
            float hw = width * 0.5f;
            float thick = Mathf.Max(0.28f, width * 0.032f);

            // 4 vertical corner columns
            mb.AddChamferedBox(new Vector3(-hw, height * 0.5f, -hw), new Vector3(thick, height, thick), 0.12f, 0.85f, 0.94f);
            mb.AddChamferedBox(new Vector3(hw, height * 0.5f, -hw), new Vector3(thick, height, thick), 0.12f, 0.85f, 0.94f);
            mb.AddChamferedBox(new Vector3(-hw, height * 0.5f, hw), new Vector3(thick, height, thick), 0.12f, 0.85f, 0.94f);
            mb.AddChamferedBox(new Vector3(hw, height * 0.5f, hw), new Vector3(thick, height, thick), 0.12f, 0.85f, 0.94f);

            // Horizontal structural floor bands
            int count = Mathf.Max(2, floors);
            for (int i = 0; i <= count; i++)
            {
                float y = (float)i / count * height;
                mb.AddChamferedBox(new Vector3(0f, y, -hw), new Vector3(width + thick, thick * 0.72f, thick * 0.72f), 0.12f, 0.86f, 0.95f);
                mb.AddChamferedBox(new Vector3(0f, y, hw), new Vector3(width + thick, thick * 0.72f, thick * 0.72f), 0.12f, 0.86f, 0.95f);
                mb.AddChamferedBox(new Vector3(-hw, y, 0f), new Vector3(thick * 0.72f, thick * 0.72f, width + thick), 0.12f, 0.86f, 0.95f);
                mb.AddChamferedBox(new Vector3(hw, y, 0f), new Vector3(thick * 0.72f, thick * 0.72f, width + thick), 0.12f, 0.86f, 0.95f);
            }
            return mb.Build(name);
        }

        /// <summary>
        /// Sculpted coastal lighthouse spiral stone tower base + external helical masonry staircase
        /// + corbeled observation gallery (1 merged chamfered mesh for Vig3).
        /// </summary>
        public static Mesh CreateCoastalLighthouseSpiralTower(string name = "CoastalLighthouseSpiralTower")
        {
            var mb = new MeshBuilder();

            // 1. Tapered 12-sided sculpted coastal stone lighthouse shaft rising straight from the mirror sea (Y = -2..19.2)
            Vector3[] shaftCenters =
            {
                new Vector3(0f, -2.5f, 0f),
                new Vector3(0f,  0.0f, 0f),
                new Vector3(0f,  4.5f, 0f),
                new Vector3(0f, 10.0f, 0f),
                new Vector3(0f, 15.5f, 0f),
                new Vector3(0f, 18.4f, 0f),
                new Vector3(0f, 19.3f, 0f)
            };
            Vector2[] shaftRadii =
            {
                new Vector2(3.8f, 3.8f),
                new Vector2(3.4f, 3.4f),
                new Vector2(2.9f, 2.9f),
                new Vector2(2.45f, 2.45f),
                new Vector2(2.05f, 2.05f),
                new Vector2(2.55f, 2.55f), // Corbeled gallery flare
                new Vector2(2.85f, 2.85f)  // Gallery deck outer rim
            };
            var xAx = new Vector3[shaftCenters.Length];
            var zAx = new Vector3[shaftCenters.Length];
            for (int i = 0; i < shaftCenters.Length; i++) { xAx[i] = Vector3.right; zAx[i] = Vector3.forward; }
            mb.AddLoftedLimb(shaftCenters, shaftRadii, xAx, zAx, sides: 12, capStart: true, capEnd: true);

            // 1B. Sculpted stepped rocky sea cliff base emerging from the mirror water beneath the 12-faceted shaft
            mb.AddChamferedBox(new Vector3(0f, -1.10f, 0f), new Vector3(11.4f, 2.4f, 10.6f), 0.12f, 0.62f, 0.84f);
            mb.AddChamferedBox(new Vector3(-2.6f, -0.35f, -1.9f), new Vector3(5.8f, 2.5f, 5.4f), 0.14f, 0.66f, 0.86f);
            mb.AddChamferedBox(new Vector3(2.9f, -0.55f, -1.4f), new Vector3(5.4f, 2.1f, 5.8f), 0.14f, 0.66f, 0.86f);
            mb.AddChamferedBox(new Vector3(0.4f, -0.20f, 2.8f), new Vector3(6.6f, 2.6f, 5.2f), 0.14f, 0.68f, 0.86f);
            mb.AddChamferedBox(new Vector3(-1.4f, 0.55f, 0.8f), new Vector3(5.6f, 1.5f, 5.2f), 0.12f, 0.72f, 0.88f);

            // 2. Sculpted Spiral Stone Staircase wrapping 310 degrees up the masonry shaft!
            const int stairSteps = 22;
            for (int s = 0; s < stairSteps; s++)
            {
                float t = (float)s / (stairSteps - 1);
                float angle = (-150f + t * 310f) * Mathf.Deg2Rad;
                float y = Mathf.Lerp(0.45f, 16.6f, t);
                float shaftR = Mathf.Lerp(3.35f, 2.08f, t);
                float r = shaftR + 0.55f;
                float cx = Mathf.Cos(angle) * r;
                float cz = Mathf.Sin(angle) * r;

                // Cantilevered chamfered stone tread + outer low parapet curb
                mb.AddChamferedBox(new Vector3(cx, y, cz), new Vector3(1.45f, 0.42f, 1.15f), 0.10f, 0.74f, 0.90f);
                float curbR = r + 0.55f;
                mb.AddChamferedBox(new Vector3(Mathf.Cos(angle) * curbR, y + 0.48f, Mathf.Sin(angle) * curbR), new Vector3(0.32f, 0.72f, 0.32f), 0.12f, 0.78f, 0.92f);
            }

            // 3. Architectural Observation Gallery Deck + 8 Perimeter Balustrade Posts
            mb.AddChamferedBox(new Vector3(0f, 19.55f, 0f), new Vector3(6.2f, 0.55f, 6.2f), 0.08f, 0.80f, 0.92f);
            for (int p = 0; p < 8; p++)
            {
                float a = p * (Mathf.PI * 2f / 8f) + Mathf.PI / 8f;
                float pr = 2.72f;
                mb.AddChamferedBox(new Vector3(Mathf.Cos(a) * pr, 20.30f, Mathf.Sin(a) * pr), new Vector3(0.28f, 1.05f, 0.28f), 0.12f, 0.82f, 0.94f);
            }
            // Gallery handrail band
            mb.AddChamferedBox(new Vector3(0f, 20.85f, -2.72f), new Vector3(5.6f, 0.18f, 0.22f), 0.12f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(0f, 20.85f,  2.72f), new Vector3(5.6f, 0.18f, 0.22f), 0.12f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(-2.72f, 20.85f, 0f), new Vector3(0.22f, 0.18f, 5.6f), 0.12f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3( 2.72f, 20.85f, 0f), new Vector3(0.22f, 0.18f, 5.6f), 0.12f, 0.84f, 0.94f);

            // 4. Simplified underwater mirror reflection merged into the SAME mesh (0 new renderers, mirrored around waterY = -0.18f!)
            // Omits the 22 individual spiral stairs so the reflection reads as a serene, dark coastal silhouette (~47% PBR brightness).
            var reflSrc = new MeshBuilder();
            Vector3[] reflShaftCenters =
            {
                new Vector3(0f, -0.18f, 0f),
                new Vector3(0f,  4.50f, 0f),
                new Vector3(0f, 10.00f, 0f),
                new Vector3(0f, 15.50f, 0f),
                new Vector3(0f, 18.40f, 0f),
                new Vector3(0f, 19.30f, 0f)
            };
            Vector2[] reflShaftRadii =
            {
                new Vector2(3.42f, 3.42f),
                new Vector2(2.90f, 2.90f),
                new Vector2(2.45f, 2.45f),
                new Vector2(2.05f, 2.05f),
                new Vector2(2.55f, 2.55f),
                new Vector2(2.85f, 2.85f)
            };
            var rxAx = new Vector3[reflShaftCenters.Length];
            var rzAx = new Vector3[reflShaftCenters.Length];
            for (int i = 0; i < reflShaftCenters.Length; i++) { rxAx[i] = Vector3.right; rzAx[i] = Vector3.forward; }
            reflSrc.AddLoftedLimb(reflShaftCenters, reflShaftRadii, rxAx, rzAx, sides: 10, capStart: false, capEnd: true);
            // Reflected coastal cliff skirt + observation gallery deck
            reflSrc.AddChamferedBox(new Vector3(0f, 0.32f, 0f), new Vector3(10.6f, 1.0f, 9.8f), 0.12f, 0.65f, 0.85f);
            reflSrc.AddChamferedBox(new Vector3(-2.4f, 0.42f, -1.7f), new Vector3(5.2f, 1.2f, 4.8f), 0.14f, 0.68f, 0.86f);
            reflSrc.AddChamferedBox(new Vector3( 2.6f, 0.35f, -1.2f), new Vector3(4.8f, 1.0f, 5.2f), 0.14f, 0.68f, 0.86f);
            reflSrc.AddChamferedBox(new Vector3(0f, 19.65f, 0f), new Vector3(6.2f, 0.85f, 6.2f), 0.08f, 0.80f, 0.90f);
            mb.AppendMirroredCopy(reflSrc, mirrorY: -0.18f, colorR: 0.18f, colorA: 0.45f);

            return mb.Build(name);
        }

        /// <summary>
        /// Architectural glowing glass lantern cupola + mullions + stepped dome + finial for Vig3,
        /// PLUS simplified underwater mirror reflection around localWaterY = waterY - cupolaLocalY (-0.18 - 19.80 = -19.98m).
        /// </summary>
        public static Mesh CreateLighthouseLanternCupola(string name = "LighthouseLanternCupola", float cupolaLocalY = 19.80f, float waterY = -0.18f)
        {
            var mb = new MeshBuilder();
            // Glowing octagonal lantern chamber glass core (Y = 0..3.6 relative to gallery top Y=19.8)
            Vector3[] glassCenters =
            {
                new Vector3(0f, 0.0f, 0f),
                new Vector3(0f, 0.45f, 0f),
                new Vector3(0f, 3.25f, 0f),
                new Vector3(0f, 3.65f, 0f)
            };
            Vector2[] glassRadii =
            {
                new Vector2(1.75f, 1.75f),
                new Vector2(1.52f, 1.52f),
                new Vector2(1.52f, 1.52f),
                new Vector2(1.95f, 1.95f)
            };
            var xAx = new[] { Vector3.right, Vector3.right, Vector3.right, Vector3.right };
            var zAx = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            mb.AddLoftedLimb(glassCenters, glassRadii, xAx, zAx, sides: 8, capStart: true, capEnd: true);

            // 6 vertical framing lantern mullions
            for (int m = 0; m < 6; m++)
            {
                float a = m * (Mathf.PI * 2f / 6f);
                mb.AddChamferedBox(new Vector3(Mathf.Cos(a) * 1.68f, 1.85f, Mathf.Sin(a) * 1.68f), new Vector3(0.24f, 3.45f, 0.24f), 0.12f, 0.78f, 0.92f);
            }

            // Overhanging lantern cornice, lofted curved cupola dome & finial spire
            Vector3[] domeCenters =
            {
                new Vector3(0f, 3.60f, 0f),
                new Vector3(0f, 4.15f, 0f),
                new Vector3(0f, 5.15f, 0f),
                new Vector3(0f, 5.90f, 0f),
                new Vector3(0f, 7.25f, 0f)
            };
            Vector2[] domeRadii =
            {
                new Vector2(2.35f, 2.35f),
                new Vector2(1.95f, 1.95f),
                new Vector2(1.25f, 1.25f),
                new Vector2(0.42f, 0.42f),
                new Vector2(0.10f, 0.10f)
            };
            var dx = new[] { Vector3.right, Vector3.right, Vector3.right, Vector3.right, Vector3.right };
            var dz = new[] { Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward, Vector3.forward };
            mb.AddLoftedLimb(domeCenters, domeRadii, dx, dz, sides: 10, capStart: true, capEnd: true);

            // Simplified underwater reflected lantern & cupola (slightly brighter amber glow than dark tower reflection, 0 new renderers!)
            var reflCupola = new MeshBuilder();
            reflCupola.AddLoftedLimb(glassCenters, glassRadii, xAx, zAx, sides: 8, capStart: true, capEnd: true);
            reflCupola.AddLoftedLimb(domeCenters, domeRadii, dx, dz, sides: 8, capStart: true, capEnd: true);
            float localWaterY = waterY - cupolaLocalY;
            mb.AppendMirroredCopy(reflCupola, mirrorY: localWaterY, colorR: 0.50f, colorA: 0.52f);

            return mb.Build(name);
        }

        /// <summary>
        /// Wordless 3x2 Carved Walnut & Brass Keepsake Wall Plaque board (ZERO text!).
        /// Faces local -Z into the Attic; mounts cleanly on WallNorthPivot and folds flat in the Finale.
        /// </summary>
        public static Mesh CreateKeepsakePlaqueBoard(string name = "KeepsakePlaqueBoard")
        {
            var mb = new MeshBuilder();
            // Carved beveled walnut backing board (0.96m x 0.68m x 0.042m)
            mb.AddChamferedBox(new Vector3(0f, 0f, 0.012f), new Vector3(0.96f, 0.68f, 0.042f), 0.08f, 0.70f, 0.88f);
            // Raised perimeter walnut molding rails
            mb.AddChamferedBox(new Vector3(0f,  0.32f, -0.014f), new Vector3(0.98f, 0.045f, 0.030f), 0.12f, 0.78f, 0.92f);
            mb.AddChamferedBox(new Vector3(0f, -0.32f, -0.014f), new Vector3(0.98f, 0.045f, 0.030f), 0.12f, 0.72f, 0.90f);
            mb.AddChamferedBox(new Vector3(-0.465f, 0f, -0.014f), new Vector3(0.045f, 0.64f, 0.030f), 0.12f, 0.75f, 0.90f);
            mb.AddChamferedBox(new Vector3( 0.465f, 0f, -0.014f), new Vector3(0.045f, 0.64f, 0.030f), 0.12f, 0.75f, 0.90f);

            // Subtle vertical column dividers separating the 3 worlds (City | Sea | Backside)
            mb.AddChamferedBox(new Vector3(-0.145f, -0.015f, -0.012f), new Vector3(0.014f, 0.54f, 0.016f), 0.14f, 0.76f, 0.90f);
            mb.AddChamferedBox(new Vector3( 0.145f, -0.015f, -0.012f), new Vector3(0.014f, 0.54f, 0.016f), 0.14f, 0.76f, 0.90f);
            // Horizontal row divider separating the 2 cross-vignette variants
            mb.AddChamferedBox(new Vector3(0f, -0.025f, -0.012f), new Vector3(0.84f, 0.012f, 0.014f), 0.14f, 0.76f, 0.90f);

            // 6 recessed beveled socket frames in exact 3x2 grid (cols: -0.29, 0.0, +0.29; rows: +0.115, -0.165)
            float[] cols = { -0.29f, 0.0f, 0.29f };
            float[] rows = { 0.115f, -0.165f };
            for (int c = 0; c < 3; c++)
            {
                for (int r = 0; r < 2; r++)
                {
                    Vector3 sc = new Vector3(cols[c], rows[r], -0.014f);
                    mb.AddChamferedBox(sc, new Vector3(0.205f, 0.205f, 0.016f), 0.16f, 0.62f, 0.82f);
                }
            }

            // Wordless top-header world glyphs carved above each column (Col 0=Stepped Tower, Col 1=Wave Arc, Col 2=Doorframe)
            // Col 0: Miniature stepped tower emblem
            mb.AddChamferedBox(new Vector3(-0.29f, 0.246f, -0.018f), new Vector3(0.056f, 0.020f, 0.014f), 0.14f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(-0.29f, 0.264f, -0.018f), new Vector3(0.036f, 0.020f, 0.014f), 0.14f, 0.86f, 0.95f);
            mb.AddChamferedBox(new Vector3(-0.29f, 0.280f, -0.018f), new Vector3(0.016f, 0.018f, 0.014f), 0.14f, 0.88f, 0.96f);
            // Col 1: Miniature horizon wave & pearl emblem
            mb.AddChamferedBox(new Vector3(0.0f, 0.246f, -0.018f), new Vector3(0.072f, 0.012f, 0.014f), 0.14f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(0.0f, 0.272f, -0.018f), new Vector3(0.024f, 0.024f, 0.014f), 0.26f, 0.88f, 0.96f);
            // Col 2: Miniature open portal arch emblem
            mb.AddChamferedBox(new Vector3(0.266f, 0.262f, -0.018f), new Vector3(0.012f, 0.044f, 0.014f), 0.14f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(0.314f, 0.262f, -0.018f), new Vector3(0.012f, 0.044f, 0.014f), 0.14f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(0.290f, 0.282f, -0.018f), new Vector3(0.060f, 0.012f, 0.014f), 0.14f, 0.86f, 0.95f);

            return mb.Build(name);
        }

        /// <summary>
        /// Sculpted wordless brass bas-relief medallion for each of the 6 cross-vignettes (0..5).
        /// Front face points toward local -Z; zero text — pure iconic silhouette!
        /// </summary>
        public static Mesh CreateKeepsakeMedallionMesh(int vignetteIndex, string name = "KeepsakeMedallion")
        {
            var mb = new MeshBuilder();
            // Beveled octagonal medallion coin disc (faces -Z)
            mb.AddChamferedBox(new Vector3(0f, 0f, 0f), new Vector3(0.168f, 0.168f, 0.018f), 0.24f, 0.78f, 0.92f);

            const float rz = -0.016f;
            switch (vignetteIndex)
            {
                case 0: // Vig1: City + Mirror Shard -> Upright & inverted stepped tower across mirror horizon bar
                    mb.AddChamferedBox(new Vector3(0f, 0f, rz), new Vector3(0.125f, 0.012f, 0.014f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3(0f,  0.022f, rz), new Vector3(0.048f, 0.028f, 0.016f), 0.14f, 0.90f, 0.98f);
                    mb.AddChamferedBox(new Vector3(0f,  0.046f, rz), new Vector3(0.026f, 0.028f, 0.016f), 0.14f, 0.92f, 0.98f);
                    mb.AddChamferedBox(new Vector3(0f, -0.022f, rz), new Vector3(0.048f, 0.028f, 0.016f), 0.14f, 0.86f, 0.95f);
                    mb.AddChamferedBox(new Vector3(0f, -0.046f, rz), new Vector3(0.026f, 0.028f, 0.016f), 0.14f, 0.84f, 0.94f);
                    break;
                case 1: // Vig2: City + Magenta Cube -> Stepped tower framed inside open blueprint wireframe cube
                    mb.AddChamferedBox(new Vector3(0f, -0.010f, rz), new Vector3(0.036f, 0.072f, 0.018f), 0.14f, 0.92f, 0.98f);
                    mb.AddChamferedBox(new Vector3(0f,  0.038f, rz), new Vector3(0.018f, 0.030f, 0.018f), 0.14f, 0.94f, 0.98f);
                    mb.AddChamferedBox(new Vector3(-0.052f, 0f, rz), new Vector3(0.012f, 0.112f, 0.014f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3( 0.052f, 0f, rz), new Vector3(0.012f, 0.112f, 0.014f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3(0f,  0.052f, rz), new Vector3(0.116f, 0.012f, 0.014f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3(0f, -0.052f, rz), new Vector3(0.116f, 0.012f, 0.014f), 0.14f, 0.88f, 0.96f);
                    break;
                case 2: // Vig3: Sea + Tower Lamp -> Wave base beneath lighthouse cupola + wide radiating beam
                    mb.AddChamferedBox(new Vector3(0f, -0.044f, rz), new Vector3(0.122f, 0.016f, 0.015f), 0.16f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3(-0.022f, 0.002f, rz), new Vector3(0.030f, 0.074f, 0.018f), 0.14f, 0.92f, 0.98f);
                    mb.AddChamferedBox(new Vector3(-0.022f, 0.046f, rz), new Vector3(0.042f, 0.022f, 0.018f), 0.16f, 0.94f, 0.98f);
                    mb.AddChamferedBox(new Vector3( 0.030f, 0.028f, rz), new Vector3(0.068f, 0.014f, 0.014f), 0.14f, 0.94f, 0.98f);
                    mb.AddChamferedBox(new Vector3( 0.030f, 0.004f, rz), new Vector3(0.062f, 0.012f, 0.014f), 0.14f, 0.90f, 0.96f);
                    break;
                case 3: // Vig4: Sea + Magenta Cube -> Ascending 4-step geometric crystal staircase + prism diamond
                    mb.AddChamferedBox(new Vector3(-0.038f, -0.042f, rz), new Vector3(0.034f, 0.018f, 0.016f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3(-0.012f, -0.020f, rz), new Vector3(0.034f, 0.018f, 0.016f), 0.14f, 0.90f, 0.97f);
                    mb.AddChamferedBox(new Vector3( 0.014f,  0.002f, rz), new Vector3(0.034f, 0.018f, 0.016f), 0.14f, 0.92f, 0.98f);
                    mb.AddChamferedBox(new Vector3( 0.038f,  0.024f, rz), new Vector3(0.034f, 0.018f, 0.016f), 0.14f, 0.94f, 0.98f);
                    mb.AddChamferedBox(new Vector3( 0.036f,  0.052f, rz), new Vector3(0.026f, 0.026f, 0.018f), 0.26f, 0.96f, 1.0f);
                    break;
                case 4: // Vig5: Backside + Tower Lamp -> Open stage portal arch lit by overhead lantern spot
                    mb.AddChamferedBox(new Vector3(-0.044f, -0.010f, rz), new Vector3(0.016f, 0.092f, 0.016f), 0.14f, 0.90f, 0.96f);
                    mb.AddChamferedBox(new Vector3( 0.044f, -0.010f, rz), new Vector3(0.016f, 0.092f, 0.016f), 0.14f, 0.90f, 0.96f);
                    mb.AddChamferedBox(new Vector3( 0.000f,  0.036f, rz), new Vector3(0.104f, 0.018f, 0.016f), 0.14f, 0.92f, 0.98f);
                    mb.AddChamferedBox(new Vector3( 0.000f, -0.042f, rz), new Vector3(0.072f, 0.014f, 0.015f), 0.16f, 0.94f, 0.98f);
                    mb.AddChamferedBox(new Vector3( 0.000f,  0.002f, rz), new Vector3(0.026f, 0.044f, 0.015f), 0.16f, 0.95f, 0.99f);
                    break;
                default: // Vig6: Backside + Mirror Shard -> Director's monitor frame containing miniature gabled Attic
                    mb.AddChamferedBox(new Vector3(-0.054f, 0f, rz), new Vector3(0.014f, 0.096f, 0.015f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3( 0.054f, 0f, rz), new Vector3(0.014f, 0.096f, 0.015f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3(0f,  0.046f, rz), new Vector3(0.122f, 0.014f, 0.015f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3(0f, -0.046f, rz), new Vector3(0.122f, 0.014f, 0.015f), 0.14f, 0.88f, 0.96f);
                    mb.AddChamferedBox(new Vector3(0f, -0.010f, rz), new Vector3(0.048f, 0.036f, 0.018f), 0.14f, 0.94f, 0.98f);
                    mb.AddChamferedBox(new Vector3(0f,  0.016f, rz), new Vector3(0.060f, 0.018f, 0.018f), 0.16f, 0.96f, 0.99f);
                    break;
            }
            return mb.Build(name);
        }

        /// <summary>
        /// Builds the Fourth Door ("Echo Threshold") carved walnut & brass arch (1.26m x 2.38m)
        /// PLUS 7 sculpted starlight socket gem cores in ONE single merged MeshRenderer.
        /// Socket world coordinates match LIMEN_ECHO_PROTOCOL_V1 to the millimeter when mounted at (0,0,-2.92).
        /// Vertex color channels: R=AO, G=SocketCoreMask, B=BrassTrimMask, A=SocketIgnition (0..1 updated at runtime).
        /// </summary>
        public static Mesh CreateDoor4ArchAndSockets(out int[] socketStarts, out int[] socketCounts, string name = "Mesh_Door4ArchAndSockets")
        {
            var mb = new MeshBuilder();
            socketStarts = new int[7];
            socketCounts = new int[7];

            float innerHalfW = 0.63f;
            float innerH = 2.38f;
            float jambW = 0.16f;
            float jambD = 0.20f;

            // Left & right carved pilasters + plinth bases
            mb.AddChamferedBox(new Vector3(-(innerHalfW + jambW * 0.5f), innerH * 0.5f, 0f), new Vector3(jambW, innerH, jambD), 0.05f, 0.72f, 0.90f);
            mb.AddChamferedBox(new Vector3( (innerHalfW + jambW * 0.5f), innerH * 0.5f, 0f), new Vector3(jambW, innerH, jambD), 0.05f, 0.72f, 0.90f);
            mb.AddChamferedBox(new Vector3(-(innerHalfW + jambW * 0.5f), 0.10f, 0.02f), new Vector3(jambW + 0.06f, 0.20f, jambD + 0.04f), 0.08f, 0.68f, 0.88f);
            mb.AddChamferedBox(new Vector3( (innerHalfW + jambW * 0.5f), 0.10f, 0.02f), new Vector3(jambW + 0.06f, 0.20f, jambD + 0.04f), 0.08f, 0.68f, 0.88f);

            // Stepped arch lintel & keystone crown
            mb.AddChamferedBox(new Vector3(0f, innerH + 0.10f, 0f), new Vector3(innerHalfW * 2f + jambW * 2f + 0.08f, 0.20f, jambD + 0.04f), 0.05f, 0.76f, 0.92f);
            mb.AddChamferedBox(new Vector3(0f, innerH + 0.25f, 0.01f), new Vector3(innerHalfW * 1.45f, 0.14f, jambD + 0.06f), 0.06f, 0.80f, 0.94f);
            mb.AddChamferedBox(new Vector3(0f, innerH + 0.35f, 0.02f), new Vector3(0.42f, 0.14f, jambD + 0.08f), 0.08f, 0.82f, 0.95f);
            // Threshold floor sill
            mb.AddChamferedBox(new Vector3(0f, 0.025f, 0.03f), new Vector3(innerHalfW * 2f + jambW * 2f + 0.14f, 0.05f, jambD + 0.08f), 0.06f, 0.65f, 0.86f);

            for (int i = 0; i < mb.Colors.Count; i++)
            {
                float ao = mb.Colors[i].r;
                mb.Colors[i] = new Color(ao, 0f, 0f, 0f);
            }

            // Inner inlaid brass molding strips + recessed socket bezels (B=1.0 brass mask)
            int brassStart = mb.Colors.Count;
            mb.AddChamferedBox(new Vector3(-(innerHalfW + 0.018f), innerH * 0.5f, 0.075f), new Vector3(0.032f, innerH, 0.036f), 0.10f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3( (innerHalfW + 0.018f), innerH * 0.5f, 0.075f), new Vector3(0.032f, innerH, 0.036f), 0.10f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(0f, innerH + 0.018f, 0.075f), new Vector3(innerHalfW * 2f + 0.07f, 0.032f, 0.036f), 0.10f, 0.86f, 0.95f);

            Vector3 archOrigin = LimenEchoProtocol.Door4WorldPosition;
            for (int s = 0; s < 7; s++)
            {
                Vector3 localPos = LimenEchoProtocol.Door4SocketWorldPositions[s] - archOrigin;
                mb.AddChamferedBox(localPos + new Vector3(0f, 0f, -0.012f), new Vector3(0.115f, 0.115f, 0.024f), 0.18f, 0.82f, 0.94f);
            }
            for (int i = brassStart; i < mb.Colors.Count; i++)
            {
                float ao = mb.Colors[i].r;
                mb.Colors[i] = new Color(ao, 0f, 1.0f, 0f);
            }

            // 7 Sculpted Starlight Socket Gem Cores (G=1.0 socket mask, A=0.0 initially, ignited dynamically per socket)
            for (int s = 0; s < 7; s++)
            {
                Vector3 localPos = LimenEchoProtocol.Door4SocketWorldPositions[s] - archOrigin;
                int vStart = mb.Verts.Count;
                float gemSz = (s == 6) ? 0.088f : 0.074f;
                mb.AddChamferedBox(localPos + new Vector3(0f, 0f, 0.012f), new Vector3(gemSz, gemSz, 0.042f), 0.24f, 0.90f, 0.98f);
                mb.AddChamferedBox(localPos + new Vector3(0f, 0f, 0.028f), new Vector3(gemSz * 0.56f, gemSz * 0.56f, 0.026f), 0.26f, 0.94f, 1.0f);
                int vCount = mb.Verts.Count - vStart;
                socketStarts[s] = vStart;
                socketCounts[s] = vCount;

                for (int i = vStart; i < vStart + vCount; i++)
                {
                    mb.Colors[i] = new Color(0.95f, 1.0f, 0f, 0f);
                }
            }

            return mb.Build(name);
        }

        /// <summary>
        /// Carved paneled wooden Door 4 leaf pivoted at left hinge edge (x = 0 .. +1.24m) so rotating -110 deg
        /// around +Y swings the leaf cleanly into the Attic without clipping the South wall.
        /// </summary>
        public static Mesh CreateDoor4Leaf(string name = "Mesh_Door4Leaf")
        {
            var mb = new MeshBuilder();
            float w = 1.24f;
            float h = 2.35f;
            float cx = w * 0.5f;

            mb.AddChamferedBox(new Vector3(cx, h * 0.5f, 0f), new Vector3(w, h, 0.062f), 0.03f, 0.68f, 0.88f);
            mb.AddChamferedBox(new Vector3(cx, 1.68f, 0.036f), new Vector3(0.86f, 0.88f, 0.024f), 0.06f, 0.76f, 0.90f);
            mb.AddChamferedBox(new Vector3(cx, 0.64f, 0.036f), new Vector3(0.86f, 0.74f, 0.024f), 0.06f, 0.74f, 0.88f);
            mb.AddChamferedBox(new Vector3(cx, 1.68f, 0.052f), new Vector3(0.24f, 0.24f, 0.018f), 0.22f, 0.84f, 0.94f);
            mb.AddChamferedBox(new Vector3(cx, 1.68f, 0.062f), new Vector3(0.06f, 0.44f, 0.014f), 0.16f, 0.86f, 0.95f);
            mb.AddChamferedBox(new Vector3(cx, 1.68f, 0.062f), new Vector3(0.44f, 0.06f, 0.014f), 0.16f, 0.86f, 0.95f);
            mb.AddChamferedBox(new Vector3(w - 0.14f, 1.06f, 0.065f), new Vector3(0.055f, 0.16f, 0.052f), 0.18f, 0.84f, 0.94f);

            return mb.Build(name);
        }

        /// <summary>
        /// Delicate celestial constellation arch set rising from the obsidian Still Sea for Vignette 3:
        /// slender 0.17m gilded rods, subtle corner breaks with diamond star joints, and exact waterY = -0.18m mirror reflection!
        /// </summary>
        public static Mesh CreateConstellationArchSet(int archCount, float startZ, float spacingZ, float baseWidth, float baseHeight, string name = "ConstellationArches")
        {
            const float waterY = -0.18f;
            var upright = new MeshBuilder();
            for (int a = 0; a < archCount; a++)
            {
                float z = startZ + a * spacingZ;
                float w = baseWidth + a * 1.4f;
                float h = baseHeight + a * 1.25f;
                float pillarT = 0.17f;
                float hw = w * 0.5f;
                float cornerGap = 0.28f;

                // Upright pillars span cleanly from water surface (waterY = -0.18) up to just below corner diamond joint
                float pillarTop = h - cornerGap;
                float pillarH = Mathf.Max(0.4f, pillarTop - waterY);
                float pillarMidY = waterY + pillarH * 0.5f;
                upright.AddChamferedBox(new Vector3(-hw, pillarMidY, z), new Vector3(pillarT, pillarH, pillarT), 0.12f, 0.80f, 0.94f);
                upright.AddChamferedBox(new Vector3( hw, pillarMidY, z), new Vector3(pillarT, pillarH, pillarT), 0.12f, 0.80f, 0.94f);

                // Slender broken lintel span leaving luminous star-node breathing room at corners
                float lintelW = Mathf.Max(1.0f, w - cornerGap * 2.2f);
                upright.AddChamferedBox(new Vector3(0f, h, z), new Vector3(lintelW, pillarT * 0.88f, pillarT * 0.88f), 0.12f, 0.86f, 0.96f);
                // Upper delicate constellation crown bar
                upright.AddChamferedBox(new Vector3(0f, h + 0.56f, z), new Vector3(w * 0.44f, pillarT * 0.64f, pillarT * 0.64f), 0.14f, 0.90f, 0.98f);

                // Faceted 45-degree diamond star joints at both upper corners & crown apex
                Quaternion diamRot = Quaternion.Euler(0f, 0f, 45f);
                float nodeSz = pillarT * 1.95f;
                upright.AddRotatedChamferedBox(new Vector3(-hw, h, z), new Vector3(nodeSz, nodeSz, pillarT * 1.35f), diamRot, 0.18f, 0.90f, 0.98f);
                upright.AddRotatedChamferedBox(new Vector3( hw, h, z), new Vector3(nodeSz, nodeSz, pillarT * 1.35f), diamRot, 0.18f, 0.90f, 0.98f);
                upright.AddRotatedChamferedBox(new Vector3(0f, h + 0.56f, z), new Vector3(nodeSz * 0.92f, nodeSz * 0.92f, pillarT * 1.25f), diamRot, 0.20f, 0.92f, 1.0f);
            }

            // Combine upright arch + exact Y-mirrored underwater reflection around waterY = -0.18f (softly darkened & emission-damped!)
            var mb = new MeshBuilder();
            mb.Verts.AddRange(upright.Verts);
            mb.Norms.AddRange(upright.Norms);
            mb.Colors.AddRange(upright.Colors);
            mb.UVs.AddRange(upright.UVs);
            mb.Tris.AddRange(upright.Tris);
            mb.AppendMirroredCopy(upright, mirrorY: waterY, colorR: 0.50f, colorA: 0.48f);

            return mb.Build(name);
        }

        /// <summary>Ascending stepped twilight crystal stair for Vignette 4 (Magenta Cube in Still Sea).</summary>
        public static Mesh CreateAscendingCrystalStair(int steps, float startY, float startZ, float stepRise, float stepRun, float width, string name = "CrystalStair")
        {
            var mb = new MeshBuilder();
            for (int i = 0; i < steps; i++)
            {
                float y = startY + i * stepRise;
                float z = startZ + i * stepRun;
                float w = Mathf.Lerp(width, width * 0.62f, (float)i / Mathf.Max(1, steps - 1));
                float thick = stepRise * 0.65f;
                mb.AddChamferedBox(new Vector3(0f, y, z), new Vector3(w, thick, stepRun * 0.94f), 0.12f, 0.82f, 0.95f);
                // Side prism edge accents
                mb.AddChamferedBox(new Vector3(-w * 0.52f, y + thick * 0.45f, z), new Vector3(0.08f, thick * 1.15f, stepRun * 0.85f), 0.14f, 0.88f, 0.96f);
                mb.AddChamferedBox(new Vector3(w * 0.52f, y + thick * 0.45f, z), new Vector3(0.08f, thick * 1.15f, stepRun * 0.85f), 0.14f, 0.88f, 0.96f);
            }
            return mb.Build(name);
        }

        /// <summary>Chamfered octagonal prism halo ring (reused for Vignette 4 water prisms & Vignette 6 director's monitor).</summary>
        public static Mesh CreateOctagonalPrismRing(float radius, float tubeWidth, float tubeHeight, string name = "OctagonalPrismRing")
        {
            var mb = new MeshBuilder();
            const int segs = 8;
            var centers = new Vector3[segs + 1];
            var radii = new Vector2[segs + 1];
            var xAx = new Vector3[segs + 1];
            var zAx = new Vector3[segs + 1];
            for (int i = 0; i <= segs; i++)
            {
                float a = (i % segs) * (Mathf.PI * 2f / segs);
                Vector3 radial = new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
                centers[i] = radial * radius;
                radii[i] = new Vector2(tubeWidth * 0.5f, tubeHeight * 0.5f);
                xAx[i] = radial;
                zAx[i] = Vector3.up;
            }
            mb.AddLoftedLimb(centers, radii, xAx, zAx, sides: 4, capStart: false, capEnd: false);
            return mb.Build(name);
        }

        /// <summary>Architectural theater stencil-shadow mullion gobo overlay for Vignette 5.</summary>
        public static Mesh CreateStencilShadowGobo(float width, float depth, string name = "StencilShadowGobo")
        {
            var mb = new MeshBuilder();
            float barH = 0.014f;
            // Outer doorway shadow frame + cross mullions
            mb.AddChamferedBox(new Vector3(-width * 0.45f, barH, 0f), new Vector3(width * 0.14f, barH, depth), 0.08f, 0.7f, 0.85f);
            mb.AddChamferedBox(new Vector3(width * 0.45f, barH, 0f), new Vector3(width * 0.14f, barH, depth), 0.08f, 0.7f, 0.85f);
            mb.AddChamferedBox(new Vector3(0f, barH, 0f), new Vector3(width * 0.09f, barH, depth), 0.08f, 0.7f, 0.85f);
            mb.AddChamferedBox(new Vector3(0f, barH, -depth * 0.34f), new Vector3(width, barH, depth * 0.10f), 0.08f, 0.7f, 0.85f);
            mb.AddChamferedBox(new Vector3(0f, barH, depth * 0.34f), new Vector3(width, barH, depth * 0.10f), 0.08f, 0.7f, 0.85f);
            return mb.Build(name);
        }

        /// <summary>Chamfered studio director's monitor bezel frame for Vignette 6.</summary>
        public static Mesh CreateDirectorMonitorFrame(float width, float height, float depth, string name = "DirectorMonitorFrame")
        {
            var mb = new MeshBuilder();
            float border = 0.14f;
            mb.AddChamferedBox(new Vector3(0f, height * 0.5f + border * 0.5f, 0f), new Vector3(width + border * 2f, border, depth), 0.08f, 0.75f, 0.90f);
            mb.AddChamferedBox(new Vector3(0f, -height * 0.5f - border * 0.5f, 0f), new Vector3(width + border * 2f, border * 1.35f, depth * 1.15f), 0.08f, 0.70f, 0.88f);
            mb.AddChamferedBox(new Vector3(-width * 0.5f - border * 0.5f, 0f, 0f), new Vector3(border, height, depth), 0.08f, 0.74f, 0.89f);
            mb.AddChamferedBox(new Vector3(width * 0.5f + border * 0.5f, 0f, 0f), new Vector3(border, height, depth), 0.08f, 0.74f, 0.89f);
            // Studio stand legs beneath bezel
            mb.AddChamferedBox(new Vector3(-width * 0.34f, -height * 0.5f - 0.55f, 0.06f), new Vector3(0.10f, 0.95f, 0.10f), 0.08f, 0.68f, 0.86f);
            mb.AddChamferedBox(new Vector3(width * 0.34f, -height * 0.5f - 0.55f, 0.06f), new Vector3(0.10f, 0.95f, 0.10f), 0.08f, 0.68f, 0.86f);
            return mb.Build(name);
        }

        /// <summary>Floating miniature Attic diorama (floor, open cutaway walls, gable roof, 3 tiny doorframes) for Vignette 6.</summary>
        public static Mesh CreateMiniAtticDiorama(float scale, string name = "MiniAtticDiorama")
        {
            var mb = new MeshBuilder();
            float s = scale;
            // Miniature floor slab
            mb.AddChamferedBox(new Vector3(0f, 0f, 0f), new Vector3(1.20f * s, 0.07f * s, 1.05f * s), 0.05f, 0.75f, 0.90f);
            // 3 low cutaway walls (front open so viewer sees inside!)
            mb.AddChamferedBox(new Vector3(0f, 0.28f * s, 0.49f * s), new Vector3(1.18f * s, 0.52f * s, 0.06f * s), 0.05f, 0.76f, 0.90f);
            mb.AddChamferedBox(new Vector3(-0.56f * s, 0.28f * s, 0f), new Vector3(0.06f * s, 0.52f * s, 1.00f * s), 0.05f, 0.74f, 0.90f);
            mb.AddChamferedBox(new Vector3(0.56f * s, 0.28f * s, 0f), new Vector3(0.06f * s, 0.52f * s, 1.00f * s), 0.05f, 0.74f, 0.90f);
            // Miniature roof ridge beam
            mb.AddChamferedBox(new Vector3(0f, 0.66f * s, 0.06f * s), new Vector3(1.24f * s, 0.07f * s, 0.10f * s), 0.06f, 0.84f, 0.94f);
            // 3 tiny portal doorframes inside the miniature Attic
            mb.AddChamferedBox(new Vector3(0f, 0.22f * s, 0.26f * s), new Vector3(0.24f * s, 0.36f * s, 0.05f * s), 0.06f, 0.85f, 0.95f);
            mb.AddChamferedBox(new Vector3(-0.34f * s, 0.21f * s, 0.12f * s), new Vector3(0.20f * s, 0.34f * s, 0.05f * s), 0.06f, 0.85f, 0.95f);
            mb.AddChamferedBox(new Vector3(0.34f * s, 0.21f * s, 0.12f * s), new Vector3(0.20f * s, 0.34f * s, 0.05f * s), 0.06f, 0.85f, 0.95f);
            return mb.Build(name);
        }

        /// <summary>Slow-drifting giant twilight dust motes floating above the colossal bookshelf so giant scale feels alive.</summary>
        public static Mesh CreateGiantTwilightDustField(int count, Vector3 center, Vector3 halfExtents, int seed, string name = "GiantTwilightDust")
        {
            var rng = new System.Random(seed);
            var verts = new List<Vector3>(count * 4);
            var norms = new List<Vector3>(count * 4);
            var cols = new List<Color>(count * 4);
            var tris = new List<int>(count * 6);

            for (int i = 0; i < count; i++)
            {
                Vector3 pos = center + new Vector3(
                    ((float)rng.NextDouble() * 2f - 1f) * halfExtents.x,
                    ((float)rng.NextDouble() * 2f - 1f) * halfExtents.y,
                    ((float)rng.NextDouble() * 2f - 1f) * halfExtents.z);

                float sz = Mathf.Lerp(0.08f, 0.22f, (float)rng.NextDouble());
                float alpha = Mathf.Lerp(0.24f, 0.72f, (float)rng.NextDouble());
                Quaternion rot = Quaternion.Euler(
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 360f,
                    (float)rng.NextDouble() * 360f);

                Vector3 r = rot * Vector3.right * sz;
                Vector3 u = rot * Vector3.up * sz;
                Vector3 n = rot * Vector3.back;
                Color c = new Color(1.0f, 0.88f, 0.66f, alpha);

                int idx = verts.Count;
                verts.Add(pos + u);
                verts.Add(pos + r);
                verts.Add(pos - u);
                verts.Add(pos - r);
                norms.Add(n); norms.Add(n); norms.Add(n); norms.Add(n);
                cols.Add(c); cols.Add(c); cols.Add(c); cols.Add(c);
                tris.Add(idx); tris.Add(idx + 1); tris.Add(idx + 2);
                tris.Add(idx); tris.Add(idx + 2); tris.Add(idx + 3);
            }

            Mesh m = new Mesh { name = name };
            m.SetVertices(verts);
            m.SetNormals(norms);
            m.SetColors(cols);
            m.SetTriangles(tris, 0);
            m.RecalculateBounds();
            return m;
        }

        // =========================================================================
        // PROCEDURAL TEXTURE2D SUITE (Window Grid, Ruler Ticks, Bilingual Notes, Title Card)
        // =========================================================================

        /// <summary>Architectural glowing window-grid emission map (256x512) for the rising 百米巨塔 (~160m skyscraper).</summary>
        public static Texture2D CreateTowerWindowGridTexture()
        {
            const int w = 256;
            const int h = 512;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            Color[] px = new Color[w * h];
            var rng = new System.Random(409);

            int cols = 8;
            int rows = 16;
            int cellW = w / cols; // 32
            int cellH = h / rows; // 32

            float[,] cellLit = new float[cols, rows];
            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < cols; c++)
                {
                    // ~78% architectural bays warmly illuminated with organic floor-to-floor brightness variation
                    cellLit[c, r] = (rng.NextDouble() < 0.22) ? 0.0f : Mathf.Lerp(0.62f, 1.0f, (float)rng.NextDouble());
                }
            }

            for (int y = 0; y < h; y++)
            {
                int r = y / cellH;
                int ly = y % cellH;
                for (int x = 0; x < w; x++)
                {
                    int c = x / cellW;
                    int lx = x % cellW;
                    // Crisp Art-Deco vertical mullion + horizontal floor spandrel border
                    bool insideGlass = (lx >= 6 && lx <= cellW - 7 && ly >= 8 && ly <= cellH - 8);
                    float v = insideGlass ? cellLit[c, r] : 0.0f;
                    // Slight warm top-to-bottom interior ceiling light gradient inside each window
                    if (insideGlass) v *= Mathf.Lerp(0.82f, 1.0f, (float)(ly - 8) / (cellH - 16));
                    px[y * w + x] = new Color(v, v, v, 1f);
                }
            }

            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }

        /// <summary>Colossal wooden ruler texture (512x128) with crisp millimeter/centimeter ticks 0..30 CM.</summary>
        public static Texture2D CreateGiantRulerTexture()
        {
            const int w = 512;
            const int h = 128;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            Color[] px = new Color[w * h];

            Color woodLight = LimenPalette.Hex("#D4C4A4");
            Color woodDark = LimenPalette.Hex("#B8A482");
            Color ink = LimenPalette.Hex("#2F2B27");
            ink.a = 0.20f;
            Color accentInk = LimenPalette.Hex("#8A4834");
            accentInk.a = 0.24f;

            for (int y = 0; y < h; y++)
            {
                float vNorm = (float)y / h;
                float bevelShade = Mathf.Lerp(0.84f, 1.0f, Mathf.SmoothStep(0f, 0.14f, Mathf.Min(vNorm, 1f - vNorm)));
                for (int x = 0; x < w; x++)
                {
                    float g1 = Mathf.Sin(y * 0.42f + Mathf.Sin(x * 0.025f) * 1.8f) * 0.5f + 0.5f;
                    float g2 = Mathf.Sin(y * 1.35f + x * 0.04f) * 0.5f + 0.5f;
                    float grain = g1 * 0.65f + g2 * 0.35f;
                    Color rowCol = Color.Lerp(woodDark, woodLight, grain * 0.68f + 0.22f) * bevelShade;
                    // Smoothness in Alpha (varnished boxwood sheen 0.72..0.88, softer along beveled edges)
                    rowCol.a = Mathf.Clamp01((0.72f + grain * 0.16f) * bevelShade);
                    px[y * w + x] = rowCol;
                }
            }

            // Crisp scale bar running along bottom/front edge (y = 0..56) across 30 cm
            int marginX = 32;
            int spanX = w - marginX * 2;
            DrawRect(px, w, h, 0, 0, w, 6, ink);

            for (int mm = 0; mm <= 150; mm++) // 5 subdivisions per major mark -> 0..30 cm
            {
                int tx = marginX + Mathf.RoundToInt((float)mm / 150f * spanX);
                bool isMajor5 = (mm % 25 == 0);
                bool isCm = (mm % 5 == 0);
                int tickH = isMajor5 ? 48 : (isCm ? 34 : 18);
                int tickW = isMajor5 ? 3 : (isCm ? 2 : 1);
                DrawRect(px, w, h, tx - tickW / 2, 6, tickW, tickH, isMajor5 ? accentInk : ink);

                if (isMajor5)
                {
                    int cmVal = mm / 5;
                    string lbl = cmVal.ToString();
                    DrawAsciiText(px, w, h, lbl, tx - (lbl.Length * 11) / 2, 66, 3, accentInk);
                }
            }
            DrawAsciiText(px, w, h, "CM", w - 64, 92, 3, ink);

            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }

        /// <summary>512x512 bilingual Chinese+English sticky-note texture with >=14% horizontal margins (zero clipping!).</summary>
        public static Texture2D CreateBilingualStickyNoteTexture(string line1Ascii, string line2Chinese, string line3Mixed, int accentKind)
        {
            const int size = 512;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, true);
            Color[] px = new Color[size * size];

            Color paperBase = LimenPalette.Hex("#EAE1B5");
            Color paperShade = LimenPalette.Hex("#DFD3A0");
            Color headerStrip = (accentKind == 0) ? LimenPalette.Hex("#C76B53")
                              : (accentKind == 1) ? LimenPalette.Hex("#4E7B82")
                              : LimenPalette.Hex("#BA439B");
            Color inkDark = LimenPalette.Hex("#282E3A");
            Color ruleLine = LimenPalette.Hex("#C5BC92");

            for (int y = 0; y < size; y++)
            {
                float ny = (float)y / size;
                for (int x = 0; x < size; x++)
                {
                    Color c = Color.Lerp(paperShade, paperBase, ny);
                    if (y >= 436 && y <= 474 && x >= 44 && x <= 468) c = headerStrip;
                    if ((y == 334 || y == 224 || y == 124) && x >= 68 && x <= 444) c = ruleLine;
                    if (x > 432 && y < 80 && (x - 432) + y < 80) c = Color.Lerp(paperShade, inkDark, 0.28f);
                    px[y * size + x] = c;
                }
            }

            // Generous >=14% horizontal margins (leftX >= 74, content width <= 364px inside 512px!)
            DrawMixedCenteredText(px, size, size, line1Ascii, 356, 6, 4, inkDark);
            DrawMixedCenteredText(px, size, size, line2Chinese, 248, 6, 5, inkDark);
            DrawMixedCenteredText(px, size, size, line3Mixed, 148, 5, 4, accentKind == 2 ? headerStrip : inkDark);

            // Clean bottom-left graphic icon
            DrawRect(px, size, size, 72, 46, 48, 48, accentKind == 2 ? headerStrip : inkDark);
            DrawRect(px, size, size, 82, 56, 28, 28, paperBase);
            if (accentKind == 2)
            {
                DrawRect(px, size, size, 82, 56, 14, 14, headerStrip);
                DrawRect(px, size, size, 96, 70, 14, 14, headerStrip);
            }

            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }

        /// <summary>Crisp serene Finale spatial title plaque: "LIMEN · 阈界" (512x192).</summary>
        public static Texture2D CreateFinaleTitleTexture()
        {
            const int w = 512;
            const int h = 192;
            var tex = new Texture2D(w, h, TextureFormat.RGBA32, true);
            Color[] px = new Color[w * h];

            Color bg = new Color(0.10f, 0.12f, 0.17f, 0.88f);
            Color border = new Color(0.86f, 0.72f, 0.45f, 0.92f);
            Color textCol = new Color(0.94f, 0.90f, 0.80f, 1.0f);

            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    bool edge = (x >= 16 && x <= w - 17 && y >= 16 && y <= h - 17) &&
                                (x <= 19 || x >= w - 20 || y <= 19 || y >= h - 20);
                    px[y * w + x] = edge ? border : bg;
                }
            }

            DrawMixedCenteredText(px, w, h, "LIMEN", 104, 7, 5, textCol);
            DrawRect(px, w, h, 176, 92, 160, 2, border);
            DrawMixedCenteredText(px, w, h, "阈界", 32, 6, 4, border);

            tex.SetPixels(px);
            tex.Apply(true, false);
            return tex;
        }

        private static void DrawRect(Color[] px, int w, int h, int rx, int ry, int rw, int rh, Color col)
        {
            for (int y = ry; y < ry + rh; y++)
            {
                if (y < 0 || y >= h) continue;
                for (int x = rx; x < rx + rw; x++)
                {
                    if (x < 0 || x >= w) continue;
                    px[y * w + x] = col;
                }
            }
        }

        private static void DrawAsciiText(Color[] px, int w, int h, string text, int startX, int startY, int scale, Color col)
        {
            int cx = startX;
            string upper = (text ?? "").ToUpperInvariant();
            for (int i = 0; i < upper.Length; i++)
            {
                string[] g = GetAsciiGlyph5x7(upper[i]);
                for (int row = 0; row < 7; row++)
                {
                    string rStr = g[row];
                    for (int c = 0; c < 5; c++)
                    {
                        if (rStr[c] == '#') DrawRect(px, w, h, cx + c * scale, startY + (6 - row) * scale, scale, scale, col);
                    }
                }
                cx += 6 * scale;
            }
        }

        private static void DrawMixedCenteredText(Color[] px, int w, int h, string text, int startY, int asciiScale, int cnScale, Color col)
        {
            if (string.IsNullOrEmpty(text)) return;
            // Measure exact total pixel width first so text is cleanly centered with >=14% margins!
            int totalW = 0;
            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                totalW += (ch > 127) ? (13 * cnScale) : (6 * asciiScale);
            }
            int cx = Mathf.Max(68, (w - totalW) / 2);

            for (int i = 0; i < text.Length; i++)
            {
                char ch = text[i];
                if (ch > 127)
                {
                    string[] g = GetChineseGlyph12x12(ch);
                    for (int row = 0; row < 12; row++)
                    {
                        string rStr = g[row];
                        for (int c = 0; c < 12; c++)
                        {
                            if (rStr[c] == '#') DrawRect(px, w, h, cx + c * cnScale, startY + (11 - row) * cnScale, cnScale, cnScale, col);
                        }
                    }
                    cx += 13 * cnScale;
                }
                else
                {
                    string[] g = GetAsciiGlyph5x7(char.ToUpperInvariant(ch));
                    int yOff = Mathf.Max(0, (12 * cnScale - 7 * asciiScale) / 2);
                    for (int row = 0; row < 7; row++)
                    {
                        string rStr = g[row];
                        for (int c = 0; c < 5; c++)
                        {
                            if (rStr[c] == '#') DrawRect(px, w, h, cx + c * asciiScale, startY + yOff + (6 - row) * asciiScale, asciiScale, asciiScale, col);
                        }
                    }
                    cx += 6 * asciiScale;
                }
            }
        }

        private static string[] GetAsciiGlyph5x7(char ch)
        {
            switch (ch)
            {
                case 'A': return new[] { ".###.", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" };
                case 'B': return new[] { "####.", "#...#", "#...#", "####.", "#...#", "#...#", "####." };
                case 'C': return new[] { ".####", "#....", "#....", "#....", "#....", "#....", ".####" };
                case 'D': return new[] { "####.", "#...#", "#...#", "#...#", "#...#", "#...#", "####." };
                case 'E': return new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#####" };
                case 'F': return new[] { "#####", "#....", "#....", "####.", "#....", "#....", "#...." };
                case 'G': return new[] { ".####", "#....", "#....", "#..##", "#...#", "#...#", ".###." };
                case 'H': return new[] { "#...#", "#...#", "#...#", "#####", "#...#", "#...#", "#...#" };
                case 'I': return new[] { ".###.", "..#..", "..#..", "..#..", "..#..", "..#..", ".###." };
                case 'J': return new[] { "..###", "...#.", "...#.", "...#.", "#..#.", "#..#.", ".##.." };
                case 'K': return new[] { "#...#", "#..#.", "#.#..", "##...", "#.#..", "#..#.", "#...#" };
                case 'L': return new[] { "#....", "#....", "#....", "#....", "#....", "#....", "#####" };
                case 'M': return new[] { "#...#", "##.##", "#.#.#", "#...#", "#...#", "#...#", "#...#" };
                case 'N': return new[] { "#...#", "##..#", "#.#.#", "#..##", "#...#", "#...#", "#...#" };
                case 'O': return new[] { ".###.", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." };
                case 'P': return new[] { "####.", "#...#", "#...#", "####.", "#....", "#....", "#...." };
                case 'Q': return new[] { ".###.", "#...#", "#...#", "#...#", "#.#.#", "#..#.", ".##.#" };
                case 'R': return new[] { "####.", "#...#", "#...#", "####.", "#.#..", "#..#.", "#...#" };
                case 'S': return new[] { ".####", "#....", "#....", ".###.", "....#", "....#", "####." };
                case 'T': return new[] { "#####", "..#..", "..#..", "..#..", "..#..", "..#..", "..#.." };
                case 'U': return new[] { "#...#", "#...#", "#...#", "#...#", "#...#", "#...#", ".###." };
                case 'V': return new[] { "#...#", "#...#", "#...#", "#...#", "#...#", ".#.#.", "..#.." };
                case 'W': return new[] { "#...#", "#...#", "#...#", "#.#.#", "#.#.#", "##.##", "#...#" };
                case 'X': return new[] { "#...#", "#...#", ".#.#.", "..#..", ".#.#.", "#...#", "#...#" };
                case 'Y': return new[] { "#...#", "#...#", ".#.#.", "..#..", "..#..", "..#..", "..#.." };
                case 'Z': return new[] { "#####", "....#", "...#.", "..#..", ".#...", "#....", "#####" };
                case '0': return new[] { ".###.", "#..##", "#.#.#", "#.#.#", "##..#", "#...#", ".###." };
                case '1': return new[] { "..#..", ".##..", "..#..", "..#..", "..#..", "..#..", ".###." };
                case '2': return new[] { ".###.", "#...#", "....#", "..##.", ".#...", "#....", "#####" };
                case '3': return new[] { "####.", "....#", "....#", ".###.", "....#", "....#", "####." };
                case '4': return new[] { "...#.", "..##.", ".#.#.", "#..#.", "#####", "...#.", "...#." };
                case '5': return new[] { "#####", "#....", "####.", "....#", "....#", "#...#", ".###." };
                case '6': return new[] { ".###.", "#....", "####.", "#...#", "#...#", "#...#", ".###." };
                case '7': return new[] { "#####", "....#", "...#.", "..#..", ".#...", ".#...", ".#..." };
                case '8': return new[] { ".###.", "#...#", "#...#", ".###.", "#...#", "#...#", ".###." };
                case '9': return new[] { ".###.", "#...#", "#...#", ".####", "....#", "...#.", ".##.." };
                case '/': return new[] { "....#", "...#.", "...#.", "..#..", ".#...", ".#...", "#...." };
                case '.': return new[] { ".....", ".....", ".....", ".....", ".....", "..#..", "..#.." };
                case '#': return new[] { ".#.#.", ".#.#.", "#####", ".#.#.", "#####", ".#.#.", ".#.#." };
                case ':': return new[] { ".....", "..#..", "..#..", ".....", "..#..", "..#..", "....." };
                case '?': return new[] { ".###.", "#...#", "....#", "..##.", "..#..", ".....", "..#.." };
                case '-': return new[] { ".....", ".....", ".....", "#####", ".....", ".....", "....." };
                case '>': return new[] { "#....", ".#...", "..#..", "...#.", "..#..", ".#...", "#...." };
                case '[': return new[] { ".###.", ".#...", ".#...", ".#...", ".#...", ".#...", ".###." };
                case ']': return new[] { ".###.", "...#.", "...#.", "...#.", "...#.", "...#.", ".###." };
                default:  return new[] { ".....", ".....", ".....", ".....", ".....", ".....", "....." };
            }
        }

        // Hand-crafted crisp 12x12 Chinese bitmap glyphs (zero Unity font dependency!)
        private static string[] GetChineseGlyph12x12(char ch)
        {
            switch (ch)
            {
                case '门': return new[] {
                    "..#...####..",
                    "...#.....#..",
                    ".#.......#..",
                    ".#.......#..",
                    ".#.......#..",
                    ".#.......#..",
                    ".#.......#..",
                    ".#.......#..",
                    ".#.......#..",
                    ".#.......#..",
                    ".#.....#.#..",
                    ".#......##.."
                };
                case '待': return new[] {
                    "..#....#....",
                    ".#...#####..",
                    "#..#...#....",
                    "..#..#######",
                    ".##....#....",
                    "#.#.########",
                    "..#......#..",
                    "..#...#..#..",
                    "..#....#.#..",
                    "..#......#..",
                    "..#....#.#..",
                    "..#.....##.."
                };
                case '完': return new[] {
                    ".....#......",
                    ".##########.",
                    ".#........#.",
                    "...######...",
                    "............",
                    "..########..",
                    "....#..#....",
                    "....#..#....",
                    "...#...#..#.",
                    "..#....#..#.",
                    ".#.....####.",
                    "............"
                };
                case '工': return new[] {
                    "............",
                    ".##########.",
                    ".....##.....",
                    ".....##.....",
                    ".....##.....",
                    ".....##.....",
                    ".....##.....",
                    ".....##.....",
                    ".....##.....",
                    ".....##.....",
                    "############",
                    "............"
                };
                case '背': return new[] {
                    "...#...#....",
                    ".###...#..#.",
                    "...#...###..",
                    ".###...#....",
                    "...#...####.",
                    "............",
                    "..########..",
                    "..#......#..",
                    "..########..",
                    "..#......#..",
                    "..#....#.#..",
                    "..#.....##.."
                };
                case '闲': return new[] {
                    "..#...####..",
                    "...#.....#..",
                    ".#...#...#..",
                    ".#...#...#..",
                    ".#.#####.#..",
                    ".#...#...#..",
                    ".#..###..#..",
                    ".#.#.#.#.#..",
                    ".#...#...#..",
                    ".#...#...#..",
                    ".#.....#.#..",
                    ".#......##.."
                };
                case '人': return new[] {
                    ".....#......",
                    ".....#......",
                    ".....#......",
                    ".....#......",
                    "....#.#.....",
                    "....#.#.....",
                    "...#...#....",
                    "...#...#....",
                    "..#.....#...",
                    ".#.......#..",
                    "#.........#.",
                    "............"
                };
                case '免': return new[] {
                    "....#.......",
                    "...#####....",
                    "..#....#....",
                    "..########..",
                    "..#..#...#..",
                    "..########..",
                    "....#..#....",
                    "...#...#....",
                    "..#....#..#.",
                    ".#.....#..#.",
                    "#......####.",
                    "............"
                };
                case '入': return new[] {
                    "...##.......",
                    ".....#......",
                    ".....#......",
                    ".....#......",
                    "....#.#.....",
                    "....#.#.....",
                    "...#...#....",
                    "...#...#....",
                    "..#.....#...",
                    ".#.......#..",
                    "#.........#.",
                    "............"
                };
                case '缺': return new[] {
                    "..#.....#...",
                    ".#####..#...",
                    "#.#.....#...",
                    "..#...#####.",
                    ".####...#.#.",
                    "..#.....#.#.",
                    "..#....#..#.",
                    "..#.#..#..#.",
                    "..##..#...#.",
                    "..#..#....#.",
                    "....#......#",
                    "............"
                };
                case '着': return new[] {
                    "...#....#...",
                    ".##########.",
                    ".....#......",
                    "..########..",
                    ".....#......",
                    ".##########.",
                    "...#........",
                    "..#.######..",
                    ".#..#....#..",
                    "#...######..",
                    "....#....#..",
                    "....######.."
                };
                case '色': return new[] {
                    "....#.......",
                    "...#####....",
                    "..#....#....",
                    "..########..",
                    "..#..#...#..",
                    "..#..#...#..",
                    "..########..",
                    "..#.........",
                    "..#.......#.",
                    "..#.......#.",
                    "...########.",
                    "............"
                };
                case '器': return new[] {
                    ".####..####.",
                    ".#..#..#..#.",
                    ".####..####.",
                    ".....#..#...",
                    ".##########.",
                    "....#..#....",
                    "..##....##..",
                    ".####..####.",
                    ".#..#..#..#.",
                    ".####..####.",
                    "............",
                    "............"
                };
                case '拖': return new[] {
                    "..#...#.....",
                    "####..#####.",
                    "..#..#......",
                    "..#.#..#....",
                    "..###..#.##.",
                    "..#...##..#.",
                    ".##...#...#.",
                    "#.#...#..##.",
                    "..#...#.....",
                    "..#...#...#.",
                    ".##....####.",
                    "............"
                };
                case '槽': return new[] {
                    "..#...#..#..",
                    ".####.######",
                    "..#...#..#..",
                    "..#.########",
                    ".###.#.#.#.#",
                    "#.#..#######",
                    "..#..#######",
                    "..#..#.....#",
                    "..#..#######",
                    "..#..#.....#",
                    "..#..#######",
                    "............"
                };
                case '阈': return new[] {
                    "..#..#####..",
                    "...#.....#..",
                    ".#.......#..",
                    ".#.#####.#..",
                    ".#...#...#..",
                    ".#.##.#..#..",
                    ".#.##.#..#..",
                    ".#.##.##.#..",
                    ".#...##..#..",
                    ".#.###.#.#..",
                    ".#.....#.#..",
                    ".#......##.."
                };
                case '界': return new[] {
                    "..########..",
                    "..#..#...#..",
                    "..########..",
                    "..#..#...#..",
                    "..########..",
                    "....#..#....",
                    "..##....##..",
                    ".#..#..#..#.",
                    "....#..#....",
                    "...#...#....",
                    "..#....#....",
                    "............"
                };
                case '静': return new[] {
                    "..#....#....",
                    "#####.####..",
                    "..#....#.#..",
                    ".####.######",
                    "..#....#.#..",
                    "#####.#####.",
                    ".###...#....",
                    ".#.#..######",
                    ".###...#....",
                    ".#.#...#....",
                    ".#.#..##....",
                    "............"
                };
                case '海': return new[] {
                    ".#...#......",
                    "..#..######.",
                    "....#.......",
                    "#...#######.",
                    ".#..#..#..#.",
                    "....#######.",
                    "..#.#..#..#.",
                    ".#..#######.",
                    ".#.....#..#.",
                    "#....####.#.",
                    ".........##.",
                    "............"
                };
                case '止': return new[] {
                    ".....#......",
                    ".....#......",
                    ".....#......",
                    "..#..#####..",
                    "..#..#......",
                    "..#..#......",
                    "..#..#......",
                    "..#..#......",
                    "..#..#......",
                    ".##########.",
                    "............",
                    "............"
                };
                case '秒': return new[] {
                    "..#.....#...",
                    "#####...#...",
                    "..#...#.#.#.",
                    ".###..#.#..#",
                    "#.#.#.#.#..#",
                    "..#.....#...",
                    "..#....#....",
                    "..#...#.....",
                    "..#..#......",
                    "..#.#.......",
                    "............",
                    "............"
                };
                case '塔': return new[] {
                    ".#....#..#..",
                    ".#...######.",
                    "###...#..#..",
                    ".#.....#....",
                    ".#....#.#...",
                    ".#...#...#..",
                    ".###.#####..",
                    "###...#..#..",
                    ".#....#..#..",
                    "......####..",
                    "............",
                    "............"
                };
                case '升': return new[] {
                    "....#..#....",
                    "..##...#....",
                    "..#....#....",
                    "..#....#....",
                    ".##########.",
                    "..#....#....",
                    "..#....#....",
                    "..#....#....",
                    ".#.....#....",
                    "#......#....",
                    "............",
                    "............"
                };
                case '次': return new[] {
                    ".#....#.....",
                    "..#...#.....",
                    ".....######.",
                    "....#.....#.",
                    "..#....#....",
                    ".#.....#....",
                    ".#....#.#...",
                    "#....#...#..",
                    "....#.....#.",
                    "...#.......#",
                    "............",
                    "............"
                };
                case '修': return new[] {
                    "..#...#.....",
                    ".#...#####..",
                    "##....#.#...",
                    ".#..#..#....",
                    ".#..#.#.#...",
                    ".#..####.##.",
                    ".#..#....#..",
                    ".#..#...#...",
                    ".#..#..#....",
                    ".#....##....",
                    "............",
                    "............"
                };
                case '补': return new[] {
                    "..#....#....",
                    "...#...#....",
                    ".###...#....",
                    "...#...##...",
                    "..##...#.#..",
                    ".#.#...#..#.",
                    "#..#...#....",
                    "...#...#....",
                    "...#...#....",
                    "...#...#....",
                    "............",
                    "............"
                };
                case '记': return new[] {
                    ".#....#####.",
                    "..#.......#.",
                    "..........#.",
                    "###...#####.",
                    "..#...#.....",
                    "..#...#.....",
                    "..#...#.....",
                    "..#.#.#...#.",
                    "..##..#...#.",
                    "..#...#####.",
                    "............",
                    "............"
                };
                case '录': return new[] {
                    "..#######...",
                    "........#...",
                    "..#######...",
                    "........#...",
                    ".##########.",
                    ".....#......",
                    "..#..#..#...",
                    "...#.#.#....",
                    "..#..#..#...",
                    ".#..##...#..",
                    "............",
                    "............"
                };
                default: return new[] {
                    "............",
                    ".##########.",
                    ".#........#.",
                    ".#........#.",
                    ".#........#.",
                    ".#........#.",
                    ".#........#.",
                    ".#........#.",
                    ".#........#.",
                    ".#........#.",
                    ".##########.",
                    "............"
                };
            }
        }
    }
}
