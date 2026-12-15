// Copied from DrakeModsLibs UI/DrakeMenuAction.cs @ d7577a9 by tools/vendor_libs.py. Edit there, then rerun.
using System;

namespace DrakesCombatTrainer.Libs.UI;

/// <summary>One row in a <see cref="DrakeWoodActionMenu"/>.</summary>
public sealed class DrakeMenuAction
{
    public DrakeMenuAction(string label, Action onClick, bool enabled = true)
    {
        Label = label ?? "";
        OnClick = onClick ?? (() => { });
        Enabled = enabled;
    }

    public string Label { get; }
    public Action OnClick { get; }
    public bool Enabled { get; set; }
}
