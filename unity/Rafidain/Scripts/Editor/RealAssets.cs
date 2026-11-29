using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Rafidain.EditorTools
{
    /// <summary>
    /// Real art and sound override the procedural placeholders when you drop them in these folders:
    ///   Assets/Rafidain/Nature/Trees   Rocks   Bushes   Palms   (prefabs or models, e.g. Poly Haven / Asset Store)
    ///   Assets/Rafidain/Nature/Grass   (grass / flower textures with alpha, for terrain details)
    ///   Assets/Rafidain/Nature/Sky     (an HDRI, e.g. from Poly Haven, used as the sky of every governorate)
    ///   Assets/Rafidain/Sounds/swing   hit   block   step   roll   pickup   death   wind   boss   fire   river   parry
    ///     (WAV/OGG files: several per folder = random variations each time)
    /// Empty folder = the generated placeholder is used. Rebuild the governorates after adding assets.
    /// </summary>
    public static class RealAssets
    {
        public const string NatureRoot = "Assets/Rafidain/Nature";
        public const string SoundRoot = "Assets/Rafidain/Sounds";

        static readonly Dictionary<string, GameObject[]> prefabCache = new Dictionary<string, GameObject[]>();

        [MenuItem("Rafidain/Real Assets/Create Folders")]
        public static void CreateFolders()
        {
            foreach (var k in new[] { "Trees", "Rocks", "Bushes", "Palms", "Houses", "Grass", "Sky" }) RafidainSceneBuilder.EnsureFolder($"{NatureRoot}/{k}");
            foreach (var k in new[] { "swing", "hit", "block", "step", "roll", "pickup", "death", "wind", "boss", "fire", "river", "parry",
                                      "music_explore", "music_boss", "music_title" })
                RafidainSceneBuilder.EnsureFolder($"{SoundRoot}/{k}");
            AssetDatabase.Refresh();
            EditorUtility.DisplayDialog("Rafidain", "Folders created under Assets/Rafidain/Nature and Assets/Rafidain/Sounds.\n\nDrop real models / sounds in them, then Rafidain > Build ALL Governorates.", "OK");
        }

        [MenuItem("Rafidain/Real Assets/Report")]
        public static void Report()
        {
            ClearCache();
            var lines = new List<string>();
            foreach (var k in new[] { "Trees", "Rocks", "Bushes", "Palms", "Houses" }) lines.Add($"{k}: {Prefabs(k).Length} models");
            lines.Add($"Grass: {Textures("Grass").Length} textures");
            lines.Add($"Sky: {(Sky() != null ? "yes" : "no")}");
            foreach (var k in new[] { "swing", "hit", "block", "step", "roll", "pickup", "death", "wind", "boss", "fire", "river", "parry",
                                      "music_explore", "music_boss", "music_title" })
                lines.Add($"sound {k}: {Clips(k).Length}");
            EditorUtility.DisplayDialog("Rafidain - real assets", string.Join("\n", lines), "OK");
        }

        public static void ClearCache() { prefabCache.Clear(); matCache.Clear(); }

        static string[] Guids(string folder, string filter)
        {
            if (!AssetDatabase.IsValidFolder(folder)) return new string[0];
            return AssetDatabase.FindAssets(filter, new[] { folder });
        }

        public static GameObject[] Prefabs(string kind)
        {
            if (prefabCache.TryGetValue(kind, out var cached)) return cached;
            string folder = $"{NatureRoot}/{kind}";
            var list = Guids(folder, "t:Prefab").Concat(Guids(folder, "t:Model")).Distinct()
                .Select(g => AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(go => go != null).ToArray();
            prefabCache[kind] = list;
            return list;
        }

        /// <summary>Places a random real model of this kind; returns null when the folder is empty (use the placeholder).</summary>
        /// <param name="position">point on the ground</param>
        /// <param name="sink">how much of the model's height goes below the ground (rocks look natural half buried)</param>
        public static GameObject Place(string kind, Transform parent, Vector3 position, float yaw, float scale, float sink = -1f)
        {
            var all = Prefabs(kind);
            if (all.Length == 0) return null;
            var src = all[Random.Range(0, all.Length)];
            var go = (GameObject)PrefabUtility.InstantiatePrefab(src, parent);
            if (go == null) go = Object.Instantiate(src, parent);
            go.transform.position = position;
            go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            // models come in all sizes (Megascans in cm, others in m): measure and size them in metres
            go.transform.localScale = src.transform.localScale;
            float measured = 0f;
            bool any = false;
            Bounds b = default;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (any) measured = Mathf.Max(b.size.x, Mathf.Max(b.size.y, b.size.z));
            float target = BaseSize(kind) * scale;
            go.transform.localScale = src.transform.localScale * (measured > 0.001f ? target / measured : scale);
            go.isStatic = true;

            // sit the model on the ground by its real bottom, not by its pivot (Megascans pivots are often in the middle)
            if (sink < 0f) sink = kind == "Rocks" ? 0.35f : kind == "Bushes" ? 0.08f : kind == "Houses" ? 0.01f : 0.03f;
            any = false;
            foreach (var r in go.GetComponentsInChildren<Renderer>(true))
            {
                if (!any) { b = r.bounds; any = true; } else b.Encapsulate(r.bounds);
            }
            if (any) go.transform.position += Vector3.up * (position.y - sink * b.size.y - b.min.y);
            // Furat must not walk through rocks and trunks: give them real collision
            if (kind == "Rocks" || kind == "Trees" || kind == "Palms" || kind == "Houses")
                foreach (var mf in go.GetComponentsInChildren<MeshFilter>(true))
                    if (mf.sharedMesh != null && mf.GetComponent<Collider>() == null)
                        mf.gameObject.AddComponent<MeshCollider>().sharedMesh = mf.sharedMesh;

            var mat = MaterialFor(src);
            if (mat != null)
                foreach (var r in go.GetComponentsInChildren<Renderer>(true))
                {
                    var mats = r.sharedMaterials;
                    for (int i = 0; i < mats.Length; i++) mats[i] = mat;
                    r.sharedMaterials = mats;
                }
            return go;
        }

        /// <summary>Typical size in metres of one model of this kind at scale 1.</summary>
        static float BaseSize(string kind)
        {
            switch (kind)
            {
                case "Trees": return 8f;
                case "Palms": return 10f;
                case "Bushes": return 1.3f;
                case "Houses": return 1f;      // scale = the footprint width in metres
                default: return 2f;     // rocks
            }
        }

        static string albedoGuess;

        /// <summary>Average colour of a texture (read through a tiny render texture, works on non-readable imports).</summary>
        static Color Average(string texPath)
        {
            var tex = AssetDatabase.LoadAssetAtPath<Texture2D>(texPath);
            if (tex == null) return Color.gray;
            var rt = RenderTexture.GetTemporary(8, 8, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            var prev = RenderTexture.active;
            Graphics.Blit(tex, rt);
            RenderTexture.active = rt;
            var read = new Texture2D(8, 8, TextureFormat.RGBA32, false);
            read.ReadPixels(new Rect(0, 0, 8, 8), 0, 0);
            read.Apply();
            RenderTexture.active = prev;
            RenderTexture.ReleaseTemporary(rt);
            Color sum = Color.clear;
            foreach (var c in read.GetPixels()) sum += c;
            Object.DestroyImmediate(read);
            return sum / 64f;
        }

        static readonly Dictionary<string, Material> matCache = new Dictionary<string, Material>();

        /// <summary>
        /// Megascans / Poly Haven models come with their textures beside them (BaseColor, Normal, Roughness...).
        /// Unity often imports them grey, so we build a URP material from those textures once and reuse it.
        /// Returns null when the model already has proper materials or no textures are found.
        /// </summary>
        static Material MaterialFor(GameObject model)
        {
            string path = AssetDatabase.GetAssetPath(model);
            if (string.IsNullOrEmpty(path)) return null;
            if (matCache.TryGetValue(path, out var cached)) return cached;
            string dir = System.IO.Path.GetDirectoryName(path).Replace('\\', '/');
            var texs = AssetDatabase.FindAssets("t:Texture2D", new[] { dir })
                .Select(g => AssetDatabase.GUIDToAssetPath(g)).ToArray();
            string Find(params string[] keys) => texs.FirstOrDefault(t =>
            {
                string n = System.IO.Path.GetFileName(t).ToLowerInvariant();
                return keys.Any(k => n.Contains(k));
            });
            string albedo = Find("basecolor", "albedo", "diffuse", "_color", "_col", "_d.", "_b.");
            string normal = Find("normal", "_nrm", "_nor", "_n.");
            // names vary between sources: fall back to looking at the pictures themselves
            if (albedo == null || normal == null)
            {
                float bestSat = 0.08f;
                foreach (var t in texs)
                {
                    var avg = Average(t);
                    bool looksNormal = avg.b > 0.7f && Mathf.Abs(avg.r - 0.5f) < 0.12f && Mathf.Abs(avg.g - 0.5f) < 0.12f;
                    if (looksNormal) { if (normal == null) normal = t; continue; }
                    Color.RGBToHSV(avg, out _, out float sat, out _);
                    if (albedo == null && sat > bestSat) { bestSat = sat; albedoGuess = t; }
                }
                if (albedo == null) albedo = albedoGuess;
                albedoGuess = null;
            }
            if (albedo == null) { matCache[path] = null; return null; }
            Debug.Log($"[Rafidain] material for {System.IO.Path.GetFileName(path)}: colour = {System.IO.Path.GetFileName(albedo)}, normal = {(normal != null ? System.IO.Path.GetFileName(normal) : "none")}");
            string matPath = dir + "/" + System.IO.Path.GetFileNameWithoutExtension(path) + "_URP.mat";
            var mat = AssetDatabase.LoadAssetAtPath<Material>(matPath);
            if (mat != null) { AssetDatabase.DeleteAsset(matPath); mat = null; }
            if (mat == null)
            {
                var sh = Shader.Find("Universal Render Pipeline/Lit");
                if (sh == null) { matCache[path] = null; return null; }
                mat = new Material(sh);
                mat.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(albedo));
                mat.SetFloat("_Smoothness", 0.08f);   // dry stone and bark barely shine
                // scanned rocks and cliffs are often open shells at the back: draw both sides so no holes show
                mat.SetFloat("_Cull", 0f);
                mat.doubleSidedGI = true;
                if (normal != null)
                {
                    var imp = AssetImporter.GetAtPath(normal) as TextureImporter;
                    if (imp != null && imp.textureType != TextureImporterType.NormalMap) { imp.textureType = TextureImporterType.NormalMap; imp.SaveAndReimport(); }
                    mat.SetTexture("_BumpMap", AssetDatabase.LoadAssetAtPath<Texture2D>(normal));
                    mat.EnableKeyword("_NORMALMAP");
                }
                // leaves and grass cards need cut-out transparency
                if (path.ToLowerInvariant().Contains("plant") || dir.Contains("/Nature/Bushes") || dir.Contains("/Nature/Trees") || dir.Contains("/Nature/Palms"))
                {
                    mat.SetFloat("_AlphaClip", 1f);
                    mat.SetFloat("_Cutoff", 0.4f);
                    mat.EnableKeyword("_ALPHATEST_ON");
                    mat.SetFloat("_Cull", 0f);
                }
                AssetDatabase.CreateAsset(mat, matPath);
            }
            mat.SetFloat("_Smoothness", 0.08f);
            EditorUtility.SetDirty(mat);
            matCache[path] = mat;
            return mat;
        }

        public static Texture2D[] Textures(string kind)
        {
            return Guids($"{NatureRoot}/{kind}", "t:Texture2D")
                .Select(g => AssetDatabase.LoadAssetAtPath<Texture2D>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(t => t != null).ToArray();
        }

        public static Texture Sky()
        {
            var g = Guids($"{NatureRoot}/Sky", "t:Texture");
            return g.Length == 0 ? null : AssetDatabase.LoadAssetAtPath<Texture>(AssetDatabase.GUIDToAssetPath(g[0]));
        }

        public static AudioClip[] Clips(string name)
        {
            if (name.StartsWith("music"))
                foreach (var g in Guids($"{SoundRoot}/{name}", "t:AudioClip"))
                {
                    var imp = AssetImporter.GetAtPath(AssetDatabase.GUIDToAssetPath(g)) as AudioImporter;
                    if (imp == null) continue;
                    var st = imp.defaultSampleSettings;
                    if (st.loadType == AudioClipLoadType.Streaming) continue;
                    st.loadType = AudioClipLoadType.Streaming;
                    st.compressionFormat = AudioCompressionFormat.Vorbis;
                    st.quality = 0.6f;
                    imp.defaultSampleSettings = st;
                    imp.SaveAndReimport();
                }
            return Guids($"{SoundRoot}/{name}", "t:AudioClip")
                .Select(g => AssetDatabase.LoadAssetAtPath<AudioClip>(AssetDatabase.GUIDToAssetPath(g)))
                .Where(c => c != null).OrderBy(c => c.name).ToArray();
        }
    }
}
