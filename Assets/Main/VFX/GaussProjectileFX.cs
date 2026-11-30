using UnityEngine;

// Визуальный эффект выстрела Некронов (Гаусс-заряд):
// 1) Вспышка на стволе (спрайт muzzle flash)
// 2) Летящий в сторону цели спрайт заряда + светящийся шлейф (TrailRenderer)
// 3) Вспышка попадания на цели (спрайт impact burst)
public class GaussProjectileFX : MonoBehaviour
{
    private static readonly Color DefaultNecronGreen = new Color(0.22f, 1f, 0.45f, 1f);

    private static Material boltMaterial;
    private static Material flashMaterial;
    private static Material trailMaterial;
    private static Mesh crossedBoltMesh;
    private static Mesh quadMesh;

    private Vector3 startPos;
    private Vector3 targetPos;
    private Vector3 direction;
    private float speed;
    private float totalDistance;
    private float traveled;
    private Color tint;
    private bool impacted;

    // ---------- публичный вход ----------

    public static void SpawnShot(
        Vector3 origin,
        Vector3 target,
        Color? color = null,
        float speed = 55f,
        float boltLength = 1.9f,
        float boltWidth = 0.46f)
    {
        Color c = color ?? DefaultNecronGreen;
        Vector3 delta = target - origin;
        float dist = delta.magnitude;
        if (dist < 0.05f)
        {
            SpawnFlash(target, c, 0.85f, 0.14f);
            return;
        }

        Vector3 dir = delta / dist;

        // 1) Вспышка на дуле оружия
        SpawnFlash(origin, c, 0.68f, 0.09f);

        // 2) Летящий спрайт заряда
        GameObject go = new GameObject("GaussProjectile");
        go.transform.position = origin;
        go.transform.rotation = Quaternion.LookRotation(dir, Vector3.up);
        go.transform.localScale = new Vector3(boltWidth, boltWidth, boltLength);

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = GetCrossedBoltMesh();

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = GetBoltMaterial();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        MaterialPropertyBlock mpb = new MaterialPropertyBlock();
        mpb.SetColor("_Color", c);
        mpb.SetColor("_BaseColor", c);
        mr.SetPropertyBlock(mpb);

        // Светящийся шлейф позади снаряда
        TrailRenderer trail = go.AddComponent<TrailRenderer>();
        trail.time = 0.09f;
        trail.startWidth = boltWidth * 0.42f;
        trail.endWidth = 0.02f;
        trail.minVertexDistance = 0.15f;
        trail.material = GetTrailMaterial();
        trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        trail.receiveShadows = false;
        Gradient grad = new Gradient();
        grad.SetKeys(
            new[]
            {
                new GradientColorKey(Color.Lerp(c, Color.white, 0.35f), 0f),
                new GradientColorKey(c, 0.45f),
                new GradientColorKey(c * 0.4f, 1f),
            },
            new[]
            {
                new GradientAlphaKey(0.95f, 0f),
                new GradientAlphaKey(0.55f, 0.5f),
                new GradientAlphaKey(0f, 1f),
            });
        trail.colorGradient = grad;

        GaussProjectileFX fx = go.AddComponent<GaussProjectileFX>();
        fx.startPos = origin;
        fx.targetPos = target;
        fx.direction = dir;
        fx.speed = Mathf.Max(8f, speed);
        fx.totalDistance = dist;
        fx.tint = c;
    }

    private void Update()
    {
        if (impacted)
        {
            return;
        }

        float step = speed * Time.deltaTime;
        traveled += step;

        if (traveled >= totalDistance)
        {
            transform.position = targetPos;
            impacted = true;

            // Прячем меш снаряда, даём шлейфу мягко раствориться
            MeshRenderer mr = GetComponent<MeshRenderer>();
            if (mr != null) mr.enabled = false;

            // 3) Вспышка попадания на цели
            SpawnFlash(targetPos, tint, 1.15f, 0.16f);
            Destroy(gameObject, 0.12f);
            return;
        }

        transform.position = startPos + direction * traveled;
    }

    // ---------- вспышка (muzzle / impact) ----------

    private static void SpawnFlash(Vector3 position, Color color, float maxScale, float duration)
    {
        GameObject go = new GameObject("GaussFlash");
        go.transform.position = position;

        MeshFilter mf = go.AddComponent<MeshFilter>();
        mf.sharedMesh = GetQuadMesh();

        MeshRenderer mr = go.AddComponent<MeshRenderer>();
        mr.sharedMaterial = GetFlashMaterial();
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        mr.receiveShadows = false;

        FlashPop pop = go.AddComponent<FlashPop>();
        pop.Init(mr, color, maxScale, duration);
    }

    private class FlashPop : MonoBehaviour
    {
        private MeshRenderer rend;
        private MaterialPropertyBlock mpb;
        private Color baseColor;
        private float maxScale;
        private float duration;
        private float age;
        private float spinAngle;

        public void Init(MeshRenderer renderer, Color color, float scale, float life)
        {
            rend = renderer;
            mpb = new MaterialPropertyBlock();
            baseColor = color;
            maxScale = scale;
            duration = Mathf.Max(0.03f, life);
            spinAngle = Random.Range(0f, 360f);
            UpdateVisual(0f);
        }

        private void Update()
        {
            age += Time.deltaTime;
            float t = age / duration;
            if (t >= 1f)
            {
                Destroy(gameObject);
                return;
            }

            UpdateVisual(t);
        }

        private void UpdateVisual(float t)
        {
            Camera cam = Camera.main;
            if (cam != null)
            {
                transform.rotation = cam.transform.rotation * Quaternion.Euler(0f, 0f, spinAngle);
            }

            float s = Mathf.Lerp(maxScale * 0.45f, maxScale, Mathf.Sqrt(t));
            transform.localScale = Vector3.one * s;

            Color c = baseColor;
            c.a = (1f - t) * (1f - t);
            mpb.SetColor("_Color", c);
            mpb.SetColor("_BaseColor", c);
            rend.SetPropertyBlock(mpb);
        }
    }

    // ---------- материалы и меши (кэшируются один раз, безопасно для URP) ----------

    private static Material GetBoltMaterial()
    {
        if (boltMaterial == null)
        {
            boltMaterial = CreateSpriteGlowMaterial(Resources.Load<Texture2D>("GaussVFX/gauss_bolt"));
        }

        return boltMaterial;
    }

    private static Material GetFlashMaterial()
    {
        if (flashMaterial == null)
        {
            flashMaterial = CreateSpriteGlowMaterial(Resources.Load<Texture2D>("GaussVFX/gauss_flash"));
        }

        return flashMaterial;
    }

    private static Material GetTrailMaterial()
    {
        if (trailMaterial == null)
        {
            Shader s = Shader.Find("Sprites/Default")
                    ?? Shader.Find("Universal Render Pipeline/Unlit")
                    ?? Shader.Find("Unlit/Color");
            trailMaterial = new Material(s);
        }

        return trailMaterial;
    }

    private static Material CreateSpriteGlowMaterial(Texture2D tex)
    {
        Shader shader = Shader.Find("Sprites/Default")
                     ?? Shader.Find("Universal Render Pipeline/Particles/Unlit")
                     ?? Shader.Find("Universal Render Pipeline/Unlit");

        Material mat = new Material(shader);
        if (tex != null)
        {
            mat.mainTexture = tex;
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
        }

        return mat;
    }

    // Два скрещённых прямоугольника вдоль оси +Z — снаряд отлично виден под любым углом RTS-камеры.
    // UV: u=0 хвост (-Z), u=1 яркий нос (+Z) — совпадает с gauss_bolt.png.
    private static Mesh GetCrossedBoltMesh()
    {
        if (crossedBoltMesh != null) return crossedBoltMesh;

        crossedBoltMesh = new Mesh { name = "GaussCrossedBolt" };
        crossedBoltMesh.vertices = new[]
        {
            // Горизонтальная плоскость (видна сверху)
            new Vector3(-0.5f, 0f, -0.7f),
            new Vector3( 0.5f, 0f, -0.7f),
            new Vector3( 0.5f, 0f,  0.3f),
            new Vector3(-0.5f, 0f,  0.3f),
            // Вертикальная плоскость (видна сбоку)
            new Vector3(0f, -0.5f, -0.7f),
            new Vector3(0f,  0.5f, -0.7f),
            new Vector3(0f,  0.5f,  0.3f),
            new Vector3(0f, -0.5f,  0.3f),
        };
        crossedBoltMesh.uv = new[]
        {
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f),
            new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f),
        };
        // Двусторонние треугольники, чтобы не отсекались Backface Culling
        crossedBoltMesh.triangles = new[]
        {
            0, 1, 2,  0, 2, 3,
            0, 2, 1,  0, 3, 2,
            4, 5, 6,  4, 6, 7,
            4, 6, 5,  4, 7, 6,
        };
        crossedBoltMesh.RecalculateBounds();
        return crossedBoltMesh;
    }

    private static Mesh GetQuadMesh()
    {
        if (quadMesh != null) return quadMesh;

        quadMesh = new Mesh { name = "GaussFlashQuad" };
        quadMesh.vertices = new[]
        {
            new Vector3(-0.5f, -0.5f, 0f),
            new Vector3( 0.5f, -0.5f, 0f),
            new Vector3( 0.5f,  0.5f, 0f),
            new Vector3(-0.5f,  0.5f, 0f),
        };
        quadMesh.uv = new[]
        {
            new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(0f, 1f),
        };
        quadMesh.triangles = new[]
        {
            0, 1, 2,  0, 2, 3,
            0, 2, 1,  0, 3, 2,
        };
        quadMesh.RecalculateBounds();
        return quadMesh;
    }
}
