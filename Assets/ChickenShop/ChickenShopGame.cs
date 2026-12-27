using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using TMPro;
using static ShopRules;
using static ShopMenu;

public sealed class ChickenShopGame : MonoBehaviour
{
    [Serializable]
    private sealed class Save
    {
        [UnityEngine.Serialization.FormerlySerializedAs("sales")] public int totalSales;
        [UnityEngine.Serialization.FormerlySerializedAs("reputation")] public int rep = 50;
        public int day = 1, cash = 30000, stock = 3;
        public int stockPieces, stockBoneless;
        public bool hasFryer2, hallOpen, stockedUnlockedIngredients;
        public string menus = "tongdak";
        public int upgrades, ending;
        public int worker = -1;
        public int sales { get => totalSales; set => totalSales = value; }
        public int reputation { get => rep; set => rep = value; }
    }

    private sealed class Order
    {
        public int number, recipe, request, channel, table;
        public float received, promise, pickup, deadline, eatingUntil;
        public bool registered;
        public bool WantsQuarters => request == QuarterRequest;
        public bool accepted, noted, sides, relativePickup;
        public int receiptSlot = -1;
    }

    private enum Stage { Raw, Prepared, ParFried, Fried, Seasoned, Packed }

    private sealed class Food
    {
        public int recipe;
        public Stage stage;
        public bool quartered;
        public float quality = 1, frySeconds;
    }

    private sealed class Cooker
    {
        public Food food;
        public float started, duration, fryTarget;
        public bool parCook;
        public BonelessBasket batch;
        public void Clear()
        {
            batch?.Dispose();
            batch = null;
            food = null;
        }
        public float FryElapsed(float time) => Mathf.Max(0, time - started);
        public float FrySeconds(float time) => food.frySeconds + FryElapsed(time);

        public Transform Basket { get; private set; }
        private Transform foodAnchor;
        private Vector3 raisedBasket, raisedFood;
        private float depth;

        public void BindBasket(Transform mesh, Transform anchor)
        {
            Basket = mesh;
            foodAnchor = anchor;
            if (Basket == null) return;
            raisedBasket = Basket.localPosition;
            raisedFood = anchor.localPosition;
        }

        public void MoveBasket(float deltaTime)
        {
            if (Basket == null) return;
            float target = food != null ? 1 : 0;
            if (depth == target) return;
            depth = Mathf.MoveTowards(depth, target, deltaTime / .35f);
            Vector3 offset = Vector3.down * Mathf.SmoothStep(0, .12f, depth);
            Basket.localPosition = raisedBasket + offset;
            foodAnchor.localPosition = raisedFood + offset;
        }
    }

    private const string SaveKey = "chickenShop";
    private const string PreviousSaveKey = "ChickenShop.Day.v1";
    private const int PickupMinutes = 23;
    private const int PhonePickup = 0, WalkIn = 1, DineIn = 2, PhoneDelivery = 3;
    // ID는 저장 데이터의 비트 위치이므로 항목을 삭제해도 재정렬하지 않는다.
    private static readonly Dictionary<int, (string name, int price)> Upgrades = new()
    {
        [0] = ("튀김기 추가", 60000),
        [1] = ("냉동고 확장", 15000),
        [2] = ("홀 확장", 200000),
        [3] = ("후라이드치킨", 30000),
        [4] = ("양념치킨", 40000),
        [5] = ("순살치킨", 40000),
        [7] = ("에어컨", 12000),
        [8] = ("히터 기능", 8000),
        [9] = ("간장치킨", 50000),
        [10] = ("치즈치킨", 50000),
        [11] = ("매운치킨", 50000),
        [12] = ("아르바이트생", 6000)
    };
    private static readonly string[] Incidents =
    {
        "단체 손님 · F 테이블 연결", "소란 · F 제지 / Q 방치", "주류 주문 · F 신분증 확인 후 응대 / Q 바로 판매",
        "실내 흡연 · F 제지 / Q 방치", "다툼 · F 직접 제지 / Q 방관 / R 경찰 호출",
        "먹튀 시도 · F 계산 요청 / Q 방치"
    };
    private static readonly string[] WorkerSkills = { "홀 서빙", "자리 청소", "맥주 따르기", "설거지" };

    public TMP_Text status, receipts, prompt, notification, guide;
    [SerializeField] private GameObject tabletRoot;
    [SerializeField] private TMP_Text tabletTabs, tabletRows, tabletDetail, tabletNotice, tabletItem;
    [SerializeField] private TMP_Text tabletFacilityTab, tabletPrevious, tabletNext, tabletConfirm, tabletClose;
    [SerializeField] private GameObject tabletStockCard, tabletFacilityGrid;
    [SerializeField] private TMP_Text[] tabletMenuNames, tabletMenuInfo, tabletMenuUnlock;
    [SerializeField] private TMP_Text tabletFryerPurchase, tabletHallPurchase;
    private static readonly int[] MenuUpgradeIds = { 3, 4, 5, 9, 10, 11 };
    [SerializeField] private Renderer heldFood;
    [SerializeField] private GameObject prepBoxVisual, prepBagVisual;
    [SerializeField] private Transform[] prepBoxFlaps;
    [SerializeField] private Transform prepBoxLid;
    [SerializeField] private ShopStation[] receiptPapers;
    [SerializeField] private Transform receiptInHand;
    [SerializeField] private BoxCollider receiptSurface;
    [SerializeField] private AudioSource phoneAudio;
    [SerializeField] private GameObject posRoot;
    [SerializeField] private TMP_Text posTicket, posRequest, posMessage, posSubmit, posClose, posClear, posCloseShop, posEdit;
    [SerializeField] private TMP_Text[] posMenuCards;
    [SerializeField] private TMP_Text[] posLines, posLess, posMore, posLineQty, posLinePrice;
    [SerializeField] private GameObject[] posLineRoots;
    private readonly List<int> basketOrder = new();
    [SerializeField] private GameObject gameOverRoot;
    [SerializeField] private TMP_Text gameOverRestart, tabletRestart, clockLabel, goalLabel;
    [SerializeField] private ShopStation fridgeStation;
    [SerializeField] private GameObject fridgeClosedModel;
    [SerializeField] private GameObject fridgeOpenModel;
    [SerializeField] private GameObject fridgeClosedInteraction;
    [SerializeField] private GameObject sauceBowlVisual;
    [SerializeField] private GameObject[] ingredientSlots;
    [SerializeField] private GameObject[] sauceJars;
    [SerializeField] private ShopStation[] dropSlots;
    private Food[] droppedFood;
    private bool[] droppedBowls, dirtyDroppedBowls;
    private Mesh roundFoodMesh, boxMesh;
    [SerializeField, Min(0f), InspectorName("버무리기 힘 배수")]
    [Tooltip("반죽과 양념을 저을 때 미는 힘, 들어 올리는 힘, 회전 토크에 적용합니다. 1은 기본 세기입니다.")]
    private float mixingForceMultiplier = 1f;
    private PrepMinigame prep;
    private ChickenModels chickenModels;
    private ChickenPrepPhysics prepPhysics;
    private Cooker openingBasket;
    private const int QuarterRequest = 4;
    private Action finishPrep;
    private Transform prepCamera;
    private Vector3 normalViewPosition;
    private Quaternion normalViewRotation;
    private Vector2 savedPromptPosition, savedGaugePosition;
    private Vector3 foodViewPosition;
    private float prepCompleteAt;
    private float fridgeCloseAt;
    private readonly bool[,] stockSlots = new bool[3, 6];
    public bool Preparing => prep != null;
    private readonly int[] posQuantities = new int[Recipes.Length];
    private Order posOrder;
    private bool editingMenu, confirmingRestart;
    private int swapMenuIndex = -1;
    private int[] visibleTicketRecipes;
    public Image timer;
    [SerializeField] private GameObject promptPanel, gaugePanel, gaugeZone;
    [SerializeField] private TMP_Text gaugeLabel, ringText;
    [SerializeField] private Image toastPanel;
    private float toastStarted = -10;
    private Graphic pressedButton;
    private float pressedUntil;
    private static readonly Color Accent = new Color32(226, 85, 43, 255);
    private static readonly Color Panel = new Color32(42, 28, 21, 250);
    private static readonly Color GaugeNormal = new(.95f, .62f, .20f);
    private static readonly Color GaugePerfect = new(.42f, .80f, .47f);
    private static readonly Color GaugeBurnt = new(.85f, .25f, .20f);
    public GameObject secondFryer, hall, fridge, selfBar, kiosk, climate, worker, foldingWindow, hallShutter, expansionShutter;
    public GameObject[] guests;
    [SerializeField] private TMP_Text[] guestSigns;
    public ShopStation[] cookingStations;

    private readonly List<Order> orders = new();
    private readonly List<int> seats = new();
    private bool ordersDirty = true, tabletDirty;
    private int displayedMinute = -1;
    private (int day, int level, int cash, int reputation, int whole, int pieces, int boneless) displayedStatus;
    private (int receipt, bool bowl, int recipe, Stage stage) displayedHand;
    private Image[] guestBackdrops;
    private MeshFilter heldMesh;
    private readonly Renderer[] cookerRenderers = new Renderer[BurnerIndex + 1];
    private readonly Cooker[] cookers = { new(), new(), new(), new(), new(), new() };
    private const int MicrowaveIndex = 4, BurnerIndex = 5;
    private float nextHallOrder;
    private int phoneArrivals, hallArrivals, missed;
    private int aimedBasket;
    private Save save;
    private Food carried, parFried;
    private ShopStation hovered;
    private float now, nextOrder, waterReady, incidentDeadline;
    private int served, revenue, nextNumber, bags, boxes, shopChoice, promiseMinutes = 15;
    private int incident = -1, workerIssue, hallVisits, incidentTable;
    private bool summary, windowOpen, endingShown, minorGuest;
    private bool[] dirtyTables;
    private Vector3[] tablePositions;
    private int selectedNumber;
    private string report;
    private string tabletMessage;
    private bool facilityTab;
    public bool TabletOpen => tabletRoot.activeSelf;
    public bool PosOpen => posRoot.activeSelf;
    public bool InterfaceOpen => TabletOpen || PosOpen;
    public bool GameOver => save.ending >= 2;
    private readonly ShopMenu menu = new();
    private static readonly string[] IngredientNames = { "생닭", "조각 닭", "순살 봉지" };
    private static readonly int[] IngredientPrices = { 5000, 6000, 7000 };
    private static readonly int[] IngredientCapacity = { 6, 4, 5 };
    private readonly int[] restockItems = new int[3];
    private int ingredientChoice;
    private int Stock(int kind) => kind == 0 ? save.stock : kind == 1 ? save.stockPieces : save.stockBoneless;
    private void AddStock(int kind, int quantity)
    {
        if (kind == 0) save.stock += quantity;
        else if (kind == 1) save.stockPieces += quantity;
        else save.stockBoneless += quantity;
    }
    private static int IngredientFor(int recipe) => recipe == 0 ? 0 : recipe == 6 ? 2 : 1;
    private bool IngredientUnlocked(int kind) => kind == 0 || (kind == 2 ? CanOrderRecipe(6) :
        CanOrderRecipe(1) || CanOrderRecipe(2) || CanOrderRecipe(3) || CanOrderRecipe(4) || CanOrderRecipe(5));
    private int RestockPrice => restockItems[0] * IngredientPrices[0] + restockItems[1] * IngredientPrices[1] + restockItems[2] * IngredientPrices[2];
    public void CycleIngredient()
    {
        if (!TabletOpen || facilityTab) return;
        do ingredientChoice = (ingredientChoice + 1) % IngredientNames.Length;
        while (!IngredientUnlocked(ingredientChoice));
        DrawTablet();
    }
    private MaterialPropertyBlock foodTint;
    private int baseColorId;
    private static readonly Color RawColor = new(1f, .66f, .68f);
    private static readonly Color BatterColor = new(1f, .93f, .62f);
    private static readonly Color FriedColor = new(.86f, .55f, .20f);
    private static readonly Color BurntColor = new(.30f, .16f, .07f);

    private int Level => ShopRules.Level(save.sales);
    private static bool IsPhone(int channel) => channel == PhonePickup || channel == PhoneDelivery;
    private bool Has(int slot) => slot switch
    {
        0 => save.hasFryer2 || (save.upgrades & 1) != 0,
        2 => save.hallOpen || (save.upgrades & 4) != 0,
        _ => (save.upgrades & (1 << slot)) != 0
    };
    private Order Selected => orders.Find(order => order.number == selectedNumber);
    private Order heldReceipt;

    void Awake()
    {
        visibleTicketRecipes = new int[posLineRoots.Length];
        dirtyTables = new bool[guests.Length];
        droppedFood = new Food[dropSlots.Length];
        droppedBowls = new bool[dropSlots.Length];
        dirtyDroppedBowls = new bool[dropSlots.Length];
        heldMesh = heldFood.GetComponent<MeshFilter>();
        roundFoodMesh = heldMesh.sharedMesh;
        guestBackdrops = Array.ConvertAll(guestSigns, sign => sign.transform.parent.GetComponentInChildren<Image>(true));
        foreach (var station in cookingStations)
        {
            int index = station.action == ShopAction.Fryer ? station.index * 2 : PeekCooker(station);
            if (index < 0 || index >= cookerRenderers.Length) continue;
            cookerRenderers[index] = station.contents.GetComponent<Renderer>();
            if (station.action == ShopAction.Fryer)
            {
                cookerRenderers[index + 1] = station.secondaryContents.GetComponent<Renderer>();
                cookers[index].BindBasket(station.leftBasket, station.contents.transform);
                cookers[index + 1].BindBasket(station.rightBasket, station.secondaryContents.transform);
            }
        }
        foodViewPosition = heldFood.transform.localPosition;
        boxMesh = receiptSurface.GetComponent<MeshFilter>().sharedMesh;
        tablePositions = Array.ConvertAll(guests, guest => guest.transform.parent.localPosition);
        foodTint = new MaterialPropertyBlock();
        chickenModels = new ChickenModels(heldFood.sharedMaterial);
        baseColorId = Shader.PropertyToID("_BaseColor");
        save = LoadSave();
        if (save == null || save.day < 1) save = new Save();
        UnlockStartingFeatures();
        phoneAudio.clip = MakePhoneRing();
        BeginDay();
    }

    private void UnlockStartingFeatures()
    {
        menu.Load(save.menus);
        for (int i = 0; i < Recipes.Length; i++) menu.Unlock(i);
        foreach (int id in Upgrades.Keys) save.upgrades |= 1 << id;
        save.hasFryer2 = save.hallOpen = true;
        if (save.worker < 0) save.worker = 4;
        if (save.stockedUnlockedIngredients) return;
        save.stockPieces = Mathf.Max(save.stockPieces, 3);
        save.stockBoneless = Mathf.Max(save.stockBoneless, 3);
        save.stockedUnlockedIngredients = true;
    }

    private static AudioClip MakePhoneRing()
    {
        const int rate = 22050;
        var samples = new float[rate * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            float t = i / (float)rate;
            float pulse = t < .35f ? t : t >= .51f && t < .86f ? t - .51f : -1;
            if (pulse < 0) continue;
            float envelope = Mathf.Min(1, pulse * 110f, (.35f - pulse) * 75f);
            samples[i] = envelope * .15f * (Mathf.Sin(t * 440f * 2 * Mathf.PI) + Mathf.Sin(t * 480f * 2 * Mathf.PI));
        }
        var clip = AudioClip.Create("Phone ring", samples.Length, 1, rate, false);
        clip.SetData(samples, 0);
        return clip;
    }

    private static Save LoadSave()
    {
        if (PlayerPrefs.HasKey(SaveKey)) return JsonUtility.FromJson<Save>(PlayerPrefs.GetString(SaveKey));
        if (!PlayerPrefs.HasKey(PreviousSaveKey)) return new Save();
        var legacy = JsonUtility.FromJson<Save>(PlayerPrefs.GetString(PreviousSaveKey));
        if (legacy == null || legacy.ending >= 2 || legacy.reputation <= 0) return new Save();
        legacy.stock = Mathf.Clamp(legacy.stock, 0, IngredientCapacity[0]);
        legacy.menus = "tongdak";
        if (legacy.sales >= 24000) legacy.menus += ",fried,yangnyeom,boneless";
        for (int i = 3; i <= 5; i++)
            if ((legacy.upgrades & (1 << (i + 6))) != 0) legacy.menus += "," + Recipes[i].key;
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(legacy));
        PlayerPrefs.Save();
        return legacy;
    }

    void Update()
    {
        if (fridgeCloseAt > 0 && Time.time >= fridgeCloseAt)
        {
            fridgeCloseAt = 0;
            ShowFridgeInterior(false);
        }
        if (fridgeStation.IsOpen && Camera.main != null)
        {
            Vector3 distance = Camera.main.transform.position - fridgeStation.transform.position;
            distance.y = 0;
            if (distance.sqrMagnitude > 2.6f * 2.6f) SetFridgeOpen(false);
        }
        if (!summary && !InterfaceOpen && save.ending < 2)
        {
            now += Time.deltaTime;
            UpdateOrderSchedule();
            if (incident >= 0 && now >= incidentDeadline) ResolveIncident(1);
        }
        if (washAt > 0 && now >= washAt)
        {
            washAt = 0;
            bowlDirty = false;
            Say("보울 세척 완료 · 작업대에 돌려놓으세요.");
        }
        bool ringing = !summary && !GameOver && orders.Exists(order => IsPhone(order.channel) && !order.accepted);
        if (ringing && !phoneAudio.isPlaying) phoneAudio.Play();
        else if (!ringing && phoneAudio.isPlaying) phoneAudio.Stop();
        Draw(ringing);
        if (TabletOpen && tabletDirty) DrawTablet();
    }

    private void OpenTablet()
    {
        facilityTab = false;
        confirmingRestart = false;
        tabletMessage = "";
        hovered = null;
        tabletRoot.SetActive(true);
        DrawTablet();
    }

    public void HandleTabletInput(bool escape, bool ordersTab, bool facilitiesTab, int direction, bool confirm)
    {
        if (!TabletOpen) return;
        if (escape)
        {
            tabletRoot.SetActive(false);
            return;
        }
        if (ordersTab || facilitiesTab || direction != 0 || confirm) tabletDirty = true;
        if (ordersTab || facilitiesTab)
        {
            facilityTab = facilitiesTab;
            if (facilityTab && Array.IndexOf(MenuUpgradeIds, shopChoice) < 0) shopChoice = MenuUpgradeIds[0];
            tabletMessage = "";
        }
        if (direction != 0)
        {
            tabletMessage = "";
            if (facilityTab)
            {
                int index = Array.IndexOf(MenuUpgradeIds, shopChoice);
                shopChoice = MenuUpgradeIds[(index + direction + MenuUpgradeIds.Length) % MenuUpgradeIds.Length];
            }
            else restockItems[ingredientChoice] = Mathf.Clamp(restockItems[ingredientChoice] - direction,
                0, IngredientCapacity[ingredientChoice] - Stock(ingredientChoice));
        }
        if (confirm)
        {
            if (!summary) { Say("포스에서 영업을 먼저 마감하세요."); return; }
            if (RestockPrice > save.cash) { Say("발주 합계가 잔액을 초과합니다."); return; }
            tabletRoot.SetActive(false);
            FinishDay();
        }
    }

    private bool HitControl(TMP_Text label, Vector2 screenPosition)
    {
        if (!label.gameObject.activeInHierarchy) return false;
        var button = label.transform.parent.GetComponent<Image>();
        var bounds = button != null ? button.rectTransform : label.rectTransform;
        if (!RectTransformUtility.RectangleContainsScreenPoint(bounds, screenPosition)) return false;
        if (button != null)
        {
            if (pressedButton != null) pressedButton.canvasRenderer.SetColor(Color.white);
            pressedButton = button;
            pressedButton.canvasRenderer.SetColor(new Color(.85f, .85f, .85f, 1));
            pressedUntil = Time.unscaledTime + .12f;
        }
        return true;
    }

    public void ClickTablet(Vector2 screenPosition)
    {
        if (!TabletOpen) return;
        tabletDirty = true;
        bool Hit(TMP_Text control) => HitControl(control, screenPosition);
        if (Hit(tabletRestart))
        {
            if (confirmingRestart) NewGame();
            else confirmingRestart = true;
            return;
        }
        confirmingRestart = false;
        if (!facilityTab)
        {
            if (Hit(tabletFryerPurchase)) { shopChoice = 0; Buy(); return; }
            if (Hit(tabletHallPurchase)) { shopChoice = 2; Buy(); return; }
            if (Hit(tabletItem)) { CycleIngredient(); return; }
        }
        else
        {
            for (int row = 0; row < MenuUpgradeIds.Length; row++)
            {
                if (IsPurchased(MenuUpgradeIds[row]) || !Hit(tabletMenuUnlock[row])) continue;
                shopChoice = MenuUpgradeIds[row];
                Buy();
                return;
            }
        }
        bool close = Hit(tabletClose);
        bool ordersTab = Hit(tabletTabs);
        bool facilitiesTab = Hit(tabletFacilityTab);
        int direction = Hit(tabletPrevious) ? -1 : Hit(tabletNext) ? 1 : 0;
        HandleTabletInput(close, ordersTab, facilitiesTab, direction, Hit(tabletConfirm));
        if (TabletOpen) DrawTablet();
    }

    private void DrawTablet()
    {
        tabletDirty = false;
        tabletTabs.transform.parent.GetComponent<Image>().color = facilityTab ? Panel : Accent;
        tabletFacilityTab.transform.parent.GetComponent<Image>().color = facilityTab ? Accent : Panel;
        tabletRestart.text = confirmingRestart ? "초기화 확인" : "새 게임";
        tabletStockCard.SetActive(!facilityTab);
        tabletFacilityGrid.SetActive(facilityTab);
        tabletNotice.text = tabletMessage;
        tabletFryerPurchase.text = Has(0) ? "보유" : "구매";
        tabletHallPurchase.text = Has(2) ? "확장 완료" : "확장";
        if (!facilityTab)
        {
            tabletRows.text = $"발주 품목  {IngredientNames[ingredientChoice]}   (재고 {Stock(ingredientChoice)}/{IngredientCapacity[ingredientChoice]})\n" +
                $"단가 {IngredientPrices[ingredientChoice]:N0}원   ·   수량 {restockItems[ingredientChoice]}\n" +
                $"생닭 {restockItems[0]} · 조각 {restockItems[1]} · 순살 {restockItems[2]}\n합계 {RestockPrice:N0}원";
            tabletDetail.text = $"오늘 결산\n\n손님 {served}명\n매출 {revenue:N0}원\n잔액 {save.cash:N0}원";
            return;
        }
        for (int row = 0; row < MenuUpgradeIds.Length; row++)
        {
            int id = MenuUpgradeIds[row];
            int recipe = UpgradeMenu(id);
            tabletMenuNames[row].text = Upgrades[id].name;
            tabletMenuInfo[row].text = $"판매가 {Recipes[recipe].price:N0}원";
            bool purchased = IsPurchased(id);
            tabletMenuUnlock[row].text = purchased ? "해금됨" : "해금";
            tabletMenuUnlock[row].transform.parent.GetComponent<Image>().color = purchased ? Panel : Accent;
        }
    }

    private int DailyTarget => PhoneLimit(save.day);
    private int HallTarget => Has(2) ? HallLimit(save.day) : 0;
    private readonly ShopAvailability availability = new();
    private readonly List<int> phoneChoices = new(7);

    private void CountFood(Food food)
    {
        if (food != null)
            availability.AddFood(food.recipe, food.stage == Stage.Packed, food.stage == Stage.Seasoned, food.quartered);
    }

    private void RefreshAvailability()
    {
        availability.Reset(save.stock, save.stockPieces, save.stockBoneless);
        CountFood(carried);
        foreach (var cooker in cookers) CountFood(cooker.food);
        foreach (var food in droppedFood) CountFood(food);
        foreach (var order in orders)
            if (order.eatingUntil <= 0)
                availability.Reserve(order.recipe, order.channel == DineIn, order.WantsQuarters);
    }

    private bool CanTakePhoneOrder(int recipe) => availability.CanPack(recipe) ||
        (recipe == 0 && Has(2) && availability.CanPackQuarters);

    private bool HasPhoneChoices()
    {
        phoneChoices.Clear();
        for (int i = 0; i < menu.Count; i++)
        {
            int recipe = menu[i];
            if (save.day == 1 && recipe != 0) continue;
            if (CanTakePhoneOrder(recipe)) phoneChoices.Add(recipe);
        }
        return phoneChoices.Count > 0;
    }

    private bool CanExpectCustomers()
    {
        if (phoneArrivals >= DailyTarget && hallArrivals >= HallTarget) return false;
        RefreshAvailability();
        return (hallArrivals < HallTarget && availability.CanSeat) ||
               (phoneArrivals < DailyTarget && HasPhoneChoices());
    }

    private void BeginDay()
    {
        ordersDirty = true;
        heldReceipt = null;
        bowlDirty = holdingBowl = false;
        bowlSauce = -1;
        washAt = 0;
        foreach (var paper in receiptPapers) paper.gameObject.SetActive(false);
        foreach (var slot in dropSlots) slot.gameObject.SetActive(false);
        Array.Clear(droppedFood, 0, droppedFood.Length);
        Array.Clear(droppedBowls, 0, droppedBowls.Length);
        for (int kind = 0; kind < IngredientNames.Length; kind++)
            for (int i = 0; i < IngredientCapacity[kind]; i++) stockSlots[kind, i] = i < Stock(kind);
        fridgeStation.SetOpen(false, true);
        fridgeCloseAt = 0;
        ShowFridgeInterior(false);
        UpdateIngredientSlots();
        now = 0;
        nextOrder = 4;
        nextHallOrder = 10;
        phoneArrivals = hallArrivals = missed = ingredientChoice = 0;
        Array.Clear(restockItems, 0, restockItems.Length);
        waterReady = 0;
        orders.Clear();
        foreach (var cooker in cookers)
        {
            cooker.Clear();
            cooker.MoveBasket(1f);
        }
        carried = parFried = null;
        served = revenue = bags = boxes = hallVisits = 0;
        nextNumber = 1;
        selectedNumber = 0;
        Array.Clear(dirtyTables, 0, dirtyTables.Length);
        incident = -1;
        windowOpen = false;
        foldingWindow.GetComponent<ShopStation>().SetOpen(false, true);
        for (int i = 0; i < guests.Length; i++) ResetTable(i);
        summary = false;
        endingShown = false;
        workerIssue = save.day > 1 && save.worker >= 0 && UnityEngine.Random.value < .15f ? UnityEngine.Random.Range(1, 3) : 0;
        if (workerIssue == 1) save.cash = Mathf.Max(0, save.cash - 3000);
        foreach (var guest in guests) guest.SetActive(false);
        ApplyUpgrades();
        if (workerIssue != 0) Say(workerIssue == 1 ? "아르바이트생이 금고에서 돈을 가져갔습니다." : "아르바이트생이 오늘 출근하지 않았습니다.");
    }

    private void UpdateOrderSchedule()
    {
        int waiting = 0;
        for (int i = orders.Count - 1; i >= 0; i--)
        {
            var order = orders[i];
            if (order.eatingUntil > 0 && now >= order.eatingUntil)
            {
                guests[order.table].SetActive(false);
                ordersDirty = true;
                orders.RemoveAt(i);
                continue;
            }
            if (order.eatingUntil > 0) continue;
            if (order.deadline <= 0 || now < order.deadline)
            {
                if (order.channel == DineIn) waiting++;
                continue;
            }
            ordersDirty = true;
            if (order.channel == DineIn) guests[order.table].SetActive(false);
            if (order.number == selectedNumber) selectedNumber = 0;
            orders.RemoveAt(i);
            missed++;
            ChangeReputation(order.channel == DineIn && order.accepted ? -5 : -3);
            Say(order.channel == DineIn ? "손님이 기다리다 돌아갔습니다." : "전화 주문을 놓쳤습니다.", ToastKind.Bad);
            if (save.ending >= 2) return;
        }
        bool phoneDue = now >= nextOrder && phoneArrivals < DailyTarget;
        bool hallDue = now >= nextHallOrder && hallArrivals < HallTarget && waiting < 3;
        if (!phoneDue && !hallDue) return;
        RefreshAvailability();
        if (phoneDue && HasPhoneChoices())
        {
            ordersDirty = true;
            phoneArrivals++;
            nextOrder = now + UnityEngine.Random.Range(28f, 42f);
            int recipe = phoneChoices[UnityEngine.Random.Range(0, phoneChoices.Count)];
            int request = recipe == 0 && Has(2) && availability.CanPackQuarters &&
                (!availability.CanPack(0) || save.day == 1 || UnityEngine.Random.value < .33f)
                ? QuarterRequest : 0;
            orders.Add(new Order { number = nextNumber++, recipe = recipe, channel = PhonePickup, request = request,
                received = now, deadline = save.day == 1 ? 0 : now + 35 });
            availability.Reserve(recipe, false, request == QuarterRequest);
            Say("전화가 울립니다. 주문대에서 접수하세요.");
        }
        if (!hallDue || !availability.CanSeat) return;

        seats.Clear();
        for (int i = 0; i < guests.Length; i++)
            if (!guests[i].activeSelf && !dirtyTables[i]) seats.Add(i);
        if (seats.Count == 0) return;
        int table = seats[UnityEngine.Random.Range(0, seats.Count)];
        ordersDirty = true;
        hallArrivals++;
        hallVisits++;
        nextHallOrder = now + UnityEngine.Random.Range(30f, 45f);
        orders.Add(new Order { number = nextNumber++, channel = DineIn, table = table, received = now, deadline = now + 45 });
        guests[table].SetActive(true);
        Say($"홀 {table + 1}번에 손님이 앉았습니다.");
    }

    private bool CanOrderRecipe(int recipe) => menu.Contains(recipe);

    private bool NeedsPos(Order order) => order != null && IsPhone(order.channel) && order.receiptSlot < 0;

    private void OpenPos()
    {
        posOrder = NeedsPos(Selected) && Selected.accepted ? Selected :
            orders.Find(order => order.accepted && NeedsPos(order));
        Array.Clear(posQuantities, 0, posQuantities.Length);
        basketOrder.Clear();
        editingMenu = false;
        swapMenuIndex = -1;
        posMessage.text = "";
        hovered = null;
        posRoot.SetActive(true);
        DrawPos();
    }

    public void ClosePos() => posRoot.SetActive(false);

    public void ClickPos(Vector2 screenPosition, bool remove)
    {
        bool Hit(TMP_Text control) => HitControl(control, screenPosition);
        if (!remove && Hit(posClose)) { ClosePos(); return; }
        if (!remove && Hit(posEdit))
        {
            editingMenu = !editingMenu;
            swapMenuIndex = -1;
            posMessage.text = editingMenu ? "메뉴 카드 두 장을 눌러 순서를 바꾸세요." : "";
            DrawPos();
            return;
        }
        if (!remove && Hit(posCloseShop)) { CloseShop(); return; }
        if (!remove && Hit(posSubmit) && !editingMenu) { SubmitPos(); return; }
        if (!remove && Hit(posClear))
        {
            Array.Clear(posQuantities, 0, posQuantities.Length);
            basketOrder.Clear();
            posMessage.text = "";
            DrawPos();
            return;
        }
        for (int i = 0; i < posMenuCards.Length; i++)
        {
            if (!Hit(posMenuCards[i])) continue;
            if (editingMenu)
            {
                if (remove) return;
                if (swapMenuIndex < 0) swapMenuIndex = i;
                else
                {
                    menu.Swap(swapMenuIndex, i);
                    swapMenuIndex = -1;
                    SaveDay();
                }
                posMessage.text = swapMenuIndex >= 0 ? "바꿀 두 번째 카드를 선택하세요." : "메뉴 순서를 저장했습니다.";
            }
            else UpdatePosQuantity(i, remove ? -1 : 1);
            DrawPos();
            return;
        }
        if (remove || editingMenu) return;
        for (int i = 0; i < visibleTicketRecipes.Length; i++)
        {
            if (visibleTicketRecipes[i] < 0) continue;
            int change = Hit(posMore[i]) ? 1 : Hit(posLess[i]) ? -1 : 0;
            if (change == 0) continue;
            UpdatePosQuantity(visibleTicketRecipes[i], change);
            DrawPos();
            return;
        }
    }

    private bool PosSoldOut(int recipe) => posOrder?.recipe != recipe && !CanTakePhoneOrder(recipe);

    private bool CanAddToTicket(int recipe)
    {
        // 접수한 주문 한 개는 이미 예약되어 있다. 추가 입력분만 남은 재고와 비교한다.
        if (posOrder?.recipe == recipe && posQuantities[recipe] == 0) return true;
        RefreshAvailability();
        foreach (int item in basketOrder)
        {
            int reserved = posOrder?.recipe == item ? 1 : 0;
            for (int n = reserved; n < posQuantities[item]; n++)
                availability.Reserve(item, false, item == 0 && !availability.CanPack(0));
        }
        return CanTakePhoneOrder(recipe);
    }

    private void UpdatePosQuantity(int recipe, int change)
    {
        if (change > 0 && !CanAddToTicket(recipe))
        {
            posMessage.text = $"{Recipes[recipe].name} 추가 불가 · 남은 재고가 없습니다.";
            return;
        }
        if (change > 0 && posQuantities[recipe] == 0 && basketOrder.Count >= visibleTicketRecipes.Length)
        {
            posMessage.text = "장바구니에는 메뉴를 네 종류까지 담을 수 있습니다.";
            return;
        }
        int before = posQuantities[recipe];
        posQuantities[recipe] = Mathf.Clamp(before + change, 0, 9);
        if (before == 0 && posQuantities[recipe] > 0) basketOrder.Add(recipe);
        if (before > 0 && posQuantities[recipe] == 0) basketOrder.Remove(recipe);
        posMessage.text = "";
    }

    private void DrawPos()
    {
        RefreshAvailability();
        int total = 0;
        for (int i = 0; i < posMenuCards.Length; i++)
        {
            var frame = posMenuCards[i].transform.parent.parent.gameObject;
            bool visible = menu.Contains(i);
            if (frame.activeSelf != visible) frame.SetActive(visible);
        }
        for (int visible = 0; visible < menu.Count && visible < posMenuCards.Length; visible++)
        {
            int i = menu[visible];
            var card = posMenuCards[i];
            var cardRect = (RectTransform)card.transform.parent.parent;
            cardRect.anchoredPosition = new Vector2(610 + visible % 3 * 217, -110 - visible / 3 * 107);
            bool soldOut = !editingMenu && PosSoldOut(i);
            card.transform.parent.GetComponent<Image>().color = swapMenuIndex == i ? new Color(1, .76f, .24f) :
                editingMenu ? new Color(.55f, .30f, .15f) : soldOut ? Panel : Accent;
            card.text = soldOut ? $"{Recipes[i].name}\n품절" : $"{Recipes[i].name}\n{Recipes[i].price:N0}원";
        }
        for (int i = 0; i < visibleTicketRecipes.Length; i++)
        {
            bool visible = i < basketOrder.Count;
            posLineRoots[i].SetActive(visible);
            visibleTicketRecipes[i] = visible ? basketOrder[i] : -1;
            if (!visible) continue;
            int recipe = basketOrder[i];
            int count = posQuantities[recipe];
            int price = count * Recipes[recipe].price;
            total += price;
            posLines[i].text = Recipes[recipe].name;
            posLineQty[i].text = count.ToString();
            posLinePrice[i].text = $"{price:N0}원";
        }
        posTicket.text = $"합계  {total:N0}원";
        posEdit.text = editingMenu ? "완료" : "편집";
        posRequest.text = posOrder == null ? "전화기에서 주문을 먼저 받으세요." :
            $"접수한 전화 주문: {Recipes[posOrder.recipe].name} 1개" +
            (posOrder.WantsQuarters ? " · 4등분" : "");
    }

    private void SubmitPos()
    {
        if (posOrder == null || !NeedsPos(posOrder)) { posMessage.text = "등록할 전화 주문이 없습니다."; return; }
        for (int i = 0; i < posQuantities.Length; i++)
            if (posQuantities[i] != (i == posOrder.recipe ? 1 : 0))
            { posMessage.text = "전화로 받은 메뉴와 수량이 일치해야 합니다."; return; }
        if (carried != null || heldReceipt != null || holdingBowl) { posMessage.text = "영수증을 받으려면 손을 비우세요."; return; }
        int slot = Array.FindIndex(receiptPapers, paper => !paper.gameObject.activeSelf);
        if (slot < 0) { posMessage.text = "기존 주문을 먼저 처리하세요."; return; }
        posOrder.receiptSlot = slot;
        HoldReceipt(posOrder);
        Say("영수증 발급 · 전화기 옆 받침에 내려놓으세요.", ToastKind.Good);
        ClosePos();
    }

    public void Hover(ShopStation station, Vector3? point = null)
    {
        hovered = station;
        if (station != null && station.action == ShopAction.Fryer && point.HasValue)
            aimedBasket = station.transform.InverseTransformPoint(point.Value).z > 0 ? 1 : 0;
    }

    private int FryerSlot(ShopStation station, bool inserting)
    {
        int primary = station.index * 2 + aimedBasket;
        int other = station.index * 2 + 1 - aimedBasket;
        if (inserting ? cookers[primary].food != null && cookers[other].food == null :
            cookers[primary].food == null && cookers[other].food != null) return other;
        return primary;
    }

    private int PeekCooker(ShopStation station) => station.action switch
    {
        ShopAction.Fryer => FryerSlot(station, carried != null),
        ShopAction.Microwave => MicrowaveIndex,
        ShopAction.Burner => BurnerIndex,
        _ => -1
    };

    public void Interact(ShopStation station, Vector3? point = null, Vector3? normal = null)
    {
        ordersDirty = true;
        if (station == null) return;
        if (station.action == ShopAction.Window && station.index == 1)
        {
            station.SetOpen(!station.IsOpen);
            return;
        }
        if (save.ending >= 2) return;
        if (station.action == ShopAction.Upgrade)
        {
            OpenTablet();
            return;
        }
        if (summary) return;

        switch (station.action)
        {
            case ShopAction.Orders:
                if (orders.Count == 0) { Say("도착한 주문이 없습니다."); break; }
                if (heldReceipt != null) { Say("손에 든 영수증을 전화기 옆에 내려놓으세요."); break; }
                var order = orders.Find(item => IsPhone(item.channel) && !item.accepted);
                if (order == null) { Say("울리는 전화가 없습니다."); break; }
                order.received = now;
                order.deadline = 0;
                if (!orders.Exists(item => item != order && IsPhone(item.channel) && !item.accepted)) phoneAudio.Stop();
                selectedNumber = order.number;
                order.accepted = true;
                if (order.promise == 0) order.promise = now + promiseMinutes * SecondsPerMinute;
                string pickup = order.pickup <= 0 ? "" : order.relativePickup ?
                    $" · 약 {PickupMinutes}분 뒤 픽업 요청" : $" · {Clock(order.pickup)}까지 픽업 요청";
                Say(NeedsPos(order)
                    ? $"#{order.number} 전화 접수 · {Recipes[order.recipe].name} 1개{pickup} · 포스에 주문을 입력하세요."
                    : $"#{order.number} 주문 접수 · {Recipes[order.recipe].name}{pickup}");
                break;
            case ShopAction.PointOfSale:
                OpenPos();
                break;
            case ShopAction.Receipt:
                if (heldReceipt != null) { PlaceReceipt(point); break; }
                var receipt = orders.Find(item => item.receiptSlot == station.index);
                if (receipt == null) break;
                if (carried != null || holdingBowl) { Say("영수증을 집으려면 손을 비우세요."); break; }
                HoldReceipt(receipt);
                Say($"영수증 #{receipt.number} · {Recipes[receipt.recipe].name} · 접수 {Clock(receipt.received)}");
                break;
            case ShopAction.ReceiptPlacement:
                PlaceReceipt(point);
                break;
            case ShopAction.Trash:
                if (carried == null) { Say("버릴 음식이 없습니다."); break; }
                carried = null;
                Say("손에 든 음식을 쓰레기통에 버렸습니다.");
                break;
            case ShopAction.Freezer:
                if (carried?.stage == Stage.Raw && fridgeStation.IsOpen) ReturnIngredient();
                else SetFridgeOpen(!fridgeStation.IsOpen);
                break;
            case ShopAction.Ingredient:
                if (carried?.stage == Stage.Raw) ReturnIngredient();
                else TakeIngredient(station.index / 6, station.index % 6);
                break;
            case ShopAction.Drop:
                if (carried != null || heldReceipt != null || holdingBowl) { Say("손을 비우세요."); break; }
                carried = droppedFood[station.index];
                droppedFood[station.index] = null;
                holdingBowl = droppedBowls[station.index];
                if (holdingBowl) bowlDirty = dirtyDroppedBowls[station.index];
                droppedBowls[station.index] = false;
                station.gameObject.SetActive(false);
                break;
            case ShopAction.Batter:
                if (CanQuarterChicken())
                {
                    carried.quartered = true;
                    Say("통닭을 4등분했습니다.");
                    break;
                }
                if (carried?.stage != Stage.Raw || carried.recipe == 6) { Say("반죽에 넣을 닭이 필요합니다."); break; }
                StartPrep(station, carried.recipe == 0 ? PrepMinigame.Mode.Whole : PrepMinigame.Mode.Circle,
                    () => carried.stage = Stage.Prepared);
                break;
            case ShopAction.Fryer:
                int basket = FryerSlot(station, carried != null);
                if (carried?.recipe == 6 && carried.stage == Stage.Raw)
                {
                    if (cookers[basket].food != null) { Say("빈 튀김망이 필요합니다."); break; }
                    openingBasket = cookers[basket];
                    StartPrep(station, PrepMinigame.Mode.Boneless, () =>
                    {
                        carried.stage = Stage.Prepared;
                        if (cookers[basket].food == null) UseCooker(basket, false);
                    });
                }
                else UseCooker(basket, false);
                break;
            case ShopAction.Microwave: UseCooker(MicrowaveIndex, false); break;
            case ShopAction.Burner: UseCooker(BurnerIndex, false); break;
            case ShopAction.SauceJar:
                if (!CanOrderRecipe(station.index)) { Say("관리 태블릿에서 해당 메뉴를 해금하세요."); break; }
                if (holdingBowl || bowlDirty || Array.IndexOf(droppedBowls, true) >= 0) { Say("깨끗한 보울을 제자리에 놓으세요."); break; }
                if (bowlSauce >= 0 && bowlSauce != station.index) { Say("다른 소스를 붓기 전에 보울을 씻으세요."); break; }
                bowlSauce = station.index;
                Say($"{Recipes[bowlSauce].name} 소스를 부었습니다.");
                break;
            case ShopAction.Sink:
                if (!holdingBowl || !bowlDirty) { Say("더러운 보울을 가져오세요."); break; }
                if (washAt <= 0) { washAt = now + 1.5f; Say("보울을 씻는 중입니다."); }
                break;
            case ShopAction.Sauce:
                if (holdingBowl)
                {
                    if (bowlDirty) { Say("싱크대에서 보울을 먼저 씻으세요."); break; }
                    holdingBowl = false;
                    bowlSauce = -1;
                    Say("보울을 제자리에 놓았습니다.");
                    break;
                }
                if (carried == null && heldReceipt == null && Array.IndexOf(droppedBowls, true) < 0 && (bowlDirty || bowlSauce >= 0))
                {
                    holdingBowl = bowlDirty = true;
                    bowlSauce = -1;
                    Say("보울을 들어 싱크대로 가져가세요.");
                    break;
                }
                if (carried?.stage != Stage.Fried || carried.recipe == 0 || carried.recipe == 6 || bowlSauce < 0 || bowlDirty)
                { Say("소스가 담긴 깨끗한 보울과 튀긴 조각 닭이 필요합니다."); break; }
                StartPrep(station, PrepMinigame.Mode.Circle, () =>
                {
                    carried.recipe = bowlSauce;
                    carried.stage = Stage.Seasoned;
                    bowlSauce = -1;
                    bowlDirty = true;
                });
                break;
            case ShopAction.Pack:
                if (carried == null)
                {
                    if (heldReceipt == null && !holdingBowl && boxes < 5)
                        StartPrep(station, PrepMinigame.Mode.FoldBox, () => boxes++);
                }
                else if (carried.stage is Stage.Fried or Stage.Seasoned)
                {
                    bool bag = carried.recipe == 0;
                    if (bag && !CanPackWhole()) break;
                    if ((bag ? bags : boxes) <= 0) { Say("먼저 포장 용기를 준비하세요."); break; }
                    StartPrep(station, bag ? PrepMinigame.Mode.PackBag : PrepMinigame.Mode.PackBox, () => Pack());
                }
                break;
            case ShopAction.Counter: Deliver(false); break;
            case ShopAction.Hall:
                var diner = orders.Find(item => item.channel == DineIn && item.table == station.index);
                if (diner != null && !diner.accepted)
                {
                    diner.accepted = true;
                    diner.deadline = now + 120;
                    Say($"홀 {diner.table + 1}번 · 통닭 1마리 주문");
                }
                else if (diner?.eatingUntil > 0) Say("손님이 식사 중입니다.");
                else if (dirtyTables[station.index]) CleanTable(station.index);
                else Deliver(true, station.index);
                break;
            case ShopAction.Window:
                windowOpen = !windowOpen;
                station.SetOpen(windowOpen);
                Say(windowOpen ? "폴딩창을 열었습니다." : "폴딩창을 닫았습니다.");
                break;
            case ShopAction.Extras:
                if (Has(4)) { Say("셀프바에 무, 마카로니 과자, 샐러드를 채웠습니다."); }
                else if (Selected != null && Selected.sides)
                { Selected.sides = false; Say("요청한 곁들임을 담아 손님에게 전달했습니다."); }
                else Say("곁들임을 요청한 홀 주문을 선택하세요.");
                break;
        }
    }

    public void Alternate(ShopStation station, Vector3? point = null, Vector3? normal = null)
    {
        ordersDirty = true;
        if (station == null || save.ending >= 2) return;
        if (summary) return;
        switch (station.action)
        {
            case ShopAction.Receipt:
            case ShopAction.ReceiptPlacement:
                var receipt = heldReceipt ?? orders.Find(item => item.receiptSlot == station.index && station.action == ShopAction.Receipt);
                if (receipt != null)
                {
                    receipt.noted = !receipt.noted;
                    UpdatePrintedReceipt(receipt);
                    Say(receipt.noted ? "전화번호와 픽업 예정 시간을 영수증에 기록했습니다." : "추가 메모를 지웠습니다.");
                }
                break;
            case ShopAction.Fryer: UseCooker(FryerSlot(station, carried != null), true); break;
            case ShopAction.Burner: waterReady = now + 4; Say("물을 끓이기 시작했습니다."); break;
            case ShopAction.Pack:
                if (carried == null && heldReceipt == null && !holdingBowl && bags < 5)
                    StartPrep(station, PrepMinigame.Mode.PrepBag, () => bags++);
                else DropFood(station, point, normal);
                break;
            case ShopAction.Sauce:
                DropFood(station, point, normal);
                break;
            case ShopAction.Counter:
                DropFood(station, point, normal);
                break;
            case ShopAction.Hall:
                if (incident >= 0 && station.index == incidentTable) ResolveIncident(1);
                else if (dirtyTables[station.index]) CleanTable(station.index);
                else DropFood(station, point, normal);
                break;
            default: DropFood(station, point, normal); break;
        }
    }

    private bool holdingBowl, bowlDirty;
    private int bowlSauce = -1;
    private float washAt;
    private readonly Color[] sauceColors = {
        new(.68f, .16f, .08f), new(.42f, .24f, .10f), new(1f, .84f, .32f), new(.82f, .08f, .04f)
    };

    private void SetFridgeOpen(bool open)
    {
        fridgeStation.SetOpen(open);
        fridgeCloseAt = open ? 0 : Time.time + .25f;
        if (open) ShowFridgeInterior(true);
        UpdateIngredientSlots();
    }

    private void ShowFridgeInterior(bool open)
    {
        fridgeOpenModel.SetActive(open);
        fridgeClosedModel.SetActive(!open);
        fridgeClosedInteraction.SetActive(!open);
    }

    private void UpdateIngredientSlots()
    {
        foreach (var slot in ingredientSlots)
        {
            int code = slot.GetComponent<ShopStation>().index;
            int kind = code / 6;
            slot.SetActive(fridgeStation.IsOpen && IngredientUnlocked(kind) && stockSlots[kind, code % 6]);
            if (slot.activeSelf && kind < 2 && slot.TryGetComponent<Renderer>(out var renderer))
                chickenModels.Show(renderer, kind == 0 ? ChickenModels.RawWhole : "Raw pieces", Color.white, false);
        }
    }

    private void ReturnIngredient()
    {
        int kind = IngredientFor(carried.recipe);
        for (int i = 0; i < IngredientCapacity[kind]; i++)
        {
            if (stockSlots[kind, i]) continue;
            stockSlots[kind, i] = true;
            AddStock(kind, 1);
            carried = null;
            UpdateIngredientSlots();
            Say("재료를 선반에 되돌렸습니다.");
            return;
        }
        Say("선반에 빈 칸이 없습니다.");
    }

    private void TakeIngredient(int kind, int slot)
    {
        if (carried != null || heldReceipt != null || holdingBowl || !fridgeStation.IsOpen || !stockSlots[kind, slot]) return;
        stockSlots[kind, slot] = false;
        AddStock(kind, -1);
        carried = new Food { recipe = kind == 0 ? 0 : kind == 1 ? 1 : 6 };
        UpdateIngredientSlots();
        Say($"{IngredientNames[kind]}을 꺼냈습니다.");
    }

    private void DropFood(ShopStation surface, Vector3? point, Vector3? normal)
    {
        if ((carried == null && !holdingBowl) || !point.HasValue || !normal.HasValue || normal.Value.y <= .7f ||
            surface.action is not (ShopAction.Batter or ShopAction.Sauce or ShopAction.Pack or ShopAction.Upgrade
                or ShopAction.Counter or ShopAction.Orders or ShopAction.Hall or ShopAction.Drop)) return;
        if (holdingBowl && washAt > 0) { Say("보울 세척이 끝날 때까지 기다리세요."); return; }
        int i = Array.FindIndex(dropSlots, station => !station.gameObject.activeSelf);
        if (i < 0) { Say("작업대 위 음식을 먼저 정리하세요."); return; }
        droppedFood[i] = carried;
        var slot = dropSlots[i].gameObject;
        droppedBowls[i] = holdingBowl;
        dirtyDroppedBowls[i] = bowlDirty;
        slot.transform.position = point.Value + Vector3.up * .07f;
        slot.transform.rotation = Quaternion.Euler(0, Camera.main.transform.eulerAngles.y, 0);
        slot.GetComponent<MeshFilter>().sharedMesh = carried?.stage == Stage.Packed ? boxMesh : roundFoodMesh;
        DrawChicken(slot.GetComponent<Renderer>(), carried, HeldItemColor());
        slot.SetActive(true);
        carried = null;
        holdingBowl = false;
    }

    private Color HeldItemColor() => carried != null ? FoodColor(carried, carried.frySeconds) :
        bowlDirty ? sauceColors[0] : BatterColor;

    private void StartPrep(ShopStation station, PrepMinigame.Mode mode, Action completed)
    {
        if (Preparing || holdingBowl) return;
        prepCamera = Camera.main.transform;
        normalViewPosition = prepCamera.localPosition;
        normalViewRotation = prepCamera.localRotation;
        Vector3 focus = station.transform.position + Vector3.up * 1.03f;
        if (station.action is ShopAction.Batter or ShopAction.Sauce)
            focus = station.transform.TransformPoint(new Vector3(0, 1.10f, .055f));
        else if (mode == PrepMinigame.Mode.Boneless)
        {
            int slot = FryerSlot(station, true);
            var basket = cookers[slot].Basket;
            focus = basket != null ? ChickenModels.BasketCenter(basket) : cookerRenderers[slot].transform.position;
        }
        prep = new PrepMinigame(mode);
        if (prep.Mixing)
        {
            prepCamera.SetPositionAndRotation(focus + Vector3.up * .76f,
                Quaternion.LookRotation(Vector3.down, -station.transform.forward));
            var promptRect = (RectTransform)promptPanel.transform;
            var gaugeRect = (RectTransform)gaugePanel.transform;
            savedPromptPosition = promptRect.anchoredPosition;
            savedGaugePosition = gaugeRect.anchoredPosition;
            promptRect.anchoredPosition += Vector2.down * 200;
            gaugeRect.anchoredPosition += Vector2.down * 200;
        }
        else
        {
            Vector3 offset = station.action == ShopAction.Pack ? new Vector3(0, .6f, .5f) : new Vector3(.6f, .55f, 0);
            prepCamera.position = focus + offset;
            prepCamera.LookAt(focus + Vector3.up * .05f);
        }
        if (carried != null && mode is (PrepMinigame.Mode.Circle or PrepMinigame.Mode.Whole
                or PrepMinigame.Mode.PackBox or PrepMinigame.Mode.PackBag))
        {
            Vector3 container = mode switch
            {
                PrepMinigame.Mode.PackBox => prepBoxVisual.transform.position,
                PrepMinigame.Mode.PackBag => prepBagVisual.transform.position,
                _ => focus
            };
            prepPhysics = new ChickenPrepPhysics(chickenModels, mode, container, prepCamera.right,
                ChickenModel(carried) ?? "Raw pieces",
                HeldItemColor(),
                station.action == ShopAction.Sauce ? sauceColors[bowlSauce - 2] : BatterColor);
        }
        finishPrep = completed;
        prepCompleteAt = 0;
    }

    public void UpdatePrep(Vector2 delta, bool held, bool pressed, bool cancel)
    {
        if (!Preparing) return;
        if (!cancel && prepCompleteAt <= 0 && prep.Advance(delta, held, pressed, Time.deltaTime))
        {
            if (openingBasket?.Basket != null)
                openingBasket.batch = new BonelessBasket(chickenModels, openingBasket.Basket, false);
            prepCompleteAt = Time.unscaledTime + (openingBasket != null ? .95f : .45f);
        }
        prepPhysics?.SetInput(prep.Motion, prepCompleteAt > 0 ? 0 : prep.TurnRadians, prep.Progress, Time.deltaTime);
        if (!cancel && (prepCompleteAt <= 0 || Time.unscaledTime < prepCompleteAt)) return;
        prepCamera.SetLocalPositionAndRotation(normalViewPosition, normalViewRotation);
        if (prep.Mixing)
        {
            ((RectTransform)promptPanel.transform).anchoredPosition = savedPromptPosition;
            ((RectTransform)gaugePanel.transform).anchoredPosition = savedGaugePosition;
        }
        prepPhysics?.Dispose();
        prepPhysics = null;
        prep = null;
        if (cancel) openingBasket?.Clear();
        openingBasket = null;
        if (!cancel) finishPrep();
        finishPrep = null;
    }

    private void FixedUpdate()
    {
        prepPhysics?.Step(Time.fixedDeltaTime, mixingForceMultiplier);
        for (int i = 0; i < MicrowaveIndex; i++)
            cookers[i].batch?.Step(Time.fixedDeltaTime);
    }

    private void OnDestroy()
    {
        prepPhysics?.Dispose();
        foreach (var cooker in cookers) cooker.Clear();
        chickenModels?.Dispose();
    }

    private bool CanQuarterChicken() => Has(2) &&
        carried != null && carried.recipe == 0 && carried.stage == Stage.Fried && !carried.quartered &&
        orders.Exists(order => order.recipe == 0 && (order.registered && order.WantsQuarters ||
            order.channel == DineIn && order.accepted && order.eatingUntil <= 0));

    private void HoldReceipt(Order order)
    {
        ordersDirty = true;
        heldReceipt = order;
        order.registered = false;
        selectedNumber = order.number;
        var paper = receiptPapers[order.receiptSlot].transform;
        paper.SetParent(receiptInHand, false);
        paper.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
        paper.GetComponent<Collider>().enabled = false;
        UpdatePrintedReceipt(order);
        paper.gameObject.SetActive(true);
    }

    private void UpdatePrintedReceipt(Order order)
    {
        var label = receiptPapers[order.receiptSlot].GetComponentInChildren<TMP_Text>(true);
        string channel = order.channel == PhoneDelivery ? "전화 배달" : "전화 포장";
        string request = RequestText(order.request);
        var recipe = Recipes[order.recipe];
        label.text = $"주문 #{order.number} · {Clock(order.received)}\n{channel}\n{recipe.name} × 1\n" +
            $"단가 {recipe.price:N0}원\n합계 {recipe.price:N0}원";
        if (request.Length > 0) label.text += $"\n요청 {request}";
        if (!order.noted) return;
        label.text += $"\n010-0000-{order.number:0000}";
        if (order.pickup > 0)
            label.text += order.relativePickup ? $"\n{PickupMinutes}분 뒤 픽업" : $"\n{Clock(order.pickup)}까지 픽업";
    }

    private void PlaceReceipt(Vector3? hitPoint)
    {
        if (heldReceipt == null) { Say("전화 영수증을 이곳에 놓을 수 있습니다."); return; }
        if (!hitPoint.HasValue) return;
        var surface = receiptSurface.transform;
        var paper = receiptPapers[heldReceipt.receiptSlot].transform;
        Vector3 point = surface.InverseTransformPoint(hitPoint.Value);
        Vector3 half = paper.localScale * .5f;
        float marginX = half.x / surface.lossyScale.x;
        float marginZ = half.z / surface.lossyScale.z;
        point.x = Mathf.Clamp(point.x, -.5f + marginX, .5f - marginX);
        point.z = Mathf.Clamp(point.z, -.5f + marginZ, .5f - marginZ);
        point.y = .5f + half.y / surface.lossyScale.y;
        int stacked = 0;
        foreach (var order in orders)
        {
            if (!order.registered || order == heldReceipt) continue;
            Vector3 other = surface.InverseTransformPoint(receiptPapers[order.receiptSlot].transform.position);
            if (Mathf.Abs(point.x - other.x) < marginX * 2 && Mathf.Abs(point.z - other.z) < marginZ * 2) stacked++;
        }
        point.y += stacked * (2 * half.y + .0003f) / surface.lossyScale.y;
        paper.SetParent(surface.parent, false);
        paper.SetPositionAndRotation(surface.TransformPoint(point),
            Quaternion.Euler(0, Camera.main.transform.eulerAngles.y + UnityEngine.Random.Range(-10f, 10f), 0));
        paper.GetComponent<Collider>().enabled = true;
        heldReceipt.registered = true;
        heldReceipt = null;
        Say("영수증을 내려놓았습니다.");
    }

    private void RemoveReceipt(Order order)
    {
        if (order.receiptSlot < 0) return;
        receiptPapers[order.receiptSlot].gameObject.SetActive(false);
        if (heldReceipt == order) heldReceipt = null;
    }

    public void Third(ShopStation station)
    {
        ordersDirty = true;
        if (station == null || save.ending >= 2) return;
        if (summary) return;
        switch (station.action)
        {
            case ShopAction.Freezer:
                if (!fridgeStation.IsOpen) { Say("냉장고를 먼저 여세요."); break; }
                if (save.stock > 0) { Say("생닭이 소진되면 긴급 보충할 수 있습니다."); break; }
                if (save.cash < 8000) { Say("긴급 보충에는 8,000원이 필요합니다."); break; }
                save.cash -= 8000;
                save.stock++;
                stockSlots[0, 0] = true;
                UpdateIngredientSlots();
                Say("생닭 1개를 긴급 보충했습니다.");
                break;
            case ShopAction.Orders:
                promiseMinutes = promiseMinutes >= 25 ? 10 : promiseMinutes + 5;
                if (Selected != null) Selected.promise = now + promiseMinutes * SecondsPerMinute;
                Say($"예상 대기 {promiseMinutes}분");
                break;
            case ShopAction.Hall when incident == 4 && station.index == incidentTable: ResolveIncident(2); break;
        }
    }

    private void UseCooker(int index, bool parCook)
    {
        var cooker = cookers[index];
        if (cooker.food != null)
        {
            if (carried != null || heldReceipt != null || holdingBowl) { Say("손을 비운 뒤 음식을 꺼내세요."); return; }
            float elapsed = now - cooker.started;
            if (index == MicrowaveIndex && elapsed < cooker.duration) { Say("아직 해동 중입니다."); return; }
            var food = cooker.food;
            cooker.Clear();
            if (index == BurnerIndex)
                food.quality *= Mathf.Clamp01(1 - Mathf.Abs(elapsed - cooker.duration) / Mathf.Max(2, cooker.duration * .65f));
            if (index < MicrowaveIndex)
            {
                food.frySeconds += cooker.FryElapsed(now);
                food.quality = Mathf.Clamp01(1 - Mathf.Abs(food.frySeconds - cooker.fryTarget) /
                    Mathf.Max(2, cooker.fryTarget * .65f));
            }
            if (cooker.parCook && food.frySeconds >= cooker.fryTarget)
            {
                food.stage = Stage.ParFried;
                if (parFried == null) { parFried = food; Say("초벌 통닭을 냉동고 작업대에 보관했습니다."); }
                else carried = food;
                return;
            }
            food.stage = index == MicrowaveIndex ? Stage.Prepared : Stage.Fried;
            carried = food;
            float remaining = index < MicrowaveIndex ? cooker.fryTarget - food.frySeconds : 0;
            Say(index == MicrowaveIndex ? "해동 완료. 버너로 이동하세요." : remaining > 0
                ? $"조리 {food.frySeconds:0.0}초 누적 · 다시 넣으면 이어서 튀깁니다."
                : $"조리 완료도 {food.quality:P0}");
            return;
        }

        if (carried == null) { Say("넣을 재료가 필요합니다."); return; }
        int recipe = carried.recipe;
        bool allowed = index switch
        {
            MicrowaveIndex => recipe >= 10 && carried.stage == Stage.Raw,
            BurnerIndex => now >= waterReady && waterReady > 0 && (recipe == 9 && carried.stage == Stage.Raw || recipe >= 10 && carried.stage == Stage.Prepared),
            _ => recipe < 9 && (carried.stage is Stage.Prepared or Stage.ParFried or Stage.Fried || recipe == 6 && carried.stage == Stage.Raw)
        };
        if (!allowed) { Say(index == BurnerIndex ? "Q로 물을 끓이고 알맞은 재료를 준비하세요." : "이 설비에 넣을 수 있는 재료가 아닙니다."); return; }
        if (parCook && (index >= MicrowaveIndex || recipe != 0 || parFried != null ||
            carried.frySeconds >= Recipes[0].minutes * SecondsPerMinute * .5f))
        { Say("초벌은 준비된 통닭 한 마리만 보관할 수 있습니다."); return; }

        float minutes = index == MicrowaveIndex ? 2 : Recipes[recipe].minutes;
        if (parCook) minutes *= .5f;
        else if (index < MicrowaveIndex && Selected?.recipe == recipe && Selected.request == 3) minutes += .5f;
        cooker.food = carried;
        carried = null;
        cooker.parCook = parCook;
        cooker.started = now;
        cooker.fryTarget = minutes * SecondsPerMinute;
        cooker.duration = index < MicrowaveIndex ? Mathf.Max(0, cooker.fryTarget - cooker.food.frySeconds) : cooker.fryTarget;
        if (recipe == 6 && cooker.Basket != null)
            cooker.batch ??= new BonelessBasket(chickenModels, cooker.Basket, cooker.food.frySeconds >= cooker.fryTarget * .6f);
        Say($"{Recipes[recipe].name} 조리 시작 · {cooker.duration:0}초");
    }

    private void Pack()
    {
        if (!ReadyToServe() || carried.stage == Stage.Packed) { Say("포장할 완성 음식이 필요합니다."); return; }
        if (carried.recipe == 0)
        {
            if (bags == 0) { Say("Q로 통닭 봉투와 소금을 준비하세요."); return; }
            bags--;
        }
        else
        {
            if (boxes == 0) { Say("빈손으로 포장대에서 F를 눌러 상자를 접으세요."); return; }
            boxes--;
        }
        NormalizeProduct();
        carried.stage = Stage.Packed;
        Say("포장했습니다. 전달대로 가져가세요.");
    }

    private bool CanPackWhole()
    {
        if (orders.Exists(order => order.registered && order.recipe == 0 &&
            order.WantsQuarters == carried.quartered)) return true;
        if (carried.quartered)
        {
            Say("통닭 4등분을 요청한 포장 영수증을 받침에 놓으세요.");
            return false;
        }
        if (!orders.Exists(order => order.registered && order.recipe == 0 && order.WantsQuarters)) return true;
        Say("작업대에서 통닭을 4등분한 뒤 포장하세요.");
        return false;
    }

    private void NormalizeProduct()
    {
        if (carried.stage == Stage.Fried && carried.recipe is >= 1 and <= 5) carried.recipe = 1;
    }

    private bool ReadyToServe() => carried != null &&
        (carried.stage == Stage.Packed || carried.stage == Stage.Seasoned ||
         carried.stage == Stage.Fried);

    private bool Deliver(bool dineIn, int table = -1)
    {
        var order = dineIn ? orders.Find(item => item.channel == DineIn && item.table == table && item.accepted && item.eatingUntil <= 0) :
            orders.Find(item => item.registered && carried != null && item.recipe == carried.recipe &&
                (item.recipe != 0 || item.WantsQuarters == carried.quartered));
        if (order == null || carried == null || (dineIn ? carried.stage != Stage.Fried || carried.recipe != 0 : carried.stage != Stage.Packed))
        { Say(dineIn ? "주문을 받은 테이블에 포장하지 않은 통닭을 제공하세요." : "받침에 놓인 영수증과 일치하는 포장 음식이 필요합니다."); return false; }
        if (dineIn && !carried.quartered)
        { Say("홀에 내기 전에 작업대에서 통닭을 4등분하세요."); return false; }
        float ratio = carried.frySeconds / (Recipes[carried.recipe].minutes * SecondsPerMinute);
        int points = DonenessScore(ratio);
        if (dineIn)
        {
            order.eatingUntil = now + 10;
            order.deadline = 0;
        }
        int price = Recipes[order.recipe].price;
        save.cash += price;
        revenue += price;
        save.sales += price;
        ChangeReputation(points);
        served++;
        RemoveReceipt(order);
        if (!dineIn) orders.Remove(order);
        selectedNumber = 0;
        carried = null;
        string handoff = order.channel == PhoneDelivery ? "배달 출발" : "전달 완료";
        Say($"#{order.number} {handoff} · {price:N0}원 · 평판 {points:+0;-0;0}", points < 0 ? ToastKind.Bad : ToastKind.Good);
        return true;
    }

    private bool WorkerCan(int skill)
    {
        if (save.worker < 0 || workerIssue != 0) return false;
        int primary = save.worker % 4;
        return primary == skill || save.worker >= 4 && (primary + 1) % 4 == skill;
    }

    private void CleanTable(int table)
    {
        dirtyTables[table] = false;
        ResetTable(table);
        Say($"홀 {table + 1}번 자리를 청소했습니다.");
    }

    private void ResetTable(int table)
    {
        guests[table].transform.parent.localPosition = tablePositions[table];
    }

    private void ResolveIncident(int choice)
    {
        ordersDirty = true;
        int current = incident;
        incident = -1;
        switch (current)
        {
            case 0:
                if (choice == 0)
                    guests[incidentTable].transform.parent.localPosition += Vector3.back * .7f;
                else ChangeReputation(-4);
                break;
            case 1: ChangeReputation(choice == 0 ? 2 : -4); break;
            case 2:
                if (choice == 0 && minorGuest) Say("신분증 확인 후 미성년자에게 주류 판매를 거절했습니다.");
                else if (choice != 0 && minorGuest && UnityEngine.Random.value < .5f)
                { save.cash = Mathf.Max(0, save.cash - 10000); ChangeReputation(-6); Say("경찰 검문으로 벌금 10,000원을 냈습니다."); }
                else
                {
                    save.cash += 4000;
                    revenue += 4000;
                    save.sales += 4000;
                    Say(WorkerCan(2) ? "직원이 맥주를 따랐습니다. +4,000원" : "맥주를 제공했습니다. +4,000원");
                }
                return;
            case 3: ChangeReputation(choice == 0 ? 2 : -6); break;
            case 4:
                if (choice == 0 && UnityEngine.Random.value < .2f)
                { save.ending = 3; SaveDay(); return; }
                ChangeReputation(choice == 1 ? -8 : 2);
                break;
            case 5:
                if (choice != 0) { save.cash = Mathf.Max(0, save.cash - 5000); revenue -= 5000; ChangeReputation(-3); }
                break;
        }
        Say(choice == 2 ? "경찰이 다툼을 정리했습니다." : "홀 이벤트가 종료됐습니다.");
    }

    private void ChangeReputation(int points)
    {
        save.reputation = Mathf.Clamp(save.reputation + points, 0, 100);
        if (save.reputation == 0)
        {
            save.ending = 2;
            PlayerPrefs.DeleteKey(SaveKey);
            PlayerPrefs.DeleteKey(PreviousSaveKey);
            PlayerPrefs.Save();
        }
        if (save.ending == 0 && Level >= 9 && save.reputation >= 80 && Has(2)) save.ending = 1;
    }

    private void CloseShop()
    {
        ordersDirty = true;
        if (orders.Count > 0) { posMessage.text = "남은 주문과 식사가 끝난 뒤 마감하세요."; return; }
        if (CanExpectCustomers())
        { posMessage.text = "오늘 예정된 손님이 아직 남아 있습니다."; return; }
        int wage = workerIssue == 2 || save.worker < 0 ? 0 : save.worker >= 4 ? 4500 : 3000;
        save.cash = Mathf.Max(0, save.cash - wage);
        report = $"완료 {served}건 · 놓친 주문 {missed}건 · 홀 방문 {hallVisits}팀\n매출 {revenue:N0}원 · 인건비 {wage:N0}원";
        restockItems[0] = Mathf.Min(5, IngredientCapacity[0] - save.stock);
        summary = true;
        ClosePos();
    }

    private void FinishDay()
    {
        save.cash -= RestockPrice;
        for (int i = 0; i < restockItems.Length; i++) AddStock(i, restockItems[i]);
        save.day++;
        SaveDay();
        BeginDay();
    }

    private void SaveDay()
    {
        save.menus = menu.ToCsv();
        save.hasFryer2 = Has(0);
        save.hallOpen = Has(2);
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(save));
        PlayerPrefs.Save();
    }

    private static int UpgradeMenu(int id) => id switch { 3 => 1, 4 => 2, 5 => 6, 9 => 3, 10 => 4, 11 => 5, _ => -1 };
    private bool IsPurchased(int id) => UpgradeMenu(id) >= 0 ? CanOrderRecipe(UpgradeMenu(id)) : id == 12 ? save.worker >= 0 : Has(id);

    private string UpgradeRequirement(int id)
    {
        if ((id == 2 || id == 12) && Level < 5) return "매장 레벨 5 필요";
        if (id == 12 && !Has(2)) return "홀 확장 필요";
        if (id == 8 && !Has(7)) return "에어컨 구매 필요";
        if (id >= 9 && id <= 11 && Level < 3) return "매장 레벨 3 필요";
        if (id >= 3 && id <= 5 && Level < 2) return "매장 레벨 2 필요";
        return null;
    }

    private void Buy()
    {
        int id = shopChoice;
        if (!Upgrades.TryGetValue(id, out var upgrade)) return;
        if (IsPurchased(id)) { Say("이미 구입했습니다."); return; }
        string requirement = UpgradeRequirement(id);
        if (requirement != null) { Say(requirement); return; }
        if (save.cash < upgrade.price) { Say("잔액이 부족합니다."); return; }
        save.cash -= upgrade.price;
        if (id == 12)
        {
            save.worker = UnityEngine.Random.Range(0, 8);
            Say($"직원 고용 · {WorkerSkills[save.worker % 4]}" +
                (save.worker >= 4 ? $" / {WorkerSkills[(save.worker + 1) % 4]} · 일급 4,500원" : " · 일급 3,000원"));
        }
        else if (UpgradeMenu(id) >= 0)
        {
            menu.Unlock(UpgradeMenu(id));
            Say($"{upgrade.name} 해금 완료");
        }
        else
        {
            save.upgrades |= 1 << id;
            Say(id == 2 ? "확장 공사 완료 · 칸막이를 철거하고 홀을 열었습니다." : $"{upgrade.name} 구입 완료");
        }
        ApplyUpgrades();
        SaveDay();
    }

    private void ApplyUpgrades()
    {
        foreach (var jar in sauceJars)
            jar.SetActive(true);
        secondFryer.SetActive(Has(0));
        hall.SetActive(Has(2));
        hallShutter.SetActive(!Has(2));
        expansionShutter.SetActive(!Has(2));
        fridge.SetActive(Has(3));
        selfBar.SetActive(Has(4));
        kiosk.SetActive(Has(5));
        climate.SetActive(Has(7));
        worker.SetActive(save.worker >= 0 && workerIssue != 2);
    }

    public void NewGame()
    {
        PlayerPrefs.DeleteKey(SaveKey);
        PlayerPrefs.DeleteKey(PreviousSaveKey);
        PlayerPrefs.Save();
        UnityEngine.SceneManagement.SceneManager.LoadScene(gameObject.scene.buildIndex);
    }

    public void ClickGameOver(Vector2 pointer)
    {
        if (HitControl(gameOverRestart, pointer)) NewGame();
    }

    private enum ToastKind { Info, Good, Bad }

    private void Say(string message, ToastKind kind = ToastKind.Info)
    {
        if (TabletOpen)
        {
            tabletMessage = message;
            tabletDirty = true;
        }
        notification.text = message;
        toastStarted = Time.unscaledTime;
        toastPanel.color = kind switch
        {
            ToastKind.Good => new Color(.22f, .58f, .30f, .95f),
            ToastKind.Bad => new Color(.72f, .16f, .14f, .95f),
            _ => new Color(.89f, .33f, .17f, .95f)
        };
    }

    private void Draw(bool ringing)
    {
        UpdateFoodVisuals();
        UpdateGuestSigns();
        int minute = Mathf.FloorToInt(now / SecondsPerMinute);
        if (minute != displayedMinute)
        {
            displayedMinute = minute;
            clockLabel.text = Clock(now);
        }
        goalLabel.text = save.ending >= 2 ? "" : CurrentGoal();
        var currentStatus = (save.day, Level, save.cash, save.reputation, save.stock, save.stockPieces, save.stockBoneless);
        if (displayedStatus != currentStatus)
        {
            displayedStatus = currentStatus;
            status.text = $"{save.day}일차 · Lv.{Level}\n현금 {save.cash:N0}원 · 평판 {save.reputation}\n재고 생닭 {save.stock} · 조각 {save.stockPieces} · 순살 {save.stockBoneless}";
        }
        ringText.gameObject.SetActive(!GameOver && ringing && Mathf.Repeat(Time.unscaledTime * 3f, 1) < .5f);
        if (pressedButton != null && Time.unscaledTime >= pressedUntil)
        {
            pressedButton.canvasRenderer.SetColor(Color.white);
            pressedButton = null;
        }
        float toastTime = Time.unscaledTime - toastStarted;
        toastPanel.gameObject.SetActive(!GameOver && toastTime < 2.6f);
        if (toastPanel.gameObject.activeSelf)
        {
            float t = Mathf.Clamp01(toastTime / .18f) - 1;
            float eased = 1 + 2.70158f * t * t * t + 1.70158f * t * t;
            toastPanel.rectTransform.localScale = Vector3.one * Mathf.LerpUnclamped(.85f, 1, eased);
        }
        if (GameOver)
        {
            if (Preparing) UpdatePrep(Vector2.zero, false, false, true);
            gameOverRoot.SetActive(true);
            promptPanel.SetActive(false);
            gaugePanel.SetActive(false);
            return;
        }
        if (save.ending == 1 && !endingShown)
        {
            Say("사업 번창 엔딩을 달성했습니다. 계속 영업할 수 있습니다.", ToastKind.Good);
            endingShown = true;
        }

        if (ordersDirty)
        {
            ordersDirty = false;
            receipts.text = summary ? $"영업 마감\n{report}\n\n매장 관리대에서 F를 눌러 발주하세요." : ReceiptText();
        }
        prompt.text = Preparing ? (prepCompleteAt > 0 ? "완료!" : prep.Prompt) :
            hovered == null ? "" : StationText(hovered);
        promptPanel.SetActive(!string.IsNullOrEmpty(prompt.text));
        var currentHand = (heldReceipt?.number ?? -1, holdingBowl, carried?.recipe ?? -1, carried?.stage ?? Stage.Raw);
        if (displayedHand != currentHand)
        {
            displayedHand = currentHand;
            string handText = heldReceipt != null ? $"영수증 #{heldReceipt.number}" : holdingBowl ? "보울" :
                carried == null ? "비어 있음" : Recipes[carried.recipe].name + " · " + StageName(carried.stage);
            guide.text = $"손: {handText}";
        }
        DrawGauge();
    }

    private void DrawGauge()
    {
        if (Preparing)
        {
            float progress = prepCompleteAt > 0 ? 1 : Mathf.Clamp01(prep.Progress);
            gaugePanel.SetActive(true);
            gaugeZone.SetActive(false);
            gaugeLabel.text = $"손질 {Mathf.RoundToInt(progress * 100)}% · Esc 그만두기";
            timer.fillAmount = progress;
            timer.color = GaugePerfect;
            return;
        }

        int index = hovered?.action == ShopAction.Fryer ? PeekCooker(hovered) : -1;
        if (index < 0 || cookers[index].food == null)
        {
            index = -1;
            float highest = -1;
            for (int i = 0; i < MicrowaveIndex; i++)
            {
                if (cookers[i].food == null) continue;
                float amount = cookers[i].FrySeconds(now) / cookers[i].fryTarget;
                if (amount <= highest) continue;
                highest = amount;
                index = i;
            }
        }
        gaugePanel.SetActive(index >= 0);
        if (index < 0) return;
        gaugeZone.SetActive(true);
        var cooker = cookers[index];
        float elapsed = cooker.FrySeconds(now);
        float ratio = elapsed / cooker.fryTarget;
        timer.fillAmount = Mathf.Clamp01(ratio / 1.6f);
        timer.color = ratio >= .933f && ratio <= 1.2f ? GaugePerfect : ratio > 1.4f ? GaugeBurnt : GaugeNormal;
        gaugeLabel.text = $"튀김기 {index / 2 + 1} {(index % 2 == 0 ? "왼쪽" : "오른쪽")} · {elapsed:0} / {cooker.fryTarget:0}초 · {Doneness(ratio)}";
    }

    private string CurrentGoal()
    {
        if (summary) return "관리 태블릿에서 발주를 확정하세요.";
        if (orders.Count == 0 && (phoneArrivals < DailyTarget || hallArrivals < HallTarget) && !CanExpectCustomers())
            return "판매 가능한 메뉴가 없습니다. 포스에서 마감하세요.";
        if (orders.Exists(order => IsPhone(order.channel) && !order.accepted))
            return "전화가 울립니다. 주문대에서 받으세요.";
        if (orders.Exists(order => order.accepted && NeedsPos(order)))
            return "포스에서 전화 주문을 입력하세요.";
        if (heldReceipt != null) return "영수증을 받침에 내려놓으세요.";
        if (holdingBowl) return bowlDirty ? "싱크대에서 보울을 씻으세요." : "보울을 작업대에 돌려놓으세요.";
        if (carried != null) return carried.stage switch
        {
            Stage.Raw when carried.recipe == 6 => "튀김기에서 순살 봉지를 뜯으세요.",
            Stage.Raw => "작업대에서 튀김옷을 입히세요.",
            Stage.Prepared or Stage.ParFried => "튀김기에서 닭을 익히세요.",
            Stage.Fried when CanQuarterChicken() => "작업대에서 F를 눌러 통닭을 4등분하세요.",
            Stage.Packed => "음식 진열대에서 주문을 전달하세요.",
            _ => "필요한 소스를 선택하거나 음식을 포장하세요."
        };
        if (orders.Exists(order => order.registered)) return "받침의 주문을 확인하고 해당 재료를 꺼내세요.";
        if (orders.Exists(order => order.channel == DineIn && order.eatingUntil <= 0))
            return "홀 테이블의 주문이나 서빙을 확인하세요.";
        return phoneArrivals >= DailyTarget && hallArrivals >= HallTarget && orders.Count == 0
            ? "포스에서 영업을 마감하세요." : "다음 손님을 기다리세요.";
    }

    private void UpdateGuestSigns()
    {
        if (!Has(2) || orders.Count == 0) return;
        var camera = Camera.main;
        if (camera == null) return;
        foreach (var order in orders)
        {
            if (order.channel != DineIn) continue;
            var sign = guestSigns[order.table];
            sign.text = order.eatingUntil > 0 ? "식사 중" : order.accepted ? "음식 대기" : "주문 대기";
            sign.transform.parent.rotation = camera.transform.rotation;
            var backdrop = guestBackdrops[order.table];
            if (backdrop != null)
                backdrop.color = order.eatingUntil > 0 ? new Color(.22f, .58f, .30f) :
                    order.accepted ? new Color(.68f, .40f, .12f) : Accent;
        }
    }

    private void UpdateFoodVisuals()
    {
        prepBoxVisual.SetActive(Preparing && prep.ShowsBox);
        prepBagVisual.SetActive(Preparing && prep.ShowsBag);
        if (prepBoxVisual.activeSelf)
        {
            for (int i = 0; i < prepBoxFlaps.Length; i++)
            {
                float progress = !prep.FoldingBox || i < prep.FoldedFlaps ? 1 : i == prep.FoldedFlaps ? prep.FlapProgress : 0;
                Vector3 axis = i < 2 ? Vector3.forward : Vector3.left;
                float sign = i % 2 == 0 ? -1 : 1;
                prepBoxFlaps[i].localRotation = Quaternion.AngleAxis(90 * sign * progress, axis);
            }
            prepBoxLid.gameObject.SetActive(!prep.FoldingBox);
            prepBoxLid.localRotation = Quaternion.Euler(Mathf.Lerp(110, 0, prep.LidProgress), 0, 0);
        }
        sauceBowlVisual.SetActive(!holdingBowl && Array.IndexOf(droppedBowls, true) < 0);
        heldFood.gameObject.SetActive(prepPhysics == null && openingBasket == null && (carried != null || holdingBowl ||
            (Preparing && !prepBoxVisual.activeSelf && !prepBagVisual.activeSelf)));
        if (heldFood.gameObject.activeSelf)
        {
            var mesh = carried?.stage == Stage.Packed ? boxMesh : roundFoodMesh;
            if (heldMesh.sharedMesh != mesh) heldMesh.sharedMesh = mesh;
            heldFood.transform.localPosition = Preparing
                ? new Vector3(prep.Motion.x, -.12f + prep.Motion.y, .46f)
                : foodViewPosition;
            DrawChicken(heldFood, carried, HeldItemColor());
        }
        for (int i = 0; i < cookerRenderers.Length; i++)
            if (cookerRenderers[i] != null) DrawCooker(cookerRenderers[i], i);
    }

    private void DrawCooker(Renderer anchor, int index)
    {
        var cooker = cookers[index];
        cooker.MoveBasket(Time.deltaTime);
        bool occupied = cooker.food != null && cooker.batch == null;
        if (anchor.gameObject.activeSelf != occupied) anchor.gameObject.SetActive(occupied);
        if (cooker.food == null) return;
        float elapsed = Mathf.Max(0, now - cooker.started);
        Color color = index < MicrowaveIndex ? FryColor(cooker.food, cooker.FrySeconds(now)) :
            Color.Lerp(FoodColor(cooker.food, 0), BatterColor, Mathf.Clamp01(elapsed / cooker.duration));
        if (index < MicrowaveIndex)
        {
            bool crust = cooker.FrySeconds(now) >= cooker.fryTarget * .6f;
            if (cooker.batch != null)
            {
                cooker.batch.UpdateAppearance(crust, color);
                return;
            }
            string model = ChickenModel(cooker.food, !crust);
            chickenModels.Show(anchor, model, color, true, cooker.Basket);
            if (anchor.enabled) TintFood(anchor, color);
        }
        else DrawChicken(anchor, cooker.food, color);
    }

    private static string ChickenModel(Food food, bool? rawOverride = null)
    {
        if (food == null || food.stage == Stage.Packed || food.recipe >= 7 ||
            food.recipe == 6 && food.stage == Stage.Raw && !rawOverride.HasValue) return null;
        if (food.quartered) return ChickenModels.Quartered;
        bool raw = rawOverride ?? (food.stage is Stage.Raw or Stage.Prepared);
        if (food.recipe == 6) return raw ? ChickenModels.RawBoneless : ChickenModels.FriedBoneless;
        return food.recipe == 0 ? (raw ? ChickenModels.RawWhole : ChickenModels.FriedWhole)
            : raw ? "Raw pieces" : "Fried pieces";
    }

    private void DrawChicken(Renderer anchor, Food food, Color color)
    {
        string model = ChickenModel(food);
        bool plain = food != null && food.stage is (Stage.Prepared or Stage.ParFried or Stage.Fried or Stage.Seasoned) &&
            !food.quartered;
        chickenModels.Show(anchor, model, model == null || plain ? color : Color.white, plain);
        if (anchor.enabled) TintFood(anchor, color);
    }

    private Color FoodColor(Food food, float elapsed) => food.stage switch
    {
        Stage.Raw => RawColor,
        Stage.Prepared => BatterColor,
        Stage.ParFried or Stage.Fried when food.recipe < 9 => FryColor(food, elapsed),
        Stage.Seasoned => sauceColors[food.recipe - 2],
        Stage.Packed => new Color(.76f, .58f, .33f),
        _ => BatterColor
    };

    private static Color FryColor(Food food, float elapsed)
    {
        float progress = elapsed / (Recipes[food.recipe].minutes * SecondsPerMinute);
        return progress <= 1 ? Color.Lerp(BatterColor, FriedColor, progress) :
            Color.Lerp(FriedColor, BurntColor, (progress - 1) / .4f);
    }

    private void TintFood(Renderer target, Color color)
    {
        foodTint.SetColor(baseColorId, color);
        target.SetPropertyBlock(foodTint);
    }

    private string ReceiptText()
    {
        var text = new System.Text.StringBuilder($"주문 현황 (오늘 {phoneArrivals}/{DailyTarget})\n");
        if (orders.Count == 0) text.AppendLine("진행 중인 주문 없음");
        foreach (var order in orders)
        {
            string request = RequestText(order.request);
            string channel = order.channel switch { PhonePickup => "전화 포장", PhoneDelivery => "전화 배달", WalkIn => "방문 포장", _ => $"홀 {order.table + 1}번" };
            text.Append(order.number == selectedNumber ? "▶ " : "   ").Append($"#{order.number} {channel}  {Recipes[order.recipe].name}");
            if (request.Length > 0) text.Append(" · ").Append(request);
            text.Append("  ").Append(Clock(order.received));
            if (order.pickup > 0 && order.accepted && order.noted)
                text.Append(order.relativePickup ? $" · 약 {PickupMinutes}분 뒤 픽업" : $" · {Clock(order.pickup)}까지 픽업");
            if (order.eatingUntil > 0) text.Append(" · 식사 중");
            else if (!order.accepted) text.Append(order.channel == DineIn ? " · 주문 대기" : " · 전화 울림");
            else if (NeedsPos(order)) text.Append(" · 포스 입력 대기");
            if (order.sides) text.Append(" · 곁들임");
            if (order.promise > 0) text.Append($" · 안내 {Clock(order.promise)}");
            if (order.noted) text.Append($"\n     010-0000-{order.number:0000}" + (order.pickup > 0 ? $" / {Clock(order.pickup)}" : ""));
            text.AppendLine();
        }
        if (incident >= 0) text.Append($"\n홀 {incidentTable + 1}번 · ").Append(Incidents[incident]);
        return text.ToString();
    }

    private static string RequestText(int request) => request switch
    {
        1 => "소스 많이", 2 => "바삭하게", 3 => "정확히 30초 추가", QuarterRequest => "통닭 4등분", _ => ""
    };

    private static string StageName(Stage stage) => stage switch
    {
        Stage.Raw => "재료", Stage.Prepared => "준비 완료", Stage.ParFried => "초벌",
        Stage.Fried => "조리 완료", Stage.Seasoned => "양념 완료", _ => "포장 완료"
    };

    private string StationText(ShopStation station)
    {
        string hint = station.action switch
        {
            ShopAction.Orders => $"F 접수/선택 · R 대기 {promiseMinutes}분 변경",
            ShopAction.PointOfSale => "F 포스 화면 열기",
            ShopAction.Batter when CanQuarterChicken() => "F 통닭 4등분",
            ShopAction.Receipt => heldReceipt == null ? "F 영수증 집기 · Q 연락처/픽업 메모" : "빈 곳을 조준하고 F로 내려놓기",
            ShopAction.ReceiptPlacement => heldReceipt == null ? "전화 영수증을 놓는 곳" : "F 조준한 위치에 영수증 내려놓기 · Q 메모",
            ShopAction.Freezer => fridgeStation.IsOpen ? "F 닫기·되돌리기 · R 생닭 긴급 보충" : "F 냉장고 열기",
            ShopAction.Ingredient => "F 선반 재료 꺼내기·되돌리기",
            ShopAction.Sink => "F 보울 씻기",
            ShopAction.SauceJar => CanOrderRecipe(station.index) ? "F 소스 붓기" : "관리 태블릿에서 메뉴 해금 필요",
            ShopAction.Drop => "F 집기 · Q 내려놓기",
            ShopAction.Trash => "F 손에 든 음식 버리기",
            ShopAction.Fryer => "F 넣기/꺼내기 · Q 초벌 넣기",
            ShopAction.Pack => $"F 포장·상자 접기 ({boxes}) · Q 봉투 준비 ({bags})",
            ShopAction.Sauce => "F 보울 사용·집기·놓기",
            ShopAction.Burner => waterReady > now ? $"물 끓는 중 {waterReady - now:0.0}초" : "Q 물 끓이기 · F 넣기/꺼내기",
            ShopAction.Hall => incident >= 0 && station.index == incidentTable ? Incidents[incident] :
                dirtyTables[station.index] ? "F 자리 청소" : "F 홀 주문 서빙",
            ShopAction.Counter => "F 포장 전달 · Q 내려놓기",
            ShopAction.Window => station.IsOpen ? "F 닫기" : "F 열기",
            ShopAction.Upgrade => "F 관리 태블릿 열기",
            _ => "F 사용"
        };
        int index = PeekCooker(station);
        if (index >= 0 && cookers[index].food != null)
        {
            float left = cookers[index].started + cookers[index].duration - now;
            hint += left > 0 ? $" · {left:0.0}초 남음" :
                index < MicrowaveIndex ? $" · 적정 시간 +{-left:0.0}초" : " · 완료";
            if (index < MicrowaveIndex) hint += $" · {Doneness(cookers[index].FrySeconds(now) / cookers[index].fryTarget)}";
        }
        return $"{station.label}\n{hint}";
    }
}






