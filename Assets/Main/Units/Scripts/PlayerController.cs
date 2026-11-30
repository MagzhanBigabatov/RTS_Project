using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

// Ввод игрока: выделение отрядов и зданий, приказы, выбор места для стройки.
// Управляет игроком BattleManager.LocalPlayerId. F1 / F2 — переключение Player1 / Player2.
public class PlayerController : MonoBehaviour
{
    public static PlayerController Instance { get; private set; }

    [Header("Input Actions")]
    [SerializeField] private InputActionReference selectAction;
    [SerializeField] private InputActionReference commandAction;
    [SerializeField] private InputActionReference pointerPositionAction;

    [Header("Scene")]
    [SerializeField] private Camera worldCamera;
    [SerializeField] private LayerMask raycastMask = ~0;

    [Header("Selection")]
    [SerializeField, Min(1f)] private float dragThreshold = 10f;

    private readonly List<Squad> selectedSquads = new();
    private Building selectedBuilding;

    private bool isSelecting;
    private bool isDragging;
    private Vector2 dragStartPosition;
    private Vector2 pointerPosition;

    // Режим выбора места для здания (после нажатия кнопки постройки).
    private SquadBuilder placingBuilder;
    private BuildingData placingBuilding;

    public int PlayerId => BattleManager.Instance != null ? BattleManager.Instance.LocalPlayerId : 0;
    public IReadOnlyList<Squad> SelectedSquads => selectedSquads;
    public Squad PrimarySquad => selectedSquads.Count > 0 ? selectedSquads[0] : null;
    public Building SelectedBuilding => selectedBuilding;

    private void Awake()
    {
        Instance = this;

        if (worldCamera == null)
        {
            worldCamera = Camera.main;
        }
    }

    private void OnEnable()
    {
        SetActionEnabled(selectAction, true);
        SetActionEnabled(commandAction, true);
        SetActionEnabled(pointerPositionAction, true);
    }

    private void OnDisable()
    {
        SetActionEnabled(selectAction, false);
        SetActionEnabled(commandAction, false);
        SetActionEnabled(pointerPositionAction, false);
    }

    private static void SetActionEnabled(InputActionReference reference, bool enabled)
    {
        if (reference == null || reference.action == null) return;
        if (enabled) reference.action.Enable();
        else reference.action.Disable();
    }

    private void Update()
    {
        HandlePlayerSwitch();

        if (worldCamera == null ||
            selectAction?.action == null ||
            commandAction?.action == null ||
            pointerPositionAction?.action == null)
        {
            return;
        }

        pointerPosition = pointerPositionAction.action.ReadValue<Vector2>();
        CleanupSelection();

        // Пока выбираем место для здания, обычное выделение не работает.
        if (placingBuilder != null)
        {
            HandlePlacementInput();
            return;
        }

        HandleSelectionInput();

        if (commandAction.action.WasPressedThisFrame() && !IsPointerOverUI())
        {
            IssueCommand(pointerPosition);
        }
    }

    // ---------- F1 / F2 ----------

    private void HandlePlayerSwitch()
    {
        Keyboard kb = Keyboard.current;
        if (kb == null || BattleManager.Instance == null) return;

        // F2 — переключает по кругу: Player1 → Player2 → Player1 ...  F1 — сразу к Player1.
        int id = -1;
        if (kb.f1Key.wasPressedThisFrame) id = 0;
        if (kb.f2Key.wasPressedThisFrame) id = (PlayerId + 1) % BattleManager.Instance.PlayerCount;

        if (id >= 0 && id != PlayerId)
        {
            ClearSelection();
            placingBuilder = null;
            BattleManager.Instance.SetLocalPlayer(id);
        }
    }

    // ---------- стройка ----------

    public void BeginBuildPlacement(SquadBuilder builder, BuildingData building)
    {
        if (builder == null || building == null) return;

        placingBuilder = builder;
        placingBuilding = building;
        isSelecting = false;
        isDragging = false;

        Debug.Log($"Выберите место для {building.buildingName}: ЛКМ — построить, ПКМ — отмена.");
    }

    private void HandlePlacementInput()
    {
        if (IsPointerOverUI()) return;

        if (commandAction.action.WasPressedThisFrame())
        {
            placingBuilder = null;
            Debug.Log("Строительство отменено.");
            return;
        }

        if (!selectAction.action.WasPressedThisFrame() || !TryGetHit(pointerPosition, out RaycastHit hit))
        {
            return;
        }

        // Если место не подошло, остаёмся в режиме выбора — можно кликнуть ещё раз.
        if (placingBuilder.TryStartBuild(placingBuilding, hit.point))
        {
            placingBuilder = null;
        }
    }

    // ---------- выделение ----------

    private void HandleSelectionInput()
    {
        // Клик по кнопкам HUD не должен сбрасывать выделение.
        if (selectAction.action.WasPressedThisFrame() && !IsPointerOverUI())
        {
            isSelecting = true;
            isDragging = false;
            dragStartPosition = pointerPosition;
        }

        if (isSelecting && Vector2.Distance(dragStartPosition, pointerPosition) >= dragThreshold)
        {
            isDragging = true;
        }

        if (selectAction.action.WasReleasedThisFrame() && isSelecting)
        {
            if (isDragging) SelectInRectangle();
            else SelectAtPointer();

            isSelecting = false;
            isDragging = false;
        }
    }

    // Клик: по бойцу — выделяется весь его отряд, по своему зданию — здание.
    private void SelectAtPointer()
    {
        ClearSelection();

        // Берём первый отряд или здание на луче, даже если перед ним стена.
        if (!TryGetSelectable(pointerPosition, out Building building, out RTSUnit unit)) return;

        int owner = building != null ? building.PlayerId : unit.PlayerId;
        if (owner != PlayerId)
        {
            string who = building != null ? building.name : unit.Squad != null ? unit.Squad.name : unit.name;
            Debug.Log($"{who} принадлежит {BattleManager.Instance?.GetPlayerName(owner)}. " +
                      $"Сейчас вы управляете {BattleManager.Instance?.GetPlayerName(PlayerId)} (F1 — Player1, F2 — Player2).");
            return;
        }

        if (building != null)
        {
            selectedBuilding = building;
        }
        else if (unit.Squad != null)
        {
            AddSquad(unit.Squad);
        }
    }

    private bool TryGetSelectable(Vector2 position, out Building building, out RTSUnit unit)
    {
        building = null;
        unit = null;

        RaycastHit[] hits = Physics.RaycastAll(worldCamera.ScreenPointToRay(position), 5000f, raycastMask);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit h in hits)
        {
            building = h.collider.GetComponentInParent<Building>();
            if (building != null) return true;

            unit = h.collider.GetComponentInParent<RTSUnit>();
            if (unit != null) return true;
        }

        return false;
    }

    // Рамка: все свои отряды, у которых хоть один боец внутри. Главный — ближайший к началу рамки.
    private void SelectInRectangle()
    {
        ClearSelection();

        Rect rect = GetScreenRect(dragStartPosition, pointerPosition);
        var found = new List<(Squad squad, float dist)>();

        foreach (Squad squad in Squad.All)
        {
            if (squad.PlayerId != PlayerId) continue;

            float best = float.MaxValue;
            foreach (RTSUnit m in squad.Members)
            {
                Vector3 sp = worldCamera.WorldToScreenPoint(m.transform.position);
                if (sp.z > 0f && rect.Contains(new Vector2(sp.x, sp.y)))
                {
                    best = Mathf.Min(best, Vector2.Distance(dragStartPosition, sp));
                }
            }

            if (best < float.MaxValue) found.Add((squad, best));
        }

        found.Sort((a, b) => a.dist.CompareTo(b.dist));
        foreach (var f in found) AddSquad(f.squad);
    }

    private void AddSquad(Squad squad)
    {
        if (squad == null || selectedSquads.Contains(squad)) return;

        selectedSquads.Add(squad);
        squad.SetSelected(true);
    }

    private void ClearSelection()
    {
        foreach (Squad s in selectedSquads)
        {
            if (s != null) s.SetSelected(false);
        }

        selectedSquads.Clear();
        selectedBuilding = null;
    }

    // Уничтоженные отряды и здания убираем из выделения.
    private void CleanupSelection()
    {
        selectedSquads.RemoveAll(s => s == null);
        if (selectedBuilding == null) selectedBuilding = null;

        if (placingBuilder == null && placingBuilding != null)
        {
            placingBuilding = null;
        }
    }

    // ---------- приказы (ПКМ) ----------

    private void IssueCommand(Vector2 position)
    {
        if (selectedSquads.Count == 0) return;

        // ПКМ по врагу (боец или здание) — атака + красное кольцо под целью.
        // Строители и отряды без оружия просто подойдут к цели.
        if (TryGetSelectable(position, out Building building, out RTSUnit unit))
        {
            Health target = building != null ? building.Health : unit.Health;
            if (target != null && target.PlayerId != PlayerId)
            {
                bool anyShooter = false;
                foreach (Squad s in selectedSquads)
                {
                    s.Attack(target);
                    anyShooter |= s.Data.weapon.CanShoot;
                }

                if (anyShooter) OrderMarker.ShowAttack(target);
                else OrderMarker.ShowMove(target.transform.position);
                return;
            }
        }

        if (!TryGetHit(position, out RaycastHit hit)) return;

        CommandPoint commandPoint = hit.collider.GetComponentInParent<CommandPoint>();
        Vector3 point = commandPoint != null ? commandPoint.WorldPosition : hit.point;

        // ПКМ по земле — движение + зелёное кольцо в точке.
        MoveSelected(point);
        OrderMarker.ShowMove(point);
    }

    // Несколько отрядов встают в ряд, чтобы не толкаться в одной точке.
    private void MoveSelected(Vector3 point)
    {
        int n = selectedSquads.Count;
        Vector3 forward = point - selectedSquads[0].Center;
        forward.y = 0f;
        Vector3 right = forward.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, forward.normalized) : Vector3.right;

        for (int i = 0; i < n; i++)
        {
            Squad s = selectedSquads[i];
            float width = Mathf.Ceil(Mathf.Sqrt(Mathf.Max(1, s.Count))) * s.Data.formationSpacing + 2f;
            s.Move(point + right * ((i - (n - 1) * 0.5f) * width));
        }
    }

    // ---------- помощники ----------

    private static bool IsPointerOverUI()
    {
        return EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
    }

    private bool TryGetHit(Vector2 position, out RaycastHit hit)
    {
        return Physics.Raycast(worldCamera.ScreenPointToRay(position), out hit, 5000f, raycastMask);
    }

    private static Rect GetScreenRect(Vector2 a, Vector2 b)
    {
        return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
    }

    private void OnGUI()
    {
        if (!isSelecting || !isDragging) return;

        Rect rect = GetScreenRect(dragStartPosition, pointerPosition);
        rect.y = Screen.height - rect.y - rect.height;
        GUI.Box(rect, GUIContent.none);
    }
}
