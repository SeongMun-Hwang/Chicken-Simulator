using System;

internal static class ShopRules
{
    internal const float SecondsPerMinute = 2f;

    internal static int PhoneLimit(int day) => day == 1 ? 1 : Math.Min(day + 1, 6);
    internal static int HallLimit(int day) => Math.Min(2 + day / 2, 6);
    internal static int Level(int totalSales) => Math.Min(1 + totalSales / 24000, 10);

    internal static int DonenessScore(float ratio) =>
        ratio < .8f || ratio > 1.4f ? -6 : ratio >= .933f && ratio <= 1.2f ? 3 : 1;

    internal static string Doneness(float ratio) => ratio < .8f ? "덜 익음" : ratio < .933f ? "조금 덜 익음" :
        ratio <= 1.2f ? "완벽" : ratio <= 1.4f ? "조금 탐" : "탐";

    internal static string Clock(float elapsed)
    {
        int minutes = 17 * 60 + (int)Math.Floor(elapsed / SecondsPerMinute);
        return $"{minutes / 60 % 24:00}:{minutes % 60:00}";
    }
}
