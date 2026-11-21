using UnityEditor;
using UnityEngine;

#if UNITY_EDITOR
public class CreateMesh
{
    [MenuItem("Scripts/Create Mesh")]
    static void CreateAssignMesh()
    {
        // var vertices = new[]
        // {
        //     new Vector3(-0.5f, -0.5f, 0f),
        //     new Vector3(0.5f, -0.5f, 0f),
        //     new Vector3(0.5f, 0.5f, 0f),
        //     new Vector3(-0.5f, -0.5f, 0f),
        //     new Vector3(0.5f, 0.5f, 0f),
        //     new Vector3(-0.5f, 0.5f, 0f),
        //     new Vector3(0.5f, -0.5f, 0f),
        //     new Vector3(1.5f, -0.5f, 0f),
        //     new Vector3(1.5f, 0.5f, 0f),
        //     new Vector3(0.5f, -0.5f, 0f),
        //     new Vector3(1.5f, 0.5f, 0f),
        //     new Vector3(0.5f, 0.5f, 0f),
        //     new Vector3(0.5f, 1.5f, 0f),
        //     new Vector3(1.5f, 2.5f, 0f),
        //     new Vector3(0.5f, 2.5f, 0f),
        // };
        //
        // var triangles = new[]
        // {
        //     0, 1, 2,
        //     3, 4, 5,
        //     6, 7, 8,
        //     9, 10, 11,
        //     12, 13, 14,
        // };
        //
        // var tangents = new[]
        // {
        //     new Vector4(1f, 0f, 1f, 1f),
        //     new Vector4(1f, 0f, 1f, 0f),
        //     new Vector4(1f, 1f, 1f, 0f),
        //     new Vector4(0f, 1f, 1f, 1f),
        //     new Vector4(1f, 0f, 1f, 0f),
        //     new Vector4(0f, 0f, 1f, 1f),
        //     new Vector4(1f, 1f, 1f, 0f),
        //     new Vector4(1f, 1f, 1f, 0f),
        //     new Vector4(1f, 1f, 1f, 0f),
        //     new Vector4(1f, 1f, 1f, 0f),
        //     new Vector4(1f, 1f, 1f, 0f),
        //     new Vector4(1f, 1f, 1f, 0f),
        //     new Vector4(0f, 1f, 0f, 1f),
        //     new Vector4(0f, 0f, 1f, 1f),
        //     new Vector4(1f, 0f, 0f, 1f),
        // };
        //
        // var mesh = new Mesh
        // {
        //     vertices = vertices,
        //     tangents = tangents,
        //     triangles = triangles,
        // };

        var mesh = CreateRectangleMesh(new Rect(0, 0, 2, 2), 0.25f, 0);
        mesh.RecalculateBounds();
        mesh.Optimize();

        Selection.activeGameObject.GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    private static Mesh CreateRectangleMesh(Rect rect, float edgeWidth, float zPos) {
        var size = rect.size;
        var xMin = -size.x * 0.5f;
        var xMax = size.x * 0.5f;
        var yMin = -size.y * 0.5f;
        var yMax = size.y * 0.5f;

        Vector3[] vertices = new[]
        {
            new Vector3(xMin, yMin, zPos),
            new Vector3(xMin, yMax, zPos),
            new Vector3(xMax, yMax, zPos),
            new Vector3(xMax, yMin, zPos),
            new Vector3(xMin + edgeWidth, yMin + edgeWidth, zPos),
            new Vector3(xMin + edgeWidth, yMax - edgeWidth, zPos),
            new Vector3(xMax - edgeWidth, yMax - edgeWidth, zPos),
            new Vector3(xMax - edgeWidth, yMin + edgeWidth, zPos),
        };

        int[] triangles;
        if (size.x <= 2f * edgeWidth || size.y <= 2f * edgeWidth) {
            triangles = new[] { 0, 1, 2, 0, 2, 3 };
        } else {
            triangles = new[]
            {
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
            };
        }

        Vector4[] tangents = new[]
        {
            new Vector4(0f, 1f, 1f, 1f),
            new Vector4(0f, 0f, 1f, 1f),
            new Vector4(1f, 0f, 1f, 1f),
            new Vector4(0f, 0f, 1f, 1f),
            new Vector4(1f, 1f, 1f, 0f),
            new Vector4(1f, 1f, 1f, 0f),
            new Vector4(1f, 1f, 1f, 0f),
            new Vector4(1f, 1f, 1f, 0f),
        };

        Vector3[] normals = new[]
        {
            new Vector3(-1f, -1f, 0f).normalized,
            new Vector3(-1f, 1f, 0f).normalized,
            new Vector3(1f, 1f, 0f).normalized,
            new Vector3(1f, -1f, 0f).normalized,
            Vector3.zero,
            Vector3.zero,
            Vector3.zero,
            Vector3.zero,
        };

        var mesh = new Mesh {
            vertices = vertices,
            triangles = triangles,
            tangents = tangents,
            normals = normals,
        };
        mesh.RecalculateBounds();
        mesh.Optimize();
        return mesh;
    }

}
#endif
