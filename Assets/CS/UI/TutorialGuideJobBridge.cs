using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// 教学引导与打工系统的桥接。
/// 挂载在计划表 UI 上，由 JobManager 在玩家确认打工计划时通知。
/// </summary>
public class TutorialGuideJobBridge : MonoBehaviour
{
    public static TutorialGuideJobBridge Instance;

    /// <summary>
    /// 玩家确认打工计划时触发
    /// </summary>
    public static event System.Action OnJobConfirmed;

    [Tooltip("打开计划表的按钮")]
    public Button openJobPanelButton;

    [Tooltip("计划表面板根节点")]
    public GameObject jobPanel;

    private void Awake()
    {
        if (Instance == null) Instance = this;
        else { Destroy(gameObject); return; }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// 通知打工计划已确认。只由 JobManager 在实际确认排班时调用，
    /// 不能绑定到会被打工事件选项复用的确认按钮上。
    /// </summary>
    public void NotifyJobConfirmed()
    {
        Debug.Log("[教学引导桥接] 打工确认事件");
        OnJobConfirmed?.Invoke();
    }

    /// <summary>
    /// 打开计划表面板
    /// </summary>
    public void OpenJobPanel()
    {
        if (openJobPanelButton != null)
        {
            openJobPanelButton.onClick.Invoke();
        }
        else if (jobPanel != null)
        {
            jobPanel.SetActive(true);
        }

        Debug.Log("[教学引导桥接] 打开计划表");
    }

    /// <summary>
    /// 关闭计划表面板
    /// </summary>
    public void CloseJobPanel()
    {
        if (jobPanel != null)
        {
            jobPanel.SetActive(false);
        }

        Debug.Log("[教学引导桥接] 关闭计划表");
    }
}
