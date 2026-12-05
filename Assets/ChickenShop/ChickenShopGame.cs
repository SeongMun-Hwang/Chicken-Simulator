using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

public sealed class ChickenShopGame : MonoBehaviour
{
    [Serializable]
    private sealed class Save
    {
        public int day = 1, cash = 0, sales, reputation = 75, stock = 8;
        public int upgrades, ending;
        public int worker = -1;
    }

    private sealed class Order
    {
        public int number, recipe, request, channel, table;
        public float received, promise, pickup;
        public bool accepted, noted, extra, sides, relativePickup;
        public int receiptSlot = -1;
    }

    private enum Stage { Raw, Prepared, ParFried, Fried, Seasoned, Packed }

    private sealed class Food
    {
        public int recipe;
        public Stage stage;
        public float quality = 1, frySeconds;
    }

    private sealed class Cooker
    {
        public Food food;
        public float started, duration, fryTarget;
        public bool parCook;
    }

    private sealed class Recipe
    {
        public readonly string name;
        public readonly int minutes, price;
        public Recipe(string name, int minutes, int price)
        {
            this.name = name;
            this.minutes = minutes;
            this.price = price;
        }
    }

    private const string SaveKey = "ChickenShop.Day.v1";
    private const float SecondsPerMinute = 2f;
    private const int PickupMinutes = 23;
    private const int PhonePickup = 0, WalkIn = 1, DineIn = 2, PhoneDelivery = 3;
    private static readonly Recipe[] Recipes =
    {
        new("통닭", 15, 12000), new("후라이드", 15, 15000), new("양념치킨", 15, 17000),
        new("간장치킨", 15, 17000), new("치즈치킨", 15, 17000), new("매운치킨", 15, 17000),
        new("순살치킨", 7, 16000), new("치즈볼", 5, 5000), new("소떡", 5, 5000),
        new("어묵탕", 5, 10000), new("떡볶이", 3, 8000), new("우동", 3, 8000)
    };
    private static readonly string[] Upgrades =
    {
        "튀김기 추가", "냉동고 확장", "홀 확장", "술 냉장고", "셀프바", "키오스크",
        "서빙 로봇", "에어컨", "히터 기능", "간장치킨", "치즈치킨", "매운치킨", "아르바이트생"
    };
    private static readonly int[] Prices =
    {
        20000, 15000, 35000, 15000, 12000, 20000, 22000, 12000, 8000, 10000, 10000, 10000, 6000
    };
    private static readonly string[] Incidents =
    {
        "단체 손님 · E 테이블 연결", "소란 · E 제지 / Q 방치", "주류 주문 · E 신분증 확인 후 응대 / Q 바로 판매",
        "실내 흡연 · E 제지 / Q 방치", "다툼 · E 직접 제지 / Q 방관 / R 경찰 호출",
        "먹튀 시도 · E 계산 요청 / Q 방치"
    };
    private static readonly string[] WorkerSkills = { "홀 서빙", "자리 청소", "맥주 따르기", "설거지" };

    public Text status, receipts, prompt, notification, guide;
    [SerializeField] private GameObject tabletRoot;
    [SerializeField] private Text tabletTabs, tabletRows, tabletDetail, tabletHelp;
    [SerializeField] private Text tabletFacilityTab, tabletPrevious, tabletNext, tabletConfirm, tabletClose;
    [SerializeField] private GameObject tabletStockCard, tabletFacilityGrid;
    [SerializeField] private Text[] tabletFacilityCards;
    [SerializeField] private Image[] tabletCardBackgrounds;
    [SerializeField] private Renderer heldFood;
    [SerializeField] private ShopStation[] receiptPapers;
    [SerializeField] private Transform receiptInHand;
    [SerializeField] private BoxCollider receiptSurface;
    [SerializeField] private GameObject posRoot;
    [SerializeField] private Text posTicket, posRequest, posMessage, posSubmit, posClose, posClear;
    [SerializeField] private Text[] posMenuCards;
    private readonly int[] posQuantities = new int[Recipes.Length];
    private Order posOrder;
    public Image timer;
    public GameObject secondFryer, hall, fridge, selfBar, kiosk, robot, climate, worker, foldingWindow, hallShutter, expansionShutter;
    public GameObject[] guests;
    public ShopStation[] cookingStations;

    private readonly List<Order> orders = new();
    private readonly Cooker[] cookers = { new(), new(), new(), new() };
    private Save save;
    private Food carried, parFried;
    private ShopStation hovered;
    private float now, nextOrder, waterReady, noticeUntil, incidentDeadline;
    private int served, revenue, nextNumber, bags, boxes, sideStock, restock, shopChoice, promiseMinutes = 15;
    private int incident = -1, workerIssue, workerTasks, hallVisits, incidentTable;
    private bool summary, windowOpen, endingShown, minorGuest;
    private readonly bool[] dirtyTables = new bool[3];
    private int dirtyBowls;
    private int selectedNumber;
    private string report;
    private string tabletMessage;
    private bool facilityTab;
    public bool TabletOpen => tabletRoot.activeSelf;
    public bool PosOpen => posRoot.activeSelf;
    public bool InterfaceOpen => TabletOpen || PosOpen;
    private const int StockUnitPrice = 1200;
    private int MaxRestock => Mathf.Min(Capacity - save.stock, save.cash / StockUnitPrice);
    private MaterialPropertyBlock foodTint;
    private int baseColorId;
    private static readonly Color RawColor = new(.98f, .48f, .59f);
    private static readonly Color BatterColor = new(1f, .94f, .69f);
    private static readonly Color FriedColor = new(.63f, .32f, .11f);
    private static readonly Color BurntColor = new(.19f, .09f, .048f);

    private int Level => Mathf.Min(10, 1 + save.sales / 24000);
    private int Season => (save.day - 1) / 13 % 4;
    private int Capacity => Has(1) ? 24 : 10;
    private static bool IsPhone(int channel) => channel == PhonePickup || channel == PhoneDelivery;
    private bool Has(int slot) => (save.upgrades & (1 << slot)) != 0;
    private Order Selected => orders.Find(order => order.number == selectedNumber);
    private Order heldReceipt;

    void Awake()
    {
        foodTint = new MaterialPropertyBlock();
        baseColorId = Shader.PropertyToID("_BaseColor");
        save = JsonUtility.FromJson<Save>(PlayerPrefs.GetString(SaveKey, "{}")) ?? new Save();
        if (save.day < 1) save = new Save();
        if (!PlayerPrefs.HasKey(SaveKey)) save = new Save();
        EnsureKoreanFonts();
        BeginDay();
    }

    private void EnsureKoreanFonts()
    {
        Font font = status.font;
        if (font == null || !font.HasCharacter('한'))
            font = Font.CreateDynamicFontFromOSFont(
                new[] { "Malgun Gothic", "Noto Sans KR", "Noto Sans CJK KR", "Apple SD Gothic Neo" }, 24);
        if (font == null || !font.HasCharacter('한')) return;

        foreach (var label in FindObjectsByType<Text>(FindObjectsInactive.Include, FindObjectsSortMode.None))
        {
            if (label.gameObject.scene == gameObject.scene && label.font != font)
                label.font = font;
        }
    }

    void Update()
    {
        if (!summary && !InterfaceOpen && save.ending < 2)
        {
            now += Time.deltaTime;
            if (now >= nextOrder && served + orders.Count < DailyTarget)
            {
                nextOrder = now + (save.day < 3 ? 32 : 18);
                AddOrder();
            }
            if (incident >= 0 && now >= incidentDeadline) ResolveIncident(1);
        }
        Draw();
        if (TabletOpen) DrawTablet();
    }

    public bool HandleTabletInput(bool toggle, bool escape, bool ordersTab, bool facilitiesTab, int direction, bool confirm)
    {
        if (toggle)
        {
            if (TabletOpen) tabletRoot.SetActive(false);
            else if (save.ending < 2)
            {
                facilityTab = false;
                tabletMessage = "";
                hovered = null;
                tabletRoot.SetActive(true);
                DrawTablet();
            }
            return true;
        }
        if (!TabletOpen) return false;
        if (escape)
        {
            tabletRoot.SetActive(false);
            return true;
        }
        if (ordersTab || facilitiesTab)
        {
            facilityTab = facilitiesTab;
            tabletMessage = "";
        }
        if (direction != 0)
        {
            tabletMessage = "";
            if (facilityTab) shopChoice = (shopChoice + direction + Upgrades.Length) % Upgrades.Length;
            else if (summary) restock = Mathf.Clamp(restock - direction, 0, MaxRestock);
        }
        if (confirm)
        {
            if (facilityTab) Buy();
            else if (summary)
            {
                tabletRoot.SetActive(false);
                FinishDay();
            }
        }
        return true;
    }

    public void ClickTablet(Vector2 screenPosition)
    {
        if (!TabletOpen) return;
        bool Hit(Graphic control) => control.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(control.rectTransform, screenPosition);
        bool close = Hit(tabletClose);
        bool ordersTab = Hit(tabletTabs);
        bool facilitiesTab = Hit(tabletFacilityTab);
        int direction = Hit(tabletPrevious) ? -1 : Hit(tabletNext) ? 1 : 0;
        if (facilityTab)
        {
            for (int i = 0; i < tabletFacilityCards.Length; i++)
            {
                if (!Hit(tabletCardBackgrounds[i])) continue;
                shopChoice = i;
                tabletMessage = "";
                break;
            }
        }
        HandleTabletInput(false, close, ordersTab, facilitiesTab, direction, Hit(tabletConfirm));
        if (TabletOpen) DrawTablet();
    }

    private void DrawTablet()
    {
        tabletTabs.text = facilityTab ? "1  발주" : "▶  1  발주";
        tabletFacilityTab.text = facilityTab ? "▶  2  시설" : "2  시설";
        tabletStockCard.SetActive(!facilityTab);
        tabletFacilityGrid.SetActive(facilityTab);
        tabletRows.gameObject.SetActive(!facilityTab);
        bool canAct = facilityTab || summary;
        tabletPrevious.transform.parent.gameObject.SetActive(canAct);
        tabletNext.transform.parent.gameObject.SetActive(canAct);
        tabletConfirm.transform.parent.gameObject.SetActive(canAct);
        tabletPrevious.text = facilityTab ? "이전" : "+ 수량";
        tabletNext.text = facilityTab ? "다음" : "− 수량";
        tabletConfirm.text = facilityTab ? "구매" : "발주 확정";
        string balance = $"매장 레벨 {Level}    ·    잔액 {save.cash:N0}원";
        if (!facilityTab)
        {
            tabletRows.text = $"공용 식재료\n보유 {save.stock}/{Capacity}개   ·   개당 {StockUnitPrice:N0}원" +
                (summary ? $"\n발주 {restock}개   ·   합계 {restock * StockUnitPrice:N0}원" : "");
            tabletDetail.text = $"{balance}\n\n" + (summary ? $"{report}\n\n발주 가능 수량 {MaxRestock}개" : "계산대에서 영업을 마감하면 재료를 발주할 수 있습니다.");
            tabletHelp.text = summary ? "↑/↓ 수량   ·   Enter 확정 및 다음 날   ·   1 / 2 탭 전환   ·   Tab / Esc 닫기" :
                "1 / 2 탭 전환   ·   Tab / Esc 닫기";
            return;
        }

        for (int i = 0; i < Upgrades.Length; i++)
        {
            string state = IsPurchased(i) ? "보유" : UpgradeRequirement(i) == null ? $"{Prices[i]:N0}원" : "잠김";
            tabletFacilityCards[i].text = $"{Upgrades[i]}\n{state}";
            tabletCardBackgrounds[i].color = i == shopChoice ? new Color(.30f, .48f, .39f) : new Color(.16f, .28f, .27f);
        }
        string requirement = UpgradeRequirement(shopChoice);
        string selectedState = IsPurchased(shopChoice) ? "구매 완료" :
            requirement ?? (save.cash < Prices[shopChoice] ? "잔액 부족" : "구매 가능");
        tabletDetail.text = $"{balance}\n\n{Upgrades[shopChoice]}\n{Prices[shopChoice]:N0}원\n{selectedState}\n\n{tabletMessage}";
        tabletHelp.text = "↑/↓ 시설 선택   ·   Enter 구매   ·   1 / 2 탭 전환   ·   Tab / Esc 닫기";
    }

    private int DailyTarget => save.day == 1 ? 1 : save.day == 2 ? 2 : Mathf.Min(8, save.day + 1);

    private void BeginDay()
    {
        heldReceipt = null;
        foreach (var paper in receiptPapers) paper.gameObject.SetActive(false);
        now = 0;
        nextOrder = 4;
        noticeUntil = 0;
        mixReady = 0;
        waterReady = 0;
        orders.Clear();
        foreach (var cooker in cookers) cooker.food = null;
        carried = parFried = null;
        served = revenue = bags = boxes = workerTasks = hallVisits = 0;
        nextNumber = 1;
        restock = selectedNumber = 0;
        sideStock = 3;
        dirtyBowls = 0;
        Array.Clear(dirtyTables, 0, dirtyTables.Length);
        incident = -1;
        windowOpen = false;
        foldingWindow.GetComponent<ShopStation>().SetOpen(false, true);
        for (int i = 0; i < guests.Length; i++) ResetTable(i);
        summary = false;
        endingShown = false;
        workerIssue = save.worker >= 0 && UnityEngine.Random.value < .15f ? UnityEngine.Random.Range(1, 3) : 0;
        if (workerIssue == 1) save.cash = Mathf.Max(0, save.cash - 3000);
        foreach (var guest in guests) guest.SetActive(false);
        ApplyUpgrades();
        if (workerIssue != 0) Say(workerIssue == 1 ? "아르바이트생이 금고에서 돈을 가져갔습니다." : "아르바이트생이 오늘 출근하지 않았습니다.");
    }

    private void AddOrder()
    {
        int channel = served == 0 && orders.Count == 0 && save.day == 1 ? PhonePickup :
            UnityEngine.Random.Range(0, Has(2) ? 4 : 3);
        if (!Has(2) && channel == DineIn) channel = PhoneDelivery;
        if (orders.Count >= (Has(5) ? 5 : 4)) return;
        int table = orders.FindAll(order => order.channel == DineIn).Count;
        if (channel == DineIn && table >= guests.Length) channel = WalkIn;
        if (channel == DineIn)
        {
            table = -1;
            for (int i = 0; i < guests.Length; i++)
                if (!guests[i].activeSelf && !dirtyTables[i]) { table = i; break; }
            if (table < 0) channel = WalkIn;
        }
        var choices = new List<int>();
        for (int i = 0; i < Recipes.Length; i++)
            if (CanOrderRecipe(i)) choices.Add(i);
        int recipe = choices[UnityEngine.Random.Range(0, choices.Count)];
        var order = new Order
        {
            number = nextNumber++, recipe = recipe, channel = channel, table = table, received = now,
            request = save.day >= 3 && recipe <= 6 ? UnityEngine.Random.Range(0, 5) : 0,
            pickup = channel == PhonePickup && save.day >= 2 && UnityEngine.Random.value < .4f ? now + PickupMinutes * SecondsPerMinute : 0,
            sides = channel == DineIn && UnityEngine.Random.value < .55f
        };
        order.relativePickup = order.pickup > 0 && UnityEngine.Random.value < .5f;
        orders.Add(order);
        if (channel == DineIn)
        {
            guests[table].SetActive(true);
            hallVisits++;
            if (incident < 0 && UnityEngine.Random.value < (windowOpen ? .65f : .38f))
            {
                incident = UnityEngine.Random.Range(0, 6);
                if (windowOpen && table == guests.Length - 1 && UnityEngine.Random.value < .5f) incident = 3;
                if (incident == 2 && !Has(3) || incident == 3 && table != guests.Length - 1) incident = 1;
                incidentTable = table;
                minorGuest = UnityEngine.Random.value < .65f;
                incidentDeadline = now + 35;
            }
        }
        Say(IsPhone(channel) ? "전화가 울립니다. 주문대에서 접수하세요." : "손님이 도착했습니다. 주문대를 확인하세요.");
        if (Has(5) && !IsPhone(channel)) { order.accepted = true; order.promise = now + 30; }
    }

    private bool CanOrderRecipe(int recipe)
    {
        if (recipe == 0) return true;
        if (save.day == 1) return false;
        if (recipe >= 9) return Has(2);
        if (recipe >= 3 && recipe <= 5) return Has(recipe + 6);
        return Level >= 2;
    }

    private bool NeedsPos(Order order) => order != null && IsPhone(order.channel) && order.receiptSlot < 0;

    private void OpenPos()
    {
        posOrder = NeedsPos(Selected) && Selected.accepted ? Selected :
            orders.Find(order => order.accepted && NeedsPos(order));
        Array.Clear(posQuantities, 0, posQuantities.Length);
        posMessage.text = "";
        hovered = null;
        posRoot.SetActive(true);
        DrawPos();
    }

    public void ClosePos() => posRoot.SetActive(false);

    public void ClickPos(Vector2 screenPosition, bool remove)
    {
        bool Hit(Text control) => control.gameObject.activeInHierarchy &&
            RectTransformUtility.RectangleContainsScreenPoint(control.rectTransform, screenPosition);
        if (!remove && Hit(posClose)) { ClosePos(); return; }
        if (!remove && Hit(posSubmit)) { SubmitPos(); return; }
        if (!remove && Hit(posClear))
        {
            Array.Clear(posQuantities, 0, posQuantities.Length);
            posMessage.text = "";
            DrawPos();
            return;
        }
        for (int i = 0; i < posMenuCards.Length; i++)
        {
            if (!Hit(posMenuCards[i])) continue;
            posQuantities[i] = Mathf.Clamp(posQuantities[i] + (remove ? -1 : 1), 0, 9);
            posMessage.text = "";
            DrawPos();
            return;
        }
    }

    private void DrawPos()
    {
        int total = 0;
        int visible = 0;
        var ticket = new System.Text.StringBuilder("메뉴 / 수량 / 금액\n\n");
        for (int i = 0; i < Recipes.Length; i++)
        {
            var card = posMenuCards[i];
            bool allowed = CanOrderRecipe(i);
            card.transform.parent.gameObject.SetActive(allowed);
            if (!allowed) continue;
            var cardRect = (RectTransform)card.transform.parent;
            cardRect.anchoredPosition = new Vector2(-174 + visible % 3 * 174, 143 - visible / 3 * 94);
            visible++;
            card.text = $"{Recipes[i].name}\n{Recipes[i].price:N0}원";
            int quantity = posQuantities[i];
            if (quantity == 0) continue;
            int subtotal = quantity * Recipes[i].price;
            total += subtotal;
            ticket.AppendLine($"{Recipes[i].name}  × {quantity}  /  {subtotal:N0}원");
        }
        if (total == 0) ticket.AppendLine("입력한 메뉴가 없습니다.");
        ticket.AppendLine().Append($"합계  {total:N0}원");
        posTicket.text = ticket.ToString();
        posRequest.text = posOrder == null ? "전화기에서 주문을 먼저 받으세요." :
            $"전화 주문 #{posOrder.number}  ·  {Recipes[posOrder.recipe].name} 1개";
    }

    private void SubmitPos()
    {
        if (posOrder == null || !NeedsPos(posOrder)) { posMessage.text = "등록할 전화 주문이 없습니다."; return; }
        for (int i = 0; i < posQuantities.Length; i++)
            if (posQuantities[i] != (i == posOrder.recipe ? 1 : 0))
            { posMessage.text = "전화로 받은 메뉴와 수량이 일치해야 합니다."; return; }
        if (carried != null || heldReceipt != null) { posMessage.text = "영수증을 받으려면 손을 비우세요."; return; }
        int slot = Array.FindIndex(receiptPapers, paper => !paper.gameObject.activeSelf);
        if (slot < 0) { posMessage.text = "기존 주문을 먼저 처리하세요."; return; }
        posOrder.receiptSlot = slot;
        HoldReceipt(posOrder);
        Say("주문 등록 완료 · 받은 영수증을 전화기 옆에 내려놓으세요.");
        ClosePos();
    }

    public void Hover(ShopStation station) => hovered = station;

    public void Interact(ShopStation station, Vector3? point = null)
    {
        if (station == null) return;
        if (station.action == ShopAction.Window && station.index == 1)
        {
            station.SetOpen(!station.IsOpen);
            return;
        }
        if (save.ending >= 2) return;
        if (summary) return;

        switch (station.action)
        {
            case ShopAction.Orders:
                if (orders.Count == 0) { Say("도착한 주문이 없습니다."); break; }
                if (heldReceipt != null) { Say("손에 든 영수증을 전화기 옆에 내려놓으세요."); break; }
                int index = orders.IndexOf(Selected);
                var order = orders[(index + 1) % orders.Count];
                selectedNumber = order.number;
                order.accepted = true;
                if (order.promise == 0) order.promise = save.day >= 3 ? now + promiseMinutes * SecondsPerMinute : -1;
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
                if (carried != null) { Say("영수증을 집으려면 손을 비우세요."); break; }
                HoldReceipt(receipt);
                Say($"영수증 #{receipt.number} · {Recipes[receipt.recipe].name} · 접수 {Clock(receipt.received)}");
                break;
            case ShopAction.ReceiptPlacement:
                PlaceReceipt(point);
                break;
            case ShopAction.Trash:
                if (carried == null) { Say("버릴 음식이 없습니다."); break; }
                carried = null;
                mixReady = 0;
                Say("손에 든 음식을 쓰레기통에 버렸습니다.");
                break;
            case ShopAction.Freezer:
                if (carried != null) { Say("손에 든 음식은 쓰레기통에서 E로 버릴 수 있습니다."); break; }
                if (heldReceipt != null) { Say("전화기 옆에 영수증을 내려놓고 재료를 꺼내세요."); break; }
                if (NeedsPos(Selected)) { Say("포스에서 주문을 등록하고 영수증을 받으세요."); break; }
                if (Selected?.recipe == 0 && parFried != null)
                {
                    carried = parFried;
                    parFried = null;
                    Say("초벌 통닭을 꺼냈습니다.");
                    break;
                }
                if (save.stock <= 0) { Say("재료가 없습니다. 마감 후 발주하세요."); break; }
                if (Selected == null && save.day < 3) { Say("주문대에서 먼저 주문을 접수하세요."); break; }
                save.stock--;
                carried = new Food { recipe = Selected?.recipe ?? 0 };
                Say($"{Recipes[carried.recipe].name} 재료를 꺼냈습니다.");
                break;
            case ShopAction.Batter:
                if (carried?.stage != Stage.Raw || carried.recipe > 6) { Say("튀김옷을 입힐 닭이 필요합니다."); break; }
                carried.stage = Stage.Prepared;
                Say("튀김옷을 입혔습니다.");
                break;
            case ShopAction.Fryer: UseCooker(station.index, false); break;
            case ShopAction.Microwave: UseCooker(2, false); break;
            case ShopAction.Burner: UseCooker(3, false); break;
            case ShopAction.Sauce:
                if (dirtyBowls >= 2) { Say("R로 보울을 설거지하세요."); break; }
                if (carried == null || carried.stage != Stage.Fried || !NeedsSauce(carried.recipe))
                { Say("버무릴 조리 완료 치킨이 필요합니다."); break; }
                if (mixReady == 0) { mixReady = now + 1; Say("버무리는 중입니다. 1초 뒤 E로 마무리하세요."); break; }
                if (now < mixReady) break;
                carried.stage = Stage.Seasoned;
                if (WorkerCan(3)) workerTasks++;
                else dirtyBowls++;
                mixReady = 0;
                Say("치킨을 소스에 버무렸습니다.");
                break;
            case ShopAction.Pack: Pack(); break;
            case ShopAction.Counter: Deliver(false); break;
            case ShopAction.Hall:
                if (incident >= 0 && station.index == incidentTable) ResolveIncident(0);
                else if (dirtyTables[station.index]) CleanTable(station.index);
                else Deliver(true, station.index);
                break;
            case ShopAction.Window:
                windowOpen = !windowOpen;
                station.SetOpen(windowOpen);
                Say(windowOpen ? "폴딩창을 열었습니다." : "폴딩창을 닫았습니다.");
                break;
            case ShopAction.Extras:
                if (Has(4)) { sideStock = 5; Say("셀프바에 무, 마카로니 과자, 샐러드를 채웠습니다."); }
                else if (Selected != null && Selected.sides)
                { Selected.sides = false; Say("요청한 곁들임을 담아 손님에게 전달했습니다."); }
                else Say("곁들임을 요청한 홀 주문을 선택하세요.");
                break;
            case ShopAction.Register: CloseShop(); break;
            case ShopAction.Upgrade: Say("Tab으로 태블릿을 열고 시설 탭을 선택하세요."); break;
        }
    }

    private float mixReady;
    private static bool NeedsSauce(int recipe) => recipe >= 2 && recipe <= 5;

    public void Alternate(ShopStation station)
    {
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
            case ShopAction.Fryer: UseCooker(station.index, true); break;
            case ShopAction.Burner: waterReady = now + 4; Say("물을 끓이기 시작했습니다."); break;
            case ShopAction.Pack:
                if (bags < 6) bags++;
                Say($"통닭 포장 준비 {bags}개 · 비닐, 종이봉투, 소금");
                break;
            case ShopAction.Sauce:
                if (Selected != null) { Selected.extra = true; Say("소스를 넉넉하게 챙겼습니다."); }
                break;
            case ShopAction.Counter:
                if (!(Has(6) || WorkerCan(0))) { Say("홀 자동 서빙에는 직원이나 서빙 로봇이 필요합니다."); break; }
                if (Selected != null && incident >= 0 && Selected.table == incidentTable)
                { Say("해당 테이블의 상황을 먼저 정리하세요."); break; }
                if (Deliver(true, Selected?.table ?? -1)) workerTasks++;
                break;
            case ShopAction.Hall:
                if (incident >= 0 && station.index == incidentTable) ResolveIncident(1);
                else if (dirtyTables[station.index]) CleanTable(station.index);
                break;
        }
    }

    private void HoldReceipt(Order order)
    {
        heldReceipt = order;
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
        var label = receiptPapers[order.receiptSlot].GetComponentInChildren<Text>(true);
        string channel = order.channel == PhoneDelivery ? "전화 배달" : "전화 포장";
        string request = RequestText(order.request);
        label.text = $"{channel}  #{order.number}\n{Recipes[order.recipe].name}  1개\n접수  {Clock(order.received)}";
        if (request.Length > 0) label.text += $"\n{request}";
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
        foreach (var order in orders)
        {
            if (order == heldReceipt || order.receiptSlot < 0) continue;
            Vector3 other = surface.InverseTransformPoint(receiptPapers[order.receiptSlot].transform.position);
            if (Mathf.Abs(point.x - other.x) < marginX * 2 && Mathf.Abs(point.z - other.z) < marginZ * 2)
            { Say("다른 영수증과 겹칩니다. 빈 곳을 조준하세요."); return; }
        }
        paper.SetParent(surface.parent, false);
        paper.SetPositionAndRotation(surface.TransformPoint(point), surface.rotation);
        paper.GetComponent<Collider>().enabled = true;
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
        if (station == null || save.ending >= 2) return;
        if (summary) return;
        switch (station.action)
        {
            case ShopAction.Orders:
                promiseMinutes = promiseMinutes >= 25 ? 10 : promiseMinutes + 5;
                if (save.day >= 3 && Selected != null) Selected.promise = now + promiseMinutes * SecondsPerMinute;
                Say($"예상 대기 {promiseMinutes}분");
                break;
            case ShopAction.Pack:
                if (boxes < 6) boxes++;
                Say($"접은 치킨 상자 {boxes}개");
                break;
            case ShopAction.Register: CancelOrder(); break;
            case ShopAction.Sauce when dirtyBowls > 0:
                dirtyBowls = 0;
                Say("양념 보울을 씻었습니다.");
                break;
            case ShopAction.Hall when incident == 4 && station.index == incidentTable: ResolveIncident(2); break;
        }
    }

    private void UseCooker(int index, bool parCook)
    {
        var cooker = cookers[index];
        if (cooker.food != null)
        {
            if (carried != null || heldReceipt != null) { Say("손을 비운 뒤 음식을 꺼내세요."); return; }
            float elapsed = now - cooker.started;
            if (index == 2 && elapsed < cooker.duration) { Say("아직 해동 중입니다."); return; }
            var food = cooker.food;
            cooker.food = null;
            if (index == 3)
                food.quality *= Mathf.Clamp01(1 - Mathf.Abs(elapsed - cooker.duration) / Mathf.Max(2, cooker.duration * .65f));
            if (index < 2)
            {
                food.frySeconds += elapsed;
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
            food.stage = index == 2 ? Stage.Prepared : Stage.Fried;
            carried = food;
            float remaining = index < 2 ? cooker.fryTarget - food.frySeconds : 0;
            Say(index == 2 ? "해동 완료. 버너로 이동하세요." : remaining > 0
                ? $"조리 {food.frySeconds:0.0}초 누적 · 다시 넣으면 이어서 튀깁니다."
                : $"조리 완료도 {food.quality:P0}");
            return;
        }

        if (carried == null) { Say("넣을 재료가 필요합니다."); return; }
        int recipe = carried.recipe;
        bool allowed = index switch
        {
            2 => recipe >= 10 && carried.stage == Stage.Raw,
            3 => now >= waterReady && waterReady > 0 && (recipe == 9 && carried.stage == Stage.Raw || recipe >= 10 && carried.stage == Stage.Prepared),
            _ => recipe < 9 && (carried.stage is Stage.Prepared or Stage.ParFried or Stage.Fried || recipe >= 7 && carried.stage == Stage.Raw)
        };
        if (!allowed) { Say(index == 3 ? "Q로 물을 끓이고 알맞은 재료를 준비하세요." : "이 설비에 넣을 수 있는 재료가 아닙니다."); return; }
        if (parCook && (index >= 2 || save.day < 3 || recipe != 0 || parFried != null ||
            carried.frySeconds >= Recipes[0].minutes * SecondsPerMinute * .5f))
        { Say("초벌은 3일차부터 준비된 통닭 한 마리만 보관할 수 있습니다."); return; }

        float minutes = index == 2 ? 2 : Recipes[recipe].minutes;
        if (parCook) minutes *= .5f;
        else if (index < 2 && Selected?.recipe == recipe && Selected.request == 3) minutes += .5f;
        cooker.food = carried;
        carried = null;
        cooker.parCook = parCook;
        cooker.started = now;
        cooker.fryTarget = minutes * SecondsPerMinute;
        cooker.duration = index < 2 ? Mathf.Max(0, cooker.fryTarget - cooker.food.frySeconds) : cooker.fryTarget;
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
            if (boxes == 0) { Say("R로 포장 상자를 접으세요."); return; }
            boxes--;
        }
        carried.stage = Stage.Packed;
        Say("포장했습니다. 전달대로 가져가세요.");
    }

    private bool ReadyToServe() => carried != null &&
        (carried.stage == Stage.Packed || carried.stage == Stage.Seasoned ||
         carried.stage == Stage.Fried && !NeedsSauce(carried.recipe));

    private bool Deliver(bool dineIn, int table = -1)
    {
        var order = Selected;
        if (NeedsPos(order)) { Say("포스에서 전화 주문을 먼저 등록하세요."); return false; }
        if (order == null || !order.accepted || (order.channel == DineIn) != dineIn || dineIn && order.table != table || !ReadyToServe() ||
            carried.recipe != order.recipe || !dineIn && carried.stage != Stage.Packed)
        { Say("선택한 주문에 맞는 완성 음식이 필요합니다. 포장 주문은 먼저 포장하세요."); return false; }
        if (order.pickup > now) { Say($"픽업까지 {Mathf.CeilToInt(order.pickup - now)}초 남았습니다."); return false; }

        int points = carried.quality >= .7f ? 4 : carried.quality >= .4f ? -4 : -12;
        if (order.request == 1 && !order.extra) points -= 4;
        if (order.request == 3 && carried.frySeconds < (Recipes[order.recipe].minutes + .5f) * SecondsPerMinute - .2f) points -= 5;
        if (order.promise > 0 && now > order.promise) points -= Mathf.Min(10, 1 + (int)(now - order.promise) / 10);
        if (orders.Exists(other => other.number < order.number && Recipes[other.recipe].minutes == Recipes[order.recipe].minutes)) points -= 3;
        if (dineIn)
        {
            if (order.sides && Has(4) && sideStock > 0) { sideStock--; order.sides = false; }
            if (order.sides) points -= 3;
            if (Season == 1 && !Has(7) || Season == 3 && !Has(8)) points -= 4;
            guests[order.table].SetActive(false);
            if (WorkerCan(1))
            {
                ResetTable(order.table);
                workerTasks++;
            }
            else dirtyTables[order.table] = true;
        }
        int price = Recipes[order.recipe].price;
        save.cash += price;
        revenue += price;
        save.sales += price;
        ChangeReputation(points);
        served++;
        RemoveReceipt(order);
        orders.Remove(order);
        selectedNumber = 0;
        carried = null;
        string handoff = order.channel == PhoneDelivery ? "배달 출발" : "전달 완료";
        Say($"#{order.number} {handoff} · {price:N0}원 · 평판 {points:+0;-0;0}");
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
        guests[table].transform.parent.localPosition = new Vector3(-10.1f, 0, -2.1f + table * 2.6f);
    }

    private void ResolveIncident(int choice)
    {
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
                    if (WorkerCan(2)) workerTasks++;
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
        if (save.reputation == 0) { save.ending = 2; SaveDay(); }
        if (save.ending == 0 && Level >= 9 && save.reputation >= 80 && Has(2)) save.ending = 1;
    }

    private void CancelOrder()
    {
        var order = Selected;
        if (order == null) { Say("취소할 주문을 먼저 선택하세요."); return; }
        if (order.channel == DineIn)
        {
            guests[order.table].SetActive(false);
            if (incident >= 0 && incidentTable == order.table) incident = -1;
        }
        RemoveReceipt(order);
        orders.Remove(order);
        selectedNumber = 0;
        ChangeReputation(-6);
        Say($"#{order.number} 주문을 취소했습니다.");
    }

    private void CloseShop()
    {
        if (orders.Count > 0) { Say("남은 주문을 전달한 뒤 마감하세요."); return; }
        if (save.day == 1 && served == 0 && save.stock > 0) { Say("첫 주문을 전달한 뒤 마감하세요."); return; }
        int wage = workerIssue == 2 || save.worker < 0 ? 0 : save.worker >= 4 ? 4500 : 3000;
        save.cash = Mathf.Max(0, save.cash - wage);
        report = $"오늘 손님 {served}팀 · 홀 {hallVisits}팀\n매출 {revenue:N0}원 · 인건비 {wage:N0}원 · 직원/로봇 처리 {workerTasks}건";
        restock = Mathf.Min(MaxRestock, DailyTarget + 2);
        summary = true;
    }

    private void FinishDay()
    {
        bool completedTutorial = save.day == 1 && served > 0;
        int quantity = Mathf.Min(restock, MaxRestock);
        save.cash -= quantity * StockUnitPrice;
        save.stock += quantity;
        save.day++;
        SaveDay();
        BeginDay();
        if (completedTutorial) Say("튜토리얼 완료 · 이제 자유롭게 매장을 운영하세요.");
    }

    private void SaveDay()
    {
        PlayerPrefs.SetString(SaveKey, JsonUtility.ToJson(save));
        PlayerPrefs.Save();
    }

    private bool IsPurchased(int id) => id == 12 ? save.worker >= 0 : Has(id);

    private string UpgradeRequirement(int id)
    {
        if ((id == 2 || id == 12) && Level < 5) return "매장 레벨 5 필요";
        if ((id >= 3 && id <= 6 || id == 12) && !Has(2)) return "홀 확장 필요";
        if (id == 8 && !Has(7)) return "에어컨 구매 필요";
        if (id >= 9 && id <= 11 && Level < 2) return "매장 레벨 2 필요";
        return null;
    }

    private void Buy()
    {
        int id = shopChoice;
        if (IsPurchased(id)) { Say("이미 구입했습니다."); return; }
        string requirement = UpgradeRequirement(id);
        if (requirement != null) { Say(requirement); return; }
        if (save.cash < Prices[id]) { Say("잔액이 부족합니다."); return; }
        save.cash -= Prices[id];
        if (id == 12)
        {
            save.worker = UnityEngine.Random.Range(0, 8);
            Say($"직원 고용 · {WorkerSkills[save.worker % 4]}" +
                (save.worker >= 4 ? $" / {WorkerSkills[(save.worker + 1) % 4]} · 일급 4,500원" : " · 일급 3,000원"));
        }
        else
        {
            save.upgrades |= 1 << id;
            Say(id == 2 ? "확장 공사 완료 · 칸막이를 철거하고 홀을 열었습니다." : $"{Upgrades[id]} 구입 완료");
        }
        ApplyUpgrades();
        if (summary) restock = Mathf.Min(restock, MaxRestock);
    }

    private void ApplyUpgrades()
    {
        secondFryer.SetActive(Has(0));
        hall.SetActive(Has(2));
        hallShutter.SetActive(!Has(2));
        expansionShutter.SetActive(!Has(2));
        fridge.SetActive(Has(3));
        selfBar.SetActive(Has(4));
        kiosk.SetActive(Has(5));
        robot.SetActive(Has(6));
        climate.SetActive(Has(7));
        worker.SetActive(save.worker >= 0 && workerIssue != 2);
    }

    private void Say(string message)
    {
        if (TabletOpen) tabletMessage = message;
        notification.text = message;
        noticeUntil = now + 6;
    }

    private void Draw()
    {
        UpdateFoodVisuals();
        status.text = $"{save.day}일차  ·  {new[] { "봄", "여름", "가을", "겨울" }[Season]}    매장 Lv.{Level}    {save.cash:N0}원    평판 {save.reputation}    재료 {save.stock}/{Capacity}";
        if (now > noticeUntil) notification.text = "";
        if (save.ending >= 2)
        {
            receipts.text = save.ending == 2 ? "폐업 · 평판이 바닥났습니다." : "다툼에 휘말려 가게 운영이 끝났습니다.";
            guide.text = "영업 종료";
            prompt.text = "";
            timer.fillAmount = 0;
            return;
        }
        if (save.ending == 1 && !endingShown)
        {
            Say("사업 번창 엔딩을 달성했습니다. 계속 영업할 수 있습니다.");
            endingShown = true;
        }

        receipts.text = summary ? $"영업 마감\n{report}\n\nTab을 눌러 태블릿에서 발주하세요." : ReceiptText();
        prompt.text = hovered == null ? "" : StationText(hovered);
        guide.text = summary ? "Tab 태블릿 · 발주를 확정하면 오늘 영업이 저장됩니다." :
            $"WASD 이동 · 마우스 시점 · E 사용 · Q/R 추가 동작 · Tab 태블릿\n손: {(heldReceipt != null ? $"영수증 #{heldReceipt.number}" : carried == null ? "비어 있음" : Recipes[carried.recipe].name + " · " + StageName(carried.stage))}";
        if (save.day == 1)
            guide.text = $"WASD 이동 · 마우스 시점 · E 사용 · Q 추가 동작 · Tab 태블릿\n{TutorialInstruction()}";

        var cooker = hovered == null ? null : hovered.action switch
        {
            ShopAction.Fryer => cookers[hovered.index],
            ShopAction.Microwave => cookers[2],
            ShopAction.Burner => cookers[3],
            _ => null
        };
        timer.fillAmount = 0;
        timer.color = new Color(.96f, .7f, .34f);
        if (cooker?.food != null)
        {
            bool frying = hovered.action == ShopAction.Fryer;
            float elapsed = now - cooker.started + (frying ? cooker.food.frySeconds : 0);
            float target = frying ? cooker.fryTarget : cooker.duration;
            timer.fillAmount = Mathf.Clamp01(elapsed / target);
            if (elapsed > target + 1) timer.color = new Color(1, .38f, .22f);
        }
    }

    private void UpdateFoodVisuals()
    {
        heldFood.gameObject.SetActive(carried != null);
        if (carried != null) TintFood(heldFood, FoodColor(carried, carried.frySeconds));
        foreach (var station in cookingStations)
        {
            int index = station.action == ShopAction.Fryer ? station.index : station.action == ShopAction.Microwave ? 2 : 3;
            var cooker = cookers[index];
            station.contents.SetActive(cooker.food != null);
            if (cooker.food == null) continue;
            float elapsed = Mathf.Max(0, now - cooker.started);
            Color color = index < 2 ? FryColor(cooker.food, cooker.food.frySeconds + elapsed) :
                Color.Lerp(FoodColor(cooker.food, 0), BatterColor, Mathf.Clamp01(elapsed / cooker.duration));
            TintFood(station.contents.GetComponent<Renderer>(), color);
        }
    }

    private static Color FoodColor(Food food, float elapsed) => food.stage switch
    {
        Stage.Raw => RawColor,
        Stage.Prepared => BatterColor,
        Stage.ParFried or Stage.Fried when food.recipe < 9 => FryColor(food, elapsed),
        Stage.Seasoned => new Color(.65f, .19f, .08f),
        Stage.Packed => new Color(.76f, .58f, .33f),
        _ => BatterColor
    };

    private static Color FryColor(Food food, float elapsed)
    {
        float progress = elapsed / (Recipes[food.recipe].minutes * SecondsPerMinute);
        return progress <= 1 ? Color.Lerp(BatterColor, FriedColor, progress) :
            Color.Lerp(FriedColor, BurntColor, (progress - 1) * 2);
    }

    private void TintFood(Renderer target, Color color)
    {
        foodTint.SetColor(baseColorId, color);
        target.SetPropertyBlock(foodTint);
    }

    private string TutorialInstruction()
    {
        if (summary) return "8/8  발주 · Tab → 발주 탭에서 수량을 고르고 [발주 확정]을 누르세요.";
        if (served > 0) return "7/8  마감 · 계산대를 바라보고 E를 눌러 오늘 영업을 마감하세요.";
        if (cookers[0].food != null)
        {
            float remaining = cookers[0].started + cookers[0].duration - now;
            return remaining > 0
                ? $"4/8  튀기기 · 게이지가 찰 때까지 기다리세요. {Mathf.CeilToInt(remaining)}초 남음"
                : "4/8  튀기기 · 조리 완료! 튀김기에서 E로 통닭을 꺼내세요.";
        }
        if (Selected == null)
            return orders.Count == 0 ? "1/8  접수 · 전화가 오면 주문대를 바라보고 E를 누르세요." :
                "1/8  접수 · 전화 주문이 도착했습니다. 주문대에서 E를 누르세요.";
        if (heldReceipt != null)
            return "1/8  영수증 · 전화기 옆 받침의 빈 곳을 조준하고 E로 내려놓으세요.";
        if (NeedsPos(Selected))
            return "1/8  주문 등록 · 포스에서 E를 누르고 통닭 카드를 선택한 뒤 [주문]을 눌러주세요.";
        if (carried == null) return "2/8  재료 · 냉동고에서 E로 닭을 꺼내세요.";
        return carried.stage switch
        {
            Stage.Raw => "3/8  튀김옷 · 튀김옷 작업대에서 E를 누르세요.",
            Stage.Prepared => "4/8  튀기기 · 튀김기에서 E로 닭을 넣으세요.",
            Stage.Fried when carried.frySeconds < Recipes[carried.recipe].minutes * SecondsPerMinute =>
                "4/8  튀기기 · 닭을 다시 넣으면 이어서 익힐 수 있습니다.",
            Stage.Fried when bags == 0 => "5/8  포장 · 포장대에서 Q로 봉투를 준비하세요.",
            Stage.Fried => "5/8  포장 · 포장대에서 E로 통닭을 포장하세요.",
            Stage.Packed => "6/8  전달 · 전달대에서 E로 손님에게 통닭을 전달하세요.",
            _ => "2/8  재료 · 냉동고에서 E로 닭을 꺼내세요."
        };
    }

    private string ReceiptText()
    {
        if (orders.Count == 0) return $"주문 없음\n오늘 전달 {served}건";
        var text = new System.Text.StringBuilder("주문 영수증\n");
        foreach (var order in orders)
        {
            string request = RequestText(order.request);
            string channel = order.channel switch { PhonePickup => "전화 포장", PhoneDelivery => "전화 배달", WalkIn => "방문 포장", _ => $"홀 {order.table + 1}번" };
            text.Append(order == Selected ? "▶ " : "   ").Append($"#{order.number} {channel}  {Recipes[order.recipe].name}");
            if (request.Length > 0) text.Append(" · ").Append(request);
            text.Append("  ").Append(Clock(order.received));
            if (order.pickup > 0 && order.accepted && order.noted)
                text.Append(order.relativePickup ? $" · 약 {PickupMinutes}분 뒤 픽업" : $" · {Clock(order.pickup)}까지 픽업");
            if (!order.accepted) text.Append(" · 미접수");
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
        1 => "소스 많이", 2 => "바삭하게", 3 => "정확히 30초 추가", _ => ""
    };

    private static string Clock(float elapsed)
    {
        int minutes = 11 * 60 + Mathf.FloorToInt(elapsed / SecondsPerMinute);
        return $"{minutes / 60 % 24:00}:{minutes % 60:00}";
    }

    private static string StageName(Stage stage) => stage switch
    {
        Stage.Raw => "재료", Stage.Prepared => "준비 완료", Stage.ParFried => "초벌",
        Stage.Fried => "조리 완료", Stage.Seasoned => "양념 완료", _ => "포장 완료"
    };

    private string StationText(ShopStation station)
    {
        string hint = station.action switch
        {
            ShopAction.Orders => save.day >= 3 ? $"E 접수/선택 · R 대기 {promiseMinutes}분 변경" : "E 접수/선택",
            ShopAction.PointOfSale => "E 포스 화면 열기",
            ShopAction.Receipt => heldReceipt == null ? "E 영수증 집기 · Q 연락처/픽업 메모" : "빈 곳을 조준하고 E로 내려놓기",
            ShopAction.ReceiptPlacement => heldReceipt == null ? "전화 영수증을 놓는 곳" : "E 조준한 위치에 영수증 내려놓기 · Q 메모",
            ShopAction.Trash => "E 손에 든 음식 버리기",
            ShopAction.Fryer => save.day >= 3 ? "E 넣기/꺼내기 · Q 초벌 넣기" : "E 넣기/꺼내기",
            ShopAction.Pack => $"E 포장 · Q 통닭 봉투 ({bags}) · R 상자 접기 ({boxes})",
            ShopAction.Sauce => $"E 양념 버무리기 · Q 소스 추가 · R 설거지 ({dirtyBowls})",
            ShopAction.Burner => waterReady > now ? $"물 끓는 중 {waterReady - now:0.0}초" : "Q 물 끓이기 · E 넣기/꺼내기",
            ShopAction.Hall => incident >= 0 && station.index == incidentTable ? Incidents[incident] :
                dirtyTables[station.index] ? "E 자리 청소" : "E 홀 주문 서빙",
            ShopAction.Counter => Has(6) || WorkerCan(0) ? "E 포장 전달 · Q 홀 자동 서빙" : "E 포장 전달",
            ShopAction.Window => station.IsOpen ? "E 닫기" : "E 열기",
            ShopAction.Register => summary ? "Tab 태블릿에서 발주" : "E 영업 마감 · R 선택 주문 취소",
            ShopAction.Upgrade => "Tab 태블릿에서 시설 구매",
            _ => "E 사용"
        };
        int index = station.action switch { ShopAction.Fryer => station.index, ShopAction.Microwave => 2, ShopAction.Burner => 3, _ => -1 };
        if (index >= 0 && cookers[index].food != null)
        {
            float left = cookers[index].started + cookers[index].duration - now;
            hint += left > 0 ? $" · {left:0.0}초 남음" : $" · 완료 +{-left:0.0}초";
        }
        return $"{station.label}\n{hint}";
    }
}






