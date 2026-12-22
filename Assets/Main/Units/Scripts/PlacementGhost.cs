using System.Collections.Generic;
using UnityEngine;

// Выбор места для здания как в DoW:
// - у нового здания и у всех стоящих зданий виден синий полупрозрачный куб — это их коллайдер (Footprint × высота модели);
// - внутри куба нового здания — призрак модели: зелёный, если строить можно, красный, если нельзя.
// После установки здания кубы исчезают. Добавляется к PlayerController автоматически.
public class PlacementGhost : MonoBehaviour
{
    private static readonly Color GhostOk = new Color(0.3f, 1f, 0.4f, 0.45f);
    private static readonly Color GhostBad = new Color(1f, 0.2f, 0.25f, 0.5f);
    private static readonly Color BoxColor = new Color(0.45f, 0.45f, 1f, 0.22f);

    private Material ghostMaterial;
    private Material boxMaterial;

    private BuildingData ghostData;
    private GameObject ghost;

    // Куб нового здания + пул кубов для стоящих зданий.
    private Transform newBox;
    private readonly List<Transform> boxPool = new();

    private void Awake()
    {
        Shader shader = Shader.Find("Sprites/Default") ?? Shader.Find("Universal Render Pipeline/Unlit");
        ghostMaterial = new Material(shader);
        boxMaterial = new Material(shader) { color = BoxColor };

        newBox = CreateBox("PlacementBox");
        newBox.gameObject.SetActive(false);
    }

    private Transform CreateBox(string name)
    {
        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Cube);
        b.name = name;
        Destroy(b.GetComponent<Collider>());
        b.layer = 2; // Ignore Raycast — луч мыши проходит сквозь куб
        b.transform.SetParent(transform, false);

        MeshRenderer r = b.GetComponent<MeshRenderer>();
        r.sharedMaterial = boxMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        r.receiveShadows = false;
        return b.transform;
    }

    private void LateUpdate()
    {
        PlayerController pc = PlayerController.Instance;
        BuildingData data = pc != null && pc.IsPlacingBuilding ? pc.PlacingBuilding : null;

        if (data == null || !pc.TryGetPointerGroundPoint(out Vector3 point))
        {
            Hide();
            return;
        }

        // Шаблон Listening Post «прилипает» к стратегической точке под курсором.
        if (data.RequiresStrategicPoint)
        {
            StrategicPoint sp = StrategicPoint.FindAt(point);
            if (sp != null) point = sp.transform.position;
        }

        bool ok = SquadBuilder.CanPlace(data, point, pc.PlayerId, out _) &&
                  SquadBuilder.CanAffordAndLimit(data, pc.PlayerId, out _);

        // Куб нового здания: Footprint × высота модели, по центру модели.
        Vector2 fp = data.Footprint;
        Vector3 bc = data.BoxCenter;
        newBox.position = point + bc;
        newBox.rotation = Quaternion.identity;
        newBox.localScale = new Vector3(fp.x, data.Height, fp.y);
        newBox.gameObject.SetActive(true);

        ShowGhost(data, point, ok);
        ShowExistingBoxes(pc.PlayerId);
    }

    private void Hide()
    {
        if (newBox.gameObject.activeSelf) newBox.gameObject.SetActive(false);
        if (ghost != null && ghost.activeSelf) ghost.SetActive(false);
        foreach (Transform b in boxPool)
        {
            if (b.gameObject.activeSelf) b.gameObject.SetActive(false);
        }
    }

    // Кубы-коллайдеры у всех стоящих зданий (враги — только видимые в тумане войны).
    private void ShowExistingBoxes(int playerId)
    {
        int used = 0;
        foreach (Building b in Building.All)
        {
            if (b == null || b.Health == null || b.Health.IsDead) continue;
            Collider c = b.Health.MainCollider;
            if (c == null) continue;

            if (b.PlayerId != playerId && FogOfWarManager.Instance != null &&
                !FogOfWarManager.Instance.IsPositionVisible(b.transform.position))
            {
                continue;
            }

            if (used >= boxPool.Count) boxPool.Add(CreateBox("BuildingBox"));
            Transform box = boxPool[used++];

            Bounds bb = c.bounds;
            box.position = bb.center;
            box.rotation = Quaternion.identity;
            box.localScale = bb.size;
            if (!box.gameObject.activeSelf) box.gameObject.SetActive(true);
        }

        for (int i = used; i < boxPool.Count; i++)
        {
            if (boxPool[i].gameObject.activeSelf) boxPool[i].gameObject.SetActive(false);
        }
    }

    // ---------- призрак модели ----------

    private void ShowGhost(BuildingData data, Vector3 point, bool ok)
    {
        if (ghostData != data)
        {
            if (ghost != null) Destroy(ghost);
            ghost = CreateGhost(data);
            ghostData = data;
        }

        if (ghost == null) return;

        ghostMaterial.color = ok ? GhostOk : GhostBad;
        ghost.transform.SetPositionAndRotation(point, Quaternion.identity);
        if (!ghost.activeSelf) ghost.SetActive(true);
    }

    // Копия модели здания без логики и коллайдеров, с полупрозрачным материалом.
    private GameObject CreateGhost(BuildingData data)
    {
        if (data.prefab == null) return null;

        GameObject g = Instantiate(data.prefab);
        g.name = "PlacementGhost_" + data.buildingName;

        // Готовый вид здания — последний кадр последнего состояния стройки в Animator (Build_N), Animator стоит на паузе.
        Animator anim = g.GetComponentInChildren<Animator>();
        if (anim != null)
        {
            anim.applyRootMotion = true;
            if (anim.GetComponent<BuildingRootMotionBlocker>() == null) anim.gameObject.AddComponent<BuildingRootMotionBlocker>();

            int last = -1;
            for (int i = 0; i < 16 && anim.HasState(0, Animator.StringToHash(Building.BuildStatePrefix + i)); i++) last = i;
            if (last >= 0)
            {
                anim.Play(Building.BuildStatePrefix + last, 0, 0.999f);
                anim.Update(0f);
            }
            anim.speed = 0f;
        }

        g.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);

        foreach (Collider c in g.GetComponentsInChildren<Collider>(true)) Destroy(c);
        foreach (UnityEngine.AI.NavMeshObstacle o in g.GetComponentsInChildren<UnityEngine.AI.NavMeshObstacle>(true)) Destroy(o);
        foreach (MonoBehaviour mb in g.GetComponentsInChildren<MonoBehaviour>(true)) if (!(mb is BuildingRootMotionBlocker)) mb.enabled = false;
        foreach (AudioSource a in g.GetComponentsInChildren<AudioSource>(true)) a.enabled = false;

        foreach (Renderer r in g.GetComponentsInChildren<Renderer>(true))
        {
            Material[] mats = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < mats.Length; i++) mats[i] = ghostMaterial;
            r.sharedMaterials = mats;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            r.receiveShadows = false;
        }

        foreach (Transform t in g.GetComponentsInChildren<Transform>(true))
        {
            t.gameObject.layer = 2;
        }

        return g;
    }

    private void OnDestroy()
    {
        if (ghost != null) Destroy(ghost);
    }
}
