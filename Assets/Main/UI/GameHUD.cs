using TMPro;
using UnityEngine;

// HUD: UI собран в редакторе на Canvas, скрипт только показывает/прячет панели и пишет текст.
// Кнопки сами знают свой SO (ProduceUnitButton, BuildBuildingButton, ReinforceButton).
public class GameHUD : MonoBehaviour
{
    [Header("Энергия (слева сверху)")]
    [SerializeField] private TMP_Text energyText;

    [Header("Панель здания (Монолит)")]
    [SerializeField] private GameObject buildingPanel;
    [SerializeField] private TMP_Text buildingTitle;
    [SerializeField] private TMP_Text queueText;

    [Header("Панель строителя (Scarabs)")]
    [SerializeField] private GameObject builderPanel;

    [Header("Панель отряда (необязательно)")]
    [SerializeField] private GameObject squadPanel;
    [SerializeField] private TMP_Text squadTitle;
    [SerializeField] private TMP_Text squadInfo;

    private void Update()
    {
        PlayerController pc = PlayerController.Instance;
        BattleManager bm = BattleManager.Instance;

        if (energyText != null && bm != null)
        {
            int id = bm.LocalPlayerId;
            int income = bm.GetIncome(id);
            energyText.text = $"{bm.GetPlayerName(id)}   Энергия: {bm.GetEnergy(id)}   ({(income >= 0 ? "+" : "")}{income})";
        }

        Building building = pc != null ? pc.SelectedBuilding : null;
        Squad squad = pc != null ? pc.PrimarySquad : null;

        UpdateBuildingPanel(building);
        SetActive(builderPanel, squad != null && squad.Builder != null);
        UpdateSquadPanel(squad);
    }

    private void UpdateBuildingPanel(Building building)
    {
        SetActive(buildingPanel, building != null);
        if (building == null) return;

        if (buildingTitle != null)
        {
            buildingTitle.text = $"{building.Data.buildingName}   ХП {building.Health.Current:0}/{building.Health.Max:0}";
        }

        if (queueText != null)
        {
            queueText.text = building.Current != null
                ? $"Строится: {building.Current.unitName} — {building.RemainingTime:0.0} с   (в очереди: {building.QueueCount})"
                : "Очередь пуста";
        }
    }

    private void UpdateSquadPanel(Squad squad)
    {
        SetActive(squadPanel, squad != null);
        if (squad == null) return;

        if (squadTitle != null)
        {
            squadTitle.text = $"{squad.Data.unitName}   {squad.Count}/{squad.Data.maxSquadSize}";
        }

        if (squadInfo != null)
        {
            float hp = 0f;
            foreach (RTSUnit m in squad.Members) hp += m.Health.Current;

            string text = $"ХП отряда: {hp:0}   Броня: {squad.Data.armorType}";

            if (squad.ReinforceQueue > 0)
            {
                text += $"\nПополнение: {squad.ReinforceRemaining:0.0} с   (в очереди: {squad.ReinforceQueue})";
            }

            if (squad.Builder != null && squad.Builder.IsBuilding)
            {
                text += $"\nСтроит: {squad.Builder.CurrentBuilding.buildingName} " +
                        $"{squad.Builder.Progress:0}/{squad.Builder.CurrentBuilding.buildTime:0} с";
            }

            squadInfo.text = text;
        }
    }

    private static void SetActive(GameObject go, bool active)
    {
        if (go != null && go.activeSelf != active) go.SetActive(active);
    }
}
