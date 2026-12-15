using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// E on the Trainer opens his menu. (Hover text comes from <see cref="ArenaTrainer.GetHoverText"/>: Character is already the
/// Hoverable; this is the Interactable the game looks for on the same object.)
/// </summary>
public sealed class TrainerTalk : MonoBehaviour, Interactable
{
    public bool Interact(Humanoid user, bool hold, bool alt)
    {
        if (hold || user != Player.m_localPlayer) return false;
        var t = GetComponent<ArenaTrainer>();
        if (t == null) return false;
        if (t.SparringWith != 0L) { t.Say("Not now, we're fighting!"); return true; }
        TrainerMenu.Open(t);
        return true;
    }

    public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
}
