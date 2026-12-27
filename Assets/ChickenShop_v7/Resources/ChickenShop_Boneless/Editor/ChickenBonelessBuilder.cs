// Optional Unity Editor helper. Run from Tools > Chicken Shop > Boneless > Create Prefabs.
// No asset postprocessor, runtime behaviours or external dependencies.
#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;

namespace ChickenShopLowPoly.Editor
{
    internal static class ChickenBonelessBuilder
    {
        private static string GetPackFolder()
        {
            string[] matches = AssetDatabase.FindAssets("ChickenBonelessBuilder t:MonoScript", new[] { "Assets" });
            foreach (string id in matches)
            {
                string path = AssetDatabase.GUIDToAssetPath(id);
                const string suffix = "/Editor/ChickenBonelessBuilder.cs";
                if (!path.EndsWith(suffix, StringComparison.Ordinal)) continue;
                string folder = path.Substring(0, path.Length - suffix.Length);
                if (AssetDatabase.LoadAssetAtPath<Texture2D>(folder + "/Models/ChickenPalette.png") != null)
                    return folder;
            }
            throw new InvalidOperationException("Keep the Models and Editor folders together in Assets/ChickenShop_Boneless.");
        }

        private static Material GetMaterial(string folder, bool fried)
        {
            string title = fried ? "BonelessBatter" : "BonelessRaw";
            string path = folder + "/" + title + ".mat";
            Material existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var pipeline = GraphicsSettings.currentRenderPipeline;
            string shaderName = pipeline == null ? "Standard" :
                pipeline.GetType().Name.Contains("HDRenderPipeline") ? "HDRP/Lit" : "Universal Render Pipeline/Lit";
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
                throw new InvalidOperationException("Cannot find " + shaderName + ". Create " + title + ".mat in the pack folder using your pipeline's shader.");
            var texturePath = "/Models/ChickenPalette.png";
            var palette = AssetDatabase.LoadAssetAtPath<Texture2D>(folder + texturePath);
            if (palette == null) throw new FileNotFoundException("Missing texture " + folder + texturePath);
            var material = new Material(shader) { name = title };
            foreach (string key in new[] { "_BaseMap", "_BaseColorMap", "_MainTex" })
                if (material.HasProperty(key)) material.SetTexture(key, palette);
            foreach (string key in new[] { "_Smoothness", "_Glossiness" })
                if (material.HasProperty(key)) material.SetFloat(key, fried ? 0.565f : 0.32f);
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        [MenuItem("Tools/Chicken Shop/Boneless/Create Prefabs")]
        private static void CreatePrefabs()
        {
            string folder = GetPackFolder();
            string output = folder + "/Prefabs";
            if (!AssetDatabase.IsValidFolder(output)) AssetDatabase.CreateFolder(folder, "Prefabs");
            Material rawMat = GetMaterial(folder, false);
            Material batterMat = GetMaterial(folder, true);
            string[] paths = AssetDatabase.FindAssets("t:Model", new[] { folder + "/Models" })
                .Select(AssetDatabase.GUIDToAssetPath)
                .Where(p => p.EndsWith(".fbx", StringComparison.OrdinalIgnoreCase))
                .OrderBy(p => p).ToArray();
            int created = 0, skipped = 0;
            foreach (string path in paths)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                if (!(name.StartsWith("Raw_Boneless_") || name.StartsWith("Fried_Boneless_"))) continue;
                bool pile = name.EndsWith("_Pile20", StringComparison.Ordinal);
                string prefabPath = output + "/" + name + ".prefab";
                if (AssetDatabase.LoadMainAssetAtPath(prefabPath) != null) { ++skipped; continue; }
                GameObject source = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                if (source == null) { Debug.LogWarning("Could not load " + path); continue; }
                // Work on a temporary object. The meshes stay linked to the FBX.
                GameObject root = new GameObject(name);
                try
                {
                    GameObject model = UnityEngine.Object.Instantiate(source, root.transform, false);
                    model.name = "Model";
                    foreach (MeshRenderer renderer in model.GetComponentsInChildren<MeshRenderer>(true))
                        renderer.sharedMaterial = name.StartsWith("Fried_") ? batterMat : rawMat;
                    foreach (MeshFilter filter in model.GetComponentsInChildren<MeshFilter>(true))
                    {
                        if (!filter.sharedMesh || filter.GetComponent<Collider>()) continue;
                        if (pile)
                        {
                            var box = filter.gameObject.AddComponent<BoxCollider>();
                            box.center = filter.sharedMesh.bounds.center;
                            box.size = filter.sharedMesh.bounds.size;
                            continue;
                        }
                        var collider = filter.gameObject.AddComponent<MeshCollider>();
                        collider.convex = true;
                        collider.sharedMesh = filter.sharedMesh;
                    }
                    PrefabUtility.SaveAsPrefabAsset(root, prefabPath, out bool ok);
                    if (ok) ++created;
                    else Debug.LogError("Could not save " + prefabPath);
                }
                finally { UnityEngine.Object.DestroyImmediate(root); }
            }
            Selection.activeObject = AssetDatabase.LoadAssetAtPath<DefaultAsset>(output);
            EditorGUIUtility.PingObject(Selection.activeObject);
            Debug.Log($"Chicken Shop Boneless | Created {created} prefabs, skipped {skipped} existing prefabs. {output}");
        }
    }
}
#endif
