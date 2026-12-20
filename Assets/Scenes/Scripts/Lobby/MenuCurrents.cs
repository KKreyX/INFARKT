using UnityEngine;
using UnityEngine.UI;

public sealed class MenuCurrents : MaskableGraphic
{
    private struct Drift
    {
        public float x, y, speed, size, phase;
    }

    private readonly Drift[] lights = new Drift[42];
    private readonly Drift[] specks = new Drift[285];
    private float elapsed;

    protected override void Awake()
    {
        base.Awake();
        raycastTarget = false;
        var random = new System.Random(713);
        float Sample() => (float)random.NextDouble();
        for (int i = 0; i < lights.Length; i++)
            lights[i] = new Drift
            {
                x = .27f + Sample() * .78f, y = .37f + Sample() * .53f,
                size = .003f + Sample() * .029f, speed = .12f + Sample() * .18f,
                phase = Sample() * 6.28f
            };
        for (int i = 0; i < specks.Length; i++)
            specks[i] = new Drift
            {
                x = Sample(), y = Sample(), size = .7f + Sample() * 1.65f,
                speed = .004f + Sample() * .013f, phase = Sample() * 6.28f
            };
    }

    private void Update()
    {
        elapsed = Time.unscaledTime;
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        mesh.Clear();
        var area = rectTransform.rect;
        foreach (var ray in lights)
        {
            float angle = elapsed * ray.speed + ray.phase;
            float x = area.xMin + area.width * (ray.x + .021f * Mathf.Sin(angle));
            float width = ray.size * area.width;
            float end = area.yMax - area.height * ray.y;
            float offset = area.height * ray.y * (.65f + .035f * Mathf.Sin(angle * .8f));
            var top = new Color(.44f, .9f, .94f, .052f + .03f * Mathf.Sin(angle * 1.3f));
            int first = mesh.currentVertCount;
            for (int n = -1; n <= 1; n++)
            {
                mesh.AddVert(new Vector3(x + n * width, area.yMax), n == 0 ? top : Color.clear, Vector2.zero);
                mesh.AddVert(new Vector3(x - offset + n * width * 2, end), Color.clear, Vector2.zero);
            }
            mesh.AddTriangle(first, first+2, first+1);
            mesh.AddTriangle(first+1, first+2, first+3);
            mesh.AddTriangle(first+2, first+4, first+3);
            mesh.AddTriangle(first+3, first+4, first+5);
        }

        foreach (var p in specks)
        {
            float phase = p.phase + elapsed * (.38f + p.speed * 13);
            float y = Mathf.Repeat(p.y + elapsed * p.speed, 1);
            float x = p.x + .011f * Mathf.Sin(phase);
            float fade = Mathf.Clamp01(Mathf.Min(y, 1-y) * 13);
            var center = new Vector3(area.xMin + area.width*x, area.yMin + area.height*y);
            float radius = area.height / 1080f * p.size;
            int first = mesh.currentVertCount;
            mesh.AddVert(center, new Color(.92f, 1, 1, fade * (.63f + .31f * Mathf.Sin(phase))), Vector2.zero);
            mesh.AddVert(center + Vector3.left * radius, Color.clear, Vector2.zero);
            mesh.AddVert(center + Vector3.up * radius, Color.clear, Vector2.zero);
            mesh.AddVert(center + Vector3.right * radius, Color.clear, Vector2.zero);
            mesh.AddVert(center + Vector3.down * radius, Color.clear, Vector2.zero);
            for (int i = 0; i < 4; i++)
                mesh.AddTriangle(first, first+1+i, first+1+(i+1)%4);
        }
    }
}