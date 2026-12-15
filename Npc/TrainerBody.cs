using HarmonyLib;
using UnityEngine;

namespace DrakesCombatTrainer;

/// <summary>
/// The "fake player" body shared by the Training Bjorn and the Trainer: a creature with the Player's body (built by Forge
/// Runtime from the Player prefab). It rebuilds what Player gives that Humanoid lacks: stamina (with regen, spent by swings,
/// blocks and rolls), the dodge roll and its invulnerable window, a way to raise the guard from code, and a look (model,
/// hair, beard, colours) that is saved with the world.
/// </summary>
public abstract class TrainerBody : Humanoid
{
    public float m_maxStamina = 110f;
    public float m_staminaRegen = 10f;        // per second, after the delay (Player: 6 base, more with food)
    public float m_staminaRegenDelay = 1f;
    public float m_dodgeStamina = 15f;
    public float m_dodgeInvulnMax = 0.6f;     // fallback if the animation event never fires

    private float _stamina;
    private float _regenAt;
    private bool _dodgeInvincible;
    private float _dodgeStart = -1f;
    private static readonly int TagDodge = ZSyncAnimation.GetHash("dodge");

    // spike bookkeeping (hooks read these)
    public Vector3 DodgeFrom;
    public float LastDodgeMoved, LastDodgeInvulnSeconds = -1f, LastDodgeInDodgeSeconds;
    public bool LastDodgeMortalEvent;
    public bool LastDodgeInvulnSeen;      // IsDodgeInvincible() was true on at least one physics step of the roll
    private float _inDodgeSince = -1f;
    public string LastBlock = "none";
    public int HitsWhileInvuln, HitsTaken;

    // look keys in our own ZDO (Humanoid re-applies hair and beard from its fields on every load)
    private static readonly int KHair = "dct_hair".GetStableHashCode();
    private static readonly int KBeard = "dct_beard".GetStableHashCode();

    public override void Awake()
    {
        base.Awake();
        _stamina = m_maxStamina;
        // The Player prefab's animator starts in the wake-up ("Standing Up") state, and only Player clears it (SetupAwake).
        // Without this a fresh sparring partner runs at you while playing the get-up clip: it glides with no leg movement.
        if (m_animator != null) m_animator.SetBool("wakeup", false);
        var zdo = m_nview != null && m_nview.IsValid() ? m_nview.GetZDO() : null;
        if (zdo != null)
        {
            var hair = zdo.GetString(KHair, "");
            var beard = zdo.GetString(KBeard, "");
            if (hair.Length > 0) m_hairItem = hair;
            if (beard.Length > 0) m_beardItem = beard;
        }
    }

    public override bool IsPlayer() => false;

    // ---- stamina -------------------------------------------------------------------------------------------------
    public float GetStamina() => _stamina;
    public override float GetMaxStamina() => m_maxStamina;
    public override bool HaveStamina(float amount = 0f) => _stamina > amount;

    public override void UseStamina(float stamina)
    {
        if (stamina <= 0f) return;
        _stamina = Mathf.Max(0f, _stamina - stamina);
        _regenAt = Time.time + m_staminaRegenDelay;
    }

    // ---- guard ---------------------------------------------------------------------------------------------------
    /// <summary>What Player.SetControls does with the block button. Humanoid.UpdateBlock runs the timer (parry) and the ZDO sync.</summary>
    public void SetBlocking(bool on) => m_blocking = on;

    public float BlockTimer => Spike.TimingProbe.BlockTimerOf(this);

    public override bool BlockAttack(HitData hit, Character attacker)
    {
        var timer = Spike.TimingProbe.BlockTimerOf(this);   // m_blockTimer is private in the game (not protected)
        var before = _stamina;
        var ok = base.BlockAttack(hit, attacker);
        LastBlock = $"blocked={ok} timer={timer:0.00} parry={ok && timer >= 0f && timer < 0.25f} stamina={before:0}->{_stamina:0} from={(attacker != null ? attacker.GetHoverName() : "?")}";
        TrainerPlugin.Log.LogDebug(name + " block: " + LastBlock);
        return ok;
    }

    // ---- dodge roll ----------------------------------------------------------------------------------------------
    /// <summary>Player.UpdateDodge's checks and effects, for a creature: same animator trigger, same stamina cost.</summary>
    public bool Dodge(Vector3 worldDir)
    {
        if (!m_nview.IsOwner() || InAttack() || InDodge() || IsStaggering() || !IsOnGround() || IsDead() || !HaveStamina(m_dodgeStamina))
            return false;
        worldDir.y = 0f;
        if (worldDir.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.LookRotation(worldDir.normalized);
            m_body.rotation = transform.rotation;
        }
        m_blocking = false;
        m_zanim.SetTrigger("dodge");
        UseStamina(m_dodgeStamina);
        _dodgeInvincible = true;
        _dodgeStart = Time.time;
        DodgeFrom = transform.position;
        LastDodgeMortalEvent = false;
        LastDodgeInvulnSeen = false;
        LastDodgeInvulnSeconds = -1f;
        return true;
    }

    /// <summary>CharacterAnimEvent.DodgeMortal only talks to Player; the patch below forwards it here.</summary>
    public void OnDodgeMortal()
    {
        if (_dodgeInvincible && _dodgeStart >= 0f) LastDodgeInvulnSeconds = Time.time - _dodgeStart;
        _dodgeInvincible = false;
        LastDodgeMortalEvent = true;
    }

    public override bool InDodge()
    {
        if (m_animator == null) return false;
        return m_animator.GetBool(TagDodge) || GetNextOrCurrentAnimHash() == TagDodge;
    }

    public override bool IsDodgeInvincible()
    {
        if (m_nview != null && m_nview.IsValid() && !m_nview.IsOwner()) return m_nview.GetZDO().GetBool(ZDOVars.s_dodgeinv);
        return _dodgeInvincible && InDodge();
    }

    public override void CustomFixedUpdate(float dt)
    {
        base.CustomFixedUpdate(dt);
        if (m_nview == null || !m_nview.IsValid() || !m_nview.IsOwner()) return;
        if (Time.time >= _regenAt && _stamina < m_maxStamina && !IsBlocking() && !InAttack())
            _stamina = Mathf.Min(m_maxStamina, _stamina + m_staminaRegen * dt);

        var inDodge = InDodge();
        if (inDodge && _inDodgeSince < 0f) _inDodgeSince = Time.time;
        if (!inDodge && _inDodgeSince >= 0f)
        {
            LastDodgeInDodgeSeconds = Time.time - _inDodgeSince;
            LastDodgeMoved = Vector3.Distance(new Vector3(DodgeFrom.x, 0f, DodgeFrom.z), new Vector3(transform.position.x, 0f, transform.position.z));
            _inDodgeSince = -1f;
        }
        if (_dodgeInvincible && _dodgeStart >= 0f && Time.time - _dodgeStart > m_dodgeInvulnMax)
        {
            if (LastDodgeInvulnSeconds < 0f) LastDodgeInvulnSeconds = Time.time - _dodgeStart;
            _dodgeInvincible = false;    // the animation event did not come: close the window ourselves
        }
        var inv = IsDodgeInvincible();
        if (inv) LastDodgeInvulnSeen = true;
        var zdo = m_nview.GetZDO();
        if (zdo.GetBool(ZDOVars.s_dodgeinv) != inv) zdo.Set(ZDOVars.s_dodgeinv, inv);
    }

    // ---- kit -----------------------------------------------------------------------------------------------------------
    /// <summary>A kit to put on once Humanoid.Start has handed out the default gear (it would otherwise equip over ours).</summary>
    internal RentalSets.Set? PendingKit;

    public override void Start()
    {
        base.Start();                              // Humanoid.Start: GiveDefaultItems (and equips them)
        if (PendingKit != null) { Outfit(PendingKit); PendingKit = null; }
    }

    /// <summary>Dresses it in a kit (a sparring partner's era): its bag is emptied and refilled, everything wearable worn.</summary>
    internal void Outfit(RentalSets.Set kit)
    {
        UnequipAllItems();
        GetInventory().RemoveAll();
        foreach (var item in kit.Items)
        {
            var go = ObjectDB.instance != null ? ObjectDB.instance.GetItemPrefab(item.Prefab) : null;
            if (go == null || go.GetComponent<ItemDrop>() is not { } drop) continue;
            var data = drop.m_itemData.Clone();                  // not tagged: this is the fighter's own kit, not a rental
            data.m_dropPrefab = go;
            data.m_quality = System.Math.Max(1, item.Quality);
            data.m_stack = System.Math.Max(1, item.Count);
            data.m_durability = data.GetMaxDurability();
            if (GetInventory().AddItem(data) && item.Equip) EquipItem(data, false);
        }
        Kit = kit.Label;
    }

    public string Kit = "";

    // ---- look ----------------------------------------------------------------------------------------------------
    /// <summary>Model, hair, beard and colours. Model and colours live in VisEquipment's ZDO keys; hair and beard also in ours.</summary>
    public void SetLook(int model, string hair, string beard, Vector3 skin, Vector3 hairColor)
    {
        var vis = GetComponent<VisEquipment>();
        var zdo = m_nview.GetZDO();
        m_hairItem = hair;
        m_beardItem = beard;
        zdo.Set(KHair, hair);
        zdo.Set(KBeard, beard);
        vis.SetModel(model);
        CallHashOrName(vis, "SetHairItem", hair);
        CallHashOrName(vis, "SetBeardItem", beard);
        vis.SetSkinColor(skin);
        vis.SetHairColor(hairColor);
    }

    /// <summary>The live game takes the item's hash, older builds (and the stub refs) the name: call whichever exists.</summary>
    private static void CallHashOrName(VisEquipment vis, string method, string item)
    {
        var m = AccessTools.Method(typeof(VisEquipment), method);
        if (m == null) return;
        var arg = m.GetParameters()[0].ParameterType == typeof(int) ? (object)(item.Length > 0 ? item.GetStableHashCode() : 0) : item;
        m.Invoke(vis, new[] { arg });
    }
}

/// <summary>Forwards the roll animation's "mortal again" event to our bodies (the game only forwards it to Player).</summary>
[HarmonyPatch(typeof(CharacterAnimEvent), "DodgeMortal")]
internal static class TrainerBody_DodgeMortal
{
    private static void Postfix(CharacterAnimEvent __instance) => __instance.GetComponentInParent<TrainerBody>()?.OnDodgeMortal();
}
