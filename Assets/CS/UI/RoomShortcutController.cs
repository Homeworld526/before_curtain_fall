using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 房间主界面的快捷键：E 设置、P 人物、M 地图、S 计划。
/// 仅在房间主界面空闲（序章完成、无对话/教学/打工流程等覆盖层）时可打开界面；
/// 对应界面已打开时仅允许其自身按键关闭，其它按键不会叠加打开新界面。
/// </summary>
public class RoomShortcutController : MonoBehaviour
{
    private enum RoomPanel
    {
        None,
        Settings,
        Characters,
        Map,
        Plan
    }

    private void Update()
    {
        bool settingsKey = Input.GetKeyDown(KeyCode.E);
        bool charactersKey = Input.GetKeyDown(KeyCode.P);
        bool mapKey = Input.GetKeyDown(KeyCode.M);
        bool planKey = Input.GetKeyDown(KeyCode.S);
        if (!settingsKey && !charactersKey && !mapKey && !planKey) return;

        // 读档确认弹窗独立于设置面板，弹窗期间不响应快捷键，避免越过确认框关闭设置面板。
        if (FindObjectOfType<ConfirmDialog>() != null) return;

        RoomPanel openPanel = GetOpenPanel();
        if (openPanel != RoomPanel.None)
        {
            if ((openPanel == RoomPanel.Settings && settingsKey) ||
                (openPanel == RoomPanel.Characters && charactersKey) ||
                (openPanel == RoomPanel.Map && mapKey) ||
                (openPanel == RoomPanel.Plan && planKey))
            {
                ClosePanel(openPanel);
            }
            return;
        }

        if (!IsRoomIdle()) return;

        if (settingsKey) OpenPanel(RoomPanel.Settings);
        else if (charactersKey) OpenPanel(RoomPanel.Characters);
        else if (mapKey) OpenPanel(RoomPanel.Map);
        else if (planKey) OpenPanel(RoomPanel.Plan);
    }

    private static RoomPanel GetOpenPanel()
    {
        if (TryGetSettingsToggle(out Toggle settingsToggle) && settingsToggle.isOn)
            return RoomPanel.Settings;

        AffectionManager affection = AffectionManager.Instance;
        if (affection != null && affection.affectionUI != null && affection.affectionUI.gameObject.activeInHierarchy)
            return RoomPanel.Characters;

        if (ShowMapButton.instance != null && ShowMapButton.instance.isShow)
            return RoomPanel.Map;

        if (JobManager.Instance != null && JobManager.Instance.isShow)
            return RoomPanel.Plan;

        return RoomPanel.None;
    }

    private static bool IsRoomIdle()
    {
        NormalEndEvent normalEndEvent = FindObjectOfType<NormalEndEvent>();
        if (normalEndEvent == null || normalEndEvent.Home == null || !normalEndEvent.Home.activeInHierarchy)
            return false;

        ShowDialog showDialog = ShowDialog.Instance;
        if (showDialog == null || showDialog.isDialogPlaying) return false;

        // 房间底栏（人物/地图/计划/教学/数值等）应全部显示。
        foreach (GameObject ui in showDialog.OtherUI)
        {
            if (ui != null && !ui.activeInHierarchy) return false;
        }

        JobManager job = JobManager.Instance;
        if (job == null || job.IsWorkSequenceInProgress || job.IsSettlementPanelOpen) return false;

        if (BlackoutTransition.Instance != null && BlackoutTransition.Instance.IsTransitioning) return false;
        if (TutorialGuideManager.IsGuideActive) return false;

        TutorialManager tutorial = TutorialManager.Instance;
        if (tutorial != null && tutorial.tutorialUI != null && tutorial.tutorialUI.activeInHierarchy) return false;

        if (EndingPresentation.Instance != null && EndingPresentation.Instance.IsShowing) return false;

        // 地图头像的前置对话、确认框以及返回主界面的提示都在地图关闭后显示，需要额外屏蔽。
        if (FindObjectOfType<SimpleDialog>() != null) return false;
        foreach (DialogTrigger trigger in FindObjectsOfType<DialogTrigger>(true))
        {
            if (trigger.confirmUI != null && trigger.confirmUI.activeInHierarchy) return false;
        }

        return true;
    }

    private static void OpenPanel(RoomPanel panel)
    {
        switch (panel)
        {
            case RoomPanel.Settings:
                if (TryGetSettingsToggle(out Toggle settingsToggle)) settingsToggle.isOn = true;
                break;
            case RoomPanel.Characters:
                AffectionManager.Instance.OpenAffectionUI();
                break;
            case RoomPanel.Map:
                ShowMapButton.instance.ShowMap();
                break;
            case RoomPanel.Plan:
                JobManager.Instance.TogglePlanPanel();
                break;
        }
    }

    private static void ClosePanel(RoomPanel panel)
    {
        switch (panel)
        {
            case RoomPanel.Settings:
                if (TryGetSettingsToggle(out Toggle settingsToggle)) settingsToggle.isOn = false;
                break;
            case RoomPanel.Characters:
                AffectionManager.Instance.affectionUI.CloseAffectionPanel();
                break;
            case RoomPanel.Map:
                ShowMapButton.instance.ShowMap();
                break;
            case RoomPanel.Plan:
                JobManager.Instance.TogglePlanPanel();
                break;
        }
    }

    private static bool TryGetSettingsToggle(out Toggle toggle)
    {
        foreach (SettingButton button in FindObjectsOfType<SettingButton>(true))
        {
            if (!button.isActiveAndEnabled || button.settings == null) continue;

            toggle = button.GetComponent<Toggle>();
            if (toggle != null) return true;
        }

        toggle = null;
        return false;
    }
}
