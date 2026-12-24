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
    private struct PerkDef { public string name, text; public bool tonight; }
    private readonly PerkDef[] Perks =
    {
        new PerkDef { name = "SHARP CLAWS",    text = "+2.5% damage",                          tonight = false },
        new PerkDef { name = "SWIFT PAWS",     text = "+2.5% speed",                           tonight = false },
        new PerkDef { name = "SPRING LEGS",    text = "+10% jump",                             tonight = false },
        new PerkDef { name = "NIGHT FURY",     text = "+15% damage on the next night",         tonight = true },
        new PerkDef { name = "HUNTER'S DASH",  text = "+12% sprint speed on the next night",   tonight = true },
        new PerkDef { name = "ROOF LEAPER",    text = "+40% jump on the next night",           tonight = true },
    };
    [Header("Perks")]
    [Tooltip("Seconds the Wolf has to pick a card; after that one is picked for it.")]
    [SerializeField] private float offerTimeoutSeconds = 20f;
    private readonly NetworkVariable<float> permDamage = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> permSpeed = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> permJump = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> nightDamage = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> nightSprint = new NetworkVariable<float>(0f);
    private readonly NetworkVariable<float> nightJump = new NetworkVariable<float>(0f);
    private DayNightCycle Cycle { get { if (cycle == null) cycle = GetComponent<DayNightCycle>(); return cycle; } }
    private bool IsNight { get { var c = Cycle; return c != null && c.IsReady && c.Phase == CyclePhase.Night; } }
    /// <summary>Wolf damage multiplier (Pigs and buildings) from the picked perks: permanent ones always, "next night" ones only at night.</summary>
    public float PerkDamageMultiplier => 1f + permDamage.Value + (IsNight ? nightDamage.Value : 0f);
    public float PerkSpeedMultiplier => 1f + permSpeed.Value;
    /// <summary>Extra multiplier on the Wolf's sprint speed (night only).</summary>
    public float PerkSprintMultiplier => 1f + (IsNight ? nightSprint.Value : 0f);
    public float PerkJumpMultiplier => 1f + permJump.Value + (IsNight ? nightJump.Value : 0f);

    private int pendingOffers, offerA, offerB, offerC;
    private bool offerOpen;
    private float offerCloseAt;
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
        if (IsServer) stacks.Value = 0;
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
            if (lastPhaseIndex >= 0 && cycle.Phase == CyclePhase.Day) { stacks.Value = 0; nightDamage.Value = 0f; nightSprint.Value = 0f; nightJump.Value = 0f; }   // the "next night" perks end with that night
            lastPhaseIndex = cycle.PhaseIndex;
        }

        if (offerOpen && Time.time >= offerCloseAt) ServerPick(Random.Range(0, 3));   // no answer: a card is picked for the Wolf
        if (pendingOffers > 0 && !offerOpen) ServerTryOffer();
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
            float radius = Random.Range(zone.PlainRadiusAt(dirPoint) + 2f, zone.OuterHalfExtent - 3f);
            var p = new Vector3(c.x + Mathf.Cos(angle) * radius, 0f, c.y + Mathf.Sin(angle) * radius);
            if (!zone.Contains(p)) continue;
            bool ground = false;
            foreach (var hit in Physics.RaycastAll(new Vector3(p.x, 60f, p.z), Vector3.down, 120f, ~0, QueryTriggerInteraction.Ignore))
                if (hit.collider.gameObject.name == "Ground") { p.y = hit.point.y + 0.2f; ground = true; break; }
            if (!ground) continue;
            if (!FreeOfObstacles(p)) continue;
            var go = Instantiate(squirrelPrefab, p, Quaternion.Euler(0f, Random.Range(0f, 360f), 0f));
            go.GetComponent<NetworkObject>().Spawn();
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
        pendingOffers++;
        offerNotBefore = Time.time + offerAfterHitSeconds;   // the cards come a moment after the hit, once the squirrel has flashed and gone
    }

    private void ServerTryOffer()
    {
        if (offerOpen || pendingOffers <= 0 || Time.time < offerNotBefore) return;
        var pool = new System.Collections.Generic.List<int>();
        for (int i = 0; i < Perks.Length; i++) pool.Add(i);
        int Take() { int k = Random.Range(0, pool.Count); int v = pool[k]; pool.RemoveAt(k); return v; }
        offerA = Take(); offerB = Take(); offerC = Take();
        offerOpen = true; offerCloseAt = Time.time + offerTimeoutSeconds;
        OfferRpc(offerA, offerB, offerC);
    }

    private void ServerPick(int slot)
    {
        if (!offerOpen) return;
        int id = slot == 0 ? offerA : slot == 1 ? offerB : offerC;
        switch (id)
        {
            case 0: permDamage.Value += 0.025f; break;
            case 1: permSpeed.Value += 0.025f; break;
            case 2: permJump.Value += 0.10f; break;
            case 3: nightDamage.Value += 0.15f; break;
            case 4: nightSprint.Value += 0.12f; break;
            case 5: nightJump.Value += 0.40f; break;
        }
        offerOpen = false; pendingOffers = Mathf.Max(0, pendingOffers - 1);
        CloseOfferRpc();
        ServerTryOffer();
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
        if (slot < 0 || slot > 2 || !offerOpen) return;
        if (!NetworkManager.ConnectedClients.TryGetValue(rpcParams.Receive.SenderClientId, out var client) || client.PlayerObject == null) return;
        if (!client.PlayerObject.TryGetComponent(out WolfController w) || !w.IsActiveWolf) return;   // only the Wolf chooses
        ServerPick(slot);
    }

    private void DrawOffer()
    {
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -100;   // above everything else
        GUI.color = new Color(0f, 0f, 0f, 0.72f); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
        var title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(34f * scale), alignment = TextAnchor.MiddleCenter };
        title.normal.textColor = new Color(1f, 0.85f, 0.5f);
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
            GUI.color = def.tonight ? new Color(1f, 0.55f, 0.3f) : new Color(0.55f, 0.85f, 1f); GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 6f * scale), Texture2D.whiteTexture);
            GUI.color = Color.white;
            nameStyle.normal.textColor = Color.white; textStyle.normal.textColor = new Color(0.88f, 0.88f, 0.9f);
            tagStyle.normal.textColor = def.tonight ? new Color(1f, 0.6f, 0.35f) : new Color(0.6f, 0.88f, 1f);
            GUI.Label(new Rect(rect.x + 12f, rect.y + 40f * scale, rect.width - 24f, 90f * scale), def.name, nameStyle);
            GUI.Label(new Rect(rect.x + 20f, rect.y + 150f * scale, rect.width - 40f, 140f * scale), def.text, textStyle);
            GUI.Label(new Rect(rect.x, rect.y + h - 50f * scale, rect.width, 30f * scale), def.tonight ? "NEXT NIGHT ONLY" : "PERMANENT", tagStyle);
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
    }

    private void OnGUI()
    {
        if (LocalOfferOpen) { DrawOffer(); return; }
        if (!IsSpawned || stacks.Value <= 0 || NetworkManager == null || NetworkManager.LocalClient == null) return;
        var local = NetworkManager.LocalClient.PlayerObject;
        if (local == null || !local.TryGetComponent(out WolfController wolf) || !wolf.IsActiveWolf) return;   // only the Wolf's screen
        float scale = Mathf.Clamp(Screen.height / 1080f, 1f, 2f);
        GUI.depth = -25;
        var style = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(18f * scale), alignment = TextAnchor.MiddleCenter };
        string text = "SQUIRREL BUFF  +" + Mathf.RoundToInt(stacks.Value * buffPerSquirrel * 100f) + "% damage to buildings  (" + stacks.Value + "/" + maxStacks + ")";
        var rect = new Rect(0f, Screen.height - 150f * scale, Screen.width, 30f * scale);
        style.normal.textColor = Color.black; GUI.Label(new Rect(rect.x + 1.5f, rect.y + 1.5f, rect.width, rect.height), text, style);
        style.normal.textColor = new Color(1f, 0.8f, 0.4f); GUI.Label(rect, text, style);
    }
}
