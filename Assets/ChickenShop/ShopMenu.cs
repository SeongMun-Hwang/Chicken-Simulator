using System;
using System.Collections.Generic;

internal sealed class ShopMenu
{
    internal sealed class Recipe
    {
        public readonly string name, key;
        public readonly int minutes, price;
        public Recipe(string name, int minutes, int price, string key = null)
        {
            this.key = key;
            this.name = name;
            this.minutes = minutes;
            this.price = price;
        }
    }

    internal static readonly Recipe[] Recipes =
    {
        new("통닭", 15, 16000, "tongdak"), new("후라이드", 15, 17000, "fried"), new("양념치킨", 15, 18000, "yangnyeom"),
        new("간장치킨", 15, 19000, "soy"), new("치즈치킨", 15, 19000, "cheese"), new("매운치킨", 15, 19000, "spicy"),
        new("순살치킨", 7, 18000, "boneless"), new("치즈볼", 5, 5000), new("소떡", 5, 5000),
        new("어묵탕", 5, 10000), new("떡볶이", 3, 8000), new("우동", 3, 8000)
    };

    private readonly List<int> ordered = new();
    internal int Count => ordered.Count;
    internal int this[int position] => ordered[position];
    internal bool Contains(int recipe) => ordered.Contains(recipe);

    internal void Load(string csv)
    {
        ordered.Clear();
        foreach (string key in (csv ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            int recipe = Array.FindIndex(Recipes, entry => entry.key == key);
            if (recipe >= 0) Unlock(recipe);
        }
    }

    internal void Unlock(int recipe)
    {
        if (Recipes[recipe].key != null && !Contains(recipe)) ordered.Add(recipe);
    }

    internal void Swap(int first, int second)
    {
        int a = ordered.IndexOf(first);
        int b = ordered.IndexOf(second);
        if (a < 0 || b < 0) return;
        (ordered[a], ordered[b]) = (ordered[b], ordered[a]);
    }

    internal string ToCsv() => string.Join(",", ordered.ConvertAll(index => Recipes[index].key));
}
