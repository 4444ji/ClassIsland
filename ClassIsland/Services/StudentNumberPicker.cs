using System;
using System.Collections.Generic;
using System.Linq;

namespace ClassIsland.Services;

// Returns each number in the range once, in random order.
public class StudentNumberPicker(int first, int last)
{
    private readonly List<int> _remaining = Enumerable.Range(first, last - first + 1).ToList();

    public int First { get; } = first;
    public int Last { get; } = last;
    public int Count => _remaining.Count;

    public int Next()
    {
        var index = Random.Shared.Next(_remaining.Count);
        var number = _remaining[index];
        _remaining.RemoveAt(index);
        return number;
    }
}
