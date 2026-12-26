using UnityEngine.UIElements;

namespace DrakesCombatTrainer;

/// <summary>
/// A list or page that scrolls (mouse wheel) once it is taller than its window. The content keeps its natural height:
/// without that, the layout squeezes the rows on top of each other instead of scrolling.
/// </summary>
internal static class ScrollPage
{
    public static ScrollView Make(float maxHeight)
    {
        var scroll = new ScrollView(ScrollViewMode.Vertical) { verticalScrollerVisibility = ScrollerVisibility.Hidden, mouseWheelScrollSize = 60f };
        scroll.style.maxHeight = maxHeight;
        scroll.contentContainer.style.flexShrink = 0f;
        return scroll;
    }

    /// <summary>Call after filling it: no row gives up height.</summary>
    public static void Settle(ScrollView scroll)
    {
        foreach (var row in scroll.contentContainer.Children()) row.style.flexShrink = 0f;
    }
}
