using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Xml;
using System.IO;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using UnityEngine.Video;
using Microsoft.International.Converters.TraditionalChineseToSimplifiedConverter;
using System.Runtime.InteropServices.WindowsRuntime;
using Object = UnityEngine.Object;

[RequireComponent(typeof(ScreenShakeEffect))]
public class DialogVisual : SingleCase<DialogVisual>
{
    private const float AutoTransitionFadeInDuration = 1f;
    private const float AutoTransitionFadeOutDuration = 0.3f;

    private static bool IsAutoTransitionCommand(string value)
    {
        return DialogCGResources.IsAutoTransitionCommand(value);
    }

    private static bool ShouldAutoTransition(DialogNode dialog)
    {
        return IsAutoTransitionCommand(dialog.cg) || IsAutoTransitionCommand(dialog.command);
    }

    [SerializeField] private Ending ending;
    
    public Action<DialogNode> ContentTracker;

    private static readonly Dictionary<string, Sprite> _spriteCache = new Dictionary<string, Sprite>();

    [SerializeField] private bool previewOnly;
    private DialogList _previewDialogList;
    private DialogStatDataSO _previewStatDataOriginal;
    private DialogStatDataSO _previewStatDataCopy;
    private TextAsset _previewDialogFileOriginal;
    private readonly HashSet<int> _previewReadLines = new HashSet<int>();
    private int _previewDialogIndex = -1;
    public bool IsPreviewScene => previewOnly;
    public bool PreviewInputEnabled { get; set; }

    private readonly DialogArtNotice _artNotice = new DialogArtNotice();

    private void LateUpdate()
    {
        _artNotice.Refresh(this);
    }

    private void OnDisable()
    {
        _artNotice.Clear();
        ResetAutoPlay();
        CG.sprite = LoadSprite(DialogCGResources.GetPath("黑屏"));
        ClearDisplayedText();
    }

    /// <summary>
    /// 场景反序列化的占位文字不是有效剧情内容。对话表尚未解析并定位到要显示的行时，
    /// 先清空这些文字，等 Visualize 写入真实台词后再显示。
    /// </summary>
    private void ClearDisplayedText()
    {
        diaName.text = "";
        text.text = "";
    }

    public static Sprite LoadSprite(string path)
    {
        if (string.IsNullOrEmpty(path)) return null;
        if (_spriteCache.TryGetValue(path, out var cached)) return cached;
        var sprite = Resources.Load<Sprite>(path);
        if (sprite != null) _spriteCache[path] = sprite;
        else if (path.StartsWith("Characters/", StringComparison.Ordinal) || path.StartsWith("Backgrounds/", StringComparison.Ordinal))
            Debug.LogError($"[DialogVisual] Sprite not found at Resources/{path}");
        return sprite;
    }

    private IEnumerator LoadSpriteAsync(string path, Action<Sprite> onLoaded)
    {
        if (string.IsNullOrEmpty(path)) { onLoaded?.Invoke(null); yield break; }
        if (_spriteCache.TryGetValue(path, out var cached)) { onLoaded?.Invoke(cached); yield break; }
        var request = Resources.LoadAsync<Sprite>(path);
        yield return request;
        var sprite = request.asset as Sprite;
        if (sprite != null) _spriteCache[path] = sprite;
        else if (path.StartsWith("Characters/", StringComparison.Ordinal) || path.StartsWith("Backgrounds/", StringComparison.Ordinal))
            Debug.LogError($"[DialogVisual] Sprite not found at Resources/{path}");
        onLoaded?.Invoke(sprite);
    }

    public static void ClearSpriteCache()
    {
        /*var usedSprites = new HashSet<Sprite>();
        foreach (var img in Object.FindObjectsOfType<Image>())
        {
            if (img.sprite != null) usedSprites.Add(img.sprite);
        }

        var keysToRemove = new List<string>();
        foreach (var kv in _spriteCache)
        {
            if (!usedSprites.Contains(kv.Value))
                keysToRemove.Add(kv.Key);
        }
        foreach (var key in keysToRemove)
            _spriteCache.Remove(key);*/
        
        _spriteCache.Clear();

        Resources.UnloadUnusedAssets();
    }

    private DialogTree tree = new DialogTree();

    public bool enableFill = false;
    
    public int startLine { get; private set; }

    #region Gets

    public DialogType GetType()
    {
        return tree.ShowDialog().links.Count > 1 ? DialogType.Choice : DialogType.Normal;
    } 
    
    public string GetCG()
    {
        DialogNode dialog = tree.ShowDialog();
        string cg = dialog.cg;
        return cg == "空" || cg == "转场" || ShouldAutoTransition(dialog) ? "" : cg;
    }
    
    public string GetContent()
    {
        return tree.ShowDialog().content;
    }
    
    public string GetBackGround()
    {
        return GetScenePic(GetBackgroundScene(tree.ShowDialog()));
    }

    public string GetNextBackGround()
    {
        if (tree.ShowDialog().links.Count < 1)
        {
            return GetScenePic("对话背景-小平房间");
        }
        return GetScenePic(GetBackgroundScene(tree.ShowNextDialog()));
    }

    public string GetMusic()
    {
        return tree.ShowDialog().music;
    }
    
    public int currentIndex
    {
        get { return tree.ShowDialog().index; }

    }

    #endregion
    
    public Action OnTextDisplayEnd;
    public Action OnTextDisplayDelay;
    public Action OnTextDisplayStart;
    public event Action<string> PreviewEnded;

    public TextAsset dialogFile;
    public string previewFileName;
    public int startIndex;
    public string ProtagonistName;

    private Coroutine TextPrintCor;
    private Coroutine _picProcessCor;
    private Coroutine _soundProcessCor;
    private ScreenShakeEffect _shakeEffect;
    private int _autoTransitionProcessedIndex = -1;
    private readonly Dictionary<int, string> _autoTransitionScenes = new Dictionary<int, string>();
    public float TextPrintInterval
    {
        get => SettingManager.Instance.settings.PrintSpeed / AutoPlaySpeedMultiplier;
    }
    public float TextPrintDuration = 0.05f;

    private float AutoPlaySpeedMultiplier
    {
        get
        {
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            return IsAuto ? GmDebugMenu.DialogAutoPlaySpeedMultiplier : 1f;
#else
            return 1f;
#endif
        }
    }

    public bool PrintOnHold = false;

    private string unclosedTagCache = "";
    private readonly List<string> _tagStack = new List<string>();

    #region PrintTool

    private int CollectFullRichTag(string str, int index)
        {
            int tagStartIndex = index;
            while (index < str.Length && str[index] != '>')
            {
                index++;
                if (index >= str.Length) break;
            }
            
            if (index < str.Length && str[index] == '>')
            {
                string fullTag = str.Substring(tagStartIndex, index - tagStartIndex + 1);
                if (fullTag.Length > 1 && fullTag[1] != '/')
                {
                    _tagStack.Add(fullTag);
                }
                else if (_tagStack.Count > 0)
                {
                    _tagStack.RemoveAt(_tagStack.Count - 1);
                }
                unclosedTagCache = string.Concat(_tagStack);
            }

            if(index + 1 < str.Length && str[index + 1] == '<')
            {
                return CollectFullRichTag(str, index + 1);
            }
            
            return index;
        }
    
    public IEnumerator PrintText(TextMeshProUGUI text, string str, float interval)
        {
            OnTextDisplayStart.Invoke();
    
            int i = 0;
            //string currentString;
            bool isTyping;


            if (!str.StartsWith(text.text))
            {
                text.text = "";
                i = 0;
            }
            else
            {
                i = text.text.Length;
            }

            //Start
            //currentString = "";
            isTyping = true;
            //inRichTag = false;
            //unclosedTagCache = "";
    
            while (i < str.Length)
            {
                while (PrintOnHold)
                {
                    yield return null;
                }
    
                if (!isTyping)
                {
                    continue;
                }

                char currentChar = str[i]; //== '^'? '\n' : str[i];
                if (currentChar == '<')
                {
                    //inRichTag = true;
                    i = CollectFullRichTag(str, i) + 1;
                }
    
                text.text = str.Substring(0, i++);
                float alpha = 0f;
                SetCharacterAlpha(text, i - 2, alpha);
                if(tree.ShowDialog().logger_name == "旁白" && !ending.IsRunning()) SoundsManager.Instance.PlayTypingSfx("文字音效");
                while (alpha < 1f)
                {
                    alpha = Mathf.Clamp01(alpha + (1 / interval) * Time.deltaTime);
                    SetCharacterAlpha(text, i - 2, alpha);
                    yield return null;
                }
    
                //yield return new WaitForSeconds(interval);
            }
    
            text.text = str;
    
    
    
            TextPrintCor = null;
    
    
            OnTextDisplayEnd.Invoke();
            yield return new WaitForSeconds(SettingManager.Instance.settings.AutoPlaySpeed / AutoPlaySpeedMultiplier);
            OnTextDisplayDelay?.Invoke();
    
        }
    
    void SetCharacterAlpha(TextMeshProUGUI tmpText, int charIndex, float alpha)
       {
           // 安全校验：字符索引需在有效范围内
           if (charIndex < 0 || charIndex >= tmpText.textInfo.characterCount)
               return;
   
           TMP_TextInfo textInfo = tmpText.textInfo;
           TMP_CharacterInfo charInfo = textInfo.characterInfo[charIndex];
           int materialIndex = charInfo.materialReferenceIndex; // 字符对应的材质索引
           Color32[] vertexColors = textInfo.meshInfo[materialIndex].colors32; // 顶点颜色数组
   
           // 每个字符由4个顶点组成，需同时修改这4个顶点的Alpha值
           int vertexIndex = charInfo.vertexIndex;
           byte alphaByte = (byte)(alpha * 255); // 转换为0-255的字节值
           vertexColors[vertexIndex + 0].a = alphaByte;
           vertexColors[vertexIndex + 1].a = alphaByte;
           vertexColors[vertexIndex + 2].a = alphaByte;
           vertexColors[vertexIndex + 3].a = alphaByte;
   
           // 标记顶点数据需要更新，让TextMeshPro刷新显示
           tmpText.UpdateVertexData(TMP_VertexDataUpdateFlags.Colors32);
       }

    public void ClearPrint()
    {
        if (TextPrintCor != null)
        {
            StopCoroutine(TextPrintCor);
            TextPrintCor = null;
            
            
            //OnTextDisplayStart.Invoke();
            
            OnTextDisplayDelay?.Invoke();
        }
        OnTextDisplayStart.Invoke();
        text.text = "";
    }
    #endregion    
    
    public float PicChangeInterval = 0.25f;
    public float PicRDoubleTime = 0.3f;
    public float PicRDoubleDistance = 200f;
    public Image PicRAlt { get; private set; }
    private Image _picRClone;
    private Vector3 picROriginalLocalPos;
    private Coroutine doublePicRCor;

    public Image Background;
    public Image Head;

    private Image PicL
    {
        get { return VisualLocator.Instance.foreGround.GetComponent<Image>(); }
    }
    private Image PicR
    {
        get { return VisualLocator.Instance.middleGround.GetComponent<Image>(); }
        set { VisualLocator.Instance.middleGround = value.GetComponent<RectTransform>(); }
    }

    public Image CG;
    
    public TextMeshProUGUI diaName;
    public TextMeshProUGUI text;
    public List<VerticalLayoutGroup> choiceGroup;
    public GameObject choicePrefab;

    public List<Button> choiceList = new List<Button>();

    public bool ForceNoClickSkip = false;
    [SerializeField, Min(0f)] private float autoPlayDelaySeconds = 1f;
    private Coroutine _autoPlayRoutine;
    private bool _autoPlayBlocksInput;
    public ReadDialogHistorySO ReadDialogHistory;
    //public DialogList.DialogAction endAction;

    protected override void Awake()
    {
        base.Awake();
        if (!IsPrimaryInstance) return;

        _shakeEffect = GetComponent<ScreenShakeEffect>();
        if (ReadDialogHistory == null)
        {
            ReadDialogHistory = ScriptableObject.CreateInstance<ReadDialogHistorySO>();
        }
    }

    private void Start()
    {
        if (IsPrimaryInstance)
            ClearDisplayedText();
    }

    public bool monitoringMouse;
    public DialogType currentType;
    public int clickDelay = 0;

    private bool Loaading = false;
    
    public void DialogStart()
    {
        _shakeEffect.ResetEffect();
        StopAllCoroutines();
        ResetAutoPlay();
        ClearDisplayedText();
        skipRoutine = null;
        LoadRoutine = null;
        TextPrintCor = null;
        _picProcessCor = null;
        _soundProcessCor = null;
        _autoTransitionProcessedIndex = -1;
        _endingDialog = false;
        Loaading = true;
        monitoringMouse = false;
        previewFileName = null;
        currentType = DialogType.End;
        if (dialogFile != null)
        {
            tree.BuildTree(dialogFile);
        }


        StartDialog(startIndex);
    }

    public void DialogStart(int skipTo)
    {
        _shakeEffect.ResetEffect();
        StopAllCoroutines();
        ResetAutoPlay();
        ClearDisplayedText();
        _autoTransitionProcessedIndex = -1;
        _endingDialog = false;
        Loaading = true;
        monitoringMouse = false;
        previewFileName = null;
        currentType = DialogType.End;
        if (dialogFile != null)
        {
            tree.BuildTree(dialogFile);
        }
        //Debug.LogWarning("V重载"+startIndex);
        StartDialog(startIndex);
        StartCoroutine(SkipUntil(skipTo));
    }

    private void SoundProcess()
    {
        DialogNode tmp = tree.ShowDialog();

        if (tmp.music == "空")
        {
            SoundsManager.Instance.PauseMusic();
            StartCoroutine(PlaySfxNextFrame(tmp.sfx));
            return;
        }

        if (tmp.music == "")
        {
            StartCoroutine(PlaySfxNextFrame(tmp.sfx));
            return;
        }

        _soundProcessCor = StartCoroutine(SoundProcessAsync(tmp));
    }

    private IEnumerator SoundProcessAsync(DialogNode tmp)
    {
        string musicPath = "Audio/Music/" + tmp.music;
        yield return SoundsManager.Instance.WaitForMusic(musicPath);

        if (SoundsManager.Instance.TryGetPreloadedMusic(musicPath, out AudioClip clip))
        {
            if (SoundsManager.Instance.IsFadingIn)
            {
                // 淡入中：只换 clip，保持淡入协程继续
                SoundsManager.Instance.SetMusicFile(musicPath);
            }
            else if (SoundsManager.Instance.IsFadingOut || SoundsManager.Instance.IsMusicFadedOut)
            {
                // 淡出进行中或已完成：不重启，只预设 clip 供下次主动播放使用
                SoundsManager.Instance.SetMusicFile(musicPath);
            }
            else
            {
                SoundsManager.Instance.PlayMusic(musicPath);
            }
            Loaading = false;
        }
        else
        {
            Debug.LogError($"[DialogVisual] Music not found at Resources/{musicPath} (dialog ID {tmp.index})");
        }

        StartCoroutine(PlaySfxNextFrame(tmp.sfx));
        _soundProcessCor = null;
    }

    private IEnumerator PlaySfxNextFrame(string sfx)
    {
        yield return null;
        var cell = sfx.Split('+');
        if (cell.Length > 0) foreach (string s in cell)
        {
            SoundsManager.Instance.PlaySfx("Audio/SFX/" + s);
        }
    }

    public static string GetScenePic(string name)
    {
        // An empty scene is intentional during the opening black screen.
        if (string.IsNullOrEmpty(name) || name == "空") return null;
        if (name.StartsWith("场景"))
        {
            return "Backgrounds/Scene/" + name;
        }
        if (name.StartsWith("对话背景"))
        {
            return "Backgrounds/DialogBg/" + name;
        }
        else
        {
            return "Backgrounds/DialogBg/对话背景-" + name;
        }
    }
    
    private void UpdateHeadVisibility(DialogNode tmp)
    {
        if (tmp.illustration != "空")
        {
            if (Head.color.a == 0f) Head.GetComponent<PicSwaper>()?.PicShow();
        }
        else
        {
            if (Head.color.a == 1f) Head.GetComponent<PicSwaper>()?.PicHide();
        }
    }

    private void PlayVisualShakes(DialogNode dialog)
    {
        const float defaultShakeDuration = 0.5f;
        const float portraitShakeIntensityScale = 1f;
        const float headShakeIntensityScale = 0.5f;
        bool hasPortrait = dialog.illustration_opponent != "空" && dialog.illustration_opponent != "";
        bool hasHead = dialog.illustration != "空" && dialog.illustration != "";
        string[] commands = dialog.command.Split('+');
        for (int commandIndex = 0; commandIndex < commands.Length; commandIndex++)
        {
            string command = commands[commandIndex].Trim();
            Image target;
            float defaultIntensityScale;
            switch (command)
            {
                case "正立绘抖动":
                    target = hasPortrait ? PicR : null;
                    defaultIntensityScale = portraitShakeIntensityScale;
                    break;
                case "左立绘抖动":
                    target = hasPortrait ? PicRAlt : null;
                    defaultIntensityScale = portraitShakeIntensityScale;
                    break;
                case "右立绘抖动":
                    target = hasPortrait && PicRAlt != null ? PicR : null;
                    defaultIntensityScale = portraitShakeIntensityScale;
                    break;
                case "头像框抖动":
                case "头像抖动":
                    target = hasHead ? Head : null;
                    defaultIntensityScale = headShakeIntensityScale;
                    break;
                default:
                    continue;
            }

            if (target == null)
            {
                Debug.LogWarning($"[DialogVisual] {command} 没有对应的显示对象，请检查本行头像、立绘及双立绘配置 (dialog ID {dialog.index})", this);
                continue;
            }
            if (DialogCommands.TryGetCommandParameter(dialog, commandIndex, out string parameter))
            {
                if (!DialogCommands.TryParseShakeParameter(parameter, defaultShakeDuration, defaultIntensityScale, out float duration, out float intensityScale))
                {
                    Debug.LogError($"[DialogVisual] {command} 的参数“{parameter}”必须是“持续秒数,强度系数”，且两项均为大于或等于 0 的数字 (dialog ID {dialog.index})", this);
                    continue;
                }

                _shakeEffect.Shake(target.rectTransform, duration, intensityScale);
            }
            else
            {
                _shakeEffect.Shake(target.rectTransform, defaultShakeDuration, defaultIntensityScale);
            }
        }
    }

    private void DoublePicR(bool enable, string sprite)
    {
        if (doublePicRCor != null) StopCoroutine(doublePicRCor);
        doublePicRCor = StartCoroutine(DoublePicRRoutine(enable, sprite));
    }

    private IEnumerator DoublePicRRoutine(bool enable, string sprite)
    {
        ForceNoClickSkip = true;
        var picR = PicR;
        if (enable)
        {
            picROriginalLocalPos = picR.transform.localPosition;
            var clone = Instantiate(picR.gameObject, picR.transform.parent);
            clone.transform.localPosition = picROriginalLocalPos;
            PicRAlt = clone.GetComponent<Image>();
            _picRClone = PicRAlt;
            
            var targetPos = picROriginalLocalPos + Vector3.right * PicRDoubleDistance;
            var targetPosAlt = picROriginalLocalPos + Vector3.left * PicRDoubleDistance;
            float t = 0f;
            string picRSpriteBaseName = picR.sprite != null ? picR.sprite.name.Split('-')[0] : "";
            if (!string.IsNullOrEmpty(picRSpriteBaseName) && sprite.Split("+")[1].Split('-')[0] == picRSpriteBaseName)
            {
                Color c = picR.color;
                c.a = 0;
                picR.color = c;
                picR.transform.localPosition = targetPos;
                while (t < 1f)
                {
                    t = Mathf.Clamp01(t + Time.deltaTime / PicRDoubleTime);
                    PicRAlt.transform.localPosition = Vector3.Lerp(picROriginalLocalPos, targetPosAlt, t);
                
                    yield return null;
                
                }
                yield return StartCoroutine(LoadSpriteAsync(DialogCharacterResources.GetBodyPath(sprite.Split("+")[0]), s => { if (s != null) picR.sprite = s; }));
                picR.GetComponent<PicSwaper>()?.PicShow();
            }
            else
            {
                Color c = PicRAlt.color;
                c.a = 0;
                PicRAlt.color = c;
                PicRAlt.transform.localPosition = targetPosAlt;

                // 在移动动画期间并行预加载两张 sprite，动画结束后同步显示
                Sprite preloadedAlt = null;
                Sprite preloadedR = null;
                yield return StartCoroutine(LoadSpriteAsync(DialogCharacterResources.GetBodyPath(sprite.Split("+")[1]), s => preloadedAlt = s));
                yield return StartCoroutine(LoadSpriteAsync(DialogCharacterResources.GetBodyPath(sprite.Split("+")[0]), s => preloadedR = s));

                while (t < 1f)
                {
                    t = Mathf.Clamp01(t + Time.deltaTime / PicRDoubleTime);
                    picR.transform.localPosition = Vector3.Lerp(picROriginalLocalPos, targetPos, t);
                    yield return null;
                }

                if (preloadedAlt != null) PicRAlt.sprite = preloadedAlt;
                PicRAlt.GetComponent<PicSwaper>().PicShow();

                if (preloadedR != null)
                {
                    if (picR.color.a == 0f)
                    {
                        picR.sprite = preloadedR;
                        picR.GetComponent<PicSwaper>()?.PicShow();
                    }
                    else
                    {
                        picR.GetComponent<PicSwaper>()?.PicChange(preloadedR);
                    }
                }
            }

        }
        else
        {
            Image slideTarget = picR;
            if (PicRAlt.sprite != null) if (sprite.Split('-')[0] == PicRAlt.sprite.name.Split('-')[0])
            {
                slideTarget = PicRAlt;
            }

            if (picR == slideTarget)
            {
                _picRClone.GetComponent<PicSwaper>().PicHide();
            }else{
                picR.GetComponent<PicSwaper>().PicHide();
            }

            float t = 0f;
            var startPos = slideTarget.transform.localPosition;
            while (t < 1f)
            {
                t = Mathf.Clamp01(t + Time.deltaTime / PicRDoubleTime);
                slideTarget.transform.localPosition = Vector3.Lerp(startPos, picROriginalLocalPos, t);
                yield return null;
            }
            slideTarget.transform.localPosition = picROriginalLocalPos;

            if (slideTarget != picR)
            {
                picR.transform.localPosition = slideTarget.transform.localPosition;
                picR.sprite = slideTarget.sprite;
                picR.color = slideTarget.color;
            }

            Destroy(_picRClone.gameObject);
            _picRClone = null;
            PicRAlt = null;
        }
        ForceNoClickSkip = false;
        doublePicRCor = null;
    }

    private IEnumerator DoublePicRHideAllRoutine(bool instant = false)
    {
        var picR = PicR;
        var clone = _picRClone;
        var alt = PicRAlt;

        // 立即清空成员，后续帧不再误判为双图状态
        _picRClone = null;
        PicRAlt = null;

        alt.GetComponent<PicSwaper>()?.PicHide();
        if (picR.color.a > 0f) picR.GetComponent<PicSwaper>()?.PicHide();

        if (!instant)
        {
            ForceNoClickSkip = true;
            yield return new WaitForSeconds(PicChangeInterval);
            ForceNoClickSkip = false;
        }

        picR.transform.localPosition = picROriginalLocalPos;
        Destroy(clone.gameObject);
        doublePicRCor = null;
    }

private IEnumerator UpdateOpponentPicAsync(DialogNode tmp, bool instant = false)
    {
        if (tmp.illustration_opponent == "空" || tmp.illustration_opponent == "")
        {
            PicR.color = new Color(1f, 1f, 1f, PicR.color.a);
            if (PicRAlt != null)
            {
                if (doublePicRCor != null) { StopCoroutine(doublePicRCor); doublePicRCor = null; }
                doublePicRCor = StartCoroutine(DoublePicRHideAllRoutine(instant));
            }
            else if (PicR.color.a > 0f)
            {
                PicR.GetComponent<PicSwaper>()?.PicHide();
            }
            yield break;
        }

        if (tmp.illustration_opponent.Contains("+"))
        {
            string[] sprites = tmp.illustration_opponent.Split('+');
            if (PicRAlt == null)
            {
                DoublePicR(true, tmp.illustration_opponent);
                yield return doublePicRCor;
                yield break;
            }
            else
            {
                if (sprites[0].Contains(tmp.logger_name) && !sprites[1].Contains(tmp.logger_name))
                    PicRAlt.color = new Color(.75f, .75f, .75f, PicRAlt.color.a);
                else
                    PicRAlt.color = new Color(1f, 1f, 1f, PicRAlt.color.a);

                Sprite altSprite = null;
                yield return StartCoroutine(LoadSpriteAsync(DialogCharacterResources.GetBodyPath(sprites[1]), s => altSprite = s));
                if (PicRAlt.color.a == 0f)
                {
                    if (altSprite != null) PicRAlt.sprite = altSprite;
                    PicRAlt.GetComponent<PicSwaper>()?.PicShow();
                }
                else
                    PicRAlt.GetComponent<PicSwaper>()?.PicChange(altSprite);
            }

            if (sprites[1].Contains(tmp.logger_name) && !sprites[0].Contains(tmp.logger_name))
                PicR.color = new Color(.75f, .75f, .75f, PicR.color.a);
            else
                PicR.color = new Color(1f, 1f, 1f, PicR.color.a);

            Sprite picRSprite = null;
            yield return StartCoroutine(LoadSpriteAsync(DialogCharacterResources.GetBodyPath(sprites[0]), s => picRSprite = s));
            if (PicR.color.a == 0f)
            {
                if (picRSprite != null) PicR.sprite = picRSprite;
                PicR.GetComponent<PicSwaper>()?.PicShow();
            }
            else
                PicR.GetComponent<PicSwaper>()?.PicChange(picRSprite);
        }
        else
        {
            if (PicRAlt != null)
            {
                DoublePicR(false, tmp.illustration_opponent);
                yield return doublePicRCor;
                yield break;
            }
            PicR.color = new Color(1f, 1f, 1f, PicR.color.a);
            Sprite sprite = null;
            yield return StartCoroutine(LoadSpriteAsync(DialogCharacterResources.GetBodyPath(tmp.illustration_opponent), s => sprite = s));
            if (PicR.color.a == 0f)
            {
                if (sprite != null) PicR.sprite = sprite;
                PicR.GetComponent<PicSwaper>()?.PicShow();
            }
            else
            {
                if (sprite == null) yield break;
                if (instant)
                    PicR.sprite = sprite;
                else
                    PicR.GetComponent<PicSwaper>()?.PicChange(sprite);
            }
        }
    }

    private string GetBackgroundScene(DialogNode dialog)
    {
        return _autoTransitionScenes.TryGetValue(dialog.index, out string scene) ? scene : dialog.scene;
    }

    private IEnumerator UpdateBackgroundAsync(DialogNode tmp, bool instantTransition = false)
    {
        var bgSwaper = Background.GetComponent<PicSwaper>();
        string scene = GetBackgroundScene(tmp);
        string scenePicPath = GetScenePic(scene);
        Sprite scenePic = null;
        yield return StartCoroutine(LoadSpriteAsync(scenePicPath, s => scenePic = s));

        bool spriteChanged = scenePic != null && Background.sprite != null && scenePic.name != Background.sprite.name;

        if (scenePic == null && !string.IsNullOrEmpty(scenePicPath))
        {
            _artNotice.MissingScene(tmp, scene);
            _artNotice.Refresh(this);
            yield break;
        }
        if (tmp.command.Contains("场景弹窗") && scenePic != null)
        {
            bgSwaper?.PicChange(scenePic, 0.5f);
        }
        else if (scenePic != null)
        {
            if (instantTransition)
                bgSwaper?.PicChange(scenePic, 0f);
            else if (tmp.command.Contains(DialogCommands.ScreenWipeTransition))
                bgSwaper?.PicChangeWGradiant(scenePic);
            else
                bgSwaper?.PicChange(scenePic);

            // 结局阅读层最终展示的是 CG（有 CG 时）而不是被 CG 盖住的场景背景。
            if (ending.IsRunning() && !HasCG(tmp))
                ending.SyncBackground(scenePic);
        }

        if (scene.StartsWith("场景") && scenePic != null)
            StatEventCenter.Instance.PicRead(scenePic.name);

        if (spriteChanged)
        {
            _spriteCache.Remove(Background.sprite.name);
            Resources.UnloadUnusedAssets();
        }
    }

    private void ApplyBackgroundSprite(DialogNode sceneDialog, Sprite scenePic)
    {
        string previousSpriteName = Background.sprite != null ? Background.sprite.name : null;
        bool spriteChanged = scenePic != null && previousSpriteName != null && scenePic.name != previousSpriteName;

        // 黑幕期间直接落到目标图，结束背景自身正在运行的旧切图动画，避免旧动画在黑幕后覆盖目标图。
        Background.GetComponent<PicSwaper>().PicShowImmediate();
        Background.sprite = scenePic;

        if (ending.IsRunning())
            ending.SyncBackground(scenePic);

        if (sceneDialog.scene.StartsWith("场景") && scenePic != null)
            StatEventCenter.Instance.PicRead(scenePic.name);

        if (spriteChanged)
        {
            _spriteCache.Remove(previousSpriteName);
            Resources.UnloadUnusedAssets();
        }
    }

    private IEnumerator UpdateBackgroundWithAutoTransitionAsync(DialogNode tmp)
    {
        // 普通背景切换使用独立的滑动协程，先取消它，避免黑幕后旧协程再次写回旧图。
        PPTSwipeShaderGradientEdge.Instance.CancelSwipe();
        bool previousForceNoClickSkip = ForceNoClickSkip;
        ForceNoClickSkip = true;
        try
        {
            DialogNode nextDialog = tree.ShowNextBackgroundDialog(tmp.scene, out List<DialogNode> transitionPath);
            if (nextDialog == null)
            {
                Debug.LogWarning($"[DialogVisual] 自动转场未找到下一张背景 (dialog ID {tmp.index})");
                yield break;
            }

            string nextScenePicPath = GetScenePic(nextDialog.scene);

            Sprite nextScenePic = null;
            yield return StartCoroutine(LoadSpriteAsync(nextScenePicPath, s => nextScenePic = s));
            if (nextScenePic == null)
            {
                _artNotice.MissingScene(tmp, nextDialog.scene);
                _artNotice.Refresh(this);
                Debug.LogError($"[DialogVisual] 自动转场的下一背景不存在：Resources/{nextScenePicPath} (dialog ID {tmp.index})");
                yield break;
            }

            BlackoutTransition blackout = BlackoutTransition.Instance;
            if (blackout == null)
            {
                Debug.LogError("[DialogVisual] 自动转场需要场景中的 BlackoutTransition，当前场景未配置；将立即切换背景。");
                CompleteAutoTransition(nextDialog, nextScenePic, transitionPath);
                yield break;
            }

            bool transitionComplete = false;
            bool backgroundChanged = false;
            blackout.FadeInWithCallback(
                () =>
                {
                    CompleteAutoTransition(nextDialog, nextScenePic, transitionPath);
                    backgroundChanged = true;
                },
                fadeInDuration: AutoTransitionFadeInDuration,
                holdDuration: 0f,
                fadeOutDuration: AutoTransitionFadeOutDuration,
                onComplete: () => transitionComplete = true);

            while (!transitionComplete)
            {
                if (!blackout.IsTransitioning)
                {
                    Debug.LogError($"[DialogVisual] 自动转场在黑幕完成前被中断 (dialog ID {tmp.index})");
                    yield break;
                }
                yield return null;
            }

            if (!backgroundChanged)
                Debug.LogError($"[DialogVisual] 自动转场未能在黑幕期间切换背景 (dialog ID {tmp.index})");
        }
        finally
        {
            ForceNoClickSkip = previousForceNoClickSkip;
        }
    }

    private void CompleteAutoTransition(DialogNode nextDialog, Sprite nextScenePic, List<DialogNode> transitionPath)
    {
        // 中间对白仍继承旧场景，记录已提前切换的背景，直到实际背景行接管。
        foreach (DialogNode dialog in transitionPath)
            _autoTransitionScenes[dialog.index] = nextDialog.scene;

        CG.GetComponent<PicSwaper>().PicHideImmediate();
        ApplyBackgroundSprite(nextDialog, nextScenePic);
    }

    private static bool HasCG(DialogNode dialog)
    {
        return dialog.cg != "空" && dialog.cg != "转场" && !IsAutoTransitionCommand(dialog.cg) && dialog.cg != "";
    }

    private IEnumerator UpdateCGAsync(DialogNode tmp, bool isFirstLine)
    {
        // CG: 只根据 cg 字段决定显示/隐藏
        bool hasCG = HasCG(tmp);
        if (hasCG)
        {
            string cgPath = DialogCGResources.GetPath(tmp.cg);
            var videoClip = Resources.Load<VideoClip>(cgPath);
            if (isFirstLine)
            {
               /* if (CG.color.a == 0f)
                {
                    Color c = CG.color;
                    c.a = 1f;
                    CG.color = c;
                }*/

                if (Head.color.a == 1f)
                {
                    Color c = Head.color;
                    c.a = 0f;
                    Head.color = c;
                }

                if (videoClip == null)
                {
                    Sprite cgSprite = null;
                    yield return StartCoroutine(LoadSpriteAsync(cgPath, s => cgSprite = s));
                    if (cgSprite != null) CG.sprite = cgSprite;
                }
            }

            if (CG.color.a == 0f)
            {
                CG.GetComponent<PicSwaper>()?.PicShow();
                ClearSpriteCache();
            }

            if (videoClip != null)
            {
                CG.GetComponent<PicSwaper>().PicChange(videoClip);
                StatEventCenter.Instance.PicRead("VIDEO_" + tmp.cg);
            }
            else
            {
                Sprite cgSpr = null;
                yield return StartCoroutine(LoadSpriteAsync(cgPath, s => cgSpr = s));
                if (cgSpr != null)
                {
                    CG.GetComponent<PicSwaper>().PicChange(cgSpr);
                    StatEventCenter.Instance.PicRead(tmp.cg);
                    if (tmp.cg == "黑屏")
                    {
                        _spriteCache.Clear();
                        Resources.UnloadUnusedAssets();
                    }
                }
                else
                {
                    _artNotice.MissingCG(tmp);
                    _artNotice.Refresh(this);
                    CG.GetComponent<PicSwaper>().PicHideImmediate();
                    Debug.LogError($"[DialogVisual] CG not found at Resources/{cgPath} (dialog ID {tmp.index}, CG {tmp.cg})");
                }
            }

        }
        else
        {
            if (CG.color.a == 1f)
            {
                CG.GetComponent<PicSwaper>()?.PicHide(0.25f);
                ClearSpriteCache();
            }
        }
    }

    private IEnumerator PicProcessAsync()
    {
        DialogNode tmp = tree.ShowDialog();
        bool isFirstLine = tmp.index == startLine;
        bool isAutoTransition = ShouldAutoTransition(tmp);

        // 自动转场保留当前画面，在全黑时统一隐藏 CG 并更换背景。
        if (!isAutoTransition)
            yield return StartCoroutine(UpdateCGAsync(tmp, isFirstLine));

        // PicR: 只根据 illustration_opponent 字段决定显示/隐藏
        bool hasPicR = tmp.illustration_opponent != "空" && tmp.illustration_opponent != "";

        UpdateHeadVisibility(tmp);
        yield return StartCoroutine(UpdateOpponentPicAsync(tmp, instant: isFirstLine));

        Sprite illustration = null;
        yield return StartCoroutine(LoadSpriteAsync(DialogCharacterResources.GetHeadPath(tmp.illustration), s => illustration = s));
        if (illustration != null)
        {
            var headSwaper = Head.GetComponent<PicSwaper>();
            if (Head.color.a < 0.99f)
            {
                // 强制终止进行中的淡入动画，直接置为完全可见再切图
                Color c = Head.color;
                c.a = 1f;
                Head.color = c;
            }
            headSwaper.PicChange(illustration);
        }
        else if (tmp.illustration != "空" && tmp.illustration != "")
        {
            if (Head.color.a >= 0.99f) Head.GetComponent<PicSwaper>().PicHide();
        }

        // Resolve shake targets after this line has created and positioned both portraits.
        PlayVisualShakes(tmp);

        bool shouldAutoTransition = isAutoTransition && _autoTransitionProcessedIndex != tmp.index;
        if (shouldAutoTransition)
        {
            _autoTransitionProcessedIndex = tmp.index;
            yield return StartCoroutine(UpdateBackgroundWithAutoTransitionAsync(tmp));
        }
        else
            yield return StartCoroutine(UpdateBackgroundAsync(tmp, instantTransition: isFirstLine));

        // ContentTracker 的“结局开始”发生在图片异步更新之前；图片处理完成后
        // 再同步一次，让结局阅读层跟随当前真正显示的 CG/背景，而不是旧背景。
        if (ending.IsRunning())
            ending.SyncBackground(!isAutoTransition && HasCG(tmp) && !_artNotice.CGLoadFailed ? CG.sprite : Background.sprite);
        _picProcessCor = null;
    }

    private IEnumerator DelayAction(Action act, float time)
    {
        yield return new WaitForSeconds(time);
        act.Invoke();
    }

    private void PreloadCurrentAndNextMusic(DialogNode currentDialog)
    {
        PreloadDialogMusic(currentDialog);

        if (currentDialog.type != DialogType.End && currentDialog.links.Count > 0)
        {
            PreloadDialogMusic(tree.ShowNextDialog());
        }
    }

    private void PreloadDialogMusic(DialogNode dialog)
    {
        if (dialog.music != "" && dialog.music != "空")
        {
            SoundsManager.Instance.PreloadMusic("Audio/Music/" + dialog.music);
        }
    }
    
    private void Visualize()
    {

        DialogNode tmp = tree.ShowDialog();
        ResetAutoPlay();
        if (tmp.type == DialogType.End && tmp.content == "")
        {
            // 无内容的 END 节点只是结束标记，不应再占用一次点击或停在画面上。
            EndDialog();
            return;
        }
        _artNotice.BeginLine(IsPreviewMode ? previewFileName : dialogFile.name, tmp, GetBackgroundScene(tmp));
        _artNotice.Refresh(this);
        _shakeEffect.ResetEffect();
        MarkLastLineAsRead();
        _lastShownDialogIndex = tmp.index;
        //Debug.Log(tmp.cg);
        if (TextPrintCor != null) { StopCoroutine(TextPrintCor); TextPrintCor = null; }
        TextPrintCor = StartCoroutine(PrintText(text, tmp.content, TextPrintInterval));

        if (tmp.logger_name != "旁白" && tmp.logger_name != "空") diaName.text = tmp.logger_name;
        else diaName.text = "";
        
        // ContentTracker 先触发（让 FadeInMusic 等 effect 先设置 IsFadingIn），
        // SoundProcess 再执行，才能正确走 SetMusicFile 而非 PlayMusic 分支
        if(ContentTracker != null) ContentTracker.Invoke(tmp);

        PreloadCurrentAndNextMusic(tmp);

        if (_soundProcessCor != null) { StopCoroutine(_soundProcessCor); _soundProcessCor = null; }
        SoundProcess();
        
        if (_picProcessCor != null) { StopCoroutine(_picProcessCor); _picProcessCor = null; }
        _picProcessCor = StartCoroutine(PicProcessAsync());

        if (currentType == DialogType.Normal && DialogCommands.HasAutoPlayCommand(tmp.command))
        {
            float delay = autoPlayDelaySeconds;
            if (DialogCommands.TryGetCommandParameter(tmp, DialogCommands.AutoPlay, out string parameter))
            {
                if (!DialogCommands.TryParseNonNegativeFloat(parameter, out delay))
                {
                    Debug.LogError($"[DialogVisual] 自动播放的参数“{parameter}”必须是大于或等于 0 的秒数 (dialog ID {tmp.index})", this);
                }
                else
                {
                    _autoPlayRoutine = StartCoroutine(AutoPlayAfterDelay(tmp.index, delay));
                }
            }
            else
            {
                _autoPlayRoutine = StartCoroutine(AutoPlayAfterDelay(tmp.index, delay));
            }
        }

        foreach (var ins in GameObject.FindObjectsOfType<ScrollviewAdder>())
        {
            ins.AddPrefab(tmp);
        }
        
    }

    private void Visualize_Choice()
    {
        Visualize();
        //StartCoroutine(DoChoice());
        StartCoroutine(DoChoiceWithPos());
    }

    private IEnumerator DoChoiceWithPos()
    {
        while (TextPrintCor != null)
        {
            yield return null;
        }
        choiceList.Clear();
        List<DialogNode> nodes = tree.ShowChoices();
        int positionIndex = nodes[0].command == "中" ? 1 : 0;
        bool waitChoice = true;
        for (int i = 0; i < nodes.Count; i++)
        {
            if (!nodes[i].CheckAllRequireMents()) continue;
            if (nodes[i].content == "")
            {
                OnButtonClick(i);
                waitChoice = false;
                i = nodes.Count;
                continue;
            }
        }
        
        if (waitChoice && skipLoading)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (!nodes[i].CheckAllRequireMents()) continue;
                OnButtonClick(i);
                yield break;
            }

            Debug.LogError("[DialogVisual] 自动跳过时没有可用选项；锁定选项不会被自动选择。");
            yield break;
        }

        if(waitChoice) for(int i = 0; i < nodes.Count; i++)
        {
            bool requirementsMet = nodes[i].CheckAllRequireMents();
            if (!requirementsMet && nodes[i].requirementBehavior == ChoiceRequirementBehavior.Hide) continue;
            GameObject ins = Instantiate(choicePrefab, choiceGroup[positionIndex].transform);
            TextMeshProUGUI tx = ins.GetComponentInChildren<TextMeshProUGUI>();
            if (tx != null)
            {
                tx.text = nodes[i].content;
                if (!requirementsMet)
                    tx.color = new Color(0.55f, 0.55f, 0.55f, tx.color.a);
            }
            int index = i;
            choiceList.Add(ins.GetComponent<Button>());
            if (requirementsMet)
                choiceList.Last().onClick.AddListener(() =>
                {
                    OnButtonClick(index);
                    clickDelay++;
                });
            else
                choiceList.Last().onClick.AddListener(() => OnLockedChoiceClick(index));

        }
    }

    void OnButtonClick(int index)
    {
        currentType = tree.Proceed(index);
        if (currentType != DialogType.Choice)
        {
            Visualize();
        }
        else
        {
            //Visualize();
            Visualize_Choice();
        }
        for (int i = 0; i < choiceList.Count; i++)
        {
            choiceList[i].onClick.RemoveAllListeners();
            Destroy(choiceList[i].gameObject);
        }
    }

    void OnLockedChoiceClick(int index)
    {
        currentType = tree.ProceedLockedChoice(index);
        if (currentType != DialogType.Choice)
        {
            Visualize();
        }
        else
        {
            Visualize_Choice();
        }
        for (int i = 0; i < choiceList.Count; i++)
        {
            choiceList[i].onClick.RemoveAllListeners();
            Destroy(choiceList[i].gameObject);
        }
        clickDelay++;
    }

    public bool index_debug;

    public int debugstart;
    private int _lastShownDialogIndex = -1;

    // GM 跳段可能越过“内容渐出”。标题层与对话框共用画布，换段时先还原，再执行目标行指令。
    private void ResetTitlePresentation()
    {
        foreach (var title in transform.root.GetComponentsInChildren<ForcePlayEffect>(true))
            title.ResetEffect();
    }

    public void StartDialog(int startIndex)
    {
        if (startIndex < 0 || startIndex >= tree.Count)
        {
            string sheetName = IsPreviewMode ? previewFileName : (dialogFile != null ? dialogFile.name : "");
            throw new System.ArgumentOutOfRangeException(
                nameof(startIndex),
                startIndex,
                $"剧情表“{sheetName}”的起始行下标无效，共 {tree.Count} 个节点。");
        }

        ResetTitlePresentation();
        _artNotice.Clear();
        ClearDisplayedText();
        _autoTransitionScenes.Clear();
        _autoTransitionProcessedIndex = -1;
        ClearSpriteCache();
        _lastShownDialogIndex = -1;
        for (int i = 0; i < choiceList.Count; i++)
        {
            if (choiceList[i] != null)
            {
                choiceList[i].onClick.RemoveAllListeners();
                Destroy(choiceList[i].gameObject);
            }
        }
        choiceList.Clear();
        foreach (var ins in GameObject.FindObjectsOfType<ScrollviewAdder>())
        {
            ins.Clear();
        }
        if (index_debug) tree.StartTree(debugstart);
        else tree.StartTree(startIndex);
        // startLine 与 DialogNode.index 一样使用 CSV 的 1 基节点 ID，供 PicProcess 判断首行。
        startLine = tree.ShowDialog().index;
        // GM 跳转或读档可能直接落在选项提示行，此时不会经过 Proceed()。
        currentType = GetType();
        if (currentType == DialogType.Choice)
            StartCoroutine(LateAction(Visualize_Choice));
        else
            StartCoroutine(LateAction(Visualize));
        
        monitoringMouse = true;
    }

    private IEnumerator LateAction(Action act)
    {
        yield return null;
        act.Invoke();
    }
    
    private bool _endingDialog = false;

    private bool IsPreviewMode => !string.IsNullOrEmpty(previewFileName);

    private void EndDialog()
    {
        if (previewOnly && !IsPreviewMode) return;
        if (_endingDialog) return;
        _artNotice.Clear();
        _endingDialog = true;
        ResetAutoPlay();
        ResetTitlePresentation();

        MarkLastLineAsRead();
        // Preview completion returns to the editor without invoking gameplay events.
        if (IsPreviewMode)
        {
            string command = tree.ShowDialog().command;
            string fileName = previewFileName;
            StopPreview();
            PreviewEnded?.Invoke(string.IsNullOrEmpty(command) ? fileName : command);
            return;
        }

        SoundsManager.Instance.ClearMusicClip();

        //Debug.LogWarning(tree.ShowDialog().index);
        monitoringMouse = false;
        if(skipRoutine != null)
        {
            StopCoroutine(skipRoutine);
            skipRoutine = null;
        }
        var x = GameObject.FindObjectOfType<DiaPlayer>();
        if (x != null) x.enabled = true;
        DialogList.Instance.InvokeEndAct(tree.ShowDialog().command == "" ? dialogFile.name : tree.ShowDialog().command);
    }

    /// <summary>
    /// 强制结束当前对话（供测试用，如 F2 跳过）
    /// </summary>
    public void ForceEndDialog()
    {
        EndDialog();
    }

    public bool CanGmSkipCurrentSegment => monitoringMouse && !_endingDialog;

    /// <summary>
    /// GM 沿当前剧情路径跳转：存在选项时停在选项前一条，否则跳到路径结束节点。
    /// 中间节点不会被执行，因此也不会结算其中配置的数值变化。
    /// </summary>
    public void GmSkipCurrentSegment()
    {
        if (!CanGmSkipCurrentSegment)
            throw new InvalidOperationException("[GM] 当前没有正在播放的剧情，无法跳过剧情段。");

        int previousDialogIndex = tree.ShowDialog().index;
        int targetNodePosition = tree.GetGmSkipTargetPosition(out bool stopsBeforeChoice);

        _shakeEffect.ResetEffect();
        StopAllCoroutines();
        ResetAutoPlay();
        skipRoutine = null;
        LoadRoutine = null;
        TextPrintCor = null;
        _picProcessCor = null;
        _soundProcessCor = null;
        _autoTransitionProcessedIndex = -1;
        ForceNoClickSkip = false;

        if (skipLoading)
        {
            ShowBigPic.Instance.Hide();
            skipLoading = false;
        }

        _endingDialog = false;
        StartDialog(targetNodePosition);
        clickDelay++;

        string targetDescription = stopsBeforeChoice ? "选项前一条" : "当前路径结束节点";
        Debug.Log($"[GM] 已从剧情节点 {previousDialogIndex} 跳到{targetDescription} {tree.ShowDialog().index}。");
    }

    private IEnumerator WaitForNoClickSkip()
    {
        while (ForceNoClickSkip)
        {
            yield return null;
        }
        AutoProcceed();
    }

    private IEnumerator AutoPlayAfterDelay(int dialogIndex, float delay)
    {
        _autoPlayBlocksInput = true;
        yield return new WaitForSeconds(delay);

        // Skip and choice flows may have moved on while this line was waiting.
        if (tree.ShowDialog().index != dialogIndex)
        {
            _autoPlayBlocksInput = false;
            _autoPlayRoutine = null;
            yield break;
        }

        _autoPlayBlocksInput = false;
        _autoPlayRoutine = null;
        AutoProcceed();
    }

    private void ResetAutoPlay()
    {
        if (_autoPlayRoutine != null)
            StopCoroutine(_autoPlayRoutine);
        if (_autoAdvanceWaitRoutine != null)
            StopCoroutine(_autoAdvanceWaitRoutine);

        _autoPlayRoutine = null;
        _autoAdvanceWaitRoutine = null;
        _autoPlayBlocksInput = false;
    }

    private Coroutine _autoAdvanceWaitRoutine;

    private bool IsAutoAdvanceBlocked()
    {
        if (IsPause || IsHistory || IsUIHidden) return true;
        return !previewOnly && SaveSystem.Instance != null && SaveSystem.Instance.saveRoutine != null;
    }

    private IEnumerator WaitForAutoAdvanceUnblocked(DialogNode waitingNode)
    {
        while (IsAutoAdvanceBlocked())
            yield return null;
        while (_picProcessCor != null)
            yield return null;

        _autoAdvanceWaitRoutine = null;
        if (!monitoringMouse || _endingDialog || tree.ShowDialog() != waitingNode)
            yield break;

        AutoProcceed();
    }
    
    /// <summary>
    /// 供 HotKeyManager onPressed 绑定：等价于鼠标左键点击前进，含跳过打印逻辑。
    /// </summary>
    public void ClickAdvance()
    {
        if (previewOnly && (!IsPreviewMode || !PreviewInputEnabled)) return;
        if (!previewOnly && SaveSystem.Instance.saveRoutine != null) return;
        if (skipLoading) return;
        if (IsSkip) return;
        if (IsHistory) return;
        if (IsAuto) return;
        if (ForceNoClickSkip || _autoPlayBlocksInput) return;
        if (!monitoringMouse) return;
        if (clickDelay > 0) { clickDelay--; return; }
        if (IsPause) return;
        if (IsUIHidden) return;

        if (TextPrintCor != null)
        {
            StopCoroutine(TextPrintCor);
            TextPrintCor = null;
            text.text = tree.ShowDialog().content;
            OnTextDisplayEnd.Invoke();
            OnTextDisplayDelay?.Invoke();
            if (!enableFill) return;
        }

        if (_picProcessCor != null) return;

        if (currentType == DialogType.Normal)
        {
            currentType = tree.Proceed();
            if (currentType != DialogType.Choice)
                Visualize();
            else
                Visualize_Choice();
        }
        else if (currentType == DialogType.Choice)
        {
        }
        else if (currentType == DialogType.End)
        {
            EndDialog();
        }
    }

    public void AutoProcceed()
    {
        if (previewOnly && !IsPreviewMode) return;
        if (IsAutoAdvanceBlocked())
        {
            if (_autoAdvanceWaitRoutine == null)
                _autoAdvanceWaitRoutine = StartCoroutine(WaitForAutoAdvanceUnblocked(tree.ShowDialog()));
            return;
        }
        if (_picProcessCor != null) return;
        if (ForceNoClickSkip)
        {
            StartCoroutine(WaitForNoClickSkip());
            return;
        }
        if (TextPrintCor != null)
        {
            StopCoroutine(TextPrintCor);
            
            TextPrintCor = null;
            DialogNode tmp = tree.ShowDialog();
            text.text = tmp.content;
        }
        //Debug.LogWarning(currentType);
        if (currentType == DialogType.Normal)
        {
            currentType = tree.Proceed();
            //Debug.LogWarning(currentType);
            if (currentType != DialogType.Choice)
            {
                
                Visualize();
            }
            else
            {
                //Visualize();
                Visualize_Choice();
            }
        }
        else if (currentType == DialogType.Choice)
        {

        }
        else if (currentType == DialogType.End)
        {
            EndDialog();
        }
    }

    public bool IsAuto = false;
    public bool IsSkip = false;
    public bool IsHistory = false;

    public bool IsPause = false;
    public bool IsUIHidden = false;

    private Coroutine skipRoutine;

    private bool skipLoading = false;
    private Coroutine LoadRoutine;
    public Action OnSkipLoadingEnds;

    public bool CanStartSkipAtCurrentLine()
    {
        if (SettingManager.Instance == null || SettingManager.Instance.settings == null)
        {
            return true;
        }

        if (!SettingManager.Instance.settings.OnlySkipReadDialog)
        {
            return true;
        }

        return HasShownCurrentDialogLine();
    }

    private bool HasShownCurrentDialogLine()
    {
        if (IsPreviewMode)
        {
            return _previewReadLines.Contains(currentIndex)
                || (_previewDialogIndex >= 0 && ReadDialogHistory != null
                    && ReadDialogHistory.HasShown(_previewDialogIndex, currentIndex));
        }

        if (ReadDialogHistory == null)
        {
            return true;
        }

        return ReadDialogHistory.HasShown(DialogList.Instance.currentIndex, currentIndex);
    }

    private void MarkLastLineAsRead()
    {
        if (_lastShownDialogIndex < 0) return;
        if (IsPreviewMode)
            _previewReadLines.Add(_lastShownDialogIndex);
        else
            ReadDialogHistory?.MarkAsShown(DialogList.Instance.currentIndex, _lastShownDialogIndex);
    }

    private IEnumerator SkipUntil(int index)
    {
        skipLoading = true;
        ShowBigPic.Instance.Show("黑屏");
        
        while (tree.ShowDialog().index < index)
        {
            //Debug.LogWarning("跳转中"+tree.ShowDialog().index + "|" + index);
            yield return null;
        }

        ShowBigPic.Instance.Hide();
        skipLoading = false;
        OnSkipLoadingEnds?.Invoke();
    }
    
    private IEnumerator Skip()
    {
        while (true)
        {
            yield return new WaitUntil(() => _picProcessCor == null);

            if (!IsSkip || !CanStartSkipAtCurrentLine())
            {
                IsSkip = false;
                skipRoutine = null;
                yield break;
            }

            if (!ForceNoClickSkip)
            {
                if (TextPrintCor != null)
                {
                    StopCoroutine(TextPrintCor);
                    TextPrintCor = null;
                    DialogNode tmp = tree.ShowDialog();
                    text.text = tmp.content;
                    OnTextDisplayEnd.Invoke();
                    OnTextDisplayDelay?.Invoke();
                }
                else if (currentType == DialogType.Normal)
                {
                    currentType = tree.Proceed();
                    if (currentType != DialogType.Choice)
                    {
                        Visualize();
                    }
                    else
                    {
                        //Visualize();
                        Visualize_Choice();
                    }
                }
                else if (currentType == DialogType.Choice)
                {

                }
                else if (currentType == DialogType.End)
                {
                    EndDialog();
                }
            }
            yield return new WaitForSeconds(0.1f);

        }
    }
    
    private bool CheckClick()
    {
        if (previewOnly && (!IsPreviewMode || !PreviewInputEnabled)) return false;
        if (!previewOnly && SaveSystem.Instance.saveRoutine != null)
        {
            return false;
        }
        
        
        if (skipLoading)
        {
            if (LoadRoutine == null)
            {
                LoadRoutine =  StartCoroutine(Skip());
            }

            return false;
        }
        else
        {
            if (LoadRoutine != null)
            {
                StopCoroutine(LoadRoutine);
                LoadRoutine = null;
            }
        }

        
        if (IsSkip)
        {
            if (skipRoutine == null)
            {
                skipRoutine =  StartCoroutine(Skip());
            }

            return false;
        }
        else
        {
            if (skipRoutine != null)
            {
                StopCoroutine(skipRoutine);
                skipRoutine = null;
            }
        }
        if (IsHistory) { return false; }
        if (IsAuto) return false;
        if (ForceNoClickSkip || _autoPlayBlocksInput) return false;
        if (!monitoringMouse) return false;
        if (!Input.GetKeyUp(KeyCode.Mouse0)) return false;
        if (clickDelay > 0) { clickDelay--; return false; }
        if (IsPause) return false;
        if (IsUIHidden) return false;
        return true;
    }
    
    private void Update()
    {
        if (!CheckClick()) return;
        
        if (TextPrintCor != null)
        {
            StopCoroutine(TextPrintCor);
            TextPrintCor = null;
            DialogNode tmp = tree.ShowDialog();
            text.text = tmp.content;
            OnTextDisplayEnd.Invoke();
            OnTextDisplayDelay?.Invoke();
            if(!enableFill) return;
        }
        
        if (_picProcessCor != null) return;
        
        if (currentType == DialogType.Normal)
        {
            currentType = tree.Proceed();
            if (currentType != DialogType.Choice)
            {
                Visualize();
            }
            else
            {
                //Visualize();
                Visualize_Choice();
            }
        }
        else if (currentType == DialogType.Choice)
        {

        }
        else if (currentType == DialogType.End)
        {
            EndDialog();
        }
    }
    /// <summary>
    /// 停止预览输入和临时数值；场景及效果的重建由 DialogPreviewManager 负责。
    /// </summary>
    public void StopPreview()
    {
        if (!IsPreviewMode) return;
        _artNotice.Clear();

        _shakeEffect.ResetEffect();
        StopAllCoroutines();
        skipRoutine = null;
        LoadRoutine = null;
        TextPrintCor = null;
        _picProcessCor = null;
        _soundProcessCor = null;
        _autoTransitionProcessedIndex = -1;
        _autoTransitionScenes.Clear();
        ResetAutoPlay();
        monitoringMouse = false;
        skipLoading = false;
        IsSkip = false;
        IsAuto = false;
        IsHistory = false;
        IsPause = false;
        IsUIHidden = false;
        PrintOnHold = false;
        ForceNoClickSkip = false;
        currentType = DialogType.End;
        _lastShownDialogIndex = -1;
        _tagStack.Clear();
        unclosedTagCache = "";

        foreach (AutoButton button in transform.root.GetComponentsInChildren<AutoButton>(true))
        {
            Toggle toggle = button.GetComponent<Toggle>();
            if (toggle.isOn) toggle.isOn = false;
        }
        foreach (HistoryButton button in transform.root.GetComponentsInChildren<HistoryButton>(true))
        {
            Toggle toggle = button.GetComponent<Toggle>();
            if (toggle.isOn) toggle.isOn = false;
        }
        clickDelay = 0;

        ClearPreviewChoices();
        DestroyPreviewDoublePortrait();
        ReleasePreviewData();

        if (SoundsManager.Instance != null)
        {
            SoundsManager.Instance.ResetMusic();
            SoundsManager.Instance.ClearMusicClip();
            SoundsManager.Instance.StopAllSfxImmediate();
        }

        diaName.text = "";
        text.text = "";
        previewFileName = null;
        _endingDialog = false;
        Loaading = false;
        ClearSpriteCache();
    }

    public void StartPreviewFromText(string csvText, bool isMiddle, string fileName)
    {
        if (!previewOnly)
            throw new InvalidOperationException("StartPreviewFromText 只能在配置了 previewOnly 的预览场景中运行。");
        if (IsPreviewMode)
            throw new InvalidOperationException("重新预览前必须重建预览场景。");

        DialogList dialogList = DialogList.Instance;
        if (dialogList == null || dialogList.statData == null)
            throw new InvalidOperationException("预览场景缺少 DialogList 或 DialogStatDataSO，无法模拟游戏中的剧情数值。");

        _previewDialogList = dialogList;
        _previewDialogFileOriginal = dialogFile;

        _endingDialog = false;
        Loaading = true;
        monitoringMouse = false;
        previewFileName = fileName;
        _previewDialogIndex = dialogList.dialogs.FindIndex(dialog => dialog.name == fileName);
        _previewReadLines.Clear();
        currentType = DialogType.End;
        try
        {
            dialogFile = null;
            _previewStatDataOriginal = dialogList.statData;
            _previewStatDataCopy = Instantiate(_previewStatDataOriginal);
            _previewStatDataCopy.LoadFromEntries(_previewStatDataOriginal.GetAllEntries());
            dialogList.statData = _previewStatDataCopy;

            tree.BuildTreeFromText(csvText);
            StartDialog(0);
            PicRSetMiddleEffect.Instance.StartEffect(isMiddle);
        }
        catch
        {
            StopPreview();
            throw;
        }
    }

    private void ReleasePreviewData()
    {
        if (_previewDialogList == null && _previewStatDataCopy == null) return;
        if (_previewStatDataCopy != null)
        {
            // Scene teardown can destroy DialogList before this component.
            if (_previewDialogList != null)
                _previewDialogList.statData = _previewStatDataOriginal;
            Destroy(_previewStatDataCopy);
            _previewStatDataCopy = null;
            _previewStatDataOriginal = null;
        }
        _previewDialogList = null;
        dialogFile = _previewDialogFileOriginal;
        _previewDialogFileOriginal = null;
    }

    protected override void OnDestroy()
    {
        ReleasePreviewData();
        base.OnDestroy();
    }

    private void ClearPreviewChoices()
    {
        for (int i = 0; i < choiceList.Count; i++)
        {
            Button choice = choiceList[i];
            if (choice == null) continue;
            choice.onClick.RemoveAllListeners();
            choice.gameObject.SetActive(false);
            Destroy(choice.gameObject);
        }

        choiceList.Clear();
    }

    private void DestroyPreviewDoublePortrait()
    {
        Image clone = _picRClone != null ? _picRClone : PicRAlt;
        if (clone != null)
        {
            clone.gameObject.SetActive(false);
            Destroy(clone.gameObject);
        }

        _picRClone = null;
        PicRAlt = null;
        doublePicRCor = null;
    }

    /// <summary>
    /// 重置静态状态（由 StaticStateResetManager 在存读档时调用）
    /// </summary>
    public static void ResetStaticState()
    {
        _spriteCache.Clear();  // readonly 字段只能清空，不能赋值
        Debug.Log("[DialogVisual] 静态状态已重置: _spriteCache已清空");
    }
}
