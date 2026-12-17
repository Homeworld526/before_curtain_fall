using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using GameSystem;
using System.Collections;
using TMPro;
using UnityEngine.EventSystems;

public class JobManager : MonoBehaviour
{
    private const string WorkCgResourceDirectory = "CG/WorkCG";
    private const float WorkEventDialogScale = 2f;
    private const float WorkEventChoiceTextVerticalOffset = 40f;
    private const float WorkEventResultTextWidth = 620f;
    private const float WorkEventResultTextHeight = 190f;
    private const float WorkEventResultTextVerticalOffset = -35f;
    private const int WeeklyCgCount = 3;

    #region 单例
    public static JobManager Instance { get; private set; }
    #endregion

    private StatEventCenter _statEventCenter;

    #region 工作数据结构
    public Dictionary<string, JobData> _allJobs = new Dictionary<string, JobData>();
    public Dictionary<string, JobData> _allcharJobs = new Dictionary<string, JobData>();
    private List<CGInfo> actCG = new List<CGInfo>();
    public JobListManager JobListManager;
    
    private struct CGInfo
    {
        public string imageName;
        public string jobName;
        public string npcName;
        public bool isCharJob;
        public int randomIndex; // 随机索引（1-3）
        public int dayIndex;
        public int scheduleIndex;
        public int jobInstanceId;
    }
    public jobLogManager jobLogManager;
    private JobData[] actjobs = new JobData[21]; // 使用固定长度数组，null表示空位
    private List<string> levelUpJobs = new List<string>();
    private List<string> performedCharJobs = new List<string>(); // 记录本周执行的角色打工
    private readonly Dictionary<string, int> settlementAffectionDeltas = new Dictionary<string, int>();
    private readonly List<string> settlementAffectionCharacters = new List<string>();
    private JobData _lyingFlatJob; // 躺平打工数据缓存

    private struct PendingWorkEvent
    {
        public string jobName;
        public int jobInstanceId;
        public string npcName;
        public bool isCharacterWorkEvent;
        public WorkEventData workEvent;
        public int proficiencyLevel;
        public int affectionLevel;
        public int jobRewardTotal;
    }

    private sealed class WeeklyWorkEventCandidate
    {
        public JobData job;
        public readonly List<string> eligibleEventIds = new List<string>();
        public int proficiencyLevel;
        public int affectionLevel;
        public int jobRewardTotal;
    }

    private enum ConfirmDialogMode
    {
        WorkExecution,
        WorkEventChoice,
        WorkEventResult
    }

    private enum WorkEventOptionIndex
    {
        Option1,
        Option2,
        Option3
    }

    private readonly Queue<PendingWorkEvent> _pendingWorkEvents = new Queue<PendingWorkEvent>();
    private int _pendingBackboneDelta;
    private bool _settlementApplied;
    private ConfirmDialogMode _confirmDialogMode;
    private PendingWorkEvent _activeWorkEvent;
    private bool _isWaitingForActiveWorkEvent;
    
    // 小图片图集缓存（合并两个图集到一个字典）
    private static Dictionary<string, Sprite> _smallSpriteDict;
    
    // 当前选中的小图片名称
    private string currentLeftSpriteName = "";
    private string currentRightSpriteName = "";
    #endregion

    #region 时间系统
    public int currentWeek = 1;
    public const int MAX_WEEKS = 13;
    public DayOfWeek currentDay;
    public TimeSlot currentTimeSlot = TimeSlot.Morning;
    public int totalDays = 0;
    private int usedDaysInWeek = 0;
    private readonly System.DateTime startDate = new System.DateTime(2026, 10, 15);
    public System.DateTime CurrentGameDate => startDate.AddDays(totalDays);
    #endregion

    #region 核心数值
    public long totalDebt = 300000;
    public long currentMoney = 3000;
    public int totalApUsed = 0;
    public int totalChar;
    private int totalReward = 0;
    private LuckType settledLuck; // 结算时保存的运势（用于结算面板显示）

    /// <summary>
    /// 增加金钱
    /// </summary>
    /// <param name="amount">金额（正数增加，负数减少）</param>
    public void AddMoney(long amount)
    {
        currentMoney += amount;
        updateUI();
    }

    /// <summary>
    /// 设置金钱
    /// </summary>
    /// <param name="amount">金额</param>
    public void SetMoney(long amount)
    {
        currentMoney = amount;
        updateUI();
    }
    #endregion

    
    #region UI根节点
    [Header("UI配置")]
    public Transform uiRoot;
    
    [Header("BGM配置")]
    public string workBgmPath = "Audio/Music/打工BGM";
    
    private readonly Dictionary<string, GameObject> _uiCache = new Dictionary<string, GameObject>();
    #endregion

    #region 运势系统
    public enum LuckType { 吉, 平, 晦 }
    public LuckType currentLuck;

    private GameObject luckTipPanel;
    private TextMeshProUGUI luckText;
    private PrayLuck prayLuck;
    #endregion

    #region UI引用
    private Button workbut;
    private Image CG;
    private Image leftSmallImage;
    private Image rightSmallImage;
    private Button SwitchBut;
    private GameObject SwitchButCue;
    private Button normalBut;
    private GameObject normalButCue;
    private Button charWorkBut;
    private GameObject charWorkButCue;
    private GameObject workUI;
    private GameObject workCGUI;
    private TextMeshProUGUI moneyText;
    private TextMeshProUGUI weekText;
    private TextMeshProUGUI monthText;
    private Button clearAllJobsBtn;
    private Button testPlayAllSmallTalksBtn;
    private Button testAdvanceDayBtn;
    
    private string previousBgmPath;

    private GameObject SettlementPanel;
    private Button CloseSettlementBtn;
    private TextMeshProUGUI settlementTitleText;
    private TextMeshProUGUI rewardText;
    private TextMeshProUGUI levelUpText;
    private TextMeshProUGUI livingCostText;
    private TextMeshProUGUI remainingMoneyText;
    private ScrollRect settlementScrollRect;
    private RectTransform settlementContent;
    private RectTransform settlementViewport;
    private RectTransform settlementAffectionRow;
    private TextMeshProUGUI settlementAffectionText;

    private const float SettlementViewportHeight = 330f;
    private const float SettlementRowMinHeight = 56.5369f;
    private const float SettlementAffectionValueWidth = 430f;

    private GameObject jobDetailPanel;
    private Text jobDetailTitle;
    private Text jobDetailText;
    private TextMeshProUGUI jobDetailDescription;
    private TextMeshProUGUI jobDetailCondition;
    private Image jobDetailConditionBg;
    private Image jobDetailImage;
    private Image jobDetailExpressionImage;
    private Vector2 jobDetailImageOriginalSize; // 保存 jobDetailImage 的原始尺寸

    private Button closeWorkBtn;
    private Button switchToMapBtn;
    private Button skipCGBtn; // 跳过CG按钮
    
    [Header("小剧场跳过按钮")]
    public Button skipSmallTalkBtn; // 跳过小剧场按钮（手动引用）
    
    private int _originalSkipBtnSortingOrder = 0;
    private Transform _skipSmallTalkBtnOriginalParent;
    private Vector3 _skipSmallTalkBtnOriginalLocalPosition;

    private GameObject confirmDialogPanel;
    private TextMeshProUGUI confirmDialogText;
    private Button confirmYesBtn;
    private Button confirmNoBtn;
    private Button confirmThirdBtn;
    private TextMeshProUGUI confirmYesButtonText;
    private TextMeshProUGUI confirmNoButtonText;
    private TextMeshProUGUI confirmThirdButtonText;
    private Image confirmYesButtonIcon;
    private Image confirmNoButtonIcon;
    private Image confirmThirdButtonIcon;
    private Button confirmDialogDismissButton;
    private readonly Dictionary<Graphic, bool> workEventResultRaycastTargets = new Dictionary<Graphic, bool>();
    private bool hasCachedConfirmationButtonPositions;
    private Vector2 confirmYesButtonOriginalPosition;
    private Vector2 confirmNoButtonOriginalPosition;
    private Vector2 confirmThirdButtonOriginalPosition;
    private bool hasCachedConfirmDialogTextPosition;
    private Vector2 confirmDialogTextOriginalPosition;
    private Vector2 confirmDialogTextOriginalSize;

    //private GameObject workBackground;
    //public float moveRange = 30f;
    //public float moveSpeed = 0.5f;
    //private Vector3 bgOriginPos;
    private float bgMoveTimer;
    
    private TextMeshProUGUI reflectionText;
    public float typingSpeed = 0.1f;

    private GameObject progressBarParent;
    private Image playerIcon;
    public Vector2 playerOffset = new Vector2(10, -10);
    public float fadeDelay = 0.5f;
    public float playerMoveDuration = 0.3f;
    public float playerAnimInterval = 0.2f;
    public float fadedAlpha = 0.4f;

    private GameObject decorationParent;
    public Color decorationInactiveColor = new Color(0xBD / 255f, 0xA3 / 255f, 0x63 / 255f);
    public Color decorationActiveColor = Color.white;

    private int currentProgress = 0;
    private List<LittleCGItem> cgItems = new List<LittleCGItem>();
    private Sprite[] playerSprites = new Sprite[3];
    private int currentPlayerSpriteIndex = 0;
    private float playerAnimTimer = 0;
    private List<Image> decorationImages = new List<Image>();
    #endregion

    #region 内部状态
    public bool isShow = false;
    private bool isNormalHover = false;
    private bool isCharHover = false;
    private Coroutine smallImageAnimCoroutine;
    private Coroutine reflectionTextCoroutine;
    private Coroutine weeklyCgFadeCoroutine;
    private bool isPlayingCG = false;
    private bool isShowingCharacterJobs = false; // 当前是否显示角色打工标签页
    private bool _hasSavedPreviousBgm = false; // 是否已保存之前的BGM
    private bool _isFirstSwitchButCueShown = false; // SwitchBut是否第一次显示过Cue
    private bool _skipCGRequested = false; // 是否请求跳过CG

    private DayOfWeek _savedDay = DayOfWeek.Sun;
    private TimeSlot _savedTimeSlot = TimeSlot.Morning;
    private int _savedTotalApUsed = 0;
    #endregion

    #region 生命周期
    private void Awake()
    {
        if (Instance == null)
        {
            Instance = this;
            // workscene runs the job system without the dialog event center.
            _statEventCenter = FindObjectOfType<StatEventCenter>();
            if (_statEventCenter != null)
                _statEventCenter.onStatChange += OnStatChanged;
        }
        else
        {
            Destroy(gameObject);
            return;
        }
        
        AutoBindUIReferences();
    }
    
    private void OnDestroy()
    {
        if (_statEventCenter != null)
            _statEventCenter.onStatChange -= OnStatChanged;

        // 清空静态变量，避免指向已销毁的对象
        if (Instance == this)
        {
            Instance = null;
        }
    }

    private void OnStatChanged(string statName, int value)
    {
        if (statName == "现金")
            AddMoney(value);
    }
    
    private void OnEnable()
    {
    }
    
    private void AutoBindUIReferences()
    {
        if (uiRoot == null) return;

        _uiCache.Clear();
        Transform[] allChildTrans = uiRoot.GetComponentsInChildren<Transform>(true);
        foreach (var t in allChildTrans)
        {
            if (!_uiCache.ContainsKey(t.name))
            {
                _uiCache.Add(t.name, t.gameObject);
            }
        }

        workbut = GetComp<Button>("workbut");
        CG = GetComp<Image>("workCG");
        leftSmallImage = GetComp<Image>("leftSmallImage");
        rightSmallImage = GetComp<Image>("rightSmallImage");
        SwitchBut = GetComp<Button>("SwitchBut");
        SwitchButCue = GetObj("SwitchButCue");
        normalBut = GetComp<Button>("normalBut");
        normalButCue = GetObj("normalButCue");
        charWorkBut = GetComp<Button>("charWorkBut");
        charWorkButCue = GetObj("charWorkButCue");

        workUI = GetObj("workUI");
        workCGUI = GetObj("workCGUI");
        moneyText = GetComp<TextMeshProUGUI>("moneyText");
        weekText = GetComp<TextMeshProUGUI>("weekText");
        monthText = GetComp<TextMeshProUGUI>("monthText");
        clearAllJobsBtn = GetComp<Button>("clearAllJobsBtn");
        testPlayAllSmallTalksBtn = GetComp<Button>("testPlayAllSmallTalksBtn");
        testAdvanceDayBtn = GetComp<Button>("testAdvanceDayBtn");

        luckTipPanel = GetObj("luckTipPanel");
        luckText = GetComp<TextMeshProUGUI>("luckText");

        SettlementPanel = GetObj("workSettlementPanel");
        CloseSettlementBtn = GetComp<Button>("workCloseSettlementBtn");
        settlementTitleText = GetComp<TextMeshProUGUI>("workSettlementTitleText");
        rewardText = GetComp<TextMeshProUGUI>("workRewardText");
        levelUpText = GetComp<TextMeshProUGUI>("workLevelUpText");
        livingCostText = GetComp<TextMeshProUGUI>("workLivingCostText");
        remainingMoneyText = GetComp<TextMeshProUGUI>("workRemainingMoneyText");
        ConfigureSettlementLayout();

        jobDetailPanel = GetObj("jobDetailPanel");
        jobDetailTitle = GetComp<Text>("jobDetailTitle");
        jobDetailText = GetComp<Text>("jobDetailText");
        jobDetailDescription = GetComp<TextMeshProUGUI>("jobDetailDescription");
        jobDetailCondition = GetComp<TextMeshProUGUI>("jobDetailCondition");
        jobDetailConditionBg = GetComp<Image>("jobDetailConditionBg");
        jobDetailImage = GetComp<Image>("jobDetailImage");
        jobDetailExpressionImage = GetComp<Image>("jobDetailExpressionImage");
        
        if (jobDetailImage != null)
        {
            RectTransform rectTransform = jobDetailImage.GetComponent<RectTransform>();
            if (rectTransform != null)
            {
                jobDetailImageOriginalSize = rectTransform.sizeDelta;
            }
        }

        closeWorkBtn = GetComp<Button>("closeWorkBtn");
        switchToMapBtn = GetComp<Button>("switchToMapBtn");
        skipCGBtn = GetComp<Button>("skipCGBtn");
        confirmDialogPanel = GetObj("confirmDialogPanel");
        confirmDialogText = GetComp<TextMeshProUGUI>("confirmDialogText");
        confirmYesBtn = GetComp<Button>("workConfirmYesBtn");
        confirmNoBtn = GetComp<Button>("workConfirmNoBtn");
        
        reflectionText = GetComp<TextMeshProUGUI>("reflectionText");
        progressBarParent = GetObj("progressBarParent");
        playerIcon = GetComp<Image>("playerIcon");
        decorationParent = GetObj("decorationParent");
        
        JobListManager = uiRoot.GetComponentInChildren<JobListManager>(true);
        jobLogManager = uiRoot.GetComponentInChildren<jobLogManager>(true);
    }

    private void ConfigureSettlementLayout()
    {
        if (SettlementPanel == null)
            return;

        Transform contentTransform = SettlementPanel.transform.Find("SettlementViewport/Content");
        if (contentTransform == null)
            contentTransform = SettlementPanel.transform.Find("Content");
        if (contentTransform == null)
            throw new System.InvalidOperationException("打工结算面板缺少 Content 节点，无法配置结算滚动区域。");

        settlementContent = contentTransform as RectTransform;
        if (settlementContent == null)
            throw new System.InvalidOperationException("打工结算面板的 Content 节点必须使用 RectTransform。");

        Transform viewportTransform = SettlementPanel.transform.Find("SettlementViewport");
        if (viewportTransform == null)
        {
            int contentSiblingIndex = settlementContent.GetSiblingIndex();
            Vector2 originalAnchorMin = settlementContent.anchorMin;
            Vector2 originalAnchorMax = settlementContent.anchorMax;
            Vector2 originalAnchoredPosition = settlementContent.anchoredPosition;
            Vector2 originalSizeDelta = settlementContent.sizeDelta;
            Vector2 originalPivot = settlementContent.pivot;

            GameObject viewportObject = new GameObject(
                "SettlementViewport",
                typeof(RectTransform),
                typeof(CanvasRenderer),
                typeof(Image),
                typeof(RectMask2D),
                typeof(ScrollRect));
            viewportObject.layer = SettlementPanel.layer;
            settlementViewport = viewportObject.GetComponent<RectTransform>();
            settlementViewport.SetParent(SettlementPanel.transform, false);
            settlementViewport.SetSiblingIndex(contentSiblingIndex);
            settlementViewport.anchorMin = originalAnchorMin;
            settlementViewport.anchorMax = originalAnchorMax;
            settlementViewport.anchoredPosition = originalAnchoredPosition;
            settlementViewport.sizeDelta = new Vector2(originalSizeDelta.x, SettlementViewportHeight);
            settlementViewport.pivot = originalPivot;

            Image viewportImage = viewportObject.GetComponent<Image>();
            viewportImage.color = new Color(1f, 1f, 1f, 0.001f);
            viewportImage.raycastTarget = true;

            settlementContent.SetParent(settlementViewport, false);
            settlementContent.anchorMin = new Vector2(0f, 1f);
            settlementContent.anchorMax = new Vector2(1f, 1f);
            settlementContent.anchoredPosition = Vector2.zero;
            settlementContent.sizeDelta = new Vector2(0f, originalSizeDelta.y);
            settlementContent.pivot = new Vector2(0f, 1f);

            settlementScrollRect = viewportObject.GetComponent<ScrollRect>();
            settlementScrollRect.content = settlementContent;
            settlementScrollRect.viewport = settlementViewport;
            settlementScrollRect.horizontal = false;
            settlementScrollRect.vertical = true;
            settlementScrollRect.movementType = ScrollRect.MovementType.Clamped;
            settlementScrollRect.inertia = true;
            settlementScrollRect.decelerationRate = 0.135f;
            settlementScrollRect.scrollSensitivity = 30f;
            settlementScrollRect.verticalScrollbar = CreateSettlementScrollbar(contentSiblingIndex + 1);
            settlementScrollRect.verticalScrollbarVisibility = ScrollRect.ScrollbarVisibility.Permanent;
            settlementScrollRect.verticalScrollbarSpacing = 8f;
        }
        else
        {
            settlementViewport = viewportTransform as RectTransform;
            settlementScrollRect = viewportTransform.GetComponent<ScrollRect>();
            if (settlementViewport == null || settlementScrollRect == null)
                throw new System.InvalidOperationException("SettlementViewport 缺少 RectTransform 或 ScrollRect 组件。");
        }

        EnsureSettlementAffectionRow();
    }

    private Scrollbar CreateSettlementScrollbar(int siblingIndex)
    {
        GameObject scrollbarObject = new GameObject(
            "SettlementScrollbar",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image),
            typeof(Scrollbar),
            typeof(LayoutElement));
        scrollbarObject.layer = SettlementPanel.layer;
        RectTransform scrollbarRect = scrollbarObject.GetComponent<RectTransform>();
        scrollbarRect.SetParent(SettlementPanel.transform, false);
        scrollbarRect.SetSiblingIndex(siblingIndex);
        scrollbarRect.anchorMin = settlementViewport.anchorMin;
        scrollbarRect.anchorMax = settlementViewport.anchorMax;
        scrollbarRect.pivot = new Vector2(0.5f, 1f);
        scrollbarRect.anchoredPosition = settlementViewport.anchoredPosition
            + new Vector2(settlementViewport.sizeDelta.x + 18f, 0f);
        scrollbarRect.sizeDelta = new Vector2(12f, SettlementViewportHeight);

        Image trackImage = scrollbarObject.GetComponent<Image>();
        trackImage.color = new Color(0.47f, 0.39f, 0.31f, 0.24f);
        scrollbarObject.GetComponent<LayoutElement>().ignoreLayout = true;

        GameObject handleObject = new GameObject(
            "Handle",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(Image));
        handleObject.layer = SettlementPanel.layer;
        RectTransform handleRect = handleObject.GetComponent<RectTransform>();
        handleRect.SetParent(scrollbarRect, false);
        handleRect.anchorMin = Vector2.zero;
        handleRect.anchorMax = Vector2.one;
        handleRect.offsetMin = new Vector2(2f, 2f);
        handleRect.offsetMax = new Vector2(-2f, -2f);

        Image handleImage = handleObject.GetComponent<Image>();
        handleImage.color = new Color(0.29f, 0.22f, 0.16f, 0.9f);

        Scrollbar scrollbar = scrollbarObject.GetComponent<Scrollbar>();
        scrollbar.handleRect = handleRect;
        scrollbar.targetGraphic = handleImage;
        scrollbar.direction = Scrollbar.Direction.BottomToTop;
        scrollbar.navigation = new Navigation { mode = Navigation.Mode.None };
        return scrollbar;
    }

    private void EnsureSettlementAffectionRow()
    {
        Transform rowTransform = settlementContent.Find("SettlementAffectionRow");
        if (rowTransform == null)
        {
            Transform template = settlementContent.Find("Item (3)");
            if (template == null)
                throw new System.InvalidOperationException("打工结算 Content 缺少“剩余现金”行模板 Item (3)。");

            GameObject rowObject = Instantiate(template.gameObject, settlementContent);
            rowObject.name = "SettlementAffectionRow";
            rowObject.SetActive(true);
            rowTransform = rowObject.transform;
            rowTransform.SetAsLastSibling();
        }

        settlementAffectionRow = rowTransform as RectTransform;
        if (settlementAffectionRow == null)
            throw new System.InvalidOperationException("角色好感结算行必须使用 RectTransform。");

        TextMeshProUGUI[] texts = settlementAffectionRow.GetComponentsInChildren<TextMeshProUGUI>(true);
        TextMeshProUGUI label = null;
        foreach (TextMeshProUGUI textComponent in texts)
        {
            if (textComponent.gameObject.name == "workRemainingMoneyText"
                || textComponent.gameObject.name == "workAffectionText")
            {
                settlementAffectionText = textComponent;
            }
            else
            {
                label = textComponent;
            }
        }

        if (label == null || settlementAffectionText == null)
            throw new System.InvalidOperationException("角色好感结算行缺少标题文本或数值文本。");

        label.gameObject.name = "SettlementAffectionLabel";
        label.text = "角色好感：";
        settlementAffectionText.gameObject.name = "workAffectionText";
        settlementAffectionText.text = string.Empty;
        settlementAffectionText.enableWordWrapping = true;
        settlementAffectionText.overflowMode = TextOverflowModes.Overflow;
        settlementAffectionText.alignment = TextAlignmentOptions.MidlineLeft;

        RectTransform valueRect = settlementAffectionText.rectTransform;
        valueRect.anchorMin = new Vector2(0.5f, 0.5f);
        valueRect.anchorMax = new Vector2(0.5f, 0.5f);
        valueRect.pivot = new Vector2(0.5f, 0.5f);
        valueRect.anchoredPosition = new Vector2(135f, 0f);
        valueRect.sizeDelta = new Vector2(SettlementAffectionValueWidth, SettlementRowMinHeight - 12f);
    }

    private void UpdateSettlementAffectionRow(string affectionSummary)
    {
        bool hasAffectionChanges = !string.IsNullOrWhiteSpace(affectionSummary);
        settlementAffectionRow.gameObject.SetActive(hasAffectionChanges);
        if (!hasAffectionChanges)
            return;

        settlementAffectionText.text = affectionSummary;
        Vector2 preferredSize = settlementAffectionText.GetPreferredValues(
            affectionSummary,
            SettlementAffectionValueWidth,
            0f);
        float rowHeight = Mathf.Max(SettlementRowMinHeight, preferredSize.y + 16f);
        settlementAffectionRow.sizeDelta = new Vector2(settlementAffectionRow.sizeDelta.x, rowHeight);
        settlementAffectionText.rectTransform.sizeDelta = new Vector2(
            SettlementAffectionValueWidth,
            rowHeight - 12f);
    }

    private GameObject GetObj(string name)
    {
        if (_uiCache.TryGetValue(name, out var go))
            return go;
        return null;
    }

    private T GetComp<T>(string name) where T : Component
    {
        GameObject go = GetObj(name);
        return go ? go.GetComponent<T>() : null;
    }

    private void AddButtonClickEvent(Button button, UnityEngine.Events.UnityAction call)
    {
        if (button == null) return;
        button.onClick.AddListener(call);
    }

    private void ConfigureChoiceButtonVisuals(string compromiseText, string assertiveText, bool showThirdChoice, string thirdText)
    {
        RestoreConfirmationButtonVisuals();

        if (showThirdChoice)
            EnsureThirdChoiceButton();

        if (confirmYesButtonText == null)
            confirmYesButtonText = CreateChoiceButtonText(confirmYesBtn);
        if (confirmNoButtonText == null)
            confirmNoButtonText = CreateChoiceButtonText(confirmNoBtn);

        if (confirmYesButtonIcon == null)
            confirmYesButtonIcon = GetConfirmationButtonIcon(confirmYesBtn);
        if (confirmNoButtonIcon == null)
            confirmNoButtonIcon = GetConfirmationButtonIcon(confirmNoBtn);

        confirmYesButtonText.text = compromiseText;
        confirmNoButtonText.text = assertiveText;
        confirmYesButtonText.gameObject.SetActive(true);
        confirmNoButtonText.gameObject.SetActive(true);

        if (confirmYesButtonIcon != null)
            confirmYesButtonIcon.enabled = false;
        if (confirmNoButtonIcon != null)
            confirmNoButtonIcon.enabled = false;

        if (!showThirdChoice)
            return;

        if (confirmThirdButtonText == null)
        {
            confirmThirdButtonText = confirmThirdBtn.GetComponentInChildren<TextMeshProUGUI>(true);
            if (confirmThirdButtonText == null)
                confirmThirdButtonText = CreateChoiceButtonText(confirmThirdBtn);
        }
        if (confirmThirdButtonIcon == null)
            confirmThirdButtonIcon = GetConfirmationButtonIcon(confirmThirdBtn);

        confirmThirdButtonText.text = thirdText;
        confirmThirdButtonText.gameObject.SetActive(true);
        if (confirmThirdButtonIcon != null)
            confirmThirdButtonIcon.enabled = false;

        confirmThirdBtn.gameObject.SetActive(true);
        SetThirdChoiceButtonLayout();
    }

    private void RestoreConfirmationButtonVisuals()
    {
        DisableWorkEventResultDismissal();
        RestoreConfirmDialogTextPosition();

        if (confirmYesBtn != null)
            confirmYesBtn.gameObject.SetActive(true);
        if (confirmNoBtn != null)
            confirmNoBtn.gameObject.SetActive(true);

        if (confirmYesButtonText != null)
            confirmYesButtonText.gameObject.SetActive(false);
        if (confirmNoButtonText != null)
            confirmNoButtonText.gameObject.SetActive(false);
        if (confirmYesButtonIcon != null)
            confirmYesButtonIcon.enabled = true;
        if (confirmNoButtonIcon != null)
            confirmNoButtonIcon.enabled = true;

        if (confirmThirdBtn != null)
        {
            confirmThirdBtn.gameObject.SetActive(false);
        }
        if (confirmThirdButtonText != null)
            confirmThirdButtonText.gameObject.SetActive(false);
        if (confirmThirdButtonIcon != null)
            confirmThirdButtonIcon.enabled = true;

        if (hasCachedConfirmationButtonPositions)
        {
            ((RectTransform)confirmYesBtn.transform).anchoredPosition = confirmYesButtonOriginalPosition;
            ((RectTransform)confirmNoBtn.transform).anchoredPosition = confirmNoButtonOriginalPosition;
            if (confirmThirdBtn != null)
                ((RectTransform)confirmThirdBtn.transform).anchoredPosition = confirmThirdButtonOriginalPosition;
        }
    }

    private void SetWorkEventChoiceTextPosition()
    {
        RectTransform textRect = confirmDialogText.rectTransform;
        CacheConfirmDialogTextLayout(textRect);

        textRect.anchoredPosition = confirmDialogTextOriginalPosition
            + new Vector2(0f, WorkEventChoiceTextVerticalOffset);
    }

    private void SetWorkEventResultTextLayout()
    {
        RectTransform textRect = confirmDialogText.rectTransform;
        CacheConfirmDialogTextLayout(textRect);
        textRect.anchoredPosition = confirmDialogTextOriginalPosition
            + new Vector2(0f, WorkEventResultTextVerticalOffset);
        textRect.sizeDelta = new Vector2(
            WorkEventResultTextWidth,
            WorkEventResultTextHeight);
    }

    private void CacheConfirmDialogTextLayout(RectTransform textRect)
    {
        if (hasCachedConfirmDialogTextPosition)
            return;

        confirmDialogTextOriginalPosition = textRect.anchoredPosition;
        confirmDialogTextOriginalSize = textRect.sizeDelta;
        hasCachedConfirmDialogTextPosition = true;
    }

    private void RestoreConfirmDialogTextPosition()
    {
        if (!hasCachedConfirmDialogTextPosition || confirmDialogText == null)
            return;

        RectTransform textRect = confirmDialogText.rectTransform;
        textRect.anchoredPosition = confirmDialogTextOriginalPosition;
        textRect.sizeDelta = confirmDialogTextOriginalSize;
    }

    private void ConfigureWorkEventResultButton()
    {
        RestoreConfirmationButtonVisuals();
        confirmYesBtn.gameObject.SetActive(false);
        confirmNoBtn.gameObject.SetActive(false);
        EnableWorkEventResultDismissal();
    }

    private void EnableWorkEventResultDismissal()
    {
        if (confirmDialogDismissButton == null)
        {
            confirmDialogDismissButton = confirmDialogPanel.GetComponent<Button>();
            if (confirmDialogDismissButton == null)
            {
                confirmDialogDismissButton = confirmDialogPanel.AddComponent<Button>();
                confirmDialogDismissButton.targetGraphic = confirmDialogPanel.GetComponent<Graphic>();
                confirmDialogDismissButton.transition = Selectable.Transition.None;
            }

            AddButtonClickEvent(confirmDialogDismissButton, OnWorkEventResultDismissed);
        }

        workEventResultRaycastTargets.Clear();
        foreach (Graphic graphic in confirmDialogPanel.GetComponentsInChildren<Graphic>(true))
        {
            if (graphic.gameObject == confirmDialogPanel)
                continue;

            workEventResultRaycastTargets.Add(graphic, graphic.raycastTarget);
            graphic.raycastTarget = false;
        }

        confirmDialogDismissButton.enabled = true;
    }

    private void DisableWorkEventResultDismissal()
    {
        if (confirmDialogDismissButton != null)
            confirmDialogDismissButton.enabled = false;

        foreach (KeyValuePair<Graphic, bool> pair in workEventResultRaycastTargets)
        {
            pair.Key.raycastTarget = pair.Value;
        }

        workEventResultRaycastTargets.Clear();
    }

    private void OnWorkEventResultDismissed()
    {
        if (_confirmDialogMode == ConfirmDialogMode.WorkEventResult)
            CompleteActiveWorkEventResult();
    }

    private void EnsureThirdChoiceButton()
    {
        if (confirmThirdBtn != null)
            return;

        RectTransform yesRect = (RectTransform)confirmYesBtn.transform;
        RectTransform noRect = (RectTransform)confirmNoBtn.transform;
        confirmYesButtonOriginalPosition = yesRect.anchoredPosition;
        confirmNoButtonOriginalPosition = noRect.anchoredPosition;

        GameObject thirdButtonObject = Instantiate(confirmNoBtn.gameObject, confirmNoBtn.transform.parent);
        thirdButtonObject.name = "workConfirmThirdBtn";
        confirmThirdBtn = thirdButtonObject.GetComponent<Button>();
        confirmThirdBtn.onClick.RemoveAllListeners();
        AddButtonClickEvent(confirmThirdBtn, OnConfirmThird);
        confirmThirdButtonOriginalPosition = ((RectTransform)confirmThirdBtn.transform).anchoredPosition;
        hasCachedConfirmationButtonPositions = true;
        confirmThirdBtn.gameObject.SetActive(false);
    }

    private void SetThirdChoiceButtonLayout()
    {
        RectTransform yesRect = (RectTransform)confirmYesBtn.transform;
        RectTransform noRect = (RectTransform)confirmNoBtn.transform;
        RectTransform thirdRect = (RectTransform)confirmThirdBtn.transform;

        yesRect.anchoredPosition = new Vector2(-200f, confirmYesButtonOriginalPosition.y);
        noRect.anchoredPosition = new Vector2(0f, confirmNoButtonOriginalPosition.y);
        thirdRect.anchoredPosition = new Vector2(200f, confirmThirdButtonOriginalPosition.y);
    }

    private TextMeshProUGUI CreateChoiceButtonText(Button button)
    {
        if (confirmDialogText == null)
            throw new System.InvalidOperationException("打工选择题无法获取确认弹窗文本样式。");

        GameObject labelObject = new GameObject(
            "WorkChoiceLabel",
            typeof(RectTransform),
            typeof(CanvasRenderer),
            typeof(TextMeshProUGUI));
        labelObject.transform.SetParent(button.transform, false);

        RectTransform rect = labelObject.GetComponent<RectTransform>();
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = new Vector2(8f, 4f);
        rect.offsetMax = new Vector2(-8f, -4f);

        TextMeshProUGUI label = labelObject.GetComponent<TextMeshProUGUI>();
        label.font = confirmDialogText.font;
        label.fontSize = 20f;
        label.enableAutoSizing = true;
        label.fontSizeMin = 12f;
        label.fontSizeMax = 20f;
        label.enableWordWrapping = true;
        label.alignment = TextAlignmentOptions.Center;
        label.color = confirmDialogText.color;
        label.raycastTarget = false;
        return label;
    }

    private static Image GetConfirmationButtonIcon(Button button)
    {
        Image[] images = button.GetComponentsInChildren<Image>(true);
        for (int i = 0; i < images.Length; i++)
        {
            if (images[i].gameObject != button.gameObject)
                return images[i];
        }

        return null;
    }

    private void Start()
    {
        // 重置运行时状态
        totalApUsed = 0;
        currentDay = DayOfWeek.Sun;
        currentTimeSlot = TimeSlot.Morning;
        currentMoney = 3000;
        
        // 清空字典，避免重复添加或引用失效
        _allJobs.Clear();
        _allcharJobs.Clear();
        
        if (ConfigManager.Instance != null)
        {
            foreach (var job in ConfigManager.Instance.normalJobs)
                _allJobs.Add(job.name, job);

            foreach (var job in ConfigManager.Instance.characterJobs)
                _allcharJobs.Add(job.name, job);
        }

        InitSmallImageDicts();

        workbut?.onClick.AddListener(ShowWorkConfirmDialog);
        SwitchBut?.onClick.AddListener(show);
        CloseSettlementBtn?.onClick.AddListener(CloseSettlementPanel);
        closeWorkBtn?.onClick.AddListener(CloseWorkPanel);
        skipCGBtn?.onClick.AddListener(OnSkipCGClicked);
        
        if (skipSmallTalkBtn != null)
        {
            skipSmallTalkBtn.onClick.AddListener(OnSkipSmallTalkClicked);
            Debug.Log("[JobManager] skipSmallTalkBtn 事件已绑定");
        }
        else
        {
            Debug.LogWarning("[JobManager] skipSmallTalkBtn 未在 Inspector 中赋值！");
        }
        
        AddButtonClickEvent(confirmYesBtn, OnConfirmYes);
        AddButtonClickEvent(confirmNoBtn, OnConfirmNo);
        switchToMapBtn?.onClick.AddListener(SwitchToMap);
        testPlayAllSmallTalksBtn?.onClick.AddListener(TestPlayAllSmallTalks);
        testAdvanceDayBtn?.onClick.AddListener(AdvanceOneDayAndSetEmpty);

        if (normalBut != null)
        {
            EventTrigger normalTrigger = normalBut.gameObject.GetComponent<EventTrigger>();
            if (normalTrigger == null) normalTrigger = normalBut.gameObject.AddComponent<EventTrigger>();
            
            EventTrigger.Entry normalEnter = new EventTrigger.Entry();
            normalEnter.eventID = EventTriggerType.PointerEnter;
            normalEnter.callback.AddListener((data) => { OnNormalButHover(true); });
            normalTrigger.triggers.Add(normalEnter);

            EventTrigger.Entry normalExit = new EventTrigger.Entry();
            normalExit.eventID = EventTriggerType.PointerExit;
            normalExit.callback.AddListener((data) => { OnNormalButHover(false); });
            normalTrigger.triggers.Add(normalExit);

            EventTrigger.Entry normalClick = new EventTrigger.Entry();
            normalClick.eventID = EventTriggerType.PointerClick;
            normalClick.callback.AddListener((data) => { OnNormalButClick(); });
            normalTrigger.triggers.Add(normalClick);
        }

        if (charWorkBut != null)
        {
            EventTrigger charTrigger = charWorkBut.gameObject.GetComponent<EventTrigger>();
            if (charTrigger == null) charTrigger = charWorkBut.gameObject.AddComponent<EventTrigger>();
            
            EventTrigger.Entry charEnter = new EventTrigger.Entry();
            charEnter.eventID = EventTriggerType.PointerEnter;
            charEnter.callback.AddListener((data) => { OnCharButHover(true); });
            charTrigger.triggers.Add(charEnter);

            EventTrigger.Entry charExit = new EventTrigger.Entry();
            charExit.eventID = EventTriggerType.PointerExit;
            charExit.callback.AddListener((data) => { OnCharButHover(false); });
            charTrigger.triggers.Add(charExit);

            EventTrigger.Entry charClick = new EventTrigger.Entry();
            charClick.eventID = EventTriggerType.PointerClick;
            charClick.callback.AddListener((data) => { OnCharButClick(); });
            charTrigger.triggers.Add(charClick);
        }

        if (JobListManager != null)
        {
            // 预填充解锁状态缓存，避免后续检查时误判为"刚解锁"而重置 hasClickedCue
            // 这在新游戏时不会有问题（hasClickedCue 默认就是 false），但在读档时很重要
            JobListManager.PreFillUnlockedStateCache();
            OnNormalButClick();
        }
        RandomWeekLuck();
        updateUI();
        InitializeProgressBar();

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        GmDebugMenu.CreateForGameScene();
#endif
    }
    
    private void InitializeProgressBar()
    {
        cgItems.Clear();
        decorationImages.Clear();
        
        if (progressBarParent != null)
        {
            LittleCGItem[] items = progressBarParent.GetComponentsInChildren<LittleCGItem>(true);
            foreach (var item in items)
            {
                item.Initialize();
                cgItems.Add(item);
            }
        }

        if (decorationParent != null)
        {
            Transform parentTransform = decorationParent.transform;
            for (int i = 0; i < parentTransform.childCount; i++)
            {
                Transform child = parentTransform.GetChild(i);
                Image image = child.GetComponent<Image>();
                
                if (image != null)
                {
                    Mask mask = image.GetComponent<Mask>();
                    if (mask != null) continue;
                    
                    if (child.GetComponent<LittleCGItem>() != null) continue;
                    
                    decorationImages.Add(image);
                    image.color = decorationInactiveColor;
                }
            }
        }

        LoadPlayerSprites();
        
        if (playerIcon != null)
        {
            playerIcon.enabled = false;
        }
    }

    private void LoadPlayerSprites()
    {
        for (int i = 0; i < 3; i++)
        {
            string path = $"UI/WorkIcon/进度条小人{i + 1}";
            playerSprites[i] = Resources.Load<Sprite>(path);
            if (playerSprites[i] == null)
            {
                Debug.LogWarning($"[JobManager] 无法加载进度条小人图片: {path}");
            }
        }
    }

    private void UpdateDecorationColors(int activeIndex)
    {
        for (int i = 0; i < decorationImages.Count; i++)
        {
            if (decorationImages[i] != null)
            {
                decorationImages[i].color = (i == activeIndex) ? decorationActiveColor : decorationInactiveColor;
            }
        }
    }

    private void Update()
    {

        UpdatePlayerAnimation();
        UpdateButtonHoverScale();

        if (isShow && !isPlayingCG && Input.GetKeyDown(KeyCode.Escape))
        {
            CloseWorkPanel();
        }
    }

    void UpdateButtonHoverScale()
    {
        float scaleSpeed = 8f;
        if (normalBut != null)
        {
            float target = isNormalHover ? 1.1f : 1f;
            normalBut.transform.localScale = Vector3.Lerp(normalBut.transform.localScale, Vector3.one * target, Time.deltaTime * scaleSpeed);
        }
        if (charWorkBut != null)
        {
            float target = isCharHover ? 1.1f : 1f;
            charWorkBut.transform.localScale = Vector3.Lerp(charWorkBut.transform.localScale, Vector3.one * target, Time.deltaTime * scaleSpeed);
        }
    }
    #endregion

    #region 鼠标悬停事件
    public void OnNormalButHover(bool isHover)
    {
        isNormalHover = isHover;
        
        GameObject effObj = normalBut.transform.Find("Eff")?.gameObject;
        if (effObj != null)
        {
            effObj.SetActive(isHover);
        }
    }

    public void OnCharButHover(bool isHover)
    {
        isCharHover = isHover;
        
        GameObject effObj = charWorkBut.transform.Find("Eff")?.gameObject;
        if (effObj != null)
        {
            effObj.SetActive(isHover);
        }
    }
    #endregion

    #region 按钮点击事件
    public void OnNormalButClick()
    {
        isShowingCharacterJobs = false;
        JobListManager.InitList(_allJobs, false);
        JobListManager.RefreshAll();
        UpdateSwitchButCueState();
    }

    public void OnCharButClick()
    {
        if (_allcharJobs.Count == 0)
        {
            if (ConfigManager.Instance != null)
            {
                foreach (var job in ConfigManager.Instance.characterJobs)
                {
                    if (!_allcharJobs.ContainsKey(job.name))
                        _allcharJobs.Add(job.name, job);
                }
            }
        }
        
        isShowingCharacterJobs = true;
        JobListManager.InitList(_allcharJobs, true);
        JobListManager.RefreshAll();
        UpdateSwitchButCueState();
    }
    
    public void RefreshCurrentJobList()
    {
        if (isShowingCharacterJobs)
        {
            OnCharButClick();
        }
        else
        {
            OnNormalButClick();
        }
    }

    /// <summary>
    /// 跳过CG按钮点击处理
    /// </summary>
    public void OnSkipCGClicked()
    {
        if (isPlayingCG)
        {
            _skipCGRequested = true;
        }
    }
    
    /// <summary>
    /// 跳过小剧场按钮点击处理
    /// </summary>
    public void OnSkipSmallTalkClicked()
    {
        Debug.Log("[JobManager] OnSkipSmallTalkClicked 被调用");
        
        if (SmallTalkManager.Instance == null)
        {
            Debug.LogWarning("[JobManager] SmallTalkManager.Instance 为 null");
            return;
        }
        
        if (!SmallTalkManager.Instance.IsPlayingSmallTalk())
        {
            Debug.LogWarning("[JobManager] IsPlayingSmallTalk() 返回 false");
            return;
        }
        
        Debug.Log("[JobManager] 调用 SkipCurrentSmallTalk()");
        SmallTalkManager.Instance.SkipCurrentSmallTalk();
    }
    
    /// <summary>
    /// 提高跳过按钮Canvas层级（在小剧场播放时调用）
    /// 将按钮移动到小剧场Canvas下最上层
    /// </summary>
    private void RaiseSkipButtonCanvasOrder()
    {
        if (skipSmallTalkBtn != null && SmallTalkManager.Instance != null && SmallTalkManager.Instance.dialog != null)
        {
            // 保存原始父对象和位置
            _skipSmallTalkBtnOriginalParent = skipSmallTalkBtn.transform.parent;
            _skipSmallTalkBtnOriginalLocalPosition = skipSmallTalkBtn.transform.localPosition;
            
            // 将按钮移动到小剧场Canvas下
            Canvas smallTalkCanvas = SmallTalkManager.Instance.dialog.GetComponent<Canvas>();
            if (smallTalkCanvas != null)
            {
                skipSmallTalkBtn.transform.SetParent(smallTalkCanvas.transform, true); // true 保持世界坐标
                // 设置为最后一个子对象，确保在最上层
                skipSmallTalkBtn.transform.SetAsLastSibling();
                
                Debug.Log("[JobManager] 将跳过按钮移动到小剧场Canvas最上层");
            }
        }
    }
    
    /// <summary>
    /// 恢复跳过按钮Canvas层级
    /// 将按钮移回原始父对象
    /// </summary>
    private void RestoreSkipButtonCanvasOrder()
    {
        if (skipSmallTalkBtn != null && _skipSmallTalkBtnOriginalParent != null)
        {
            skipSmallTalkBtn.transform.SetParent(_skipSmallTalkBtnOriginalParent, false);
            skipSmallTalkBtn.transform.localPosition = _skipSmallTalkBtnOriginalLocalPosition;
            Debug.Log("[JobManager] 将跳过按钮移回原始位置");
        }
    }
    #endregion

    #region 任务列表管理
    private static int _instanceIdCounter = 0;
    

    public void Addjob(JobData jobTemplate)
    {
        int requiredSlots = jobTemplate.apCost;
        int availableSlots = 0;
        
        for (int i = 0; i < actjobs.Length; i++)
        {
            if (actjobs[i] == null) availableSlots++;
        }
        
        if (availableSlots < requiredSlots) return;

        JobData job = new JobData
        {
            name = jobTemplate.name,
            ischar = jobTemplate.ischar,
            apCost = jobTemplate.apCost,
            timeType = jobTemplate.timeType,
            cdVal = jobTemplate.cdVal,
            rewards = jobTemplate.rewards,
            unlockWeek = jobTemplate.unlockWeek,
            Backbone = jobTemplate.Backbone,
            workEventIds = jobTemplate.workEventIds,
            imageName = jobTemplate.imageName,
            head = jobTemplate.head,
            BG = jobTemplate.BG,
            npcName = jobTemplate.npcName,
            Refs = jobTemplate.Refs,
            currentLevel = jobTemplate.currentLevel,
            exp = jobTemplate.exp,
            curcd = jobTemplate.curcd
        };
        
        job.instanceId = ++_instanceIdCounter;
        
        int startSlot = FindFirstValidSlot(job);
        if (startSlot < 0) return;
        
        int filledSlots = 0;
        int slotIndex = startSlot;
        while (slotIndex < actjobs.Length && filledSlots < requiredSlots)
        {
            if (actjobs[slotIndex] == null)
            {
                int dayIndex = slotIndex / 3;
                bool hasEmptyJobInDay = false;
                for (int j = dayIndex * 3; j < dayIndex * 3 + 3 && j < actjobs.Length; j++)
                {
                    if (actjobs[j] != null && actjobs[j].isEmpty)
                    {
                        hasEmptyJobInDay = true;
                        break;
                    }
                }
                
                if (!hasEmptyJobInDay)
                {
                    actjobs[slotIndex] = job;
                    filledSlots++;
                }
                else
                {
                    break;
                }
            }
            slotIndex++;
        }
        
        totalApUsed += job.apCost;
        
        if (job.cdVal > 0)
        {
            if (job.ischar)
            {
                if (_allcharJobs.TryGetValue(job.name, out JobData charJob))
                {
                    charJob.curcd++;
                }
            }
            else
            {
                if (_allJobs.TryGetValue(job.name, out JobData normalJob))
                {
                    normalJob.curcd++;
                }
            }
        }
        
        if (job.ischar) totalChar++;

        RefreshTimeFromAp();
        jobLogManager.updatelist(actjobs);
        updateUI();
    }

    public void Removejob(JobData job)
    {
        int targetInstanceId = job.instanceId;
        int jobApCost = job.apCost;
        bool isCharJob = job.ischar;
        
        if (job.cannotBeRemoved) return;
        
        for (int i = 0; i < actjobs.Length; i++)
        {
            if (actjobs[i] != null && actjobs[i].instanceId == targetInstanceId)
            {
                actjobs[i] = null;
            }
        }
        
        totalApUsed -= jobApCost;
        
        if (job.cdVal > 0)
        {
            if (isCharJob)
            {
                if (_allcharJobs.TryGetValue(job.name, out JobData charJob))
                {
                    if (charJob.curcd > 0) charJob.curcd--;
                }
            }
            else
            {
                if (_allJobs.TryGetValue(job.name, out JobData normalJob))
                {
                    if (normalJob.curcd > 0) normalJob.curcd--;
                }
            }
        }
        
        if (isCharJob) totalChar--;
        
        RefreshTimeFromAp();
        jobLogManager.updatelist(actjobs);
        updateUI();
    }

    public void ClearAllJobs()
    {
        foreach (var job in actjobs)
        {
            if (job != null && job.curcd > 0 && job.cdVal > 0)
                job.curcd = 0;
        }

        System.Array.Clear(actjobs, 0, actjobs.Length);
        totalApUsed = 0;
        totalChar = 0;

        currentDay = (DayOfWeek)6;
        currentTimeSlot = TimeSlot.Morning;

        jobLogManager.updatelist(actjobs);
        updateUI();
    }
    #endregion

    #region 时间与行动力计算
    public void RefreshTimeFromAp()
    {
        int dayProgress = totalApUsed / 3;
        int newDayInt = dayProgress % 7;
        
        int mappedDayInt = (newDayInt + 6) % 7;
        currentDay = (DayOfWeek)mappedDayInt;

        int slot = totalApUsed % 3;
        currentTimeSlot = slot switch
        {
            0 => TimeSlot.Morning,
            1 => TimeSlot.Afternoon,
            2 => TimeSlot.Night,
            _ => currentTimeSlot
        };
    }
    #endregion

    #region 打工确认对话框
    void ShowWorkConfirmDialog()
    {
        _confirmDialogMode = ConfirmDialogMode.WorkExecution;
        RestoreConfirmationButtonVisuals();

        if (confirmDialogPanel == null)
        {
            gowork();
            return;
        }

        confirmDialogPanel.transform.localScale = Vector3.one;
        
        bool hasJobs = false;
        foreach (var job in actjobs)
        {
            if (job != null)
            {
                hasJobs = true;
                break;
            }
        }
        
        if (confirmDialogText != null)
        {
            confirmDialogText.text = hasJobs ? "是否按以上计划执行？" : "确定要摆烂吗？";
        }
        
        confirmDialogPanel.SetActive(true);
    }
    
    void OnConfirmYes()
    {
        if (_confirmDialogMode == ConfirmDialogMode.WorkEventChoice)
        {
            ResolveActiveWorkEvent(WorkEventOptionIndex.Option1);
            return;
        }

        if (_confirmDialogMode == ConfirmDialogMode.WorkEventResult)
        {
            CompleteActiveWorkEventResult();
            return;
        }

        if (confirmDialogPanel != null)
        {
            confirmDialogPanel.SetActive(false);
        }

        // 引导期间不真正执行打工
        if (TutorialGuideManager.IsGuideActive)
        {
            Debug.Log("[JobManager] 引导期间，跳过打工执行");
            return;
        }

        gowork();
    }

    void OnConfirmNo()
    {
        if (_confirmDialogMode == ConfirmDialogMode.WorkEventChoice)
        {
            ResolveActiveWorkEvent(WorkEventOptionIndex.Option2);
            return;
        }

        if (confirmDialogPanel != null)
        {
            confirmDialogPanel.SetActive(false);
        }

        OnNormalButClick();
    }

    void OnConfirmThird()
    {
        if (_confirmDialogMode != ConfirmDialogMode.WorkEventChoice)
            throw new System.InvalidOperationException("第三个确认按钮只能用于打工事件。");

        ResolveActiveWorkEvent(WorkEventOptionIndex.Option3);
    }
    #endregion

    #region 打工执行逻辑
    void gowork()
    {
        totalReward = 0;
        _pendingBackboneDelta = 0;
        _pendingWorkEvents.Clear();
        _settlementApplied = false;
        _isWaitingForActiveWorkEvent = false;
        actCG.Clear();
        levelUpJobs.Clear();
        performedCharJobs.Clear();
        settlementAffectionDeltas.Clear();
        settlementAffectionCharacters.Clear();
        FillEmptySlotsWithLyingFlat();
        
        Dictionary<int, int> jobExecutionCounts = new Dictionary<int, int>();
        HashSet<int> countedInstances = new HashSet<int>();
        
        foreach (var job in actjobs)
        {
            if (job != null && !job.isEmpty)
            {
                if (countedInstances.Contains(job.instanceId)) continue;
                countedInstances.Add(job.instanceId);
                jobExecutionCounts[job.instanceId] = 1;
            }
        }

        Dictionary<string, int> jobNameExecutionCounts = new Dictionary<string, int>();
        Dictionary<string, int> weeklyJobRewardTotals = new Dictionary<string, int>();
        HashSet<int> countedInstanceIds = new HashSet<int>();
        
        foreach (var job in actjobs)
        {
            if (job != null && !job.isEmpty)
            {
                if (countedInstanceIds.Contains(job.instanceId)) continue;
                countedInstanceIds.Add(job.instanceId);
                
                string jobKey = job.ischar ? job.npcName : job.name;
                if (!jobNameExecutionCounts.ContainsKey(jobKey))
                {
                    jobNameExecutionCounts[jobKey] = 0;
                }
                jobNameExecutionCounts[jobKey] += jobExecutionCounts[job.instanceId];
            }
        }

        HashSet<int> processedInstanceIds = new HashSet<int>();
        
        foreach (var job in actjobs)
        {
            if (job != null && !job.isEmpty)
            {
                if (processedInstanceIds.Contains(job.instanceId)) continue;
                processedInstanceIds.Add(job.instanceId);
                
                int executionCount = jobExecutionCounts[job.instanceId];

                int reward = 0;
                if (job.ischar)
                {
                    if (string.IsNullOrEmpty(job.npcName))
                    {
                        int safeLevel = Mathf.Clamp(0, 0, job.rewards.Length - 1);
                        reward = job.rewards[safeLevel];
                    }
                    else
                    {
                        int affectionLevel = 0;
                        int affection = 0;
                        if (AffectionManager.Instance != null)
                        {
                            affectionLevel = AffectionManager.Instance.GetAffectionLevel(job.npcName);
                            affection = AffectionManager.Instance.GetAffection(job.npcName);
                        }
                        else
                        {
                            Debug.LogWarning($"[JobManager] AffectionManager.Instance 为 null，无法获取 {job.npcName} 的好感度等级");
                        }
                        int safeLevel = Mathf.Clamp(affectionLevel, 0, job.rewards.Length - 1);
                        reward = job.rewards[safeLevel];
                        
                        job.plannedAffectionLevel = affectionLevel;
                        job.plannedAffection = affection;
                        
                        if (AffectionManager.Instance != null)
                        {
                            int baseAffectionDelta = 3 * executionCount;
                            AffectionManager.Instance.AddAffection(job.npcName, baseAffectionDelta);
                            RecordSettlementAffectionChange(job.npcName, baseAffectionDelta);
                        }
                        
                        if (!performedCharJobs.Contains(job.npcName))
                        {
                            performedCharJobs.Add(job.npcName);
                        }
                    }
                }
                else
                {
                    string jobKey = job.name;
                    
                    if (job.name == "躺平")
                    {
                        reward = 0;
                    }
                    else
                    {
                        JobData originalJob = null;
                        if (_allJobs.TryGetValue(job.name, out originalJob))
                        {
                            int safeLevel = Mathf.Clamp(originalJob.currentLevel, 0, originalJob.rewards.Length - 1);
                            reward = originalJob.rewards[safeLevel];
                            originalJob.exp += executionCount;
                            while (originalJob.exp >= 6)
                            {
                                LevelUp(originalJob);
                                originalJob.exp -= 6;
                            }
                        }
                        else
                        {
                            int safeLevel = Mathf.Clamp(job.currentLevel, 0, job.rewards.Length - 1);
                            reward = job.rewards[safeLevel];
                        }
                    }
                }

                int jobRewardTotal = checked(GetFinalReward(reward) * executionCount);
                totalReward = checked(totalReward + jobRewardTotal);

                string jobTypeKey = GetWeeklyJobTypeKey(job);
                weeklyJobRewardTotals.TryGetValue(jobTypeKey, out int accumulatedReward);
                weeklyJobRewardTotals[jobTypeKey] = checked(accumulatedReward + jobRewardTotal);
                RegisterJobBaseSettlementEffects(job, executionCount);
            }
        }

        QueueWeeklyWorkEvents(weeklyJobRewardTotals);
        SelectWeeklyCgs();

        if (!string.IsNullOrEmpty(workBgmPath))
        {
            SoundsManager.Instance.PreloadMusic(workBgmPath);
        }

        SoundsManager.Instance.PreloadMusic("Audio/Music/小平房间循环曲");

        StartCoroutine(PlayCGAndPaySequence());
    }

    private void RegisterJobBaseSettlementEffects(JobData job, int executionCount)
    {
        if (job.ischar)
            return;

        checked
        {
            _pendingBackboneDelta += job.Backbone * executionCount;
        }
    }

    private static string GetWeeklyJobTypeKey(JobData job)
    {
        return GetWeeklyJobTypeKey(job.ischar, job.name, job.npcName);
    }

    private static string GetWeeklyJobTypeKey(bool isCharacterJob, string jobName, string npcName)
    {
        return isCharacterJob
            ? $"角色:{npcName}:{jobName}"
            : $"普通:{jobName}";
    }

    private void QueueWeeklyWorkEvents(Dictionary<string, int> weeklyJobRewardTotals)
    {
        Dictionary<string, WeeklyWorkEventCandidate> weeklyJobTypes =
            new Dictionary<string, WeeklyWorkEventCandidate>();

        foreach (JobData job in actjobs)
        {
            if (job == null || job.isEmpty || job.workEventIds == null || job.workEventIds.Length == 0)
                continue;

            string jobTypeKey = GetWeeklyJobTypeKey(job);
            if (!weeklyJobTypes.TryGetValue(jobTypeKey, out WeeklyWorkEventCandidate candidate))
            {
                if (!weeklyJobRewardTotals.TryGetValue(jobTypeKey, out int jobRewardTotal))
                {
                    throw new System.InvalidOperationException(
                        $"打工“{job.name}”已进入事件候选，但缺少本周报酬汇总。");
                }

                candidate = new WeeklyWorkEventCandidate
                {
                    job = job,
                    proficiencyLevel = job.ischar ? 0 : GetCurrentJobLevel(job),
                    affectionLevel = job.ischar ? GetCharacterEventAffectionLevel(job) : 0,
                    jobRewardTotal = jobRewardTotal
                };
                weeklyJobTypes.Add(jobTypeKey, candidate);
            }

            foreach (string workEventId in job.workEventIds)
            {
                if (candidate.eligibleEventIds.Contains(workEventId))
                    continue;

                if (job.ischar)
                {
                    WorkEventData characterWorkEvent = ConfigManager.Instance.GetCharacterWorkEvent(workEventId);
                    if (candidate.affectionLevel < characterWorkEvent.requiredAffectionLevel)
                        continue;
                }

                candidate.eligibleEventIds.Add(workEventId);
            }
        }

        List<WeeklyWorkEventCandidate> normalCandidates = new List<WeeklyWorkEventCandidate>();
        List<WeeklyWorkEventCandidate> characterCandidates = new List<WeeklyWorkEventCandidate>();
        foreach (WeeklyWorkEventCandidate candidate in weeklyJobTypes.Values)
        {
            if (candidate.eligibleEventIds.Count == 0)
                continue;

            if (candidate.job.ischar)
                characterCandidates.Add(candidate);
            else
                normalCandidates.Add(candidate);
        }

        QueueRandomWeeklyWorkEvent(normalCandidates);
        QueueRandomWeeklyWorkEvent(characterCandidates);
    }

    private void QueueRandomWeeklyWorkEvent(List<WeeklyWorkEventCandidate> candidates)
    {
        if (candidates.Count == 0)
            return;

        WeeklyWorkEventCandidate selectedCandidate = candidates[UnityEngine.Random.Range(0, candidates.Count)];
        JobData selectedJob = selectedCandidate.job;
        int eventIndex = UnityEngine.Random.Range(0, selectedCandidate.eligibleEventIds.Count);
        string eventId = selectedCandidate.eligibleEventIds[eventIndex];
        WorkEventData workEvent = selectedJob.ischar
            ? ConfigManager.Instance.GetCharacterWorkEvent(eventId)
            : ConfigManager.Instance.GetWorkEvent(eventId);

        _pendingWorkEvents.Enqueue(new PendingWorkEvent
        {
            jobName = selectedJob.name,
            jobInstanceId = selectedJob.instanceId,
            npcName = selectedJob.npcName,
            isCharacterWorkEvent = selectedJob.ischar,
            workEvent = workEvent,
            proficiencyLevel = selectedCandidate.proficiencyLevel,
            affectionLevel = selectedCandidate.affectionLevel,
            jobRewardTotal = selectedCandidate.jobRewardTotal
        });

        string poolName = selectedJob.ischar ? "角色打工池" : "普通打工池";
        Debug.Log(
            $"[JobManager] 第 {currentWeek} 周从{poolName}抽取打工事件：{selectedJob.name} -> {workEvent.id}。");
    }

    private int GetCharacterEventAffectionLevel(JobData job)
    {
        if (string.IsNullOrWhiteSpace(job.npcName))
        {
            throw new System.InvalidOperationException(
                $"角色打工“{job.name}”配置了角色打工事件，但缺少关联角色名称。");
        }

        if (job.plannedAffection < 0)
        {
            throw new System.InvalidOperationException(
                $"角色打工“{job.name}”在抽取打工事件前没有记录本周结算前的好感度。");
        }

        return job.plannedAffection;
    }

    private int GetCurrentJobLevel(JobData job)
    {
        if (_allJobs.TryGetValue(job.name, out JobData originalJob))
            return originalJob.currentLevel;

        return job.currentLevel;
    }

    private IEnumerator PlayQueuedWorkEvents()
    {
        while (_pendingWorkEvents.Count > 0)
        {
            _isWaitingForActiveWorkEvent = true;
            ShowNextWorkEvent();
            yield return new WaitUntil(() => !_isWaitingForActiveWorkEvent);
        }
    }

    private void CompleteWorkSettlement()
    {
        FinishWork();
    }

    private void ShowNextWorkEvent()
    {
        ShowWorkEvent(_pendingWorkEvents.Dequeue());
    }

    private void ShowWorkEvent(PendingWorkEvent pendingWorkEvent)
    {
        if (confirmDialogPanel == null || confirmDialogText == null || confirmYesBtn == null || confirmNoBtn == null)
        {
            throw new System.InvalidOperationException("打工事件需要完整的确认弹窗引用。");
        }

        _activeWorkEvent = pendingWorkEvent;
        _confirmDialogMode = ConfirmDialogMode.WorkEventChoice;
        bool showThirdChoice = IsActiveWorkEventThirdOptionAvailable();
        ConfigureChoiceButtonVisuals(
            _activeWorkEvent.workEvent.option1.text,
            _activeWorkEvent.workEvent.option2.text,
            showThirdChoice,
            _activeWorkEvent.workEvent.option3.text);
        SetWorkEventChoiceTextPosition();
        confirmDialogText.text =
            $"{_activeWorkEvent.workEvent.title}\n\n{_activeWorkEvent.workEvent.description}";
        confirmDialogPanel.transform.localScale = Vector3.one * WorkEventDialogScale;
        confirmDialogPanel.SetActive(true);
    }

    private bool IsThirdOptionAvailable(WorkEventData workEvent, int jobLevel)
    {
        if (workEvent.thirdOptionRequiredLevel < 0 || workEvent.thirdOptionRequiredLevel > 2)
        {
            throw new System.InvalidOperationException(
                $"打工事件“{workEvent.id}”的第三个选择项熟练度条件必须为新手、熟手或老手。");
        }

        return jobLevel >= workEvent.thirdOptionRequiredLevel
            && IsThirdOptionBackboneRequirementSatisfied(workEvent);
    }

    private bool IsCharacterThirdOptionAvailable(WorkEventData workEvent, int affectionLevel)
    {
        if (workEvent.thirdOptionRequiredAffectionLevel < 0)
        {
            throw new System.InvalidOperationException(
                $"角色打工事件“{workEvent.id}”的第三个选择项好感度条件不能小于 0。");
        }

        return affectionLevel >= workEvent.thirdOptionRequiredAffectionLevel
            && IsThirdOptionBackboneRequirementSatisfied(workEvent);
    }

    private bool IsThirdOptionBackboneRequirementSatisfied(WorkEventData workEvent)
    {
        switch (workEvent.thirdOptionBackboneRequirementType)
        {
            case BackboneRequirementType.None:
                return true;
            case BackboneRequirementType.AtLeast:
                return BackboneSystem.CurrentValue >= workEvent.thirdOptionBackboneRequirementValue;
            case BackboneRequirementType.AtMost:
                return BackboneSystem.CurrentValue <= workEvent.thirdOptionBackboneRequirementValue;
            default:
                throw new System.InvalidOperationException(
                    $"打工事件“{workEvent.id}”的第三个选择项骨气要求类型必须为 0、1 或 2。");
        }
    }

    private bool IsActiveWorkEventThirdOptionAvailable()
    {
        return _activeWorkEvent.isCharacterWorkEvent
            ? IsCharacterThirdOptionAvailable(_activeWorkEvent.workEvent, _activeWorkEvent.affectionLevel)
            : IsThirdOptionAvailable(_activeWorkEvent.workEvent, _activeWorkEvent.proficiencyLevel);
    }

    private void ResolveActiveWorkEvent(WorkEventOptionIndex selectedOption)
    {
        WorkEventOption option;

        switch (selectedOption)
        {
            case WorkEventOptionIndex.Option1:
                option = _activeWorkEvent.workEvent.option1;
                break;
            case WorkEventOptionIndex.Option2:
                option = _activeWorkEvent.workEvent.option2;
                break;
            case WorkEventOptionIndex.Option3:
                if (!IsActiveWorkEventThirdOptionAvailable())
                {
                    string requirementName = _activeWorkEvent.isCharacterWorkEvent ? "好感度" : "熟练度";
                    throw new System.InvalidOperationException(
                        $"打工“{_activeWorkEvent.jobName}”当前{requirementName}或骨气值不满足第三个选择项的显示条件。");
                }

                option = _activeWorkEvent.workEvent.option3;
                break;
            default:
                throw new System.ArgumentOutOfRangeException(nameof(selectedOption), selectedOption, null);
        }

        int cashDelta = CalculateWorkEventCashDelta(
            _activeWorkEvent.jobRewardTotal,
            option.cashPercentage);
        totalReward = checked(totalReward + cashDelta);

        if (option.backboneDelta != 0)
        {
            BackboneSystem.Adjust(
                option.backboneDelta,
                $"第 {currentWeek} 周打工事件“{_activeWorkEvent.workEvent.id}”");
        }

        if (_activeWorkEvent.isCharacterWorkEvent && option.affectionDelta != 0)
        {
            if (string.IsNullOrWhiteSpace(_activeWorkEvent.npcName))
            {
                throw new System.InvalidOperationException(
                    $"角色打工“{_activeWorkEvent.jobName}”触发事件时缺少关联角色名称。");
            }

            if (AffectionManager.Instance == null)
            {
                throw new System.InvalidOperationException(
                    $"角色打工事件“{_activeWorkEvent.workEvent.id}”需要 AffectionManager 实例。");
            }

            AffectionManager.Instance.AddAffection(_activeWorkEvent.npcName, option.affectionDelta);
            RecordSettlementAffectionChange(_activeWorkEvent.npcName, option.affectionDelta);
        }

        string settlementLog =
            $"[JobManager] {_activeWorkEvent.jobName} 打工事件“{_activeWorkEvent.workEvent.id}”已结算：" +
            $"报酬 {option.cashPercentage:+#;-#;0}%（现金 {cashDelta:+#;-#;0}），骨气 {option.backboneDelta:+#;-#;0}";
        if (_activeWorkEvent.isCharacterWorkEvent)
            settlementLog += $"，{_activeWorkEvent.npcName}好感 {option.affectionDelta:+#;-#;0}";

        Debug.Log(settlementLog);
        ShowWorkEventResult(option);
    }

    private static int CalculateWorkEventCashDelta(int jobRewardTotal, int cashPercentage)
    {
        decimal adjustedReward = jobRewardTotal * (100m + cashPercentage) / 100m;
        int roundedReward = checked((int)System.Math.Round(
            adjustedReward,
            System.MidpointRounding.AwayFromZero));
        return checked(roundedReward - jobRewardTotal);
    }

    private void ShowWorkEventResult(WorkEventOption option)
    {
        _confirmDialogMode = ConfirmDialogMode.WorkEventResult;
        ConfigureWorkEventResultButton();
        SetWorkEventResultTextLayout();

        List<string> effectDescriptions = new List<string>();
        if (option.cashPercentage != 0)
            effectDescriptions.Add($"报酬 {option.cashPercentage:+#;-#;0}%");
        if (option.backboneDelta != 0)
            effectDescriptions.Add($"骨气 {option.backboneDelta:+#;-#;0}");
        if (_activeWorkEvent.isCharacterWorkEvent)
            effectDescriptions.Add($"{_activeWorkEvent.npcName}好感 {option.affectionDelta:+#;-#;0}");

        confirmDialogText.text = effectDescriptions.Count > 0
            ? $"{option.resultDescription}\n\n{string.Join("\n", effectDescriptions)}"
            : option.resultDescription;
        confirmDialogPanel.transform.localScale = Vector3.one * WorkEventDialogScale;
        confirmDialogPanel.SetActive(true);
    }

    private void CompleteActiveWorkEventResult()
    {
        confirmDialogPanel.SetActive(false);
        RestoreConfirmationButtonVisuals();
        _confirmDialogMode = ConfirmDialogMode.WorkExecution;

        if (_isWaitingForActiveWorkEvent)
        {
            _isWaitingForActiveWorkEvent = false;
            return;
        }

        CompleteWorkSettlement();
    }

    private void ApplyPendingBackboneChanges()
    {
        if (_pendingBackboneDelta == 0)
            return;

        BackboneSystem.Adjust(_pendingBackboneDelta, $"第 {currentWeek} 周打工结算");
    }

    private void RecordSettlementAffectionChange(string characterName, int delta)
    {
        if (!settlementAffectionDeltas.TryGetValue(characterName, out int currentDelta))
        {
            settlementAffectionDeltas.Add(characterName, delta);
            settlementAffectionCharacters.Add(characterName);
            return;
        }

        checked
        {
            settlementAffectionDeltas[characterName] = currentDelta + delta;
        }
    }

    private string GetSettlementAffectionText()
    {
        if (settlementAffectionCharacters.Count == 0)
            return string.Empty;

        List<string> changes = new List<string>();
        foreach (string characterName in settlementAffectionCharacters)
        {
            changes.Add($"{characterName} {settlementAffectionDeltas[characterName]:+#;-#;0}");
        }

        return string.Join("，", changes);
    }

    private void FillEmptySlotsWithLyingFlat()
    {
        for (int i = 0; i < actjobs.Length; i++)
        {
            if (actjobs[i] == null)
            {
                JobData lyingFlatJob = new JobData
                {
                    name = "躺平",
                    ischar = false,
                    apCost = 1,
                    timeType = TimeType.AllDay,
                    cdVal = 0,
                    rewards = new int[] { 0, 0, 0, 0 },
                    unlockWeek = 0,
                    imageName = "躺平",
                    head = "",
                    BG = "",
                    npcName = "",
                    Refs = new string[] { "报复性地每天睡满12个小时……", "听着喜欢的音乐剧磁带，时间过得很快。", "文学是逃避现实的最佳去处……" },
                    currentLevel = 0,
                    exp = 0,
                    curcd = 0
                };

                lyingFlatJob.instanceId = ++_instanceIdCounter;
                actjobs[i] = lyingFlatJob;
            }
        }
    }

    private void SelectWeeklyCgs()
    {
        actCG.Clear();
        int luckIndex = GetLuckIndex();
        Dictionary<string, List<CGInfo>> candidatesByJobType = new Dictionary<string, List<CGInfo>>();
        HashSet<int> addedJobInstances = new HashSet<int>();

        for (int scheduleIndex = 0; scheduleIndex < actjobs.Length; scheduleIndex++)
        {
            JobData job = actjobs[scheduleIndex];
            if (job == null || job.isEmpty || string.IsNullOrEmpty(job.imageName)
                || !addedJobInstances.Add(job.instanceId))
                continue;

            string cgPath = $"{WorkCgResourceDirectory}/打工cg-{job.imageName}-{luckIndex}";
            if (Resources.Load<Sprite>(cgPath) == null)
            {
                Debug.LogWarning($"[JobManager] 打工 CG 资源不存在，已跳过候选项：{cgPath}。");
                continue;
            }

            string jobTypeKey = GetWeeklyJobTypeKey(job);
            if (!candidatesByJobType.TryGetValue(jobTypeKey, out List<CGInfo> candidates))
            {
                candidates = new List<CGInfo>();
                candidatesByJobType.Add(jobTypeKey, candidates);
            }

            candidates.Add(new CGInfo
            {
                imageName = job.imageName,
                jobName = job.name,
                npcName = job.npcName,
                isCharJob = job.ischar,
                randomIndex = luckIndex,
                dayIndex = scheduleIndex / 3,
                scheduleIndex = scheduleIndex,
                jobInstanceId = job.instanceId
            });
        }

        // 打工事件在本周 CG 播完后才逐条显示，但触发类型已在 QueueWeeklyWorkEvents 中确定。
        HashSet<string> eventJobTypeKeys = new HashSet<string>(System.StringComparer.Ordinal);
        foreach (PendingWorkEvent pendingWorkEvent in _pendingWorkEvents)
        {
            eventJobTypeKeys.Add(GetWeeklyJobTypeKey(
                pendingWorkEvent.isCharacterWorkEvent,
                pendingWorkEvent.jobName,
                pendingWorkEvent.npcName));
        }

        int prioritizedTypeCount = 0;
        List<CGInfo> otherTypeRepresentatives = new List<CGInfo>();
        List<CGInfo> duplicateCandidates = new List<CGInfo>();
        foreach (KeyValuePair<string, List<CGInfo>> group in candidatesByJobType)
        {
            List<CGInfo> candidates = group.Value;
            int representativeIndex = UnityEngine.Random.Range(0, candidates.Count);
            CGInfo representative = candidates[representativeIndex];

            // 实际触发了打工事件的打工类型优先入选，每种类型只占一个代表名额。
            if (eventJobTypeKeys.Contains(group.Key) && actCG.Count < WeeklyCgCount)
            {
                actCG.Add(representative);
                prioritizedTypeCount++;
            }
            else
            {
                otherTypeRepresentatives.Add(representative);
            }

            for (int i = 0; i < candidates.Count; i++)
            {
                if (i != representativeIndex)
                    duplicateCandidates.Add(candidates[i]);
            }
        }

        // 事件类型之外，优先从本周其余打工类型中随机选取互不重复的代表补位。
        Shuffle(otherTypeRepresentatives);
        foreach (CGInfo candidate in otherTypeRepresentatives)
        {
            if (actCG.Count == WeeklyCgCount)
                break;

            actCG.Add(candidate);
        }

        // 本周不同打工类型仍不足三个时，才从剩余实例中随机补足，允许画面重复。
        Shuffle(duplicateCandidates);
        foreach (CGInfo candidate in duplicateCandidates)
        {
            if (actCG.Count == WeeklyCgCount)
                break;

            actCG.Add(candidate);
        }

        actCG.Sort((left, right) => left.scheduleIndex.CompareTo(right.scheduleIndex));
        Debug.Log(
            $"[JobManager] 第 {currentWeek} 周选取 {actCG.Count} 张打工 CG，其中优先匹配 {prioritizedTypeCount} 种触发打工事件的打工类型。");
    }

    private static void Shuffle<T>(List<T> items)
    {
        for (int i = items.Count - 1; i > 0; i--)
        {
            int swapIndex = UnityEngine.Random.Range(0, i + 1);
            T temporary = items[i];
            items[i] = items[swapIndex];
            items[swapIndex] = temporary;
        }
    }
    #endregion

    #region UI显示控制
    void show()
    {
        // 添加空值检查
        if (ShowDialog.Instance != null && ShowDialog.Instance.isDialogPlaying)
        {
            Debug.Log("[JobManager] 对话框正在播放，无法打开打工界面");
            return;
        }
        
        _isFirstSwitchButCueShown = true;
        isShow = true;
        workUI.SetActive(isShow);
        
        if (isShow)
        {
            if (workCGUI != null)
            {
                workCGUI.SetActive(false);
            }
            
            _savedDay = currentDay;
            _savedTimeSlot = currentTimeSlot;
            _savedTotalApUsed = totalApUsed;
            
            StartCoroutine(ShowWorkUICoroutine());
        }
        else
        {
            RemoveAllNonEmptyJobs();
            
            currentDay = _savedDay;
            currentTimeSlot = _savedTimeSlot;
            totalApUsed = _savedTotalApUsed;
            updateUI();
        }
    }
    
    private System.Collections.IEnumerator ShowWorkUICoroutine()
    {
        yield return null;
        OnNormalButClick();
        // 刷新打工槽位显示
        if (jobLogManager != null)
        {
            jobLogManager.updatelist(actjobs);
        }
        updateUI();
    }
    
    private void PlayWorkBgm()
    {
        if (SoundsManager.Instance != null && !string.IsNullOrEmpty(workBgmPath))
        {
            if (!_hasSavedPreviousBgm)
            {
                string currentBgm = SoundsManager.Instance.CurrentMusicPath;
                if (!string.IsNullOrEmpty(currentBgm))
                {
                    previousBgmPath = currentBgm;
                    _hasSavedPreviousBgm = true;
                }
            }
            
            SoundsManager.Instance.PlayMusic(workBgmPath);
        }
    }
    
    private void StopWorkBgm()
    {
        if (SoundsManager.Instance != null)
        {
            SoundsManager.Instance.FadeOutMusic();
            SoundsManager.Instance.PlayMusic("Audio/Music/小平房间循环曲");
            _hasSavedPreviousBgm = false;
        }
    }

    void CloseSettlementPanel()
    {
        SettlementPanel.SetActive(false);
        ReturnHomeStoryService.TryStartForReturnHome(ReturnHomeTriggerSource.WeeklySettlementClosed);
    }

    void CloseWorkPanel()
    {
        workUI.SetActive(false);
        isShow = false;
        
        RemoveAllNonEmptyJobs();
        
        currentDay = _savedDay;
        currentTimeSlot = _savedTimeSlot;
        totalApUsed = _savedTotalApUsed;
        updateUI();
    }

    void RemoveAllNonEmptyJobs()
    {
        int reservedAp = 0;
        for (int i = 0; i < actjobs.Length; i++)
        {
            if (actjobs[i] != null && actjobs[i].isEmpty)
            {
                reservedAp++;
            }
        }
        
        for (int i = 0; i < actjobs.Length; i++)
        {
            if (actjobs[i] != null && !actjobs[i].isEmpty)
            {
                actjobs[i] = null;
            }
        }
        
        foreach (var job in _allJobs.Values)
        {
            if (job != null)
                job.curcd = 0;
        }
        foreach (var job in _allcharJobs.Values)
        {
            if (job != null)
                job.curcd = 0;
        }
        
        totalChar = 0;
        totalApUsed = reservedAp;
        
        jobLogManager.updatelist(actjobs);
        updateUI();
    }

    void SwitchToMap()
    {
        if (ShowMapButton.instance != null)
        {
            workUI.SetActive(false);
            isShow = false;
            
            RemoveAllNonEmptyJobs();
            
            currentDay = _savedDay;
            currentTimeSlot = _savedTimeSlot;
            totalApUsed = _savedTotalApUsed;
            updateUI();
            
            if (ShowMapButton.instance.isShow)
            {
                ShowMapButton.instance.ShowMap();
            }
            
            ShowMapButton.instance.ShowMap();
        }
    }
    #endregion

    #region 打工动画与结算
    [Header("CG动画设置")]
    public float frameDuration = 0.3f;
    public int sequenceFrameCount = 3;
    public bool useFadeEffect = true;

    IEnumerator PlayCGAndPaySequence()
    {
        PlayWorkBgm();
        
        if (progressBarParent != null && !progressBarParent.activeInHierarchy)
        {
            progressBarParent.SetActive(true);
            yield return null;
        }
        
        if (playerIcon != null && !playerIcon.gameObject.activeInHierarchy)
        {
            playerIcon.gameObject.SetActive(true);
            yield return null;
        }
        
        if (cgItems.Count == 0)
        {
            InitializeProgressBar();
            yield return null;
        }
        
        if (workCGUI != null)
        {
            workCGUI.SetActive(true);
        }

        CG.gameObject.SetActive(false);
        if (reflectionText != null)
        {
            reflectionText.gameObject.SetActive(false);
        }
        isPlayingCG = true;
        _skipCGRequested = false;

        // 显示跳过按钮
        if (skipCGBtn != null)
        {
            skipCGBtn.gameObject.SetActive(true);
        }

        ResetProgressBar();

        yield return StartCoroutine(WaitForBlackoutTransition(false));

        for (int dayIndex = 0; dayIndex < 7; dayIndex++)
        {
            if (_skipCGRequested)
            {
                break;
            }

            ShowWeeklyCgForDay(dayIndex);
            yield return StartCoroutine(AdvanceProgressBarCoroutine(dayIndex));
        }

            StopWeeklyCgPresentation();
            if (CG.gameObject.activeSelf && useFadeEffect && !_skipCGRequested)
                yield return FadeOut(CG.gameObject, 0.2f);
            CG.gameObject.SetActive(false);

            isPlayingCG = false;
            if (skipCGBtn != null)
            {
                skipCGBtn.gameObject.SetActive(false);
            }

            // CG 已完整播放或被跳过后，依次处理普通打工池和角色打工池抽取的事件。
            yield return StartCoroutine(PlayQueuedWorkEvents());

            // 在进入小剧场前隐藏整个打工UI，避免跳过小剧场时闪现
            if (workUI != null)
            {
                workUI.SetActive(false);
            }

            // 检查 SmallTalkManager 和相关组件是否可用
            if (SmallTalkManager.Instance != null && 
                DialogList.Instance != null && 
                DialogList.Instance.smallTalk != null && 
                performedCharJobs.Count > 0)
            {
                // 显示跳过小剧场按钮并提高Canvas层级
                if (skipSmallTalkBtn != null)
                {
                    skipSmallTalkBtn.gameObject.SetActive(true);
                }
                RaiseSkipButtonCanvasOrder();
                
                int randomIndex = Random.Range(0, performedCharJobs.Count);
                string selectedNpc = performedCharJobs[randomIndex];
                
                Coroutine bgmMonitorCoroutine = StartCoroutine(MonitorAndRestoreWorkBgmCoroutine());
                
                yield return StartCoroutine(SmallTalkManager.Instance.PlayCharacterSideStory(
                    selectedNpc + "-对话" + (Random.value < 0.5 ? "1" : "2")
                ));
                
                StopCoroutine(bgmMonitorCoroutine);
                
                // 隐藏跳过小剧场按钮并恢复Canvas层级
                RestoreSkipButtonCanvasOrder();
                if (skipSmallTalkBtn != null)
                {
                    skipSmallTalkBtn.gameObject.SetActive(false);
                }
                
                if (SoundsManager.Instance != null && !string.IsNullOrEmpty(workBgmPath))
                {
                    SoundsManager.Instance.PlayMusic(workBgmPath);
                }
            }
            else if (performedCharJobs.Count > 0)
            {
                Debug.LogWarning($"[JobManager] 无法播放角色打工小剧场: SmallTalkManager.Instance={SmallTalkManager.Instance != null}, DialogList.Instance={DialogList.Instance != null}, smallTalk={DialogList.Instance?.smallTalk != null}");
            }
            else
            {
                // 没有小剧场播放时，隐藏跳过小剧场按钮
                if (skipSmallTalkBtn != null)
                {
                    skipSmallTalkBtn.gameObject.SetActive(false);
                }
            }

            // 使用黑屏过渡进入结算（UI已在小剧场播放前隐藏）
            yield return StartCoroutine(WaitForBlackoutTransitionWithCallback(() =>
            {
                CompleteWorkSettlement();
            }));
    }

    private void ShowWeeklyCgForDay(int dayIndex)
    {
        if (dayIndex != 0 && dayIndex != 2 && dayIndex != 4)
            return;

        int cgIndex = dayIndex / 2;
        if (cgIndex >= actCG.Count)
            return;

        CGInfo cgInfo = actCG[cgIndex];
        int randomIndex = cgInfo.randomIndex > 0 ? cgInfo.randomIndex : GetLuckIndex();
        string cgPath = $"{WorkCgResourceDirectory}/打工cg-{cgInfo.imageName}-{randomIndex}";
        Sprite sprite = Resources.Load<Sprite>(cgPath);
        if (sprite == null)
        {
            throw new System.InvalidOperationException(
                $"第 {currentWeek} 周打工 CG 已被选中但资源不存在：{cgPath}。");
        }

        if (weeklyCgFadeCoroutine != null)
        {
            StopCoroutine(weeklyCgFadeCoroutine);
            weeklyCgFadeCoroutine = null;
        }

        CG.sprite = sprite;
        CG.gameObject.SetActive(true);
        if (useFadeEffect)
        {
            weeklyCgFadeCoroutine = StartCoroutine(FadeIn(CG.gameObject, 0.2f));
        }
        else
        {
            CanvasGroup canvasGroup = CG.GetComponent<CanvasGroup>();
            if (canvasGroup != null)
                canvasGroup.alpha = 1f;
        }

        LoadSmallImagesForJob(cgInfo.imageName, randomIndex);
        if (smallImageAnimCoroutine != null)
            StopCoroutine(smallImageAnimCoroutine);
        smallImageAnimCoroutine = StartCoroutine(AnimateSmallImages());

        if (reflectionTextCoroutine != null)
            StopCoroutine(reflectionTextCoroutine);
        reflectionTextCoroutine = StartCoroutine(ShowReflectionText(cgInfo.imageName, randomIndex));
    }

    private void StopWeeklyCgPresentation()
    {
        if (weeklyCgFadeCoroutine != null)
        {
            StopCoroutine(weeklyCgFadeCoroutine);
            weeklyCgFadeCoroutine = null;
        }

        if (smallImageAnimCoroutine != null)
        {
            StopCoroutine(smallImageAnimCoroutine);
            smallImageAnimCoroutine = null;
        }

        if (reflectionTextCoroutine != null)
        {
            StopCoroutine(reflectionTextCoroutine);
            reflectionTextCoroutine = null;
        }

        if (leftSmallImage != null)
            leftSmallImage.transform.rotation = Quaternion.identity;
        if (rightSmallImage != null)
            rightSmallImage.transform.rotation = Quaternion.identity;
        if (reflectionText != null)
            reflectionText.gameObject.SetActive(false);
    }

    private IEnumerator WaitForBlackoutTransition(bool fadeInOut = true)
    {
        bool transitionComplete = false;
        
        if (BlackoutTransition.Instance != null)
        {
            if (fadeInOut)
            {
                BlackoutTransition.Instance.FadeInOut(() =>
                {
                    transitionComplete = true;
                });
            }
            else
            {
                BlackoutTransition.Instance.FadeOutOnly(() =>
                {
                    transitionComplete = true;
                });
            }
        }
        else
        {
            transitionComplete = true;
        }

        while (!transitionComplete)
        {
            yield return null;
        }
    }

    private IEnumerator WaitForBlackoutTransitionWithCallback(System.Action onBlackout)
    {
        bool transitionComplete = false;
        
        if (BlackoutTransition.Instance != null)
        {
            BlackoutTransition.Instance.FadeOutWithCallback(
                onBlackout,
                () =>
                {
                    transitionComplete = true;
                }
            );
        }
        else
        {
            onBlackout?.Invoke();
            transitionComplete = true;
        }

        while (!transitionComplete)
        {
            yield return null;
        }
    }
    
    private IEnumerator ShowReflectionText(string imageName, int index)
    {
        if (reflectionText == null) yield break;
        
        JobData job = null;
        
        foreach (var j in actjobs)
        {
            if (j != null && j.imageName == imageName)
            {
                job = j;
                break;
            }
        }
        
        if (job == null)
        {
            foreach (var j in actjobs)
            {
                if (j != null && j.ischar && !string.IsNullOrEmpty(j.npcName) && imageName == j.npcName)
                {
                    job = j;
                    break;
                }
            }
        }
        
        if (job == null || job.Refs == null || job.Refs.Length == 0)
        {
            reflectionText.gameObject.SetActive(false);
            yield break;
        }
        
        int refIndex = index - 1;
        if (refIndex < 0 || refIndex >= job.Refs.Length)
        {
            reflectionText.gameObject.SetActive(false);
            yield break;
        }
        
        string reflectionContent = job.Refs[refIndex];
        if (string.IsNullOrEmpty(reflectionContent))
        {
            reflectionText.gameObject.SetActive(false);
            yield break;
        }
        
        reflectionText.gameObject.SetActive(true);
        yield return StartCoroutine(TypeText(reflectionContent));
    }

    private IEnumerator TypeText(string text)
    {
        reflectionText.text = "";
        foreach (char c in text)
        {
            reflectionText.text += c;
            yield return new WaitForSeconds(typingSpeed);
        }
    }

    private void ResetProgressBar()
    {
        currentProgress = 0;
        
        foreach (var item in cgItems)
        {
            if (item != null)
            {
                item.Initialize();
            }
        }
        
        foreach (var decoration in decorationImages)
        {
            if (decoration != null)
            {
                decoration.color = decorationInactiveColor;
            }
        }
        
        if (playerIcon != null)
        {
            playerIcon.enabled = false;
            
            if (cgItems.Count > 0 && cgItems[0] != null)
            {
                Transform targetTransform = cgItems[0].transform;
                RectTransform targetRect = cgItems[0].GetComponent<RectTransform>();
                RectTransform playerRect = playerIcon.GetComponent<RectTransform>();
                
                if (playerRect != null && targetRect != null)
                {
                    Vector2 targetAnchoredPos = targetRect.anchoredPosition;
                    Vector2 targetPivot = targetRect.pivot;
                    Vector2 targetAnchorMin = targetRect.anchorMin;
                    Vector2 targetAnchorMax = targetRect.anchorMax;
                    
                    Transform originalParent = playerRect.parent;
                    
                    playerRect.SetParent(targetRect.parent);
                    playerRect.pivot = targetPivot;
                    playerRect.anchorMin = targetAnchorMin;
                    playerRect.anchorMax = targetAnchorMax;
                    playerRect.anchoredPosition = targetAnchoredPos + playerOffset;
                    
                    playerRect.SetParent(originalParent);
                }
                else
                {
                    Vector3 targetWorldPos = targetTransform.position;
                    targetWorldPos.z = playerIcon.transform.position.z;
                    playerIcon.transform.position = targetWorldPos;
                }
            }
        }
    }

    private IEnumerator AdvanceProgressBarCoroutine(int dayIndex)
    {
        if (dayIndex < 0 || dayIndex >= cgItems.Count)
        {
            yield break;
        }

        LittleCGItem item = cgItems[dayIndex];
        if (item != null)
        {
            ConfigureDailyCg(item, dayIndex);
        }

        yield return StartCoroutine(MovePlayerToPosition(dayIndex));
        UpdateDecorationColors(dayIndex);
        float elapsed = 0f;
        while (elapsed < 0.975f && !_skipCGRequested)
        {
            elapsed += Time.deltaTime;
            yield return null;
        }

        if (_skipCGRequested)
            yield break;

        currentProgress = dayIndex + 1;
        
        for (int i = 0; i < dayIndex && i < cgItems.Count; i++)
        {
            var previousItem = cgItems[i];
            if (previousItem != null)
            {
                previousItem.FadeOut(fadedAlpha);
            }
        }
    }

    private void ConfigureDailyCg(LittleCGItem item, int dayIndex)
    {
        string characterName = GetCharacterJobForDay(dayIndex);
        if (!string.IsNullOrEmpty(characterName))
        {
            Sprite headSprite = Resources.Load<Sprite>($"UI/WorkIcon/打工cg-{characterName}");
            if (headSprite == null)
            {
                throw new System.InvalidOperationException(
                    $"角色打工“{characterName}”缺少下方行程格头像资源：UI/WorkIcon/打工cg-{characterName}。");
            }

            item.SetCharacterHead(headSprite);
            item.ShowReward(CalculateDayReward(dayIndex));
            return;
        }

        JobData job = GetRandomNormalJobForDay(dayIndex);
        string imageName = job != null ? job.imageName : "躺平";
        int randomIndex = GetLuckIndex();
        string cgPath = $"{WorkCgResourceDirectory}/打工cg-{imageName}-{randomIndex}";
        Sprite sprite = Resources.Load<Sprite>(cgPath);
        if (sprite == null)
        {
            throw new System.InvalidOperationException(
                $"下方行程格缺少打工 CG 资源：{cgPath}。");
        }

        item.SetIcon(sprite);
        item.ShowIcon();
        if (job != null)
            item.ShowReward(CalculateDayReward(dayIndex));
    }

    private JobData GetRandomNormalJobForDay(int dayIndex)
    {
        List<JobData> jobs = new List<JobData>();
        for (int slot = 0; slot < 3; slot++)
        {
            int slotIndex = dayIndex * 3 + slot;
            if (slotIndex >= actjobs.Length)
                break;

            JobData job = actjobs[slotIndex];
            if (job != null && !job.isEmpty && !job.ischar && job.name != "躺平"
                && !string.IsNullOrWhiteSpace(job.imageName))
            {
                jobs.Add(job);
            }
        }

        return jobs.Count == 0 ? null : jobs[UnityEngine.Random.Range(0, jobs.Count)];
    }

    private string GetCharacterJobForDay(int dayIndex)
    {
        for (int slot = 0; slot < 3; slot++)
        {
            int slotIndex = dayIndex * 3 + slot;
            if (slotIndex < actjobs.Length)
            {
                var job = actjobs[slotIndex];
                if (job != null && !job.isEmpty && job.ischar && !string.IsNullOrEmpty(job.npcName))
                {
                    return job.npcName;
                }
            }
        }
        return null;
    }

    private int CalculateDayReward(int cellIndex)
    {
        int dayReward = 0;
        int dayIndex = cellIndex;
        
        HashSet<int> countedInstanceIds = new HashSet<int>();
        for (int slot = 0; slot < 3; slot++)
        {
            int slotIndex = dayIndex * 3 + slot;
            
            if (slotIndex < actjobs.Length)
            {
                var job = actjobs[slotIndex];
                if (job != null && !job.isEmpty && !countedInstanceIds.Contains(job.instanceId))
                {
                    countedInstanceIds.Add(job.instanceId);
                    int reward = 0;
                    if (job.ischar && !string.IsNullOrEmpty(job.npcName))
                    {
                        int affectionLevel = job.plannedAffectionLevel >= 0 
                            ? job.plannedAffectionLevel 
                            : (AffectionManager.Instance != null ? AffectionManager.Instance.GetAffectionLevel(job.npcName) : 0);
                        int safeLevel = Mathf.Clamp(affectionLevel, 0, job.rewards.Length - 1);
                        reward = job.rewards[safeLevel];
                    }
                    else
                    {
                        JobData originalJob = null;
                        if (_allJobs.TryGetValue(job.name, out originalJob))
                        {
                            int safeLevel = Mathf.Clamp(originalJob.currentLevel, 0, originalJob.rewards.Length - 1);
                            reward = originalJob.rewards[safeLevel];
                        }
                        else
                        {
                            int safeLevel = Mathf.Clamp(job.currentLevel, 0, job.rewards.Length - 1);
                            reward = job.rewards[safeLevel];
                        }
                    }
                    int finalReward = GetFinalReward(reward);
                    dayReward += finalReward;
                }
            }
        }
        
        return dayReward;
    }

    private IEnumerator MovePlayerToPosition(int targetIndex)
    {
        if (playerIcon == null) yield break;
        
        if (targetIndex < 0 || targetIndex >= cgItems.Count) yield break;
        
        if (!playerIcon.gameObject.activeInHierarchy)
        {
            playerIcon.gameObject.SetActive(true);
            yield return null;
        }

        playerIcon.enabled = true;
        Transform targetTransform = cgItems[targetIndex].transform;
        RectTransform targetRect = cgItems[targetIndex].GetComponent<RectTransform>();
        RectTransform playerRect = playerIcon.GetComponent<RectTransform>();
        
        if (playerRect != null && targetRect != null)
        {
            Vector2 targetAnchoredPos = targetRect.anchoredPosition + playerOffset;
            Vector2 targetPivot = targetRect.pivot;
            Vector2 targetAnchorMin = targetRect.anchorMin;
            Vector2 targetAnchorMax = targetRect.anchorMax;
            
            Transform originalParent = playerRect.parent;
            
            playerRect.SetParent(targetRect.parent);
            playerRect.pivot = targetPivot;
            playerRect.anchorMin = targetAnchorMin;
            playerRect.anchorMax = targetAnchorMax;
            
            Vector2 startPos = playerRect.anchoredPosition;
            
            playerRect.SetParent(originalParent);
            
            float elapsed = 0;
            while (elapsed < playerMoveDuration)
            {
                elapsed += Time.deltaTime;
                playerRect.anchoredPosition = Vector2.Lerp(startPos, targetAnchoredPos, elapsed / playerMoveDuration);
                yield return null;
            }
            
            playerRect.anchoredPosition = targetAnchoredPos;
            yield break;
        }

        Vector3 targetWorldPos = targetTransform.position;
        targetWorldPos.z = playerIcon.transform.position.z;
        
        if (currentProgress == 0)
        {
            playerIcon.transform.position = targetWorldPos;
        }
        else
        {
            Vector3 startPos = playerIcon.transform.position;
            float elapsed = 0;

            while (elapsed < playerMoveDuration)
            {
                elapsed += Time.deltaTime;
                playerIcon.transform.position = Vector3.Lerp(startPos, targetWorldPos, elapsed / playerMoveDuration);
                yield return null;
            }

            playerIcon.transform.position = targetWorldPos;
        }
    }

    private void UpdatePlayerAnimation()
    {
        if (playerIcon == null || !playerIcon.enabled)
            return;

        playerAnimTimer += Time.deltaTime;
        if (playerAnimTimer >= playerAnimInterval)
        {
            playerAnimTimer = 0;
            currentPlayerSpriteIndex = (currentPlayerSpriteIndex + 1) % 3;

            if (playerSprites[currentPlayerSpriteIndex] != null)
            {
                playerIcon.sprite = playerSprites[currentPlayerSpriteIndex];
            }
        }
    }

    private IEnumerator MonitorAndRestoreWorkBgmCoroutine()
    {
        while (true)
        {
            if (SoundsManager.Instance != null && !string.IsNullOrEmpty(workBgmPath))
            {
                string currentBgm = SoundsManager.Instance.CurrentMusicPath;
                bool isPlaying = SoundsManager.Instance.IsMusicPlaying;
                
                if (currentBgm != workBgmPath)
                {
                    SoundsManager.Instance.PlayMusic(workBgmPath);
                    yield return null;
                }
                else
                {
                    if (!isPlaying)
                    {
                        SoundsManager.Instance.PlayMusic();
                        yield return null;
                    }
                }
            }
            yield return new WaitForSeconds(0.5f);
        }
    }
    

    void FinishWork()
    {
        if (_settlementApplied)
        {
            Debug.LogError("[JobManager] 本周打工结算已完成，拒绝重复结算。");
            return;
        }

        _settlementApplied = true;
        ApplyPendingBackboneChanges();
        StopWorkBgm();
        
        if (ShowMapButton.instance != null && ShowMapButton.instance.isShow)
        {
            ShowMapButton.instance.ShowMap();
        }
        
        currentMoney += totalReward;
        currentMoney -= 1000;
        currentWeek++;
        totalDays += 7-usedDaysInWeek;
        usedDaysInWeek = 0;

        currentDay = (DayOfWeek)6;
        currentTimeSlot = TimeSlot.Morning;
        totalApUsed = 0;
        totalChar = 0;
        System.Array.Clear(actjobs, 0, actjobs.Length);

        if (workUI != null)
        {
            workUI.SetActive(false);
        }
        if (workCGUI != null)
        {
            workCGUI.SetActive(false);
        }
        if (jobDetailPanel != null)
        {
            jobDetailPanel.SetActive(false);
        }

        JobListManager.Nextweek();
        jobLogManager.updatelist(actjobs);
        
        // 保存当前周的运势用于结算面板显示
        settledLuck = currentLuck;
        
        RandomWeekLuck();
        if (PrayLuck.Instance != null)
        {
            PrayLuck.Instance.ResetWeeklyState();
        }

        ShowSettlementPanel();
        updateUI();

        // 周数变化，刷新感叹号状态
        if (StoryDotManager.Instance != null)
            StoryDotManager.Instance.NotifyStateChanged();
    }
    #endregion

    #region 打工动画辅助方法
    void LoadSmallImagesForJob(string imageName, int index)
    {
        currentLeftSpriteName = $"打工cg贴纸-{imageName}-{index}";
        currentRightSpriteName = $"打工表情-{imageName}-{index}";

        if (leftSmallImage != null)
        {
            Sprite leftSprite = GetSmallSprite(currentLeftSpriteName);
            leftSmallImage.sprite = leftSprite;
            leftSmallImage.enabled = leftSprite != null;
        }

        if (rightSmallImage != null)
        {
            Sprite rightSprite = GetSmallSprite(currentRightSpriteName);
            rightSmallImage.sprite = rightSprite;
            rightSmallImage.enabled = rightSprite != null;
        }
    }

    private Sprite GetSmallSprite(string spriteName)
    {
        if (_smallSpriteDict == null)
        {
            InitSmallImageDicts();
        }

        if (_smallSpriteDict != null && _smallSpriteDict.TryGetValue(spriteName, out Sprite sprite))
        {
            return sprite;
        }
        
        return null;
    }

    private void InitSmallImageDicts()
    {
        if (_smallSpriteDict != null) return;

        _smallSpriteDict = new Dictionary<string, Sprite>();

        Sprite[] leftSprites = Resources.LoadAll<Sprite>("UI/WorkIcon/WorkLabel_view_atlas");
        Sprite[] rightSprites = Resources.LoadAll<Sprite>("UI/WorkIcon/WorkHead_view_atlas");

        foreach (var sprite in leftSprites)
        {
            if (!_smallSpriteDict.ContainsKey(sprite.name))
            {
                _smallSpriteDict.Add(sprite.name, sprite);
            }
        }

        foreach (var sprite in rightSprites)
        {
            if (!_smallSpriteDict.ContainsKey(sprite.name))
            {
                _smallSpriteDict.Add(sprite.name, sprite);
            }
        }
    }

    System.Collections.IEnumerator AnimateSmallImages()
    {
        float timer = 0;
        float[] angles = new float[] { 20f, -20f };
        int currentIndex = 0;
        float holdDuration = 0.3f;

        while (true)
        {
            timer += Time.deltaTime;

            if (timer >= holdDuration)
            {
                currentIndex = (currentIndex + 1) % angles.Length;
                timer = 0;

                float angle = angles[currentIndex];

                if (leftSmallImage != null && leftSmallImage.enabled)
                {
                    leftSmallImage.transform.localRotation = Quaternion.Euler(0, 0, angle);
                }
                if (rightSmallImage != null && rightSmallImage.enabled)
                {
                    rightSmallImage.transform.localRotation = Quaternion.Euler(0, 0, -angle);
                }
            }

            yield return new WaitForFixedUpdate();
        }
    }

    System.Collections.IEnumerator FadeIn(GameObject obj, float duration)
    {
        CanvasGroup canvasGroup = obj.GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = obj.AddComponent<CanvasGroup>();
        }

        canvasGroup.alpha = 0;
        float elapsed = 0;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            canvasGroup.alpha = Mathf.Clamp01(elapsed / duration);
            yield return null;
        }

        canvasGroup.alpha = 1;
    }

    System.Collections.IEnumerator FadeOut(GameObject obj, float duration)
    {
        CanvasGroup canvasGroup = obj.GetComponent<CanvasGroup>();
        if (canvasGroup == null)
        {
            canvasGroup = obj.AddComponent<CanvasGroup>();
        }

        canvasGroup.alpha = 1;
        float elapsed = 0;

        while (elapsed < duration)
        {
            elapsed += Time.deltaTime;
            canvasGroup.alpha = 1 - Mathf.Clamp01(elapsed / duration);
            yield return null;
        }

        canvasGroup.alpha = 0;
    }
    #endregion

    #region 打工升级与报酬
    void LevelUp(JobData job)
    {
        int maxLevel = job.rewards.Length - 1;
        if (job.currentLevel < maxLevel)
        {
            job.currentLevel++;
            levelUpJobs.Add(job.name);
        }
    }

    int GetFinalReward(int baseReward)
    {
        int finalReward = currentLuck switch
        {
            LuckType.吉 => Mathf.RoundToInt(baseReward * 1.2f),
            LuckType.晦 => Mathf.RoundToInt(baseReward * 0.8f),
            _ => baseReward
        };
        Debug.Log($"[JobManager] GetFinalReward: 基础奖励={baseReward}, 运势={currentLuck}, 最终奖励={finalReward}");
        return finalReward;
    }
    #endregion

    #region 打工详情
    public void ShowJobDetail(JobData job)
    {
        if (jobDetailPanel == null) return;

        // 角色打工使用好感度等级，普通打工使用currentLevel
        int displayLevel;
        int displayReward;
        if (job.ischar && !string.IsNullOrEmpty(job.npcName))
        {
            displayLevel = AffectionManager.Instance != null 
                ? AffectionManager.Instance.GetAffectionLevel(job.npcName) 
                : 0;
            int safeLevel = Mathf.Clamp(displayLevel, 0, job.rewards.Length - 1);
            displayReward = job.rewards[safeLevel];
        }
        else
        {
            displayLevel = job.currentLevel;
            displayReward = job.rewards[job.currentLevel];
        }

        jobDetailTitle.text = job.name;
        jobDetailText.text = $"工时：{job.apCost}\n" +
                            $"等级：{GetJobLevelName(displayLevel)}\n" +
                            $"薪资：${displayReward}";

        if (jobDetailDescription != null)
        {
            if (!string.IsNullOrEmpty(job.Description))
            {
                jobDetailDescription.text = job.Description;
                jobDetailDescription.gameObject.SetActive(true);
            }
            else
            {
                jobDetailDescription.gameObject.SetActive(false);
            }
        }

        if (jobDetailCondition != null)
        {
            string conditionText = GetJobConditionText(job);
            if (!string.IsNullOrEmpty(conditionText))
            {
                jobDetailCondition.text = conditionText;
                jobDetailCondition.gameObject.SetActive(true);
                if (jobDetailConditionBg != null)
                {
                    int lineCount = conditionText.Split('\n').Length;
                    string bgPath = $"UI/WorkIcon/打工条件-{GetChineseNumber(lineCount)}行";
                    Sprite bgSprite = Resources.Load<Sprite>(bgPath);
                    if (bgSprite != null)
                    {
                        jobDetailConditionBg.sprite = bgSprite;
                        jobDetailConditionBg.enabled = true;
                        jobDetailConditionBg.gameObject.SetActive(true);
                    }
                    else
                    {
                        jobDetailConditionBg.enabled = false;
                        jobDetailConditionBg.gameObject.SetActive(false);
                    }
                }
            }
            else
            {
                jobDetailCondition.gameObject.SetActive(false);
                if (jobDetailConditionBg != null)
                {
                    jobDetailConditionBg.enabled = false;
                    jobDetailConditionBg.gameObject.SetActive(false);
                }
            }
        }

        if (jobDetailImage != null)
        {
            string imageIndex = job.ischar && !string.IsNullOrEmpty(job.npcName) ? job.npcName : job.imageName;
            if (!string.IsNullOrEmpty(imageIndex))
            {
                Sprite sprite = Resources.Load<Sprite>("UI/WorkIcon/打工名片-" + imageIndex);
                if (sprite != null)
                {
                    jobDetailImage.sprite = sprite;
                    jobDetailImage.enabled = true;
                    jobDetailImage.gameObject.SetActive(true);
                    
                    RectTransform rectTransform = jobDetailImage.GetComponent<RectTransform>();
                    if (rectTransform != null)
                    {
                        if (job.ischar)
                        {
                            rectTransform.sizeDelta = new Vector2(203, 215);
                        }
                        else
                        {
                            rectTransform.sizeDelta = jobDetailImageOriginalSize;
                        }
                    }
                }
                else
                {
                    jobDetailImage.enabled = false;
                    jobDetailImage.gameObject.SetActive(false);
                }
            }
            else
            {
                jobDetailImage.enabled = false;
                jobDetailImage.gameObject.SetActive(false);
            }
        }

        if (jobDetailExpressionImage != null)
        {
            if (!string.IsNullOrEmpty(job.imageName))
            {
                string spriteName = $"打工表情-{job.imageName}-1";
                Sprite expressionSprite = GetSmallSprite(spriteName);
                if (expressionSprite != null)
                {
                    jobDetailExpressionImage.sprite = expressionSprite;
                    jobDetailExpressionImage.enabled = true;
                    jobDetailExpressionImage.gameObject.SetActive(true);
                }
                else
                {
                    jobDetailExpressionImage.enabled = false;
                    jobDetailExpressionImage.gameObject.SetActive(false);
                }
            }
            else
            {
                jobDetailExpressionImage.enabled = false;
                jobDetailExpressionImage.gameObject.SetActive(false);
            }
        }

        jobDetailPanel.SetActive(true);
    }

    public void HideJobDetail()
    {
    }

    private string GetChineseNumber(int number)
    {
        string[] chineseNumbers = { "", "一", "二", "三", "四", "五", "六", "七", "八", "九", "十" };
        if (number <= 0 || number >= chineseNumbers.Length)
        {
            return number.ToString();
        }
        return chineseNumbers[number];
    }

    private string GetJobConditionText(JobData job)
    {
        System.Text.StringBuilder conditions = new System.Text.StringBuilder();

        if (job.ischar)
        {
            conditions.AppendLine("仅能从白天开始");
            conditions.Append("每周限3次");
            return conditions.ToString().Trim();
        }

        switch (job.timeType)
        {
            case TimeType.NightOnly:
                conditions.AppendLine("仅能从晚上开始");
                break;
            case TimeType.DayOnly:
                conditions.AppendLine("仅能从白天开始");
                break;
            case TimeType.SundayOnly:
                conditions.AppendLine("仅周日可进行");
                break;
            case TimeType.MorningOnly:
                conditions.AppendLine("仅能从上午开始");
                break;
            case TimeType.AfternoonOnly:
                conditions.AppendLine("仅能从下午开始");
                break;
        }

        if (job.cdVal > 0)
        {
            conditions.AppendLine($"每周限{job.cdVal}次");
            conditions.Append("无法连续进行");
        }

        return conditions.ToString().Trim();
    }

    private string GetJobLevelName(int level)
    {
        return level switch
        {
            0 => "新手",
            1 => "熟手",
            2 => "老手",
            3 => "大师",
            _ => "未知等级"
        };
    }
    #endregion

    #region UI更新
    void updateUI()
    {
        if (moneyText != null)
        {
            moneyText.text = $"现金/{currentMoney:N0}\n债务/{totalDebt:N0}";
        }

        if (weekText != null)
        {
            string dayOfWeekStr = GetDayOfWeekString(currentDay);
            weekText.text = $"第{currentWeek}周/（{dayOfWeekStr}）";
        }

        if (monthText != null)
        {
            System.DateTime currentDate = startDate.AddDays(totalDays);
            monthText.text = $"{currentDate.Month}月{currentDate.Day}日";
        }
    }

    private string GetDayOfWeekString(DayOfWeek day)
    {
        switch (day)
        {
            case DayOfWeek.Sun: return "日";
            case DayOfWeek.Mon: return "一";
            case DayOfWeek.Tue: return "二";
            case DayOfWeek.Wed: return "三";
            case DayOfWeek.Thu: return "四";
            case DayOfWeek.Fri: return "五";
            case DayOfWeek.Sat: return "六";
            default: return "日";
        }
    }

    void ShowSettlementPanel()
    {
        if (SettlementPanel == null) return;

        settlementTitleText.text = $"结算--第{currentWeek - 1}周";
        livingCostText.text = "生活费：-$1000";

        // 获取运势显示文本
        string luckText = settledLuck switch
        {
            LuckType.吉 => "（吉）",
            LuckType.晦 => "（晦）",
            _ => "（平）"
        };
        rewardText.text = $"总收入：+${totalReward:N0} {luckText}";
        remainingMoneyText.text = $"剩余：${currentMoney:N0}";

        string levelUpSummary = levelUpJobs.Count > 0
            ? "升级：" + string.Join(", ", levelUpJobs)
            : "本周无升级";
        string affectionSummary = GetSettlementAffectionText();
        levelUpText.text = levelUpSummary;
        UpdateSettlementAffectionRow(affectionSummary);

        SettlementPanel.SetActive(true);
        Canvas.ForceUpdateCanvases();
        LayoutRebuilder.ForceRebuildLayoutImmediate(settlementContent);
        settlementScrollRect.StopMovement();
        settlementScrollRect.verticalNormalizedPosition = 1f;
    }
    #endregion

    #region 打工判断逻辑
    private int FindFirstValidSlot(JobData job)
    {
        int requiredSlots = job.apCost;
        int slotIndex = 0;
        
        while (slotIndex < actjobs.Length)
        {
            if (actjobs[slotIndex] == null)
            {
                int dayIndex = slotIndex / 3;
                bool hasEmptyJobInDay = false;
                for (int j = dayIndex * 3; j < dayIndex * 3 + 3 && j < actjobs.Length; j++)
                {
                    if (actjobs[j] != null && actjobs[j].isEmpty)
                    {
                        hasEmptyJobInDay = true;
                        break;
                    }
                }
                
                if (hasEmptyJobInDay)
                {
                    slotIndex = (dayIndex + 1) * 3;
                    continue;
                }
                
                int dayProgress = slotIndex / 3;
                int dayIndexInWeek = dayProgress % 7;
                TimeSlot slotTime = (TimeSlot)(slotIndex % 3);
                
                bool timeMatch;
                if (job.ischar)
                {
                    timeMatch = slotTime == TimeSlot.Morning;
                }
                else
                {
                    timeMatch = job.timeType switch
                    {
                        TimeType.AllDay => true,
                        TimeType.DayOnly => slotTime is TimeSlot.Morning or TimeSlot.Afternoon,
                        TimeType.NightOnly => slotTime == TimeSlot.Night,
                        TimeType.SundayOnly => dayIndexInWeek == 0,
                        TimeType.MorningOnly => slotTime == TimeSlot.Morning,
                        TimeType.CharOnly => slotTime == TimeSlot.Morning,
                        TimeType.AfternoonOnly => slotTime == TimeSlot.Afternoon,
                        _ => true
                    };
                }
                
                if (!timeMatch)
                {
                    slotIndex++;
                    continue;
                }
                
                int availableSlots = 0;
                for (int i = slotIndex; i < actjobs.Length && availableSlots < requiredSlots; i++)
                {
                    int checkDayIndex = i / 3;
                    bool checkHasEmptyJob = false;
                    for (int j = checkDayIndex * 3; j < checkDayIndex * 3 + 3 && j < actjobs.Length; j++)
                    {
                        if (actjobs[j] != null && actjobs[j].isEmpty)
                        {
                            checkHasEmptyJob = true;
                            break;
                        }
                    }
                    
                    if (checkHasEmptyJob)
                    {
                        break;
                    }
                    
                    if (actjobs[i] == null)
                    {
                        availableSlots++;
                    }
                    else
                    {
                        break;
                    }
                }
                
                if (availableSlots >= requiredSlots)
                {
                    return slotIndex;
                }
                
                slotIndex++;
            }
            else
            {
                slotIndex++;
            }
        }
        
        return -1;
    }
    
    public bool CanJobBeTaken(JobData job)
    {
        int firstValidSlot = FindFirstValidSlot(job);
        if (firstValidSlot < 0) return false;

        if (job.ischar)
        {
            if (totalChar >= 3) return false;
            if (!string.IsNullOrEmpty(job.unlockDialogKeyword))
            {
                if (!DialogKeywordDetector.IsKeywordUnlocked(job.unlockDialogKeyword))
                {
                    return false;
                }
            }
            return true;
        }

        if (job.cdVal > 0 && job.curcd >= job.cdVal) return false;

        if (job.cdVal > 0 && job.timeType != TimeType.SundayOnly)
        {
            if (firstValidSlot > 0)
            {
                var prevJob = actjobs[firstValidSlot - 1];
                if (prevJob != null && prevJob.name == job.name)
                {
                    return false;
                }
            }
        }

        return true;
    }

    public void UpdateSwitchButCueState()
    {
        bool hasUnclickedNormalCue = false;
        bool hasUnclickedCharCue = false;
        bool hasUnclickedCue = false;
        
        if (JobListManager.Instance != null)
        {
            hasUnclickedNormalCue = JobListManager.Instance.HasUnclickedCueInJobs();
            hasUnclickedCharCue = JobListManager.Instance.HasUnclickedCueInCharJobs();
        }
        
        hasUnclickedCue = hasUnclickedNormalCue || hasUnclickedCharCue;
        
        if (SwitchButCue != null)
        {
            bool shouldShowSwitchCue = hasUnclickedCue;
            if (!_isFirstSwitchButCueShown)
            {
                shouldShowSwitchCue = true;
            }
            
            SwitchButCue.SetActive(shouldShowSwitchCue);
        }
        
        if (normalButCue != null)
        {
            normalButCue.SetActive(hasUnclickedNormalCue);
        }
        
        if (charWorkButCue != null)
        {
            charWorkButCue.SetActive(hasUnclickedCharCue);
        }
    }
    #endregion

    #region 运势逻辑
    /// <summary>
    /// 重置本周运势为默认值"平"
    /// </summary>
    public void RandomWeekLuck()
    {
        currentLuck = LuckType.平;
        Debug.Log($"[JobManager] 本周运势已重置为默认值: {currentLuck}, 运势索引: {GetLuckIndex()}");
    }

    /// <summary>
    /// 点击雕像后随机抽取运势（从吉、平、晦三个中随机）
    /// </summary>
    public void DrawLuckAfterPray()
    {
        System.Array lucks = System.Enum.GetValues(typeof(LuckType));
        currentLuck = (LuckType)lucks.GetValue(Random.Range(0, lucks.Length));
        Debug.Log($"[JobManager] 祈祷后抽取运势: {currentLuck}, 运势索引: {GetLuckIndex()}");
    }

    /// <summary>
    /// 根据运势返回对应的CG小图标索引
    /// 吉 -> 1, 平 -> 2, 晦 -> 3
    /// </summary>
    private int GetLuckIndex()
    {
        return currentLuck switch
        {
            LuckType.吉 => 1,
            LuckType.平 => 2,
            LuckType.晦 => 3,
            _ => 2
        };
    }

    public void ShowPrayTip(System.Action onComplete = null)
    {
        luckTipPanel.SetActive(true);
        StartCoroutine(ShowPrayTipCoroutine(onComplete));
    }

    public void ShowBackboneTip(string statusText, System.Action onComplete = null)
    {
        if (string.IsNullOrWhiteSpace(statusText))
            throw new System.ArgumentException("骨气状态提示文本不能为空。", nameof(statusText));
        if (luckTipPanel == null || luckText == null)
            throw new System.InvalidOperationException("骨气状态提示需要 luckTipPanel 和 luckText 引用。");

        luckTipPanel.SetActive(true);
        StartCoroutine(ShowBackboneTipCoroutine(statusText, onComplete));
    }

    private IEnumerator ShowPrayTipCoroutine(System.Action onComplete)
    {
        luckText.text = "划过十字，你闭上眼，十指交扣，在圣母像前祷告。";
        yield return new WaitForSeconds(2f);

        // 点击雕像后随机抽取运势
        DrawLuckAfterPray();

        string luckDesc = currentLuck switch
        {
            LuckType.吉 => "本周运势：大吉（报酬+20%）",
            LuckType.晦 => "本周运势：晦气（报酬-20%）",
            _ => "本周运势：平（报酬不变）"
        };

        Debug.Log($"[JobManager] 显示运势提示: {currentLuck} -> {luckDesc}");

        luckText.text = luckDesc;
        yield return new WaitForSeconds(2f);

        luckTipPanel.SetActive(false);
        onComplete?.Invoke();
    }

    private IEnumerator ShowBackboneTipCoroutine(string statusText, System.Action onComplete)
    {
        luckText.text = statusText;
        yield return new WaitForSeconds(2f);
        luckTipPanel.SetActive(false);
        onComplete?.Invoke();
    }
    #endregion

    #region 空打工测试
    void AddEmptyJop(int count)
    {
        for (int i = 0; i < count && i < actjobs.Length; i++)
        {
            if (actjobs[i] == null)
            {
                JobData emptyJob = new JobData
                    {
                        name = "空打工",
                        isEmpty = true,
                        apCost = 1,
                        imageName = "",
                        instanceId = ++_instanceIdCounter
                    };
                actjobs[i] = emptyJob;
            }
        }
        jobLogManager.updatelist(actjobs);
        updateUI();
    }

    public void SetDayJobsEmpty(int dayIndex)
    {
        if (dayIndex < 0 || dayIndex > 6) return;

        int startSlot = dayIndex * 3;
        for (int i = 0; i < 3; i++)
        {
            int slotIndex = startSlot + i;
            if (slotIndex < actjobs.Length)
            {
                JobData emptyJob = new JobData
                    {
                        name = "空打工",
                        isEmpty = true,
                        apCost = 1,
                        imageName = "",
                        instanceId = ++_instanceIdCounter
                    };
                actjobs[slotIndex] = emptyJob;
            }
        }
        
        jobLogManager.updatelist(actjobs);
    }


    public void AdvanceTimeByDays(int days)
    {
        if (days <= 0) return;

        int apToAdd = days * 3;
        totalApUsed += apToAdd;
        totalDays += days;

        RefreshTimeFromAp();
        updateUI();
    }
    
    public void AdvanceOneDayAndSetEmpty()
    {
        usedDaysInWeek++;
        int dayIndex = ((int)currentDay + 1) % 7;
        int startSlot = dayIndex * 3;

        JobData emptyJob = new JobData
        {
            name = "拜访",
            isEmpty = true,
            cannotBeRemoved = true,
            apCost = 3,
            imageName = "",
            instanceId = ++_instanceIdCounter
        };

        for (int i = 0; i < 3; i++)
        {
            int slotIndex = startSlot + i;
            if (slotIndex < actjobs.Length)
            {
                actjobs[slotIndex] = emptyJob;
            }
        }
        
        AdvanceTimeByDays(1);

        jobLogManager.updatelist(actjobs);
        updateUI();

        // 天数变化，刷新感叹号状态
        if (StoryDotManager.Instance != null)
            StoryDotManager.Instance.NotifyStateChanged();
    }

    int FindFirstAvailable3APSlot()
    {
        for (int dayIndex = 0; dayIndex < 7; dayIndex++)
        {
            int startSlot = dayIndex * 3;
            
            bool isDayEmpty = true;
            for (int i = 0; i < 3; i++)
            {
                int slotIndex = startSlot + i;
                if (slotIndex >= actjobs.Length || actjobs[slotIndex] != null)
                {
                    isDayEmpty = false;
                    break;
                }
            }
            
            if (isDayEmpty)
            {
                return startSlot;
            }
        }
        
        return -1;
    }
    
    #endregion

    #region 存档支持方法
    /// <summary>
    /// 获取活动打工数组（供存档系统使用）
    /// </summary>
    public JobData[] GetActJobs()
    {
        return actjobs;
    }

    /// <summary>
    /// 清空活动打工数组（供存档系统使用）
    /// </summary>
    public void ClearActJobs()
    {
        System.Array.Clear(actjobs, 0, actjobs.Length);
    }

    /// <summary>
    /// 设置指定槽位的打工（供存档系统使用）
    /// </summary>
    public void SetActJob(int slotIndex, JobData job, int instanceId)
    {
        if (slotIndex >= 0 && slotIndex < actjobs.Length)
        {
            job.instanceId = instanceId;
            actjobs[slotIndex] = job;
        }
    }

    /// <summary>
    /// 获取本周已使用天数（供存档系统使用）
    /// </summary>
    public int GetUsedDaysInWeek()
    {
        return usedDaysInWeek;
    }

    /// <summary>
    /// 设置本周已使用天数（供存档系统使用）
    /// </summary>
    public void SetUsedDaysInWeek(int value)
    {
        usedDaysInWeek = value;
    }

    /// <summary>
    /// 同步保存的状态变量（供存档系统使用）
    /// 防止关闭面板时恢复到错误的状态
    /// </summary>
    public void SyncSavedState()
    {
        _savedDay = currentDay;
        _savedTimeSlot = currentTimeSlot;
        _savedTotalApUsed = totalApUsed;
    }

    /// <summary>
    /// 重新计算角色打工计数器（供存档系统使用）
    /// 因为 SetActJob 不会更新 totalChar，需要在恢复槽位后调用
    /// </summary>
    public void RecalculateTotalChar()
    {
        totalChar = 0;
        foreach (var job in actjobs)
        {
            if (job != null && job.ischar)
            {
                totalChar++;
            }
        }
        Debug.Log($"[JobManager] 重新计算 totalChar={totalChar}");
    }

    /// <summary>
    /// 刷新打工列表UI（供存档系统使用）
    /// </summary>
    public void RefreshJobLogUI()
    {
        if (jobLogManager != null)
        {
            jobLogManager.updatelist(actjobs);
        }
        updateUI();
    }
    #endregion

    #region 测试功能
    public void TestPlayAllSmallTalks()
    {
        if (SmallTalkManager.Instance == null) return;

        StartCoroutine(TestPlayAllSmallTalksCoroutine());
    }

    private IEnumerator TestPlayAllSmallTalksCoroutine()
    {
        HashSet<string> npcNames = new HashSet<string>();
        foreach (var job in _allcharJobs.Values)
        {
            if (!string.IsNullOrEmpty(job.npcName))
            {
                npcNames.Add(job.npcName);
            }
        }

        if (npcNames.Count == 0) yield break;

        int total = 0;
        foreach (string npcName in npcNames)
        {
            for (int i = 1; i <= 2; i++)
            {
                string smallTalkName = $"{npcName}-对话{i}";

                bool finished = false;
                total++;
                bool isLast = (total == npcNames.Count * 2);
                yield return StartCoroutine(SmallTalkManager.Instance.PlayCharacterSideStory(smallTalkName, isLast));
                finished = true;
            }
        }
    }
    #endregion

    /// <summary>
    /// 重置静态状态（由 StaticStateResetManager 在存读档时调用）
    /// </summary>
    public static void ResetStaticState()
    {
        _smallSpriteDict = null;  // 设为 null，让下次使用时重新加载
        _instanceIdCounter = 0;
        Debug.Log("[JobManager] 静态状态已重置: _smallSpriteDict=null, _instanceIdCounter=0");
    }
}
