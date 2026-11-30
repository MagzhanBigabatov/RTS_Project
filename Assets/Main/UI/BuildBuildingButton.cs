using TMPro;
using UnityEngine;
using UnityEngine.UI;

// Кнопка постройки здания выделенными строителями. Перетащите BuildingData в поле.
[RequireComponent(typeof(Button))]
public class BuildBuildingButton : MonoBehaviour
{
    [SerializeField] private BuildingData building;
    [Tooltip("Если пусто — берётся первый TMP_Text внутри кнопки.")]
    [SerializeField] private TMP_Text label;

    private Button button;

    private void Awake()
    {
        button = GetComponent<Button>();
        if (label == null) label = GetComponentInChildren<TMP_Text>();
        button.onClick.AddListener(OnClick);
    }

    private void Update()
    {
        SquadBuilder builder = GetBuilder();
        BattleManager bm = BattleManager.Instance;

        button.interactable = builder != null && building != null && !builder.IsBuilding &&
                              bm != null && bm.CanAfford(bm.LocalPlayerId, building.cost);

        if (label != null && building != null)
        {
            label.text = $"{building.buildingName}\n{building.cost} эн. · {building.buildTime:0} с";
        }
    }

    private void OnClick()
    {
        SquadBuilder builder = GetBuilder();
        if (builder != null) PlayerController.Instance.BeginBuildPlacement(builder, building);
    }

    private static SquadBuilder GetBuilder()
    {
        Squad s = PlayerController.Instance != null ? PlayerController.Instance.PrimarySquad : null;
        return s != null ? s.Builder : null;
    }
}
