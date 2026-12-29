using System;
using Chimera.Core.Voxels;
using Godot;
using SysVec3 = System.Numerics.Vector3;

namespace Chimera.Presentation.Godot.Voxel;

/// <summary>
/// Phase 5A/5B Presentation Builder: Generates a tight-wrapped AAA smooth outer sheath
/// around an underlying <see cref="IsotropicMicroVoxelGrid"/>.
/// Intact outer faces are projected onto the smooth sheath surface with smooth normals;
/// newly exposed interior fracture faces retain crisp micro-voxel cleavage facets (form-preserving breakage).
/// </summary>
public static class HybridSheathMeshBuilder
{
    public static ArrayMesh BuildHybridMesh(
        in IsotropicMicroVoxelGrid grid,
        SheathPropArchetype archetype,
        float curvature01,
        Color baseColor)
    {
        var st = new SurfaceTool();
        st.Begin(Mesh.PrimitiveType.Triangles);

        float s = grid.VoxelSizeMeters;
        int dx = grid.DimX;
        int dy = grid.DimY;
        int dz = grid.DimZ;
        float ox = -dx * s * 0.5f;
        float oy = -dy * s * 0.5f;
        float oz = -dz * s * 0.5f;
        var halfExtents = new SysVec3(dx * s * 0.5f, dy * s * 0.5f, dz * s * 0.5f);

        Color topCol = baseColor.Lightened(0.14f);
        Color sideCol = baseColor;
        Color botCol = baseColor.Darkened(0.22f);
        Color fractureCol = baseColor.Darkened(0.12f);

        for (int y = 0; y < dy; y++)
        {
            float y0 = oy + y * s;
            float y1 = y0 + s;
            for (int z = 0; z < dz; z++)
            {
                float z0 = oz + z * s;
                float z1 = z0 + s;
                for (int x = 0; x < dx; x++)
                {
                    if (!grid.GetVoxel(x, y, z)) continue;

                    float x0 = ox + x * s;
                    float x1 = x0 + s;
                    float grain = (((x * 73856093) ^ (y * 19349663) ^ (z * 83492791)) & 7) * 0.012f - 0.042f;

                    if (!grid.GetVoxel(x, y + 1, z))
                    {
                        bool isIntactOuter = !IsIntactNeighbor(archetype, x, y + 1, z, dx, dy, dz);
                        EmitHybridQuadCw(st, archetype, halfExtents, curvature01, isIntactOuter,
                            new Vector3(x0, y1, z0), new Vector3(x1, y1, z0), new Vector3(x1, y1, z1), new Vector3(x0, y1, z1),
                            Vector3.Up, ShiftTone(isIntactOuter ? topCol : fractureCol, grain));
                    }
                    if (!grid.GetVoxel(x, y - 1, z))
                    {
                        bool isIntactOuter = !IsIntactNeighbor(archetype, x, y - 1, z, dx, dy, dz);
                        EmitHybridQuadCw(st, archetype, halfExtents, curvature01, isIntactOuter,
                            new Vector3(x0, y0, z1), new Vector3(x1, y0, z1), new Vector3(x1, y0, z0), new Vector3(x0, y0, z0),
                            Vector3.Down, ShiftTone(isIntactOuter ? botCol : fractureCol, grain));
                    }
                    if (!grid.GetVoxel(x, y, z + 1))
                    {
                        bool isIntactOuter = !IsIntactNeighbor(archetype, x, y, z + 1, dx, dy, dz);
                        EmitHybridQuadCw(st, archetype, halfExtents, curvature01, isIntactOuter,
                            new Vector3(x0, y1, z1), new Vector3(x1, y1, z1), new Vector3(x1, y0, z1), new Vector3(x0, y0, z1),
                            Vector3.Back, ShiftTone(isIntactOuter ? sideCol : fractureCol, grain));
                    }
                    if (!grid.GetVoxel(x, y, z - 1))
                    {
                        bool isIntactOuter = !IsIntactNeighbor(archetype, x, y, z - 1, dx, dy, dz);
                        EmitHybridQuadCw(st, archetype, halfExtents, curvature01, isIntactOuter,
                            new Vector3(x1, y1, z0), new Vector3(x0, y1, z0), new Vector3(x0, y0, z0), new Vector3(x1, y0, z0),
                            Vector3.Forward, ShiftTone(isIntactOuter ? sideCol : fractureCol, grain - 0.04f));
                    }
                    if (!grid.GetVoxel(x + 1, y, z))
                    {
                        bool isIntactOuter = !IsIntactNeighbor(archetype, x + 1, y, z, dx, dy, dz);
                        EmitHybridQuadCw(st, archetype, halfExtents, curvature01, isIntactOuter,
                            new Vector3(x1, y1, z1), new Vector3(x1, y1, z0), new Vector3(x1, y0, z0), new Vector3(x1, y0, z1),
                            Vector3.Right, ShiftTone(isIntactOuter ? sideCol : fractureCol, grain - 0.02f));
                    }
                    if (!grid.GetVoxel(x - 1, y, z))
                    {
                        bool isIntactOuter = !IsIntactNeighbor(archetype, x - 1, y, z, dx, dy, dz);
                        EmitHybridQuadCw(st, archetype, halfExtents, curvature01, isIntactOuter,
                            new Vector3(x0, y1, z0), new Vector3(x0, y1, z1), new Vector3(x0, y0, z1), new Vector3(x0, y0, z0),
                            Vector3.Left, ShiftTone(isIntactOuter ? sideCol : fractureCol, grain - 0.03f));
                    }
                }
            }
        }

        return st.Commit();
    }

    private static bool IsIntactNeighbor(SheathPropArchetype archetype, int x, int y, int z, int dx, int dy, int dz)
    {
        if (x < 0 || x >= dx || y < 0 || y >= dy || z < 0 || z >= dz)
            return false;
        float nx = ((x + 0.5f) - dx * 0.5f) / MathF.Max(0.5f, dx * 0.5f);
        float ny = ((y + 0.5f) - dy * 0.5f) / MathF.Max(0.5f, dy * 0.5f);
        float nz = ((z + 0.5f) - dz * 0.5f) / MathF.Max(0.5f, dz * 0.5f);
        return HybridSheathVoxelRegistry.EvaluateNormalizedOccupancy(archetype, nx, ny, nz);
    }

    private static void EmitHybridQuadCw(
        SurfaceTool st,
        SheathPropArchetype archetype,
        SysVec3 halfExtents,
        float curvature01,
        bool projectToSheath,
        Vector3 a, Vector3 b, Vector3 c, Vector3 d,
        Vector3 flatNormal,
        Color col)
    {
        Vector3 na = flatNormal, nb = flatNormal, nc = flatNormal, nd = flatNormal;
        if (projectToSheath)
        {
            ProjectVertex(archetype, halfExtents, curvature01, ref a, out na, flatNormal);
            ProjectVertex(archetype, halfExtents, curvature01, ref b, out nb, flatNormal);
            ProjectVertex(archetype, halfExtents, curvature01, ref c, out nc, flatNormal);
            ProjectVertex(archetype, halfExtents, curvature01, ref d, out nd, flatNormal);
        }

        Vector3 nSum = na + nb + nc + nd;
        if ((b - a).Cross(c - a).Dot(nSum) > 0f)
        {
            (b, d) = (d, b);
            (nb, nd) = (nd, nb);
        }

        st.SetColor(col); st.SetNormal(na); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(nb); st.AddVertex(b);
        st.SetColor(col); st.SetNormal(nc); st.AddVertex(c);

        st.SetColor(col); st.SetNormal(na); st.AddVertex(a);
        st.SetColor(col); st.SetNormal(nc); st.AddVertex(c);
        st.SetColor(col); st.SetNormal(nd); st.AddVertex(d);
    }

    private static void ProjectVertex(
        SheathPropArchetype archetype,
        SysVec3 halfExtents,
        float curvature01,
        ref Vector3 v,
        out Vector3 normal,
        Vector3 fallbackNormal)
    {
        HybridSheathVoxelRegistry.ProjectToSheathSurface(
            archetype,
            new SysVec3(v.X, v.Y, v.Z),
            halfExtents,
            curvature01,
            out SysVec3 proj,
            out SysVec3 sn);
        v = new Vector3(proj.X, proj.Y, proj.Z);
        Vector3 blended = new Vector3(sn.X, sn.Y, sn.Z) * curvature01 + fallbackNormal * (1.0f - curvature01);
        normal = blended.LengthSquared() > 1e-6f ? blended.Normalized() : fallbackNormal;
    }

    private static Color ShiftTone(Color c, float delta) =>
        new(Math.Clamp(c.R + delta, 0f, 1f), Math.Clamp(c.G + delta, 0f, 1f), Math.Clamp(c.B + delta, 0f, 1f), c.A);
}
