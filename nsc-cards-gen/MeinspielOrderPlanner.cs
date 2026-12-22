namespace SvgPdfGenerator;

public static class MeinspielOrderPlanner
{
    private static readonly int[] OrderSizes = [110, 56, 33];

    public static List<int> Plan(int cardCount)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(cardCount);
        // Use as few orders as possible, then minimize spare cards.
        int largestOrder = OrderSizes[0];
        int orderCount = cardCount / largestOrder + (cardCount % largestOrder == 0 ? 0 : 1);
        int limit = checked(orderCount * largestOrder);
        var minimumSets = new int[limit + 1];
        var lastSize = new int[limit + 1];
        Array.Fill(minimumSets, int.MaxValue);
        minimumSets[0] = 0;
        for (int total = 1; total <= limit; total++)
        {
            foreach (int size in OrderSizes)
            {
                if (total < size || minimumSets[total - size] == int.MaxValue)
                    continue;
                int sets = minimumSets[total - size] + 1;
                if (sets < minimumSets[total])
                {
                    minimumSets[total] = sets;
                    lastSize[total] = size;
                }
            }
        }

        var result = new List<int>();
        int capacity = cardCount;
        while (minimumSets[capacity] != orderCount)
            capacity++;
        while (capacity > 0)
        {
            int size = lastSize[capacity];
            result.Add(size);
            capacity -= size;
        }
        result.Sort((left, right) => right.CompareTo(left));
        return result;
    }
}
