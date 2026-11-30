using UnityEngine;

// Маркер приказа как в DoW: кольцо на земле.
// Движение — зелёное кольцо сжимается и гаснет. Атака — красное кольцо под целью мигает и гаснет.
public class OrderMarker : MonoBehaviour
{
    private static readonly Color MoveColor = new Color(0.3f, 1f, 0.4f, 1f);
    private static readonly Color AttackColor = new Color(1f, 0.2f, 0.15f, 1f);
    private static Material sharedMaterial;

    private const int Segments = 40;

    private LineRenderer line;
    private Transform follow;
    private float radius;
    private float lifetime;
    private float age;
    private bool attack;
    private Color color;

    // ---------- создание ----------

    public static void ShowMove(Vector3 point)
    {
        Create(point, null, 1.2f, 0.7f, false);
    }

    // Под вражеским отрядом — кольцо под каждым бойцом, под зданием — одно большое.
    public static void ShowAttack(Health target)
    {
        if (target == null) return;

        if (target.Squad != null)
        {
            foreach (RTSUnit m in target.Squad.Members)
            {
                if (m != null) Create(m.transform.position, m.transform, 0.9f, 1f, true);
            }
            return;
        }

        Collider c = target.GetComponentInChildren<Collider>();
        float r = c != null ? Mathf.Max(c.bounds.extents.x, c.bounds.extents.z) + 0.5f : 2f;
        Create(target.transform.position, target.transform, r, 1f, true);
    }

    private static void Create(Vector3 position, Transform follow, float radius, float lifetime, bool attack)
    {
        GameObject go = new GameObject(attack ? "AttackMarker" : "MoveMarker");
        go.transform.position = GroundPoint(position);

        OrderMarker m = go.AddComponent<OrderMarker>();
        m.follow = follow;
        m.radius = radius;
        m.lifetime = lifetime;
        m.attack = attack;
        m.color = attack ? AttackColor : MoveColor;

        m.line = go.AddComponent<LineRenderer>();
        m.line.useWorldSpace = false;
        m.line.loop = true;
        m.line.positionCount = Segments;
        m.line.widthMultiplier = 0.12f;
        m.line.material = GetMaterial();
        m.line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        m.line.receiveShadows = false;
        m.UpdateVisual(0f);
    }

    private static Material GetMaterial()
    {
        if (sharedMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default")
                         ?? Shader.Find("Universal Render Pipeline/Unlit")
                         ?? Shader.Find("Unlit/Color");
            sharedMaterial = new Material(shader);
        }

        return sharedMaterial;
    }

    // Чуть выше земли, чтобы кольцо не пряталось в рельефе.
    private static Vector3 GroundPoint(Vector3 p)
    {
        if (Physics.Raycast(p + Vector3.up * 5f, Vector3.down, out RaycastHit hit, 20f) &&
            hit.collider.GetComponentInParent<RTSUnit>() == null)
        {
            p.y = hit.point.y;
        }

        return p + Vector3.up * 0.08f;
    }

    // ---------- анимация ----------

    private void Update()
    {
        age += Time.deltaTime;
        float t = age / lifetime;

        if (t >= 1f || (attack && follow == null))
        {
            Destroy(gameObject);
            return;
        }

        if (follow != null)
        {
            Vector3 p = follow.position;
            p.y = transform.position.y;
            transform.position = p;
        }

        UpdateVisual(t);
    }

    private void UpdateVisual(float t)
    {
        float r;
        float alpha;

        if (attack)
        {
            // Мигает 3 раза и гаснет.
            r = radius;
            alpha = (0.55f + 0.45f * Mathf.Cos(t * Mathf.PI * 6f)) * (1f - t * t);
        }
        else
        {
            // Сжимается от полного размера к трети и гаснет.
            r = Mathf.Lerp(radius, radius * 0.3f, t);
            alpha = 1f - t;
        }

        Color c = color;
        c.a = alpha;
        line.startColor = c;
        line.endColor = c;

        for (int i = 0; i < Segments; i++)
        {
            float a = i / (float)Segments * Mathf.PI * 2f;
            line.SetPosition(i, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r));
        }
    }
}
