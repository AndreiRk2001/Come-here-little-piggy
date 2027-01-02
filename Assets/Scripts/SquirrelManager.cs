using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Keeps a few squirrels in the forest and gives the Wolf its buff when it eats one: each squirrel adds
/// buffPerSquirrel (5%) to the Wolf's damage against BUILDINGS, up to maxStacks (3). The buff lasts until the end of the
/// night it was earned in (it is cleared when the next day begins). Lives on the DayNightCycle scene object (an
/// in-scene NetworkObject), so no new scene NetworkObject is needed. Squirrels do not feed the Wolf.
/// </summary>
public class SquirrelManager : NetworkBehaviour
{
    [SerializeField] private GameObject squirrelPrefab;
    [SerializeField] private int squirrelCount = 6;
    [SerializeField] private float respawnSeconds = 15f;
    [Tooltip("Extra damage to buildings per squirrel eaten (0.05 = +5%).")]
    [SerializeField] private float buffPerSquirrel = 0.05f;
    [SerializeField] private int maxStacks = 3;
    [Tooltip("Squirrels vanish this many seconds before the day ends and come back with the next day.")]
    [SerializeField] private float vanishBeforeNightSeconds = 10f;

    private readonly NetworkVariable<int> stacks = new NetworkVariable<int>(0);
    private readonly System.Collections.Generic.List<Squirrel> alive = new System.Collections.Generic.List<Squirrel>();
    private float nextSpawn;
    private int lastPhaseIndex = -1;
    private DayNightCycle cycle;
    private ForestZone zone;

    // ---- Wolf perks (picked when a squirrel is caught): 3 random cards, the Wolf stands still while it chooses.
    private struct PerkDef { public string name, text; public bool tonight, rare; }
    private readonly PerkDef[] Perks =
    {
        new PerkDef { name = "SHARP CLAWS",    text = "+2.5% damage",                          tonight = false },
        new PerkDef { name = "SWIFT PAWS",     text = "+2.5% speed",                           tonight = false },
        new PerkDef { name = "SPRING LEGS",    text = "+10% jump",                             tonight = false },
        new PerkDef { name = "NIGHT FURY",     text = "+15% damage on the next night",         tonight = true },
        new PerkDef { name = "HUNTER'S DASH",  text = "+12% sprint speed on the next night",   tonight = true },
        new PerkDef { name = "ROOF LEAPER",    text = "+40% jump on the next night",           tonight = true },
        new PerkDef { name = "DOUBLE JUMP",    text = "A second jump in the air",              tonight = false, rare = true },   // rare: index 6, never in the normal pool
    };
    [Header("Perks")]
    private readonly NetworkVariable<float> permDamage = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> permSpeed = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> permJump = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> nightDamage = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> nightSprint = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> nightJump = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<bool> doubleJump = new NetworkVariable<bool>(false);
    /// <summary>The rare perk: the Wolf can jump a second time in the air.</summary>
    public bool HasDoubleJump => doubleJump.Value;
    [Tooltip("Chance (0..1) that one of the three cards is the rare DOUBLE JUMP, until the Wolf has it.")]
    [SerializeField, Range(0f, 1f)] private float rarePerkChance = 0.15f;
    private DayNightCycle Cycle { get { if (cycle == null) cycle = GetComponent<DayNightCycle>(); return cycle; } }
    private bool IsNight { get { var c = Cycle; return c != null && c.IsReady && c.Phase == CyclePhase.Night; } }
    /// <summary>Wolf damage multiplier (Pigs and buildings) from the picked perks: permanent ones always, "next night" ones only at night.</summary>
    public float PerkDamageMultiplier => 1f + permDamage.Value + (IsNight ? nightDamage.Value : 0f);
    public float PerkSpeedMultiplier => 1f + permSpeed.Value;
    /// <summary>Extra multiplier on the Wolf's sprint speed (night only).</summary>
    public float PerkSprintMultiplier => 1f + (IsNight ? nightSprint.Value : 0f);
    public float PerkJumpMultiplier => 1f + permJump.Value + (IsNight ? nightJump.Value : 0f);

    [Header("Per day")]
    [Tooltip("The Wolf may CHOOSE this many perk cards per day (GIVE UP uses nothing); after that squirrels only heal it.")]
    [SerializeField] private int maxPerkOffersPerDay = 3;
    [Tooltip("Hit points the Wolf gets back for every squirrel it eats.")]
    [SerializeField] private int healPerSquirrel = 5;
    private readonly NetworkVariable<int> perkOffersToday = new NetworkVariable<int>(0);   // cards CHOSEN today; on every screen: the buffs panel of a Wolf that is not the host shows it too
    /// <summary>Perk cards chosen today (for the buffs panel).</summary>
    public int PerksChosenToday => perkOffersToday.Value;
    public int PerkOffersPerDay => maxPerkOffersPerDay;
    public int HealPerSquirrel => healPerSquirrel;
    public float PermDamage => permDamage.Value;
    public float PermSpeed => permSpeed.Value;
    public float PermJump => permJump.Value;
    public float NightDamage => nightDamage.Value;
    public float NightSprint => nightSprint.Value;
    public float NightJump => nightJump.Value;
    private int pendingOffers, pendingDevOffers, offerA, offerB, offerC;
    private bool offerOpen, offerIsDev;
    private readonly int[] shown = new int[3];
    [Tooltip("The cards appear this long after the slash hit the squirrel (it flashes white and disappears first).")]
    [SerializeField] private float offerAfterHitSeconds = 0.5f;
    [Tooltip("A click that is made in the first moments after the cards appear is ignored (a slash made just before).")]
    [SerializeField] private float offerClickGuardSeconds = 0.12f;
    private float offerNotBefore;
    private float offerShownAt;
    private bool offerCursorFree;
    /// <summary>On this screen: the card pop-up is open (the Wolf cannot move or attack).</summary>
    public bool LocalOfferOpen { get; private set; }

    public int Stacks => stacks.Value;
    /// <summary>Wolf damage multiplier against buildings (1 = no buff).</summary>
    public float BuildingDamageMultiplier => 1f + stacks.Value * buffPerSquirrel;

    public override void OnNetworkSpawn()
    {
        if (IsServer) { stacks.Value = 0; perkOffersToday.Value = 0; }
        nextSpawn = Time.time + 2f;
    }

    private void Update()
    {
        if (LocalOfferOpen && !offerCursorFree && Time.time - offerShownAt >= offerClickGuardSeconds)
        {
            offerCursorFree = true;
            Cursor.lockState = CursorLockMode.None; Cursor.visible = true;
        }
        if (!IsSpawned || !IsServer) return;
        if (cycle == null) cycle = GetComponent<DayNightCycle>();
        if (zone == null) zone = FindAnyObjectByType<ForestZone>();

        // the buff ends when a night ends: i.e. as soon as a new day begins
        if (cycle != null && cycle.IsReady && cycle.PhaseIndex != lastPhaseIndex)
        {
            if (lastPhaseIndex >= 0 && cycle.Phase == CyclePhase.Day) { stacks.Value = 0; nightDamage.Value = 0f; nightSprint.Value = 0f; nightJump.Value = 0f; perkOffersToday.Value = 0; }   // the "next night" perks end with that night
            lastPhaseIndex = cycle.PhaseIndex;
        }

        if (pendingOffers + pendingDevOffers > 0 && !offerOpen) ServerTryOffer();
        alive.RemoveAll(s => s == null || !s.IsSpawned);
        bool squirrelTime = cycle == null || !cycle.IsReady || (cycle.Phase == CyclePhase.Day && cycle.Remaining > vanishBeforeNightSeconds);
        if (!squirrelTime)
        {
            foreach (var s in alive) if (s != null && s.IsSpawned) s.NetworkObject.Despawn(true);
            alive.Clear();
            return;
        }
        if (squirrelPrefab != null && zone != null && alive.Count < squirrelCount && Time.time >= nextSpawn)
        {
            nextSpawn = Time.time + (alive.Count == 0 ? 1f : respawnSeconds / Mathf.Max(1, squirrelCount));
            SpawnOne();
        }
    }

    private void SpawnOne()
    {
        for (int tries = 0; tries < 12; tries++)
        {
            var c = zone.Center;
            float angle = Random.Range(0f, Mathf.PI * 2f);
            var dirPoint = new Vector3(c.x + Mathf.Cos(angle), 0f, c.y + Mathf.Sin(angle));
            float radius = Random.Range(zone.PlainRadiusAt(dirPoint) + zone.WolfInset + 1f, zone.OuterHalfExtent - 3f);   // never in the fog band, always where the Wolf can reach
            var p = new Vector3(c.x + Mathf.Cos(angle) * radius, 0f, c.y + Mathf.Sin(angle) * radius);
            if (!zone.Contains(p, 0f, zone.WolfInset + 0.6f)) continue;
            bool ground = false;
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 60f, p.z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.gameObject.name == "Ground") { p.y = hit.point.y + 0.2f; ground = true; break; }
            if (!ground) continue;
            if (!FreeOfObstacles(p)) continue;
            var go = Instantiate(squirrelPrefab, p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.GetComponent<NetworkObject>().Spawn(true);
            alive.Add(go.GetComponent<Squirrel>());
            return;
        }
    }

    private static bool FreeOfObstacles(Vector3 p)
    {
        foreach (var col in Physics.OverlapSphere(p + Vector3.up * 0.45f, 0.35f, ~0, QueryTriggerInteraction.Ignore))
            if (col.gameObject.name != "Ground") return false;
        return true;
    }

    /// <summary>Server only: the Wolf caught this squirrel.</summary>
    public void ServerEaten(Squirrel squirrel)
    {
        if (!IsServer) return;
        if (squirrel != null && squirrel.Caught) return;   // already caught by this slash
        if (squirrel != null && squirrel.IsSpawned) squirrel.ServerCatch(0.35f);   // it flashes white on every screen, then goes
        stacks.Value = Mathf.Min(maxStacks, stacks.Value + 1);
        HealWolf(healPerSquirrel);   // every squirrel heals the Wolf a little
        if (perkOffersToday.Value + pendingOffers < maxPerkOffersPerDay)   // as long as the Wolf has not chosen its cards of the day
        {
            pendingOffers++;
            offerNotBefore = Time.time + offerAfterHitSeconds;   // the cards come a moment after the hit, once the squirrel has flashed and gone
        }
    }

    /// <summary>Server only, the dev button PERK CARDS: an extra offer that does not use up one of the day.</summary>
    public void ServerDevOffer() { if (IsServer) pendingDevOffers++; }

    private void HealWolf(int amount)
    {
        foreach (var client in NetworkManager.ConnectedClientsList)
        {
            var p = client.PlayerObject;
            if (p != null && p.TryGetComponent(out WolfController w) && w.IsActiveWolf && p.TryGetComponent(out Health h)) h.ServerHeal(amount);
        }
    }

    private void ServerTryOffer()
    {
        if (offerOpen || pendingOffers + pendingDevOffers <= 0 || Time.time < offerNotBefore) return;
        offerIsDev = pendingOffers <= 0;
        var pool = new System.Collections.Generic.List<int>();
        for (int i = 0; i < Perks.Length; i++) if (!Perks[i].rare) pool.Add(i);   // the rare card is not in the normal pool
        int Take() { int k = Random.Range(0, pool.Count); int v = pool[k]; pool.RemoveAt(k); return v; }
        offerA = Take(); offerB = Take(); offerC = Take();
        if (!doubleJump.Value && Random.value < rarePerkChance) { int slot = Random.Range(0, 3); if (slot == 0) offerA = 6; else if (slot == 1) offerB = 6; else offerC = 6; }   // now and then one card is the rare one
        offerOpen = true;
        OfferRpc(offerA, offerB, offerC);
    }

    private void ServerPick(int slot)
    {
        if (!offerOpen) return;
        int id = slot < 0 ? -1 : slot == 0 ? offerA : slot == 1 ? offerB : offerC;   // -1: given up, nothing is picked
        switch (id)
        {
            case 0: permDamage.Value += 0.025f; break;
            case 1: permSpeed.Value += 0.025f; break;
            case 2: permJump.Value += 0.10f; break;
            case 3: nightDamage.Value += 0.15f; break;
            case 4: nightSprint.Value += 0.12f; break;
            case 5: nightJump.Value += 0.40f; break;
            case 6: doubleJump.Value = true; break;
        }
        offerOpen = false;
        if (offerIsDev) pendingDevOffers = Mathf.Max(0, pendingDevOffers - 1);
        else { pendingOffers = Mathf.Max(0, pendingOffers - 1); if (id >= 0) perkOffersToday.Value++; }   // only a chosen card counts, giving up leaves the number as it was
        offerNotBefore = Time.time + offerAfterHitSeconds;   // two squirrels at once: the next cards come after a pause, so a double click on GIVE UP does not throw them away too
        CloseOfferRpc();
    }

    private bool IsLocalWolf()
    {
        if (NetworkManager == null || NetworkManager.LocalClient == null) return false;
        var local = NetworkManager.LocalClient.PlayerObject;
        return local != null && local.TryGetComponent(out WolfController w) && w.IsActiveWolf;
    }

    [Rpc(SendTo.Everyone)]
    private void OfferRpc(int a, int b, int c)
    {
        if (!IsLocalWolf()) return;
        shown[0] = a; shown[1] = b; shown[2] = c; LocalOfferOpen = true;
        offerShownAt = Time.time; offerCursorFree = false;   // the cursor is freed only after the short delay (see Update)
    }

    [Rpc(SendTo.Everyone)]
    private void CloseOfferRpc()
    {
        if (!LocalOfferOpen) return;
        LocalOfferOpen = false; offerCursorFree = false;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ChooseRpc(int slot, RpcParams rpcParams = default)
    {
        if (slot < -1 || slot > 2 || !offerOpen) return;
        if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null) return;
        if (!client.PlayerObject.TryGetComponent(out WolfController w) || !w.IsActiveWolf) return;   // only the Wolf chooses
        ServerPick(slot);
    }

    private void DrawOffer()
    {
        float scale = UiScale.Value;
        GUI.depth = -100;   // above everything else
        GUI.color = new Color(0f, 0f, 0f, 0.72f); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
        var title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(34f * scale), alignment = TextAnchor.MiddleCenter };
        title.normal.textColor = new Color(1f, 0.85f, 0.5f); title.hover.textColor = title.normal.textColor;
        bool inputReady = Time.time - offerShownAt >= offerClickGuardSeconds;
        GUI.Label(new Rect(0, Screen.height * 0.14f, Screen.width, 50f * scale), inputReady ? "CHOOSE A PERK" : "...", title);
        float w = 300f * scale, h = 380f * scale, gap = 40f * scale;
        float x0 = (Screen.width - (3 * w + 2 * gap)) * 0.5f, y0 = (Screen.height - h) * 0.5f + 10f * scale;
        var nameStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(26f * scale), alignment = TextAnchor.MiddleCenter, wordWrap = true };
        var textStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(21f * scale), alignment = TextAnchor.UpperCenter, wordWrap = true };
        var tagStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(16f * scale), alignment = TextAnchor.MiddleCenter };
        var keyboard = UnityEngine.InputSystem.Keyboard.current;
        for (int i = 0; i < 3; i++)
        {
            var def = Perks[shown[i]];
            var rect = new Rect(x0 + i * (w + gap), y0, w, h);
            bool hover = inputReady && rect.Contains(Event.current.mousePosition);
            GUI.color = hover ? new Color(0.35f, 0.3f, 0.18f, 0.97f) : new Color(0.14f, 0.14f, 0.17f, 0.97f); GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = def.rare ? new Color(1f, 0.85f, 0.2f) : def.tonight ? new Color(1f, 0.55f, 0.3f) : new Color(0.55f, 0.85f, 1f); GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 6f * scale), Texture2D.whiteTexture);
            GUI.color = Color.white;
            nameStyle.normal.textColor = Color.white; nameStyle.hover.textColor = nameStyle.normal.textColor; textStyle.normal.textColor = new Color(0.88f, 0.88f, 0.9f); textStyle.hover.textColor = textStyle.normal.textColor;
            tagStyle.normal.textColor = def.rare ? new Color(1f, 0.88f, 0.3f) : def.tonight ? new Color(1f, 0.6f, 0.35f) : new Color(0.6f, 0.88f, 1f); tagStyle.hover.textColor = tagStyle.normal.textColor;
            GUI.Label(new Rect(rect.x + 12f, rect.y + 40f * scale, rect.width - 24f, 90f * scale), def.name, nameStyle);
            GUI.Label(new Rect(rect.x + 20f, rect.y + 150f * scale, rect.width - 40f, 140f * scale), def.text, textStyle);
            GUI.Label(new Rect(rect.x, rect.y + h - 50f * scale, rect.width, 30f * scale), def.rare ? "RARE  -  PERMANENT" : def.tonight ? "NEXT NIGHT ONLY" : "PERMANENT", tagStyle);
            GUI.Label(new Rect(rect.x + 10f, rect.y + 8f * scale, 40f * scale, 30f * scale), (i + 1).ToString(), tagStyle);
            bool pressed = inputReady && keyboard != null && (i == 0 ? keyboard.digit1Key : i == 1 ? keyboard.digit2Key : keyboard.digit3Key).wasPressedThisFrame;
            if ((hover && Event.current.type == EventType.MouseDown && Event.current.button == 0) || pressed)
            {
                LocalOfferOpen = false; offerCursorFree = false; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
                ChooseRpc(i);
                Event.current.Use();
                return;
            }
        }

        // GIVE UP: close the window without choosing anything (it does not count: the next squirrel offers cards again)
        var giveUp = new Rect((Screen.width - 240f * scale) * 0.5f, y0 + h + 26f * scale, 240f * scale, 50f * scale);
        bool overGiveUp = inputReady && giveUp.Contains(Event.current.mousePosition);
        GUI.color = overGiveUp ? new Color(0.45f, 0.2f, 0.2f, 0.97f) : new Color(0.25f, 0.14f, 0.14f, 0.97f); GUI.DrawTexture(giveUp, Texture2D.whiteTexture); GUI.color = Color.white;
        var giveStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(22f * scale), alignment = TextAnchor.MiddleCenter };
        giveStyle.normal.textColor = Color.white; giveStyle.hover.textColor = Color.white;
        GUI.Label(giveUp, "GIVE UP", giveStyle);
        if (overGiveUp && Event.current.type == EventType.MouseDown && Event.current.button == 0)
        {
            LocalOfferOpen = false; offerCursorFree = false; Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
            ChooseRpc(-1);
            Event.current.Use();
        }
    }

    private void OnGUI()
    {
        if (LocalOfferOpen) DrawOffer();   // the squirrel buff itself is listed in the buffs panel (V)
    }
}
