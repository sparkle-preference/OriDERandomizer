#nullable enable

using System;
using System.Collections.Generic;
using Game;
using UnityEngine;
using static RandomizerBox;

public class RandomizerBoxPrefab : MonoBehaviour {
    private void OnDestroy() {
        if (meshFilter.sharedMesh != null) {
            Destroy(meshFilter.sharedMesh);
        }

        if (meshCollider != null) {
            Destroy(meshCollider.sharedMesh);
        }
    }

    public static RandomizerBoxPrefab Create(RandomizerBox box) {
        var go = Instantiate(PrefabInstance.gameObject);
        go.transform.SetParent(BoxParent, false);
        var rb = go.GetComponent<RandomizerBoxPrefab>();
        rb.Init(box);
        rb.UpdateActive();
        return rb;
    }

    public void UpdateActive() {
        gameObject.SetActive(!Box.IsOff && RandomizerBoxes.Enabled);
    }

    // everything the box owns hangs off this transform, so moving or turning it moves them all; a turn keeps the pivot still
    public void Place() {
        var lines = RandomizerBoxes.ShowingLines;
        var turn = Quaternion.Euler(0f, 0f, lines ? 0f : RandomizerBoxes.Rotation(Box.BoxNumber) / 100f);
        transform.rotation = turn;
        transform.position = (lines ? Box.Rect : Box.CurrentRect).center + Box.Pivot - (Vector2)(turn * Box.Pivot);
    }

    private void Init(RandomizerBox box) {
        Box = box;
        var rect = box.Rect;
        box.Pivot = Vector2.zero;

        var fillColor = (Color)box.Color;
        var edgeColor = fillColor;
        edgeColor.a = Math.Min(edgeColor.a + 0.45f, 1f);

        Mesh? rendererMesh = null;
        Mesh? colliderMesh = null;
        var points = RandomizerBoxGeometry.Loops(box);
        if (points != null) {
            CreateMeshes(box.ShapeType, points, rect.center, box.ParallaxDepth, out rendererMesh, out colliderMesh, out var simplifiedShape);
            if (simplifiedShape != null) {
                box.SimplifiedShape = simplifiedShape;
            }
        }

        Place();

        if (box.Invisible) {
            renderer.enabled = false;
            if (rendererMesh != null) {
                Destroy(rendererMesh);
            }
        } else {
            meshFilter.sharedMesh = rendererMesh ?? CreateRectangleMesh(box.ParallaxDepth);
            renderer.sharedMaterial = GetMaterial(box.Unlit, box.RenderDepth);
            UberShaderRenderQueue.SetRenderQueueExplicit(gameObject, box.RenderDepth);

            var propertyBlock = new MaterialPropertyBlock();
            propertyBlock.SetColor(OuterColor, edgeColor);
            propertyBlock.SetColor(InnerColor, fillColor);
            renderer.SetPropertyBlock(propertyBlock);
        }

        if (colliderMesh == null) {
            var collider = gameObject.AddComponent<BoxCollider>();
            collider.isTrigger = !box.Solid;
            collider.size = new Vector3(rect.width, rect.height, ColliderDepth);
        } else if (box.Solid || box.Convex) {
            meshCollider = gameObject.AddComponent<MeshCollider>();
            meshCollider.convex = box.Convex;
            meshCollider.sharedMesh = colliderMesh;
            meshCollider.isTrigger = !box.Solid;
        } else {
            Destroy(colliderMesh);
        }

        if (box.DamageAmount > 0f) {
            GameObject ddGo;
            if (box.ExtendedHitboxes) {
                gameObject.layer = RandomizerLayers.RandomizerSolidDamage;
                ddGo = gameObject;
            } else {
                ddGo = new GameObject("Damage Dealer") {
                    layer = RandomizerLayers.KillEverything,
                };
                ddGo.transform.SetParent(transform, false);

                if (colliderMesh == null) {
                    var ddCollider = ddGo.AddComponent<BoxCollider>();
                    ddCollider.isTrigger = !box.Solid;
                    ddCollider.size = new Vector3(rect.width, rect.height, ColliderDepth);
                } else {
                    var ddCollider = ddGo.AddComponent<MeshCollider>();
                    ddCollider.convex = box.Convex;
                    ddCollider.sharedMesh = colliderMesh;
                    ddCollider.isTrigger = !box.Solid;
                }
            }

            var dd = ddGo.AddComponent<DamageDealer>();
            dd.Damage = box.DamageAmount;
            dd.DamageType = box.DamageType;
            dd.PlayerOnly = box.DamageTarget == BoxDamageTarget.Player;
            dd.UseExtendedHitboxes = box.ExtendedHitboxes;
        }

        if (box.Unsafe) {
            var zoneGo = new GameObject("Unsafe Zone");
            var zoneTf = zoneGo.transform;
            zoneTf.SetParent(transform, false);
            zoneTf.localScale = rect.size;

            zoneGo.AddComponent<NoSoulFlameZone>();
        }
    }

    private void CreateMeshes(BoxShapeType shapeType, List<List<Vector2>> points, Vector2 offset, float z,
        out Mesh? visualMesh, out Mesh? colliderMesh, out List<object>? simplifiedShape) {

        if (points.Count == 0) {
            visualMesh = new Mesh();
            colliderMesh = new Mesh();
            simplifiedShape = null;
            return;
        }

        var shape = RandomizerBoxGeometry.Compute(shapeType, points, offset);
        if (shape == null) {
            visualMesh = colliderMesh = null;
            simplifiedShape = null;
            return;
        }

        Box.Pivot = RandomizerBoxGeometry.Centroid(shape.Outline);

        visualMesh = CreateVisualMesh(shape, z);
        colliderMesh = CreateColliderMesh(shape);
        simplifiedShape = RandomizerBoxGeometry.ToRawShape(shapeType, shape, offset);
    }

    private Mesh CreateVisualMesh(RandomizerBoxGeometry.Shape shape, float z) {
        RandomizerBoxGeometry.VisualVertices(shape, z, out var vertices, out var triangles, out var tangents);

        var mesh = new Mesh {
            name = "Box Mesh",
            vertices = vertices,
            triangles = triangles,
            tangents = tangents,
        };
        mesh.RecalculateBounds();
        mesh.Optimize();
        return mesh;
    }

    private Mesh CreateColliderMesh(RandomizerBoxGeometry.Shape shape) {
        RandomizerBoxGeometry.ColliderVertices(shape, out var vertices, out var tris);

        var mesh = new Mesh {
            name = "Box Collider Mesh",
            vertices = vertices.ToArray(),
            triangles = tris.ToArray(),
        };
        mesh.RecalculateBounds();
        mesh.Optimize();
        return mesh;
    }

    private void OnTriggerStay(Collider other) {
        if (other.GetComponent<SeinCharacter>() == null) {
            return;
        }

        if (!Characters.Sein || Characters.Sein.IsSuspended) {
            return;
        }

        if (Box.BoxNumber < 0) {
            return;
        }

        RandomizerBoxes.MarkActive(Box.BoxNumber);
    }

    private void OnCollisionStay(Collision other) {
        OnTriggerStay(other.collider);
    }

    private Mesh CreateRectangleMesh(float zPos) {
        var size = Box.Rect.size;
        var xMin = -size.x * 0.5f;
        var xMax = size.x * 0.5f;
        var yMin = -size.y * 0.5f;
        var yMax = size.y * 0.5f;

        Vector3[] vertices = [
            new(xMin, yMin, zPos),
            new(xMin, yMax, zPos),
            new(xMax, yMax, zPos),
            new(xMax, yMin, zPos),
            new(xMin + EdgeWidth, yMin + EdgeWidth, zPos),
            new(xMin + EdgeWidth, yMax - EdgeWidth, zPos),
            new(xMax - EdgeWidth, yMax - EdgeWidth, zPos),
            new(xMax - EdgeWidth, yMin + EdgeWidth, zPos),
        ];

        int[] triangles;
        if (size.x <= 2f * EdgeWidth || size.y <= 2f * EdgeWidth) {
            triangles = [0, 1, 2, 0, 2, 3];
        } else {
            triangles = [
                0, 1, 5,
                0, 5, 4,
                1, 2, 6,
                1, 6, 5,
                2, 3, 7,
                2, 7, 6,
                3, 0, 4,
                3, 4, 7,
                4, 5, 6,
                4, 6, 7,
            ];
        }

        Vector4[] edgeValues = [
            new(0f, 1f, 1f, 1f),
            new(0f, 0f, 1f, 1f),
            new(1f, 0f, 1f, 1f),
            new(0f, 0f, 1f, 1f),
            new(1f, 1f, 1f, 0f),
            new(1f, 1f, 1f, 0f),
            new(1f, 1f, 1f, 0f),
            new(1f, 1f, 1f, 0f),
        ];

        var mesh = new Mesh {
            vertices = vertices,
            triangles = triangles,
            tangents = edgeValues,
        };
        mesh.RecalculateBounds();
        mesh.Optimize();
        return mesh;
    }

    private static RandomizerBoxPrefab CreatePrefab() {
        var go = new GameObject("RandomizerBoxPrefab") {
            layer = RandomizerLayers.Solids,
        };
        DontDestroyOnLoad(go);

        go.SetActive(false);
        go.transform.SetParent(BoxParent, false);

        var rb = go.AddComponent<RandomizerBoxPrefab>();
        rb.meshFilter = go.AddComponent<MeshFilter>();
        rb.renderer = go.AddComponent<MeshRenderer>();

        return rb;
    }

    public static Material GetMaterial(bool unlit, float renderDepth) {
        if (MaterialCache.TryGetValue((unlit, renderDepth), out var material)) {
            return material;
        }

        material = Instantiate(unlit ? UnlitMaterial : LitMaterial);
        MaterialCache[(unlit, renderDepth)] = material;
        return material;
    }

    public const float EdgeWidth = 0.25f;

    public const float ColliderDepth = 100f;

    private static readonly int OuterColor = Shader.PropertyToID("_OuterColor");

    private static readonly int InnerColor = Shader.PropertyToID("_InnerColor");

    private static Transform BoxParent => field ??= new GameObject("RandomizerBoxes").transform;

    private static RandomizerBoxPrefab PrefabInstance => field ??= CreatePrefab();

    private static readonly Dictionary<(bool, float), Material> MaterialCache = new();

    private static AssetBundle AssetBundle => field ??= AssetBundle.LoadFromMemory(RandomizerResources.ReadResource("box.assetbundle"));

    private static Material LitMaterial => field ??= AssetBundle.LoadAsset<Material>("assets/box-lit.mat");

    private static Material UnlitMaterial => field ??= AssetBundle.LoadAsset<Material>("assets/box-unlit.mat");

    public RandomizerBox Box = null!;

    public MeshFilter meshFilter = null!;

    public MeshRenderer renderer = null!;

    public MeshCollider? meshCollider;
}
