using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The Pig skill tree, the part that counts: the points and the levels live on the Pig itself (written by the server, read by everyone), so a new match
/// starts from zero by itself. A passive skill has up to 3 levels for 1 point each; a skill the Pig USES (teleport, traps, shield: PigActiveSkills) has one level for 3 points and stands first
/// in its column. A skill below another one needs ONE level of it (not all of them). In Creative Mode every skill is free. The screen is
/// SkillTreeUI; PigPerks (server) calls ServerSkillTick for every Pig. Every number is PROVISIONAL.
/// A skill's number is mastery * 8 + column * 4 + row, the same order as the table in SkillTreeUI.
/// </summary>
public partial class FirstPersonController
{
    public const int SkillHay = 0, SkillMove = 1, SkillTeleport = 4, SkillWood = 8, SkillRepair = 9, SkillSturdy = 10, SkillTrap = 12, SkillStone = 16, SkillThrow = 17, SkillShield = 20, SkillHp = 21, SkillRegen = 22;
    public const int SkillSlots = 24;
    public static bool SkillIsActive(int id) => id == SkillTeleport || id == SkillTrap || id == SkillShield;
    public static int SkillMaxLevel(int id) => SkillIsActive(id) ? 1 : 3;
    public int SkillCost(int id) => SkillIsActive(id) ? skillActiveCost : 1;

    [Header("Skill tree (PROVISIONAL numbers, all per level)")]
    [Tooltip("Points every Pig has when the match starts (none: the first ones come after the first night).")]
    [SerializeField] private int skillStartPoints = 0;
    [Tooltip("Points for every night the Pig is alive at the end of.")]
    [SerializeField] private int skillPointsPerNight = 3;
    [Tooltip("Points for a skill that is used (teleport, traps, shield).")]
    [SerializeField] private int skillActiveCost = 3;
    [SerializeField] private float skillGatherSpeed = 0.1f;
    [SerializeField] private float skillMoveSpeed = 0.03f;
    [Tooltip("How much of the building cost is taken off a repair (a repair costs half of it at first).")]
    [SerializeField] private float skillRepairDiscount = 0.1f;
    [SerializeField] private float skillWoodHp = 0.1f;
    [SerializeField] private float skillStunSeconds = 0.5f;
    [SerializeField] private int skillMaxHp = 10;
    [Tooltip("Hit points back every 10 seconds.")]
    [SerializeField] private float skillRegenPerTenSeconds = 1f;
    [Tooltip("After being hurt the Pig does not heal by itself for this long.")]
    [SerializeField] private float skillRegenPause = 10f;

    private readonly NetworkVariable<ulong> skillLevels = new NetworkVariable<ulong>(0UL);   // 2 bits for every skill
    private readonly NetworkVariable<int> skillPoints = new NetworkVariable<int>(0);

    public int SkillPoints => skillPoints.Value;
    public int SkillLevel(int id) => (int)((skillLevels.Value >> (id * 2)) & 3UL);
    /// <summary>Skills that do something already (the others are shown as SOON and cannot be bought).</summary>
    public static bool SkillWorks(int id) => SkillIsActive(id) || id == SkillHay || id == SkillMove || id == SkillWood || id == SkillRepair || id == SkillSturdy || id == SkillStone || id == SkillThrow || id == SkillHp || id == SkillRegen;
    public static int SkillNeeds(int id) => id % 4 == 0 || id == SkillHp ? -1 : id - 1;   // MORE HP stands under the shield but does not need it
    private Inventory skillInventory;
    /// <summary>Creative Mode: the points are not counted.</summary>
    public bool SkillsFree { get { if (skillInventory == null) skillInventory = GetComponent<Inventory>(); return skillInventory != null && skillInventory.Creative; } }
    public bool CanBuySkill(int id) => id >= 0 && id < SkillSlots && SkillWorks(id) && (SkillsFree || skillPoints.Value >= SkillCost(id)) && SkillLevel(id) < SkillMaxLevel(id) && (SkillNeeds(id) < 0 || SkillLevel(SkillNeeds(id)) > 0);

    // ---- what the levels give
    public float SkillGatherFactor(int id) => 1f + skillGatherSpeed * SkillLevel(id);
    public float SkillMoveFactor => 1f + skillMoveSpeed * SkillLevel(SkillMove);
    public float SkillRepairShare => Mathf.Max(0.05f, 0.5f - skillRepairDiscount * SkillLevel(SkillRepair));
    public int SkillWoodHpPercent => Mathf.RoundToInt(100f * skillWoodHp * SkillLevel(SkillSturdy));
    public float SkillStunBonus => skillStunSeconds * SkillLevel(SkillThrow);

    /// <summary>What one level gives, for the screen.</summary>
    public string SkillText(int id)
    {
        string P(float share) => Mathf.RoundToInt(share * 100f) + "%";
        switch (id)
        {
            case SkillHay: return "Gather hay " + P(skillGatherSpeed) + " faster per level.";
            case SkillWood: return "Gather wood " + P(skillGatherSpeed) + " faster per level.";
            case SkillStone: return "Gather stone " + P(skillGatherSpeed) + " faster per level.";
            case SkillMove: return "Walk, sprint and crouch " + P(skillMoveSpeed) + " faster per level.";
            case SkillRepair: return "A repair costs 50% of the building cost. Each level takes " + P(skillRepairDiscount) + " off.";
            case SkillSturdy: return "Wooden pieces you build from now on have " + P(skillWoodHp) + " more HP per level.";
            case SkillThrow: return "A fully charged stone stuns the Wolf " + skillStunSeconds.ToString("0.0") + " s longer per level.";
            case SkillHp: return "+" + skillMaxHp + " maximum health per level.";
            case SkillRegen: return "Heal " + skillRegenPerTenSeconds.ToString("0.#") + " HP every 10 s per level, unless you were hurt in the last " + Mathf.RoundToInt(skillRegenPause) + " s.";
            case SkillTeleport: return "Build hay piles on the plain (HAY tab, up to " + mostHayPiles + "). Get into a hay pile (E), press F, look at another of your piles within " + Mathf.RoundToInt(teleportRange) + " m and press F again to teleport. Being hurt in the meantime breaks it and stuns you.";
            case SkillTrap: return "Build traps on the plain (WOOD tab, up to " + mostTraps + "). The Wolf only notices one from very close. It hurts and holds the Wolf for a moment, then it breaks.";
            case SkillShield: return "Hold the right mouse button with an empty hand (press the key of the tool in your hand to put it away). Raise it right before a slash: no damage, and the Wolf is stunned. Held up it stops half of a slash. No help against the breath.";
            default: return "";
        }
    }

    public void BuySkill(int id) { if (IsSpawned && IsOwner && CanBuySkill(id)) BuySkillRpc(id); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void BuySkillRpc(int id)
    {
        if (character == null || !character.HasChosen || character.ChoseWolf || health == null || !health.IsAlive || !CanBuySkill(id)) return;
        if (!SkillsFree) skillPoints.Value -= SkillCost(id);
        skillLevels.Value += 1UL << (id * 2);   // never overflows into the next skill: CanBuySkill stops at 3
        if (id == SkillHp) health.ServerRaiseMax(skillMaxHp);
    }

    private int skillSeenPhase = -1, skillSeenHp; private float skillHurtAt = -999f, skillRegenCarry;   // server

    /// <summary>Server, every frame while the match runs: gives the points and the slow healing.</summary>
    public void ServerSkillTick(int phaseIndex)
    {
        if (!IsServer || !IsSpawned || character == null || !character.HasChosen || character.ChoseWolf || health == null) return;
        int nights = 0;
        if (skillSeenPhase < 0) { skillPoints.Value += skillStartPoints; skillSeenHp = health.Current; }
        else for (int p = skillSeenPhase + 1; p <= phaseIndex; p++) if (p % 2 == 0) nights++;   // an even phase is a day: a night has ended
        skillSeenPhase = phaseIndex;
        if (!health.IsAlive) return;
        if (nights > 0) skillPoints.Value += nights * skillPointsPerNight;

        if (health.Current < skillSeenHp) skillHurtAt = Time.time;
        int level = SkillLevel(SkillRegen);
        if (level > 0 && health.Current < health.Max && Time.time - skillHurtAt >= skillRegenPause)
        {
            skillRegenCarry += skillRegenPerTenSeconds * 0.1f * level * Time.deltaTime;
            if (skillRegenCarry >= 1f) { skillRegenCarry -= 1f; health.ServerHeal(1); }
        }
        else skillRegenCarry = 0f;
        skillSeenHp = health.Current;
    }
}
