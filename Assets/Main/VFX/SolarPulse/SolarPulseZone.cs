using System.Collections.Generic;
using UnityEngine;

// Круг Solar Pulse. Стоит на месте, пока не выйдет время.
// 1) Волна расходится от Necron Lord: каждый вражеский отряд, до которого она дошла, бросает приказы и стоит.
// 2) Пока круг держится, враги внутри него не могут стрелять — только ближний бой. Снаружи стреляют как обычно.
// Внешний вид настраивается в префабе SolarPulse.prefab, числа — в SkillData.
public class SolarPulseZone : MonoBehaviour
{
    private const int Segments = 128; // точек в кольце
    private const int Rings = 20;     // шагов рельефа от центра до края
    private const float Lift = 0.3f;  // высота линий над землёй

    private static readonly List<SolarPulseZone> All = new();

    [Header("Волна")]
    [SerializeField, Min(0.1f)] private float waveTime = 0.9f;
    [SerializeField] private LineRenderer wave;
    [SerializeField] private LineRenderer waveEdge;
    [Tooltip("Молнии от посоха к фронту волны.")]
    [SerializeField] private LineRenderer[] bolts = new LineRenderer[0];

    [Header("Вспышка у посоха")]
    [SerializeField] private Transform flashRoot;
    [SerializeField] private Light flashLight;
    [SerializeField] private float lightIntensity = 60f;

    [Header("Круг, пока действует")]
    [SerializeField] private LineRenderer border;
    [SerializeField] private LineRenderer ripple;
    [SerializeField, Min(0.5f)] private float ripplePeriod = 4f;
    [SerializeField] private ParticleSystem motes;
    [Tooltip("Искры над врагами, которые не могут стрелять.")]
    [SerializeField] private ParticleSystem enemySparks;
    [SerializeField, Min(0.1f)] private float fadeTime = 1.5f;

    private int ownerId;
    private float radius;
    private float duration;
    private float age;
    private float waveRadius;
    private float boltTimer;
    private float sparkTimer;
    private float fogTimer;
    private bool shown = true;
    private Vector3 staff;
    private readonly HashSet<Squad> hit = new();
    private readonly float[,] heights = new float[Rings + 1, Segments];

    // Нельзя ли бойцу этого игрока стрелять, стоя в этой точке.
    public static bool Blocks(int playerId, Vector3 position)
    {
        foreach (SolarPulseZone z in All)
        {
            if (z.ownerId != playerId && z.age < z.duration && z.FlatDistance(position) <= z.waveRadius) return true;
        }
        return false;
    }

    public static SolarPulseZone Spawn(SkillData skill, int ownerId, Vector3 center, Vector3 staff, float radius)
    {
        if (skill.effectPrefab == null)
        {
            Debug.LogError($"{skill.skillName}: не задан Effect Prefab.", skill);
            return null;
        }

        SolarPulseZone zone = Instantiate(skill.effectPrefab, center, Quaternion.identity).GetComponent<SolarPulseZone>();
        zone.Init(ownerId, radius, skill.effectDuration, staff);
        return zone;
    }

    private void OnEnable() => All.Add(this);
    private void OnDisable() => All.Remove(this);

    private void Init(int owner, float zoneRadius, float seconds, Vector3 staffPoint)
    {
        ownerId = owner;
        radius = zoneRadius;
        duration = seconds;
        staff = staffPoint;
        ReadGround();

        flashRoot.position = staff;
        foreach (ParticleSystem p in flashRoot.GetComponentsInChildren<ParticleSystem>()) p.Play();

        ParticleSystem.ShapeModule shape = motes.shape;
        shape.radius = radius;
        ParticleSystem.MainModule main = motes.main;
        main.duration = Mathf.Max(0.5f, duration - 2f);
        motes.Play();

        Animate();
        UpdateFog(true);
    }

    private void Update()
    {
        age += Time.deltaTime;
        if (age > duration + fadeTime)
        {
            Destroy(gameObject);
            return;
        }

        waveRadius = radius * Mathf.Clamp01(age / waveTime);
        HitSquads();
        Animate();
        EmitEnemySparks();
        UpdateFog(false);
    }

    // Отряд останавливается, когда до него дошла волна. Кто вошёл в круг позже, приказ не теряет, но стрелять не может.
    private void HitSquads()
    {
        if (age > waveTime + 0.1f) return;

        foreach (Squad s in Squad.All)
        {
            if (s == null || s.PlayerId == ownerId || hit.Contains(s)) continue;

            foreach (RTSUnit m in s.Members)
            {
                if (m == null || FlatDistance(m.transform.position) > waveRadius) continue;
                hit.Add(s);
                s.SuppressByPulse();
                break;
            }
        }
    }

    private float FlatDistance(Vector3 p)
    {
        p -= transform.position;
        p.y = 0f;
        return p.magnitude;
    }

    // ---------- вид ----------

    private void Animate()
    {
        float t = Mathf.Clamp01(age / waveTime);
        bool waving = age < waveTime * 1.35f;
        float waveFade = Mathf.Clamp01((waveTime * 1.35f - age) / (waveTime * 0.6f));
        wave.enabled = waveEdge.enabled = waving && shown;
        if (waving)
        {
            float r = Mathf.Max(0.5f, waveRadius);
            // Ширина линии — в обе стороны от фронта, поэтому у центра она уже, чтобы кольцо не схлопывалось.
            float width = Mathf.Min(9f, r * 1.6f);
            DrawRing(wave, Mathf.Max(0.3f, r - width * 0.27f), width, waveFade);
            DrawRing(waveEdge, r, 1.6f, waveFade);
        }

        UpdateBolts(t < 1f);

        if (flashLight != null) flashLight.intensity = lightIntensity * Mathf.Pow(Mathf.Clamp01(1f - age / 1.1f), 2f);

        // Граница круга проявляется, когда волна дошла до края, и гаснет в конце.
        float life = Mathf.Clamp01((age - waveTime * 0.8f) / 0.5f) * Mathf.Clamp01((duration + fadeTime - age) / fadeTime);
        border.enabled = life > 0f && shown;
        if (border.enabled) DrawRing(border, radius, 2.6f, life * (0.8f + 0.2f * Mathf.Sin(age * 3f)));

        // Слабая рябь внутри круга напоминает, что он ещё действует.
        float k = Mathf.Repeat(age - waveTime, ripplePeriod) / ripplePeriod;
        ripple.enabled = age > waveTime * 1.4f && life > 0f && shown;
        if (ripple.enabled) DrawRing(ripple, Mathf.Max(1f, radius * k), 4f, life * 0.5f * Mathf.Sin(k * Mathf.PI));
    }

    private void DrawRing(LineRenderer line, float r, float width, float alpha)
    {
        if (line.positionCount != Segments) line.positionCount = Segments;
        line.widthMultiplier = width;
        SetAlpha(line, alpha);
        for (int i = 0; i < Segments; i++) line.SetPosition(i, GroundPoint(i, r));
    }

    private static void SetAlpha(LineRenderer line, float alpha)
    {
        Color c = line.startColor;
        c.a = alpha;
        line.startColor = c;
        line.endColor = c;
    }

    private void UpdateBolts(bool active)
    {
        if (!active || !shown)
        {
            foreach (LineRenderer b in bolts) b.enabled = false;
            return;
        }

        boltTimer -= Time.deltaTime;
        if (boltTimer > 0f) return;
        boltTimer = 0.05f;

        for (int i = 0; i < bolts.Length; i++)
        {
            LineRenderer b = bolts[i];
            b.enabled = true;
            int seg = Mathf.RoundToInt((i + Random.Range(-0.4f, 0.4f)) * Segments / bolts.Length + Segments) % Segments;
            Vector3 end = GroundPoint(seg, Mathf.Max(1f, waveRadius));
            int n = b.positionCount;
            for (int p = 0; p < n; p++)
            {
                float k = p / (n - 1f);
                // Молния быстро падает от посоха к земле и дальше стелется над ней.
                float r = Mathf.Max(0.1f, waveRadius * k);
                Vector3 point = Vector3.Lerp(staff, end, k);
                point.y = Mathf.Lerp(GroundPoint(seg, r).y + 0.4f, staff.y, Mathf.Pow(1f - k, 4f));
                if (p > 0 && p < n - 1) point += Random.insideUnitSphere * Mathf.Min(1.4f, waveRadius * 0.12f);
                b.SetPosition(p, point);
            }
        }
    }

    private void EmitEnemySparks()
    {
        sparkTimer -= Time.deltaTime;
        if (sparkTimer > 0f || age >= duration || !shown) return;
        sparkTimer = 0.09f;

        FogOfWarManager fog = FogOfWarManager.Instance;
        foreach (Squad s in Squad.All)
        {
            if (s == null || s.PlayerId == ownerId || !s.Data.weapon.CanShoot) continue;

            foreach (RTSUnit m in s.Members)
            {
                if (m == null || FlatDistance(m.transform.position) > waveRadius) continue;
                if (fog != null && !IsLocal(s.PlayerId) && !fog.IsPositionVisible(m.transform.position)) continue;

                var e = new ParticleSystem.EmitParams
                {
                    position = m.transform.position + new Vector3(Random.Range(-0.6f, 0.6f), Random.Range(0.6f, 2.4f), Random.Range(-0.6f, 0.6f)),
                };
                enemySparks.Emit(e, 1);
            }
        }
    }

    private static bool IsLocal(int playerId) =>
        BattleManager.Instance == null || BattleManager.Instance.LocalPlayerId == playerId;

    // Чужой круг виден, только если видно его центр, край или в нём стоит свой отряд (он и так видит вокруг себя).
    private void UpdateFog(bool now)
    {
        fogTimer -= Time.deltaTime;
        if (!now && fogTimer > 0f) return;
        fogTimer = 0.25f;

        bool visible = IsLocal(ownerId) || FogOfWarManager.Instance == null ||
                       FogOfWarManager.Instance.IsPositionVisible(transform.position);
        for (int i = 0; !visible && i < Segments; i += 8)
        {
            visible = FogOfWarManager.Instance.IsPositionVisible(GroundPoint(i, radius)) ||
                      FogOfWarManager.Instance.IsPositionVisible(GroundPoint(i, radius * 0.5f));
        }

        if (visible == shown) return;
        shown = visible;
        foreach (ParticleSystemRenderer r in GetComponentsInChildren<ParticleSystemRenderer>(true)) r.enabled = visible;
        if (flashLight != null) flashLight.enabled = visible;
    }

    // ---------- рельеф ----------

    // Высоты земли под кругом меряем один раз; юнитов и здания пропускаем.
    private void ReadGround()
    {
        var hits = new RaycastHit[16];
        for (int s = 0; s < Segments; s++)
        {
            for (int r = 0; r <= Rings; r++)
            {
                Vector3 p = transform.position + Direction(s) * (radius * r / Rings);
                int n = Physics.RaycastNonAlloc(p + Vector3.up * 80f, Vector3.down, hits, 200f, ~0, QueryTriggerInteraction.Ignore);
                float y = float.MinValue;
                for (int i = 0; i < n; i++)
                {
                    if (hits[i].point.y > y && hits[i].collider.GetComponentInParent<Health>() == null) y = hits[i].point.y;
                }
                heights[r, s] = n == 0 || y == float.MinValue ? transform.position.y : y;
            }
        }
    }

    private static Vector3 Direction(int segment)
    {
        float a = segment * Mathf.PI * 2f / Segments;
        return new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a));
    }

    private Vector3 GroundPoint(int segment, float r)
    {
        float k = Mathf.Clamp01(r / radius) * Rings;
        int a = Mathf.Min((int)k, Rings - 1);
        Vector3 p = transform.position + Direction(segment) * r;
        p.y = Mathf.Lerp(heights[a, segment], heights[a + 1, segment], k - a) + Lift;
        return p;
    }
}
