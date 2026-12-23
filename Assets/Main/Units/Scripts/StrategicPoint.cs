using System.Collections.Generic;
using UnityEngine;

// Стратегическая точка. Как в DoW:
// 1) отряд с приказом захвата (ПКМ по точке) стоит рядом captureTime секунд — точка его;
// 2) чужую точку сначала опускают до нейтральной, потом поднимают свой флаг;
// 3) пока на точке стоит Listening Post, захватить её нельзя — сначала разрушить пост;
// 4) если рядом одновременно захватывают оба игрока — прогресс стоит.
// Порядок 100: отряды (Squad.Update) успевают сообщить о захвате раньше, чем точка его посчитает.
[DefaultExecutionOrder(100)]
public class StrategicPoint : MonoBehaviour
{
    public static readonly List<StrategicPoint> All = new();

    [Header("Захват")]
    [Tooltip("Секунд на захват нейтральной точки. Чужую сначала столько же опускают до нейтральной.")]
    [SerializeField, Min(0.1f)] private float captureTime = 10f;
    [Tooltip("Насколько близко к центру должен стоять отряд, чтобы захватывать.")]
    [SerializeField, Min(1f)] private float captureRadius = 6f;
    [Tooltip("Радиус самой точки: клик по ней, шаблон Listening Post, запрет строить другие здания.")]
    [SerializeField, Min(1f)] private float pointRadius = 4.2f;

    [Header("Вид")]
    [SerializeField] private Animator animator;
    [SerializeField] private string neutralState = "Uncaptured";

    private static readonly Color NeutralColor = new Color(0.95f, 0.8f, 0.35f, 1f);
    private static readonly Color OwnColor = new Color(0.25f, 0.95f, 0.4f, 1f);
    private static readonly Color EnemyColor = new Color(0.95f, 0.2f, 0.15f, 1f);

    // Кому сейчас принадлежит точка (-1 — ничья).
    public int OwnerId { get; private set; } = -1;

    // Чей флаг на точке и насколько он поднят (0..1).
    public int FlagPlayerId { get; private set; } = -1;
    public float FlagProgress { get; private set; }

    // Listening Post (или его недострой) на точке.
    public Building Post { get; private set; }
    public bool HasPost => Post != null && Post.Health != null && !Post.Health.IsDead;

    // Кто захватывает в этом кадре: -1 — никто, -2 — сразу несколько игроков.
    private int reporter = -1;

    private LineRenderer ring;
    private Transform bar;
    private Transform barFill;
    private Renderer barFillRenderer;
    private MaterialPropertyBlock block;

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    private void Awake()
    {
        if (animator == null) animator = GetComponentInChildren<Animator>();
        CreateMarker();
    }

    // ---------- поиск точек ----------

    // Точка под этим местом на земле (клик, шаблон здания).
    public static StrategicPoint FindAt(Vector3 ground)
    {
        foreach (StrategicPoint p in All)
        {
            if (p != null && p.FlatDistance(ground) <= p.pointRadius) return p;
        }
        return null;
    }

    // Задевает ли прямоугольник здания какую-нибудь точку.
    public static bool Overlaps(Vector3 center, Vector2 size)
    {
        foreach (StrategicPoint p in All)
        {
            if (p == null) continue;
            float dx = Mathf.Max(0f, Mathf.Abs(p.transform.position.x - center.x) - size.x * 0.5f);
            float dz = Mathf.Max(0f, Mathf.Abs(p.transform.position.z - center.z) - size.y * 0.5f);
            if (dx * dx + dz * dz < p.pointRadius * p.pointRadius) return true;
        }
        return false;
    }

    public static int CountOwned(int playerId)
    {
        int n = 0;
        foreach (StrategicPoint p in All) if (p != null && p.OwnerId == playerId) n++;
        return n;
    }

    // ---------- захват ----------

    public bool IsInCaptureZone(Vector3 position) => FlatDistance(position) <= captureRadius;

    public bool CanBeCapturedBy(int playerId, out string reason)
    {
        if (HasPost && Post.PlayerId != playerId)
        {
            reason = $"сначала разрушьте {Post.Data.buildingName}";
            return false;
        }

        if (OwnerId == playerId && FlagProgress >= 1f)
        {
            reason = "точка уже ваша";
            return false;
        }

        reason = "";
        return true;
    }

    // Вызывает каждый кадр каждый отряд, который стоит рядом и имеет приказ захватить.
    public void ReportCapture(int playerId)
    {
        if (reporter == -1) reporter = playerId;
        else if (reporter != playerId) reporter = -2;
    }

    private void LateUpdate()
    {
        int who = reporter;
        reporter = -1;

        if (!RTSBattleNetSync.IsClient && who != -2) UpdateFlag(who);
        UpdateMarker();
    }

    public void ApplyRemoteState(int ownerId, int flagPlayerId, float flagProgress, Building post)
    {
        FlagPlayerId = flagPlayerId;
        FlagProgress = flagProgress;
        Post = post;
        SetOwner(ownerId);
    }

    private void UpdateFlag(int who)
    {
        float step = Time.deltaTime / captureTime;

        if (who < 0 || !CanBeCapturedBy(who, out _))
        {
            // Никто не захватывает: флаг возвращается к владельцу или опускается, если точка ничья.
            if (FlagPlayerId < 0) return;
            FlagProgress = Mathf.MoveTowards(FlagProgress, OwnerId == FlagPlayerId ? 1f : 0f, step);
            if (FlagProgress <= 0f) FlagPlayerId = -1;
            return;
        }

        if (FlagPlayerId != who && FlagPlayerId >= 0)
        {
            // Опускаем чужой флаг.
            FlagProgress = Mathf.MoveTowards(FlagProgress, 0f, step);
            if (FlagProgress > 0f) return;
            FlagPlayerId = -1;
            SetOwner(-1);
            return;
        }

        FlagPlayerId = who;
        FlagProgress = Mathf.MoveTowards(FlagProgress, 1f, step);
        if (FlagProgress >= 1f) SetOwner(who);
    }

    private void SetOwner(int playerId)
    {
        if (OwnerId == playerId) return;
        OwnerId = playerId;

        BattleManager bm = BattleManager.Instance;
        FactionData faction = bm != null ? bm.GetFaction(playerId) : null;
        PlayState(faction != null ? faction.pointCapturedState : neutralState);
        Debug.Log(playerId >= 0 && bm != null ? $"{name}: захвачена, {bm.GetPlayerName(playerId)}." : $"{name}: снова ничья.");
    }

    private void PlayState(string state)
    {
        if (animator == null || string.IsNullOrEmpty(state)) return;

        int hash = Animator.StringToHash(state);
        if (animator.HasState(0, hash)) animator.Play(hash, 0, 0f);
        else Debug.LogWarning($"{name}: в Animator точки нет состояния «{state}».", this);
    }

    // ---------- Listening Post ----------

    public bool CanBuildPost(int playerId, out string reason)
    {
        if (OwnerId != playerId)
        {
            reason = "сначала захватите эту точку";
            return false;
        }

        if (HasPost)
        {
            reason = "на точке уже стоит пост";
            return false;
        }

        reason = "";
        return true;
    }

    public void SetPost(Building post) => Post = post;

    // ---------- кольцо владельца и полоска захвата ----------

    private void CreateMarker()
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        Material material = new Material(shader);
        block = new MaterialPropertyBlock();

        ring = new GameObject("OwnerRing").AddComponent<LineRenderer>();
        ring.transform.SetParent(transform, false);
        ring.sharedMaterial = material;
        ring.useWorldSpace = false;
        ring.loop = true;
        ring.widthMultiplier = 0.18f;
        ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        ring.positionCount = 48;
        for (int i = 0; i < ring.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / ring.positionCount;
            ring.SetPosition(i, new Vector3(Mathf.Cos(a) * pointRadius, 0.45f, Mathf.Sin(a) * pointRadius));
        }

        bar = new GameObject("CaptureBar").transform;
        bar.SetParent(transform, false);
        bar.localPosition = Vector3.up * 9f;
        SetColor(CreateQuad("Back", material, new Vector3(4.12f, 0.44f, 1f), 0f), new Color(0.03f, 0.04f, 0.03f, 0.85f));
        barFillRenderer = CreateQuad("Fill", material, new Vector3(4f, 0.32f, 1f), -0.01f);
        barFill = barFillRenderer.transform;
        bar.gameObject.SetActive(false);
    }

    private Renderer CreateQuad(string quadName, Material material, Vector3 scale, float z)
    {
        GameObject q = GameObject.CreatePrimitive(PrimitiveType.Quad);
        q.name = quadName;
        Destroy(q.GetComponent<Collider>());
        q.layer = 2; // Ignore Raycast
        q.transform.SetParent(bar, false);
        q.transform.localScale = scale;
        q.transform.localPosition = new Vector3(0f, 0f, z);

        MeshRenderer r = q.GetComponent<MeshRenderer>();
        r.sharedMaterial = material;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return r;
    }

    private void SetColor(Renderer r, Color c)
    {
        block.SetColor("_Color", c);
        block.SetColor("_BaseColor", c);
        r.SetPropertyBlock(block);
    }

    // Цвет игрока для локального экрана: свой — зелёный, враг — красный, ничья — жёлтый.
    public static Color ColorFor(int playerId)
    {
        if (playerId < 0) return NeutralColor;
        return BattleManager.Instance != null && playerId == BattleManager.Instance.LocalPlayerId ? OwnColor : EnemyColor;
    }

    private void UpdateMarker()
    {
        Color owner = ColorFor(OwnerId);
        ring.startColor = owner;
        ring.endColor = owner;

        bool show = FlagProgress > 0f && FlagProgress < 1f &&
                    (FogOfWarManager.Instance == null || FogOfWarManager.Instance.IsPositionVisible(transform.position));
        if (bar.gameObject.activeSelf != show) bar.gameObject.SetActive(show);
        if (!show) return;

        barFill.localScale = new Vector3(Mathf.Max(0.001f, 4f * FlagProgress), 0.32f, 1f);
        barFill.localPosition = new Vector3(-2f + 2f * FlagProgress, 0f, -0.01f);
        SetColor(barFillRenderer, ColorFor(FlagPlayerId));

        Camera cam = Camera.main;
        if (cam != null) bar.rotation = cam.transform.rotation;
    }

    private float FlatDistance(Vector3 p)
    {
        Vector3 d = p - transform.position;
        d.y = 0f;
        return d.magnitude;
    }
}
