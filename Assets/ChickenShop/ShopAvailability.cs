using System;

// 주문 한 건은 한 마리다. 완성품을 먼저 배정하고 남은 주문만 공용 재료를 사용한다.
internal sealed class ShopAvailability
{
    private int whole, pieces, boneless;
    private int plainBags, quarterBags, cutChicken, hallOrders;
    private readonly int[] boxedOrSeasoned = new int[6];

    internal void Reset(int whole, int pieces, int boneless)
    {
        this.whole = whole;
        this.pieces = pieces;
        this.boneless = boneless;
        plainBags = quarterBags = cutChicken = hallOrders = 0;
        Array.Clear(boxedOrSeasoned, 0, boxedOrSeasoned.Length);
    }

    internal void AddFood(int recipe, bool packed, bool seasoned, bool quartered)
    {
        if (recipe == 0)
        {
            if (packed && quartered) quarterBags++;
            else if (packed) plainBags++;
            else if (quartered) cutChicken++;
            else whole++;
        }
        else if (recipe == 6) boneless++;
        else if (recipe is >= 1 and <= 5)
        {
            if (packed || seasoned) boxedOrSeasoned[recipe]++;
            else pieces++;
        }
    }

    internal void Reserve(int recipe, bool hall, bool quarters)
    {
        if (hall) hallOrders++;
        else if (recipe == 0)
        {
            if (quarters) quarterBags--;
            else plainBags--;
        }
        else if (recipe == 6) boneless--;
        else if (recipe is >= 1 and <= 5) boxedOrSeasoned[recipe]--;
    }

    // 홀에는 포장하지 않은 4등분 통닭만 낼 수 있다.
    private int SpareCuts => cutChicken - hallOrders + Math.Min(0, quarterBags);
    private int SpareWhole => whole + Math.Min(0, plainBags) + Math.Min(0, SpareCuts);
    internal bool CanSeat => SpareCuts > 0 || SpareWhole > 0;
    internal bool CanPackQuarters => quarterBags > 0 || CanSeat;

    internal bool CanPack(int recipe)
    {
        if (recipe == 0) return plainBags > 0 || SpareWhole > 0;
        if (recipe == 6) return boneless > 0;
        if (recipe < 1 || recipe > 5) return false;
        if (boxedOrSeasoned[recipe] > 0) return true;
        int spare = pieces;
        for (int i = 1; i <= 5; i++) spare += Math.Min(0, boxedOrSeasoned[i]);
        return spare > 0;
    }
}
