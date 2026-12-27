using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

internal sealed class ChickenPrepPhysics
{
    private readonly Scene scene;
    private readonly PhysicsScene physics;
    private readonly GameObject setup;
    private readonly List<Rigidbody> pieces = new();
    private readonly List<Renderer> displays = new();
    private readonly Vector3 focus, right;
    private readonly bool mixing, packing;
    private readonly ChickenModels models;
    private readonly string model;
    private readonly Color color;
    private readonly Color coating;
    private readonly MaterialPropertyBlock coatingTint = new();
    private Vector2 motion;
    private float stirSpeed;
    private float progress;

    internal ChickenPrepPhysics(ChickenModels models, PrepMinigame.Mode mode, Vector3 focus, Vector3 right,
        string model, Color color, Color coating)
    {
        this.models = models;
        this.focus = focus;
        this.right = right;
        this.model = model;
        this.color = color;
        this.coating = coating;
        mixing = mode == PrepMinigame.Mode.Circle;
        packing = mode is PrepMinigame.Mode.PackBag or PrepMinigame.Mode.PackBox;
        setup = new GameObject("Preparation physics");
        scene = SceneManager.CreateScene($"Chicken preparation {setup.GetInstanceID()}",
            new CreateSceneParameters(LocalPhysicsMode.Physics3D));
        physics = scene.GetPhysicsScene();
        SceneManager.MoveGameObjectToScene(setup, scene);
        BuildContainer();
        if (mixing) Pour();
        else Spawn(model, focus + Vector3.up * .19f, new Vector3(.19f, .105f, .22f), Vector3.zero);
    }

    private void BuildContainer()
    {
        float radius = mixing ? .20f : packing ? .135f : .16f;
        AddBoundary(focus - Vector3.up * .032f, new Vector3(2 * radius, .025f, 2 * radius), Quaternion.identity);
        for (int i = 0; i < 12; i++)
        {
            var rotation = Quaternion.Euler(mixing ? -17 : 0, i * 30, 0);
            var outward = Quaternion.Euler(0, i * 30, 0) * Vector3.forward;
            float height = mixing ? .26f : .16f;
            AddBoundary(focus + outward * radius + Vector3.up * (height * .5f - .035f),
                new Vector3(radius * .62f, height, .022f), rotation);
        }
    }

    private void AddBoundary(Vector3 position, Vector3 size, Quaternion rotation)
    {
        var wall = new GameObject("Container collider");
        wall.transform.SetParent(setup.transform, false);
        wall.transform.SetPositionAndRotation(position, rotation);
        wall.AddComponent<BoxCollider>().size = size;
    }

    private void Pour()
    {
        int count = ChickenModels.Cuts.Length;
        for (int i = 0; i < count; i++)
        {
            float angle = i * Mathf.PI * .5f + (i / 4) * .45f;
            const float radius = .112f;
            Vector2 scatter = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius + Random.insideUnitCircle * .006f;
            var offset = new Vector3(scatter.x, .12f + (i / 4) * .14f, scatter.y);
            string cut = (model == "Raw pieces" ? "Raw_" : "Fried_") + ChickenModels.Cuts[i];
            var size = new Vector3(.067f, .043f, .082f) * ChickenModels.PieceScale;
            var velocity = new Vector3(scatter.y, -.35f, -scatter.x) + right * -.15f;
            Spawn(cut, focus + offset, size, velocity);
        }
    }

    private void Spawn(string key, Vector3 position, Vector3 size, Vector3 velocity)
    {
        var piece = new GameObject("Chicken piece");
        piece.transform.SetParent(setup.transform, false);
        piece.transform.SetPositionAndRotation(position, mixing ? Random.rotation : Quaternion.identity);
        var shape = piece.AddComponent<BoxCollider>();
        shape.size = size * .92f;
        var body = piece.AddComponent<Rigidbody>();
        body.mass = .09f;
        body.linearDamping = mixing ? 1.8f : 1.4f;
        body.angularDamping = 2f;
        body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
        body.linearVelocity = velocity;
        if (mixing) body.angularVelocity = Random.onUnitSphere * 5f;
        var display = new GameObject("Model dimensions");
        display.transform.SetParent(piece.transform, false);
        display.transform.localScale = size;
        var mesh = models.Spawn(display.transform, key, color, false, out var modelSize);
        if (mesh != null)
        {
            shape.size = modelSize * .92f;
            displays.AddRange(mesh.GetComponentsInChildren<Renderer>());
        }
        pieces.Add(body);
    }

    internal void SetInput(Vector2 nextMotion, float turnRadians, float progress, float dt)
    {
        motion = nextMotion;
        if (mixing && dt > 0)
        {
            float speed = Mathf.Clamp(turnRadians / dt, -11f, 11f);
            stirSpeed = Mathf.Lerp(stirSpeed, speed, 1f - Mathf.Exp(-12f * dt));
        }
        if (this.progress == progress) return;
        this.progress = progress;
        if (!packing && progress > 0)
        {
            foreach (var mesh in displays)
            {
                mesh.GetPropertyBlock(coatingTint);
                coatingTint.SetColor("_BaseColor", Color.Lerp(color, coating, progress));
                if (progress > .5f) coatingTint.SetTexture("_BaseMap", Texture2D.whiteTexture);
                mesh.SetPropertyBlock(coatingTint);
            }
        }
    }

    private void Stir(float forceMultiplier)
    {
        if (forceMultiplier <= 0f || Mathf.Abs(stirSpeed) < .04f) return;
        Vector3 screenUp = Vector3.Cross(right, Vector3.up);
        Vector3 tool = right * motion.x + screenUp * motion.y;
        float strength = Mathf.Clamp01(Mathf.Abs(stirSpeed) / 5f);
        foreach (var piece in pieces)
        {
            Vector3 radial = piece.worldCenterOfMass - focus;
            float height = radial.y;
            if (height > .21f) continue;
            radial.y = 0;
            float proximity = Mathf.Clamp01(1f - (radial - tool).sqrMagnitude / .0324f);
            // Drive the whole pile around the bowl, rolling the lower layer up near the hand.
            Vector3 tangent = Vector3.Cross(radial, Vector3.up);
            Vector3 flow = tangent * (stirSpeed * (.65f + .4f * proximity));
            flow += Vector3.Cross(tool, Vector3.up) * (stirSpeed * .32f * proximity);
            flow -= radial * (strength * Mathf.Lerp(.4f, 2.8f, Mathf.InverseLerp(.09f, .18f, radial.magnitude)));
            Vector3 velocity = piece.linearVelocity;
            velocity.y = 0;
            Vector3 drag = Vector3.ClampMagnitude((flow - velocity) * 16f, 22f);
            float lift = 14f * strength * proximity * Mathf.Clamp01((.14f - height) / .09f);
            piece.AddForce((drag + Vector3.up * lift) * forceMultiplier, ForceMode.Acceleration);
            Vector3 roll = Vector3.Cross(Vector3.up, flow) * (8f + 6f * proximity);
            piece.AddTorque((roll - piece.angularVelocity) * (7f * forceMultiplier), ForceMode.Acceleration);
        }
    }

    internal void Step(float dt, float mixingForceMultiplier)
    {
        if (!scene.isLoaded) return;
        if (mixing)
        {
            Stir(mixingForceMultiplier);
        }
        else if (!packing || progress < .49f)
        {
            var piece = pieces[0];
            var target = focus + right * motion.x + Vector3.up * (packing ? .20f - progress * .30f : .10f + motion.y);
            piece.AddForce(Vector3.ClampMagnitude((target - piece.position) * 145f - piece.linearVelocity * 18f,
                35f) - Physics.gravity, ForceMode.Acceleration);
            piece.AddTorque(Vector3.Cross(piece.transform.up, Vector3.up) * 7f, ForceMode.Acceleration);
        }
        physics.Simulate(dt);
    }

    internal void Dispose()
    {
        if (setup != null) setup.SetActive(false);
        if (scene.isLoaded) SceneManager.UnloadSceneAsync(scene);
    }
}
