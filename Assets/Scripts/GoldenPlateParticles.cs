using UnityEngine;

[System.Serializable]
public sealed class GoldenPlateParticles
{
    [SerializeField] private Sprite[] sprites;
    [SerializeField, Min(0.01f)] private float duration = 0.7f;
    [SerializeField, Min(0f)] private float size = 1f;

    private struct Spark
    {
        public SpriteRenderer view;
        public float angle, delay, travel, spin, scale;
    }

    private Spark[] sparks;
    private Transform root;
    private float radius, lifetime;
    private double started;

    public void Play(SpriteRenderer plate, float visibleSeconds = float.PositiveInfinity)
    {
        if (sprites == null || sprites.Length == 0)
            return;

        if (root == null)
        {
            root = new GameObject("Golden plate particles").transform;
            root.SetParent(plate.transform, false);
            sparks = new Spark[sprites.Length];
            for (int i = 0; i < sprites.Length; i++)
            {
                if (!sprites[i])
                    continue;
                var view = new GameObject(sprites[i].name).AddComponent<SpriteRenderer>();
                view.transform.SetParent(root, false);
                view.sprite = sprites[i];
                view.sharedMaterial = plate.sharedMaterial;
                view.sortingLayerID = plate.sortingLayerID;
                view.sortingOrder = plate.sortingOrder + 5;
                sparks[i].view = view;
            }
        }

        root.localPosition = plate.sprite.bounds.center;
        radius = plate.sprite.bounds.extents.x;
        lifetime = Mathf.Min(duration, visibleSeconds);
        started = Time.timeAsDouble;
        float offset = Random.value * 2f * Mathf.PI;
        for (int i = 0; i < sparks.Length; i++)
        {
            ref Spark spark = ref sparks[i];
            if (!spark.view)
                continue;

            spark.angle = offset + (i + Random.Range(-0.22f, 0.22f)) * 2f * Mathf.PI / sparks.Length;
            spark.delay = Random.Range(0f, 0.18f);
            spark.travel = Random.Range(0.22f, 0.48f);
            spark.spin = Random.Range(-65f, 65f);
            Vector3 bounds = spark.view.sprite.bounds.size;
            float extent = Mathf.Max(bounds.x, bounds.y);
            float length = Mathf.Clamp(extent, radius * 0.11f, radius * 0.31f);
            spark.scale = size * length / extent * Random.Range(0.85f, 1.15f);
        }
        root.gameObject.SetActive(true);
    }

    public void Tick()
    {
        if (!root || !root.gameObject.activeSelf)
            return;
        float progress = (float)(Time.timeAsDouble - started) / lifetime;
        if (progress >= 1f)
        {
            Stop();
            return;
        }

        foreach (var spark in sparks)
        {
            if (!spark.view)
                continue;
            float t = Mathf.Clamp01((progress - spark.delay) / (1f - spark.delay));
            float burst = t * (2f - t);
            float distance = radius * (0.98f + spark.travel * burst);
            Vector3 direction = new Vector3(Mathf.Cos(spark.angle), Mathf.Sin(spark.angle), 0f);
            Vector3 position = direction * distance + Vector3.down * (radius * 0.14f * t * t);
            float fade = 1f - Mathf.SmoothStep(0f, 1f, (t - 0.55f) / 0.45f);
            float scale = spark.scale * Mathf.SmoothStep(0f, 1f, t / 0.22f) * fade;
            var tr = spark.view.transform;
            tr.localRotation = Quaternion.Euler(0f, 0f, spark.spin * (t - 0.3f));
            tr.localScale = Vector3.one * scale;
            tr.localPosition = position - tr.localRotation * (spark.view.sprite.bounds.center * scale);
            spark.view.color = new Color(1f, 1f, 1f, fade);
        }
    }

    public void Stop()
    {
        if (root)
            root.gameObject.SetActive(false);
    }
}
