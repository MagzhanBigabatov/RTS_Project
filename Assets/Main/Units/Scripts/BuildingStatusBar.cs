using UnityEngine;

// Полоска над зданием, видна всегда:
// - пока здание строится — жёлтая, показывает прогресс стройки;
// - после постройки — ХП: зелёная у своих, красная у врагов.
// Вражеские здания в тумане войны полоску не показывают.
public class BuildingStatusBar : MonoBehaviour
{
    private static readonly Color BackColor = new Color(0.03f, 0.04f, 0.03f, 0.85f);
    private static readonly Color BuildColor = new Color(1f, 0.82f, 0.2f, 1f);
    private static readonly Color OwnColor = new Color(0.25f, 0.95f, 0.4f, 1f);
    private static readonly Color EnemyColor = new Color(0.95f, 0.2f, 0.15f, 1f);

    private static Material sharedMaterial;

    private Building building;
    private Transform root;
    private Transform fill;
    private MeshRenderer fillRenderer;
    private MaterialPropertyBlock block;
    private float width;

    public static void Attach(Building b)
    {
        if (b == null || b.GetComponent<BuildingStatusBar>() != null) return;
        b.gameObject.AddComponent<BuildingStatusBar>().building = b;
    }

    private void Start()
    {
        if (building == null) building = GetComponent<Building>();

        if (sharedMaterial == null)
        {
            Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
            sharedMaterial = new Material(shader);
        }

        block = new MaterialPropertyBlock();
        width = Mathf.Clamp(building.Data.Footprint.x * 0.8f, 2.5f, 8f);

        root = new GameObject("StatusBar").transform;
        root.SetParent(transform, false);
        Vector3 ls = transform.lossyScale;
        root.localScale = new Vector3(1f / Mathf.Max(0.001f, Mathf.Abs(ls.x)), 1f / Mathf.Max(0.001f, Mathf.Abs(ls.y)), 1f / Mathf.Max(0.001f, Mathf.Abs(ls.z)));

        CreateQuad("Back", root, BackColor, new Vector3(width + 0.12f, 0.34f, 1f), 0f);
        fillRenderer = CreateQuad("Fill", root, OwnColor, new Vector3(width, 0.22f, 1f), -0.01f);
        fill = fillRenderer.transform;
    }

    private MeshRenderer CreateQuad(string name, Transform parent, Color color, Vector3 scale, float z)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = name;
        Destroy(q.GetComponent<Collider>());
        q.layer = 2; // Ignore Raycast
        q.transform.SetParent(parent, false);
        q.transform.localScale = scale;
        q.transform.localPosition = new Vector3(0f, 0f, z);

        MeshRenderer r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = sharedMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        SetColor(r, color);
        return r;
    }

    private void SetColor(Renderer r, Color c)
    {
        block.SetColor("_Color", c);
        block.SetColor("_BaseColor", c);
        r.SetPropertyBlock(block);
    }

    private void LateUpdate()
    {
        if (building == null || building.Health == null || root == null) return;

        // Враг в тумане войны — не показываем.
        bool enemy = BattleManager.Instance != null && building.PlayerId != BattleManager.Instance.LocalPlayerId;
        bool visible = !enemy || FogOfWarManager.Instance == null ||
                       FogOfWarManager.Instance.IsPositionVisible(transform.position);
        if (root.gameObject.activeSelf != visible) root.gameObject.SetActive(visible);
        if (!visible) return;

        float value;
        Color color;
        if (!building.IsConstructed)
        {
            value = building.ConstructionProgress;
            color = BuildColor;
        }
        else
        {
            value = building.Health.Max > 0f ? building.Health.Current / building.Health.Max : 0f;
            color = enemy ? EnemyColor : OwnColor;
        }

        value = Mathf.Clamp01(value);
        fill.localScale = new Vector3(Mathf.Max(0.001f, width * value), 0.22f, 1f);
        fill.localPosition = new Vector3(-width * 0.5f + width * value * 0.5f, 0f, -0.01f);
        SetColor(fillRenderer, color);

        // Над верхом коллайдера здания, всегда лицом к камере.
        Collider c = building.Health.MainCollider;
        float top = c != null ? c.bounds.max.y : transform.position.y + 3f;
        Vector3 center = c != null ? c.bounds.center : transform.position;
        root.position = new Vector3(center.x, top + 1f, center.z);

        Camera cam = Camera.main;
        if (cam != null) root.rotation = cam.transform.rotation;
    }
}
