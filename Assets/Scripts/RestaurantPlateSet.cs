using UnityEngine;

[System.Serializable]
public sealed class RestaurantPlateSet
{
    [SerializeField, Min(1)] private int firstRestaurant;
    [SerializeField, Min(1)] private int lastRestaurant;
    [SerializeField] private Sprite[] variants;

    public static Sprite Pick(RestaurantPlateSet[] sets, int restaurant, Sprite fallback)
    {
        if (sets == null)
            return fallback;

        foreach (var set in sets)
        {
            if (set == null || restaurant < set.firstRestaurant || restaurant > set.lastRestaurant ||
                set.variants == null || set.variants.Length == 0)
                continue;

            Sprite sprite = set.variants[Random.Range(0, set.variants.Length)];
            return sprite != null ? sprite : fallback;
        }
        return fallback;
    }
}
