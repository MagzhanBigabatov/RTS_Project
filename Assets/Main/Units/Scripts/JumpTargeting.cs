using System.Collections.Generic;
using UnityEngine;

// Метки выбора точки на земле.
// Призыв отряда (Flayed Ones): зелёная метка — сюда можно, красная — туман войны или непроходимо.
// Прыжок: круг радиуса скилла вокруг каждого отряда, который может прыгнуть,
// и метка приземления под курсором. Добавляется к PlayerController автоматически.
// Метка: голубая — прыгнут сразу, жёлтая — сначала подойдут ногами, красная — сюда не приземлиться.
public class JumpTargeting : MonoBehaviour
{
    private static readonly Color RangeColor = new Color(0.35f, 0.65f, 1f, 0.95f);
    private static readonly Color DeployColor = new Color(0.3f, 1f, 0.45f, 1f);
    private static readonly Color WalkColor = new Color(1f, 0.8f, 0.25f, 1f);
    private static readonly Color BadColor = new Color(1f, 0.25f, 0.2f, 1f);

    private readonly List<LineRenderer> circles = new();
    private LineRenderer cursor;
    private Material material;

    private void Awake()
    {
        material = new Material(Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit"));
        cursor = CreateLine("JumpLanding", 40, 0.2f);
    }

    private LineRenderer CreateLine(string lineName, int points, float width)
    {
        LineRenderer line = new GameObject(lineName).AddComponent<LineRenderer>();
        line.transform.SetParent(transform, false);
        line.sharedMaterial = material;
        line.useWorldSpace = true;
        line.loop = true;
        line.positionCount = points;
        line.widthMultiplier = width;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.gameObject.SetActive(false);
        return line;
    }

    private void LateUpdate()
    {
        PlayerController pc = PlayerController.Instance;
        int used = 0;
        bool inRange = false;
        bool hasPoint = false;
        Vector3 point = Vector3.zero;

        if (pc != null && pc.IsJumpMode)
        {
            hasPoint = pc.TryGetPointerGroundPoint(out point);

            foreach (Squad s in pc.SelectedSquads)
            {
                if (s == null || !s.CanJump(out _)) continue;
                if (used == circles.Count) circles.Add(CreateLine("JumpRange", 128, 0.35f));
                Draw(circles[used++], s.Center, s.JumpRange, RangeColor);
                inRange |= s.IsInJumpRange(point);
            }
        }

        for (int i = used; i < circles.Count; i++) circles[i].gameObject.SetActive(false);

        if (pc != null && pc.IsDeployMode && BattleManager.Instance != null && pc.TryGetPointerGroundPoint(out point))
        {
            bool ok = BattleManager.Instance.CanDeployAt(pc.PlayerId, point, out _, out _);
            Draw(cursor, point, 3f, ok ? DeployColor : BadColor);
            return;
        }

        if (used == 0 || !hasPoint)
        {
            cursor.gameObject.SetActive(false);
            return;
        }

        Color color = !Squad.CanLandAt(point, out _) ? BadColor : inRange ? RangeColor : WalkColor;
        Draw(cursor, point, 1.8f, color);
    }

    // Круг лежит на рельефе.
    private static void Draw(LineRenderer line, Vector3 center, float radius, Color color)
    {
        line.gameObject.SetActive(true);
        line.startColor = color;
        line.endColor = color;

        for (int i = 0; i < line.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / line.positionCount;
            Vector3 p = center + new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius);
            if (Physics.Raycast(new Vector3(p.x, center.y + 80f, p.z), Vector3.down, out RaycastHit hit, 200f)) p.y = hit.point.y;
            line.SetPosition(i, p + Vector3.up * 0.25f);
        }
    }
}
