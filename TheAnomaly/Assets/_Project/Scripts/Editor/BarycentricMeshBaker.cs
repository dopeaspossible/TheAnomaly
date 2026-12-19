using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace TheAnomaly.Editor
{
    /// <summary>
    /// Bakes barycentric coordinates into UV2 (TEXCOORD2) of split-vertex mesh copies so
    /// M3's HLSL_BarycentricWireframe shader renders crisp, anti-aliased #39FF7A wireframes
    /// in WebGL 2.0 without unsupported GL.wireframe or geometry shaders.
    ///
    /// Note: UV0 (albedo) and UV1 (lightmaps) are preserved untouched.
    /// </summary>
    public static class BarycentricMeshBaker
    {
        private const string OutputFolder = "Assets/_Project/Art/Meshes/Baked";

        [MenuItem("The Anomaly/Archive (Legacy)/Tools/Bake Barycentric Wireframe (Selection)")]
        public static void BakeSelected()
        {
            Object[] selection = Selection.objects;
            if (selection == null || selection.Length == 0)
            {
                Debug.LogWarning("[BarycentricMeshBaker] Select one or more Mesh assets or GameObjects with MeshFilters.");
                return;
            }

            EnsureOutputFolder();

            int bakedCount = 0;
            HashSet<Mesh> processed = new HashSet<Mesh>();

            foreach (Object obj in selection)
            {
                if (obj is Mesh meshAsset && processed.Add(meshAsset))
                {
                    SaveBakedMesh(meshAsset);
                    bakedCount++;
                }
                else if (obj is GameObject go)
                {
                    MeshFilter[] filters = go.GetComponentsInChildren<MeshFilter>(true);
                    foreach (MeshFilter mf in filters)
                    {
                        if (mf.sharedMesh != null && processed.Add(mf.sharedMesh))
                        {
                            SaveBakedMesh(mf.sharedMesh);
                            bakedCount++;
                        }
                    }
                }
            }

            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[BarycentricMeshBaker] Baked {bakedCount} mesh(es) into {OutputFolder}.");
        }

        public static Mesh Bake(Mesh source)
        {
            if (source == null)
            {
                return null;
            }

            Vector3[] srcVerts = source.vertices;
            Vector3[] srcNormals = source.normals;
            Vector4[] srcTangents = source.tangents;
            Vector2[] srcUv0 = source.uv;
            Vector2[] srcUv1 = source.uv2;
            int[] triangles = source.triangles;

            int triCount = triangles.Length;
            Vector3[] dstVerts = new Vector3[triCount];
            Vector3[] dstNormals = srcNormals.Length == srcVerts.Length ? new Vector3[triCount] : null;
            Vector4[] dstTangents = srcTangents.Length == srcVerts.Length ? new Vector4[triCount] : null;
            Vector2[] dstUv0 = srcUv0.Length == srcVerts.Length ? new Vector2[triCount] : null;
            Vector2[] dstUv1 = srcUv1.Length == srcVerts.Length ? new Vector2[triCount] : null;
            List<Vector3> barycentrics = new List<Vector3>(triCount);
            int[] dstTriangles = new int[triCount];

            for (int i = 0; i < triCount; i += 3)
            {
                int i0 = triangles[i];
                int i1 = triangles[i + 1];
                int i2 = triangles[i + 2];

                dstVerts[i] = srcVerts[i0];
                dstVerts[i + 1] = srcVerts[i1];
                dstVerts[i + 2] = srcVerts[i2];

                if (dstNormals != null)
                {
                    dstNormals[i] = srcNormals[i0];
                    dstNormals[i + 1] = srcNormals[i1];
                    dstNormals[i + 2] = srcNormals[i2];
                }

                if (dstTangents != null)
                {
                    dstTangents[i] = srcTangents[i0];
                    dstTangents[i + 1] = srcTangents[i1];
                    dstTangents[i + 2] = srcTangents[i2];
                }

                if (dstUv0 != null)
                {
                    dstUv0[i] = srcUv0[i0];
                    dstUv0[i + 1] = srcUv0[i1];
                    dstUv0[i + 2] = srcUv0[i2];
                }

                if (dstUv1 != null)
                {
                    dstUv1[i] = srcUv1[i0];
                    dstUv1[i + 1] = srcUv1[i1];
                    dstUv1[i + 2] = srcUv1[i2];
                }

                barycentrics.Add(new Vector3(1f, 0f, 0f));
                barycentrics.Add(new Vector3(0f, 1f, 0f));
                barycentrics.Add(new Vector3(0f, 0f, 1f));

                dstTriangles[i] = i;
                dstTriangles[i + 1] = i + 1;
                dstTriangles[i + 2] = i + 2;
            }

            Mesh baked = new Mesh
            {
                name = $"{source.name}_WireBaked",
                indexFormat = triCount > 65535 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16,
                vertices = dstVerts,
                triangles = dstTriangles
            };

            if (dstNormals != null) baked.normals = dstNormals;
            else baked.RecalculateNormals();

            if (dstTangents != null) baked.tangents = dstTangents;
            if (dstUv0 != null) baked.uv = dstUv0;
            if (dstUv1 != null) baked.uv2 = dstUv1;

            // Channel 2 = TEXCOORD2 (preserves UV0 albedo and UV1 lightmaps)
            baked.SetUVs(2, barycentrics);
            baked.RecalculateBounds();
            return baked;
        }

        private static void SaveBakedMesh(Mesh source)
        {
            Mesh baked = Bake(source);
            if (baked == null) return;

            string safeName = string.Join("_", source.name.Split(Path.GetInvalidFileNameChars()));
            string assetPath = $"{OutputFolder}/{safeName}_WireBaked.asset";

            Mesh existing = AssetDatabase.LoadAssetAtPath<Mesh>(assetPath);
            if (existing != null)
            {
                EditorUtility.CopySerialized(baked, existing);
                Object.DestroyImmediate(baked);
            }
            else
            {
                AssetDatabase.CreateAsset(baked, assetPath);
            }
        }

        private static void EnsureOutputFolder()
        {
            if (!Directory.Exists(OutputFolder))
            {
                Directory.CreateDirectory(OutputFolder);
                AssetDatabase.Refresh();
            }
        }
    }
}
