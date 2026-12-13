using UnityEngine;

public enum ShopAction
{
    Orders, Freezer, Batter, Fryer, Pack, Counter, Sauce = 7, Microwave,
    Burner, Extras, Hall, Window, Upgrade, Trash, Receipt, ReceiptPlacement, PointOfSale, Ingredient, Sink, Drop, SauceJar
}

public sealed class ShopStation : MonoBehaviour
{
    public ShopAction action;
    public int index;
    public string label;
    public GameObject contents;
    public GameObject secondaryContents;
    [SerializeField] private Transform[] openingPanels = System.Array.Empty<Transform>();
    [SerializeField] private float[] openingAngles = System.Array.Empty<float>();
    private float openingProgress;
    public bool IsOpen { get; private set; }

    public void SetOpen(bool open, bool immediate = false)
    {
        IsOpen = open;
        if (!immediate) return;
        openingProgress = open ? 1 : 0;
        UpdateOpeningPose();
    }

    void Update()
    {
        if (openingPanels.Length == 0) return;
        float target = IsOpen ? 1 : 0;
        if (openingProgress == target) return;
        openingProgress = Mathf.MoveTowards(openingProgress, target,
            Time.deltaTime * (action == ShopAction.Freezer ? 4f : 2.5f));
        UpdateOpeningPose();
    }

    private void UpdateOpeningPose()
    {
        float amount = Mathf.SmoothStep(0, 1, openingProgress);
        for (int i = 0; i < openingPanels.Length; i++)
            openingPanels[i].localRotation = Quaternion.Euler(0, openingAngles[i] * amount, 0);
    }
}


