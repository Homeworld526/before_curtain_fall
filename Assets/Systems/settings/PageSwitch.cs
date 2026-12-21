using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public class PageSwitch : DelayMoves
{
    // 共享设置面板的页序：0=游戏设置，1=存档，2=读取。
    private const int SavePageIndex = 1;

    public List<RectTransform> elements;

    private void Awake()
    {
        elements[0].gameObject.SetActive(true);
    }

    public void Switch(int index)
    {
        if (index == SavePageIndex && !SaveSystem.CanSaveInCurrentScene)
        {
            Debug.LogWarning("[PageSwitch] 主界面禁止进入存档页。");
            return;
        }

        for (int i = 0; i < elements.Count; i++)
        {
            elements[i].gameObject.SetActive(i == index);
            
        }
    }
}
