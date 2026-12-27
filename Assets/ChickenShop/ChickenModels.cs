using System.Collections.Generic;
using UnityEngine;

internal sealed class ChickenModels
{
    internal static readonly string[] Cuts =
    {
        "Leg_L", "Leg_R", "Wing_L", "Wing_R", "BreastRib_L", "BreastRib_R",
        "Thigh_L", "Thigh_R", "Drumette_L", "Drumette_R", "Breast_L", "Breast_R", "Rib_L", "Rib_R"
    };
    internal const int BonelessCount = 20;
    internal static Vector3 BasketCenter(Transform basket) =>
        basket.TransformPoint(new Vector3(0, -.065f, .252f));
    internal const string RawBoneless = "Raw_Boneless_Pile20";
    internal const string FriedBoneless = "Fried_Boneless_Pile20";
    private const string BonelessFolder = "ChickenShop_Boneless/Models/";
    internal static string BonelessPiece(bool raw, int index) =>
        (raw ? "Raw_Boneless_" : "Fried_Boneless_") + (index % 8 + 1).ToString("00");
    internal const float PieceScale = 2f;
    internal const string RawWhole = "Raw_Whole";
    internal const string FriedWhole = "Fried_Whole_Open";
    internal const string Quartered = "Quarters/Fried_4Cut";
    private const string Folder = "ChickenShopV7/";
    private readonly Dictionary<string, GameObject> assets = new();
    private readonly Dictionary<Renderer, Visual> attached = new();
    private readonly Material palette, quarters, boneless;
    private readonly MaterialPropertyBlock tint = new();

    private sealed class Visual
    {
        internal string Key;
        internal GameObject Root;
        internal Renderer[] Renderers;
        internal Vector3 Size;
        internal Color Color;
        internal bool Plain, Painted;
    }

    internal ChickenModels(Material template)
    {
        palette = CreateMaterial(template, Folder + "ChickenPalette");
        quarters = CreateMaterial(template, Folder + "Quarters/QuarterPalette");
        boneless = CreateMaterial(template, BonelessFolder + "ChickenPalette");
    }

    private static Material CreateMaterial(Material template, string texture)
    {
        var material = new Material(template) { name = "Chicken V7 Palette" };
        var map = Resources.Load<Texture2D>(texture);
        foreach (string property in new[] { "_BaseMap", "_MainTex" })
            if (material.HasProperty(property)) material.SetTexture(property, map);
        return material;
    }

    internal void Show(Renderer placeholder, string key, Color color, bool plain, Transform basket = null)
    {
        if (!attached.TryGetValue(placeholder, out var visual) || visual.Key != key)
        {
            if (visual?.Root != null)
            {
                visual.Root.SetActive(false);
                Object.Destroy(visual.Root);
            }
            visual = key == null ? null : Create(placeholder.transform, key, basket);
            if (visual == null) attached.Remove(placeholder);
            else attached[placeholder] = visual;
        }
        placeholder.enabled = visual == null;
        if (visual != null) Paint(visual, color, plain);
    }

    internal GameObject Spawn(Transform parent, string key, Color color, bool plain, out Vector3 size)
    {
        var visual = Create(parent, key);
        size = visual?.Size ?? Vector3.zero;
        if (visual == null) return null;
        Paint(visual, color, plain);
        return visual.Root;
    }

    private Visual Create(Transform parent, string key, Transform basket = null)
    {
        var root = new GameObject("Chicken V7");
        root.transform.SetParent(parent, false);
        bool isBoneless = key.Contains("_Boneless_");
        int variants = key switch
        {
            "Raw pieces" or "Fried pieces" => Cuts.Length,
            _ => 1
        };
        for (int i = 0; i < variants; i++)
        {
            string name = variants == 1 ? key : (key.StartsWith("Raw") ? "Raw_" : "Fried_") + Cuts[i];
            if (!assets.TryGetValue(name, out var asset))
                assets[name] = asset = Resources.Load<GameObject>((isBoneless ? BonelessFolder : Folder) + name);
            if (asset == null) continue;
            var model = Object.Instantiate(asset, root.transform, false);
            if (variants > 1)
            {
                int layer = i / 9;
                int slot = i % 9;
                model.transform.localPosition = new Vector3((slot % 3 - 1) * .085f + layer * .025f,
                    layer * .055f + .01f * (i % 2), (slot / 3 - 1) * .09f + layer * .04f);
                model.transform.localRotation = Quaternion.Euler(0, i * 61, 0) * model.transform.localRotation;
            }
        }
        var renderers = root.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0)
        {
            Object.Destroy(root);
            return null;
        }

        // Measure without inheriting the placeholder's world rotation or nonuniform scale.
        root.transform.SetParent(null, false);
        Bounds bounds = renderers[0].bounds;
        foreach (var renderer in renderers) bounds.Encapsulate(renderer.bounds);
        foreach (Transform model in root.transform) model.localPosition -= bounds.center;

        Vector3 parentScale = parent.lossyScale;
        Vector3 capacity = new(Mathf.Abs(parentScale.x), Mathf.Abs(parentScale.y), Mathf.Abs(parentScale.z));
        Vector3 modelSize = bounds.size;
        float uniformScale = Mathf.Min(
            capacity.x / Mathf.Max(.001f, modelSize.x),
            capacity.y / Mathf.Max(.001f, modelSize.y),
            capacity.z / Mathf.Max(.001f, modelSize.z));

        bool pieces = key is "Raw pieces" or "Fried pieces";
        if (pieces) uniformScale *= PieceScale;
        if (pieces && basket != null && uniformScale > 0)
        {
            // Prop_Frier p02/p03 have a rim from local z=.047 to .457, excluding the handle.
            Vector3 scale = basket.lossyScale;
            Vector3 interior = new(.40f * Mathf.Abs(scale.z), .15f * Mathf.Abs(scale.y), .19f * Mathf.Abs(scale.x));
            ArrangeBasket(root.transform, interior / uniformScale);
            modelSize = interior / uniformScale;
        }

        // Cancel the placeholder scale so only the uniform fit affects the imported mesh.
        root.transform.SetParent(parent, false);
        if (pieces && basket != null)
            root.transform.position = BasketCenter(basket);
        root.transform.localScale = new Vector3(uniformScale / Mathf.Max(.001f, capacity.x),
            uniformScale / Mathf.Max(.001f, capacity.y), uniformScale / Mathf.Max(.001f, capacity.z));
        return new Visual { Key = key, Root = root, Renderers = renderers, Size = modelSize * uniformScale };
    }

    private static void ArrangeBasket(Transform root, Vector3 size)
    {
        const int bottomCount = 8;
        for (int i = 0; i < root.childCount; i++)
        {
            Transform piece = root.GetChild(i);
            var meshes = piece.GetComponentsInChildren<Renderer>();
            if (meshes.Length == 0) continue;
            Bounds bounds = meshes[0].bounds;
            foreach (var mesh in meshes) bounds.Encapsulate(mesh.bounds);

            bool upper = i >= bottomCount;
            int columns = upper ? 3 : 4;
            int slot = upper ? i - bottomCount : i;
            float x = 2f * (slot % columns) / (columns - 1) - 1f;
            float z = slot / columns == 0 ? -1f : 1f;
            Vector3 clearance = Vector3.Max(Vector3.zero, (size - bounds.size) * .5f);
            Vector3 center = new(x * clearance.x, (upper ? .65f : -.65f) * clearance.y, z * clearance.z);
            piece.localPosition += center - bounds.center;
        }
    }

    private void Paint(Visual visual, Color color, bool plain)
    {
        if (visual.Painted && visual.Plain == plain && visual.Color == color) return;
        visual.Painted = true;
        visual.Color = color;
        visual.Plain = plain;
        bool isBoneless = visual.Key.Contains("_Boneless_");
        var material = isBoneless ? boneless : visual.Key == Quartered ? quarters : palette;
        if (isBoneless) plain = false;
        var texture = plain ? Texture2D.whiteTexture : material.mainTexture;
        tint.SetColor("_BaseColor", color);
        tint.SetColor("_Color", color);
        tint.SetTexture("_BaseMap", texture != null ? texture : Texture2D.whiteTexture);
        tint.SetTexture("_MainTex", texture != null ? texture : Texture2D.whiteTexture);
        foreach (var renderer in visual.Renderers)
        {
            if (renderer.sharedMaterial != material) renderer.sharedMaterial = material;
            renderer.SetPropertyBlock(tint);
        }
    }

    internal void Dispose()
    {
        Object.Destroy(palette);
        Object.Destroy(quarters);
        Object.Destroy(boneless);
    }
}
