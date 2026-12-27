using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

// The same physics scene owns the pour and the entire frying cycle.
internal sealed class BonelessBasket
{
    private readonly ChickenModels models;
    private readonly Transform basket;
    private readonly Scene scene;
    private readonly PhysicsScene physics;
    private readonly Rigidbody container;
    private readonly List<Rigidbody> pieces = new(ChickenModels.BonelessCount);
    private readonly List<Renderer> renderers = new();
    private readonly MaterialPropertyBlock tint = new();
    private readonly Vector3 dimensions;
    private float nextRelease;
    private bool fried;
    private Color color = Color.white;

    internal BonelessBasket(ChickenModels models, Transform basket, bool fried)
    {
        this.models = models;
        this.basket = basket;
        this.fried = fried;
        var root = new GameObject("Boneless basket");
        scene = SceneManager.CreateScene($"Basket {root.GetInstanceID()}",
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        physics = scene.GetPhysicsScene();
        SceneManager.MoveGameObjectToScene(root, scene);
        root.transform.SetPositionAndRotation(ChickenModels.BasketCenter(basket), basket.rotation);
        container = root.AddComponent<Rigidbody>();
        container.isKinematic = true;
        Vector3 scale = basket.lossyScale;
        dimensions = new Vector3(.19f * Mathf.Abs(scale.x), .155f * Mathf.Abs(scale.y), .40f * Mathf.Abs(scale.z));
        const float thickness = .012f;
        Wall(Vector3.down * (dimensions.y + thickness) * .5f,
            new Vector3(dimensions.x + thickness * 2, thickness, dimensions.z + thickness * 2));
        foreach (int side in new[] { -1, 1 })
        {
            Wall(Vector3.right * (side * (dimensions.x + thickness) * .5f),
                new Vector3(thickness, dimensions.y, dimensions.z + thickness * 2));
            Wall(Vector3.forward * (side * (dimensions.z + thickness) * .5f),
                new Vector3(dimensions.x, dimensions.y, thickness));
        }
    }

    private void Wall(Vector3 center, Vector3 size)
    {
        var wall = container.gameObject.AddComponent<BoxCollider>();
        wall.center = center;
        wall.size = size;
        wall.contactOffset = .001f;
    }

    private void Release(int side)
    {
        var piece = new GameObject("Boneless piece");
        SceneManager.MoveGameObjectToScene(piece, scene);
        var offset = new Vector3(Random.Range(-.018f, .018f), .21f + Random.Range(0f, .025f),
            side * Random.Range(.044f, .064f));
        piece.transform.SetPositionAndRotation(container.position + container.rotation * offset, Random.rotation);
        var body = piece.AddComponent<Rigidbody>();
        body.mass = .045f;
        body.angularDamping = 2.5f;
        body.solverIterations = 10;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
        var display = new GameObject("Boneless model");
        display.transform.SetParent(piece.transform, false);
        display.transform.localScale = new Vector3(.072f, .056f, .083f) * Random.Range(.93f, 1.07f);
        AddModel(display.transform, pieces.Count);
        body.linearVelocity = container.rotation * new Vector3(Random.Range(-.09f, .09f), -.65f, Random.Range(-.15f, .15f));
        body.angularVelocity = Random.onUnitSphere * Random.Range(3f, 8f);
        pieces.Add(body);
    }

    private void AddModel(Transform display, int index)
    {
        string key = ChickenModels.BonelessPiece(!fried, index);
        var model = models.Spawn(display, key, color, false, out _);
        if (model == null) return;
        renderers.AddRange(model.GetComponentsInChildren<Renderer>());
        foreach (var filter in model.GetComponentsInChildren<MeshFilter>())
        {
            // Configure convex cooking before assigning a mesh to a dynamic body.
            var collider = new GameObject("Piece hull");
            collider.transform.SetParent(filter.transform, false);
            var hull = collider.AddComponent<MeshCollider>();
            hull.convex = true;
            hull.sharedMesh = filter.sharedMesh;
            hull.contactOffset = .001f;
        }
    }

    internal void Step(float dt)
    {
        if (!scene.isLoaded) return;
        var center = ChickenModels.BasketCenter(basket);
        if (container.position != center) container.MovePosition(center);
        nextRelease -= dt;
        if (pieces.Count < ChickenModels.BonelessCount && nextRelease <= 0)
        {
            Release(-1);
            if (pieces.Count < ChickenModels.BonelessCount) Release(1);
            nextRelease += .065f;
        }
        physics.Simulate(dt);
        foreach (var body in pieces)
        {
            if (body.IsSleeping()) continue;
            Vector3 local = Quaternion.Inverse(container.rotation) * (body.position - container.position);
            if (local.y >= -dimensions.y && Mathf.Abs(local.x) < dimensions.x * .5f &&
                Mathf.Abs(local.z) < dimensions.z * .5f) continue;
            // Return a piece knocked over the rim through the same central pour.
            body.position = container.position + container.rotation *
                new Vector3(0, .21f, Random.Range(-.05f, .05f));
            body.linearVelocity = Vector3.down * .5f;
            body.angularVelocity = Random.onUnitSphere * 3f;
        }
    }

    internal void UpdateAppearance(bool crust, Color nextColor)
    {
        if (crust != fried)
        {
            fried = crust;
            renderers.Clear();
            for (int i = 0; i < pieces.Count; i++)
            {
                Transform display = pieces[i].transform.GetChild(0);
                if (display.childCount > 0)
                {
                    var old = display.GetChild(0).gameObject;
                    old.SetActive(false);
                    Object.Destroy(old);
                }
                AddModel(display, i);
                pieces[i].WakeUp();
            }
        }
        if (color == nextColor) return;
        color = nextColor;
        tint.SetColor("_BaseColor", color);
        tint.SetColor("_Color", color);
        foreach (var renderer in renderers) renderer.SetPropertyBlock(tint);
    }

    internal void Dispose()
    {
        if (!scene.isLoaded) return;
        foreach (var piece in pieces)
            if (piece != null) piece.gameObject.SetActive(false);
        SceneManager.UnloadSceneAsync(scene);
    }
}
