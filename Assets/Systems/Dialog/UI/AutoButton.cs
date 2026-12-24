using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public class AutoButton : MonoBehaviour, IEffect
{
    private float originalInterval;
    private bool hasSavedInterval;
    public Sprite sprite;
    //private bool state = false;
    public bool skip = false;
    private bool force = false;
    
    public void FlipToggle()
    {
        GetComponent<Toggle>().isOn = !GetComponent<Toggle>().isOn;
    }

    private void DisableOtherMode()
    {
        foreach (AutoButton button in transform.root.GetComponentsInChildren<AutoButton>(true))
        {
            if (button == this || button.skip == skip) continue;

            Toggle otherToggle = button.GetComponent<Toggle>();
            if (otherToggle.isOn)
                otherToggle.isOn = false;
        }
    }

    public void StartAuto()
    {
        bool state = GetComponent<Toggle>().isOn;
        Debug.LogWarning(state);
        if (!skip)
        {
            if (state)
            {
                DisableOtherMode();
                DialogVisual.Instance.IsAuto = true;
                DialogVisual.Instance.OnTextDisplayDelay += DialogVisual.Instance.AutoProcceed;
                DialogVisual.Instance.AutoProcceed();
                //state = true;
            }
            else
            {
                //if (force) return;
                GetComponent<Image>().sprite = sprite;
                EndAuto();
                //state = false;
            }
        }
        if (skip)
        {
            if (state)
            {
                if (!DialogVisual.Instance.CanStartSkipAtCurrentLine())
                {
                    GetComponent<Toggle>().isOn = false;
                    return;
                }

                DisableOtherMode();
                DialogVisual.Instance.IsSkip = true;
                if (!hasSavedInterval)
                {
                    originalInterval = DialogVisual.Instance.PicChangeInterval;
                    hasSavedInterval = true;
                }
                DialogVisual.Instance.PicChangeInterval = 0;
                //state = true;

            }
            else
            {
                EndAuto();
                //state= false;
            }

        }
    }
    public void EndAuto()
    {
        if(!skip)
        {
            DialogVisual.Instance.OnTextDisplayDelay -= DialogVisual.Instance.AutoProcceed;
            DialogVisual.Instance.IsAuto = false;
        }
        else
        {
            DialogVisual.Instance.IsSkip = false;
            if (hasSavedInterval)
            {
                DialogVisual.Instance.PicChangeInterval = originalInterval;
                hasSavedInterval = false;
            }
        }
    }

    public bool IsRunning()
    {
        throw new System.NotImplementedException();
    }

    public void StartEffect(string param)
    {
        bool state = GetComponent<Toggle>().isOn;
        if (param == "自动")
        {
            if(!state)
            {
                //DialogVisual.Instance.OnTextDisplayDelay += DialogVisual.Instance.AutoProcceed;
                //DialogVisual.Instance.IsAuto = true;
                force = true;
                GetComponent<Toggle>().isOn = true;
            }
        }

        if (param == "恢复")
        {
            if (state)
            {
                //DialogVisual.Instance.OnTextDisplayDelay -= DialogVisual.Instance.AutoProcceed;
                //DialogVisual.Instance.IsAuto = false;
                force = false;
                GetComponent<Toggle>().isOn = false;
                //state = !state;
            }
        }
    }

    public void PauseEffect()
    {
        throw new System.NotImplementedException();
    }

    public void ContinueEffect()
    {
        throw new System.NotImplementedException();
    }

    public void ResetEffect()
    {
        throw new System.NotImplementedException();
    }
}
