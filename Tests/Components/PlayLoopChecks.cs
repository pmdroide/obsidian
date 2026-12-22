using Engine.Logic;

/// <summary>The script update walks a copy of the entity list while scripts add and remove entities.</summary>
internal static class PlayLoopChecks
{
    public static void Run()
    {
        var list = new List<string> { "a", "b", "c", "d", "e" };
        Check(Walk(list, _ => { }) == "abcde", "an unchanged list is walked in full");
        Check(Walk(new(list), l => l.Add("f")) == "abcde", "an added item waits for the next frame");
        Check(Walk(new(list), l => l.Remove("a")) == "abcde", "after removing an item that already ran the rest still run");
        Check(Walk(new(list), l => l.Remove("c")) == "abde", "a removed later item is skipped");
        Check(Walk(new(list), l => l.RemoveRange(0, 4)) == "abe", "after removing several items the survivor still runs");
        Check(Walk(new(list), l => l.Insert(0, "z")) == "abcde", "an inserted item doesn't disturb the rest");
    }

    /// <summary>The items reached, when <paramref name="change"/> happens while the second one (b) runs.</summary>
    private static string Walk(List<string> list, Action<List<string>> change)
    {
        string reached = "";
        int cursor = 0;
        foreach (string item in list.ToArray())
        {
            if (!PlayModeController.StillListed(list, item, ref cursor)) continue;
            reached += item;
            if (item == "b") change(list);
        }
        return reached;
    }

    private static void Check(bool ok, string what)
    {
        if (!ok) throw new Exception("FAIL: " + what);
        Console.WriteLine("PASS: " + what);
    }
}
