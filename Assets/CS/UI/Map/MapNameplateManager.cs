using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// 管理所有地图名牌，负责在地图关闭前立即清理详情
/// </summary>
public class MapNameplateManager : MonoBehaviour
{
    public static MapNameplateManager Instance;

    [Header("所有名牌列表（自动收集或手动拖入）")]
    public List<MapNameplate> nameplates = new List<MapNameplate>();

    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            // 自动收集子物体中的所有名牌
            CollectNameplates();
        }
        else
        {
            Destroy(gameObject);
        }
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
        }
    }

    /// <summary>
    /// 自动收集名牌
    /// </summary>
    private void CollectNameplates()
    {
        nameplates.Clear();
        nameplates.AddRange(GetComponentsInChildren<MapNameplate>(true));
    }

    /// <summary>
    /// 立即隐藏并销毁所有详情，供关闭地图、停用地图对象前调用。
    /// </summary>
    public void HideAllImmediate()
    {
        foreach (var np in nameplates)
        {
            if (np != null)
                np.HideDetailImmediate();
        }
    }
}
