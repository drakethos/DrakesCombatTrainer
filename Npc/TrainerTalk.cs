using System.Linq;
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
        if (user is Player me) t.ClearStaleSpar(me);
        if (t.SparringWith != 0L)
        {
            // you can always talk to him: mid-fight he asks what you want (stop, go home, or carry on)
            if (user is Player you && t.SparringWith == you.GetPlayerID()) { TrainerMenu.OpenSparring(t); return true; }
            var other = Player.GetAllPlayers().FirstOrDefault(x => x != null && x.GetPlayerID() == t.SparringWith);
            t.Say($"I'm sparring with {(other != null ? other.GetPlayerName() : "someone")}. Wait your turn!");
            return true;
        }
        TrainerMenu.Open(t);
        return true;
    }

    public bool UseItem(Humanoid user, ItemDrop.ItemData item) => false;
}
