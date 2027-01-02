using System;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// A player's personal inventory (Wood and Stone only). The server is the only writer; only the owning client
/// receives the values, so nobody sees (or can change) anybody else's inventory. Also draws the top-right text.
/// </summary>
public class Inventory : NetworkBehaviour
{
    private readonly NetworkVariable<int> wood = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);
    private readonly NetworkVariable<int> stone = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

    private readonly NetworkVariable<int> hay = new NetworkVariable<int>(
        0, NetworkVariableReadPermission.Owner, NetworkVariableWritePermission.Server);

    [Header("Creative mode (testing feature)")]
    [Tooltip("Master switch. The SERVER checks it too: untick to disable Creative Mode entirely (e.g. for a release build).")]
    [SerializeField] private bool allowCreativeMode = true;
    [SerializeField] private Key creativeKey = Key.L;   // was K; K is now "hold to destroy a piece you just built"

    // Per player. Server writes (only through SetCreativeRpc, which checks allowCreativeMode), everyone reads.
    private readonly NetworkVariable<bool> creative = new NetworkVariable<bool>(false);

    // DEV MODE (the developer's own test tools, key = or +): a hidden switch, NOT in the controls list. Same rules as Creative: the owner asks, the server stores it.
    private readonly NetworkVariable<bool> dev = new NetworkVariable<bool>(false);
    public bool Dev => dev.Value;
    private bool wasDevKey;

    /// <summary>The REAL amounts. They are never touched by Creative Mode.</summary>
    public int Wood => wood.Value;
    public int Stone => stone.Value;
    public int Hay => hay.Value;
    public bool Creative => creative.Value;
    public Key CreativeKey => creativeKey;
    public event Action Changed;
    private bool wasCreativeKey;

    private PlayerCharacter character;
    private GUIStyle style;
    private string woodText = "Wood: 0", stoneText = "Stone: 0", hayText = "Hay: 0"; // rebuilt only when a value changes (no per-frame garbage)

    private void Awake() => character = GetComponent<PlayerCharacter>();

    public override void OnNetworkSpawn()
    {
        wood.OnValueChanged += OnValueChanged;
        stone.OnValueChanged += OnValueChanged;
        hay.OnValueChanged += OnValueChanged;
        creative.OnValueChanged += OnCreativeChanged;
        Refresh();
    }

    public override void OnNetworkDespawn()
    {
        wood.OnValueChanged -= OnValueChanged;
        stone.OnValueChanged -= OnValueChanged;
        hay.OnValueChanged -= OnValueChanged;
        creative.OnValueChanged -= OnCreativeChanged;
    }

    private void OnValueChanged(int previous, int now) => Refresh();
    private void OnCreativeChanged(bool previous, bool now) => Refresh();

    private void Refresh()
    {
        // In Creative Mode the UI shows infinity; the real numbers underneath stay as they were.
        woodText = creative.Value ? "Wood: ∞" : "Wood: " + wood.Value;
        stoneText = creative.Value ? "Stone: ∞" : "Stone: " + stone.Value;
        hayText = creative.Value ? "Hay: ∞" : "Hay: " + hay.Value;
        Changed?.Invoke();
    }

    private void Update()
    {
        if (!IsSpawned || !IsOwner || !allowCreativeMode) return;
        if (character != null && !character.HasChosen) return;

        var keyboard = Keyboard.current;
        bool held = keyboard != null && keyboard[creativeKey].isPressed;
        bool pressed = held && !wasCreativeKey;   // one toggle per physical key press, never while held
        wasCreativeKey = held;
        if (pressed) SetCreativeRpc(!creative.Value);

        bool devHeld = keyboard != null && (keyboard[Key.Equals].isPressed || keyboard[Key.NumpadPlus].isPressed);
        bool devPressed = devHeld && !wasDevKey;
        wasDevKey = devHeld;
        if (devPressed) SetDevRpc(!dev.Value);
    }

    /// <summary>The server decides: only the owner may ask, and only if Creative Mode is allowed at all.</summary>
    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SetCreativeRpc(bool on)
    {
        if (!allowCreativeMode) return;
        creative.Value = on;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SetDevRpc(bool on)
    {
        if (!allowCreativeMode) return;
        dev.Value = on;
    }

    /// <summary>Server only.</summary>
    public void ServerAdd(int woodAmount, int stoneAmount, int hayAmount = 0)
    {
        if (!IsServer) return;
        if (woodAmount > 0) wood.Value += woodAmount;
        if (stoneAmount > 0) stone.Value += stoneAmount;
        if (hayAmount > 0) hay.Value += hayAmount;
    }

    /// <summary>Server only. Empties the real inventory (used when a dead player is revived: a fresh start).</summary>
    public void ServerResetAll()
    {
        if (!IsServer) return;
        wood.Value = 0;
        stone.Value = 0;
        hay.Value = 0;
    }

    public bool CanAfford(int woodCost, int stoneCost, int hayCost) =>
        creative.Value || (wood.Value >= woodCost && stone.Value >= stoneCost && hay.Value >= hayCost);

    /// <summary>Server only. Takes the whole cost or nothing (never a partial payment). Free in Creative Mode.</summary>
    public bool ServerTrySpend(int woodCost, int stoneCost, int hayCost)
    {
        if (!IsServer || !CanAfford(woodCost, stoneCost, hayCost)) return false;
        if (creative.Value) return true;   // the server's own flag: nothing is taken, the real inventory is untouched
        wood.Value -= woodCost;
        stone.Value -= stoneCost;
        hay.Value -= hayCost;
        return true;
    }

    /// <summary>Server only. Gives back a cost taken by ServerTrySpend (used if a placement fails after paying).</summary>
    public void ServerRefund(int woodCost, int stoneCost, int hayCost)
    {
        if (creative.Value) return;   // nothing was taken in Creative Mode, so nothing is given back
        ServerAdd(woodCost, stoneCost, hayCost);
    }

    private void OnGUI()
    {
        if (LobbyHud.Waiting) return;
        if (!IsSpawned || !IsOwner) return;
        if (character != null && !character.HasChosen) return;

        float scale = UiScale.Value;
        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, fontStyle = FontStyle.Bold };
        style.fontSize = Mathf.RoundToInt(22f * scale);

        // The Wolf does not gather or build, so it has no Wood / Stone / Hay to show.
        bool isWolf = TryGetComponent(out WolfController wolfController) && wolfController.IsActiveWolf;
        if (!isWolf)
        {
            float w = 260f * scale, h = 30f * scale, m = 20f * scale;
            var r = new Rect(Screen.width - w - m, m, w, h);
            DrawShadowed(r, woodText);
            r.y += h;
            DrawShadowed(r, stoneText);
            r.y += h;
            DrawShadowed(r, hayText);
        }

        if (creative.Value)
        {
            var banner = new GUIStyle(style) { alignment = TextAnchor.UpperCenter, fontSize = Mathf.RoundToInt(26f * scale) };
            banner.normal.textColor = new Color(0f, 0f, 0f, 0.8f); banner.hover.textColor = banner.normal.textColor;
            var br = new Rect(0f, 16f * scale, Screen.width, 36f * scale);
            GUI.Label(new Rect(br.x + 1.5f, br.y + 1.5f, br.width, br.height), "CREATIVE MODE  (" + creativeKey + " to turn off)", banner);
            banner.normal.textColor = new Color(1f, 0.85f, 0.2f); banner.hover.textColor = banner.normal.textColor;
            GUI.Label(br, "CREATIVE MODE  (" + creativeKey + " to turn off)", banner);
        }
    }

    private void DrawShadowed(Rect r, string text)
    {
        style.normal.textColor = new Color(0f, 0f, 0f, 0.8f); style.hover.textColor = style.normal.textColor;
        GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
        style.normal.textColor = Color.white; style.hover.textColor = style.normal.textColor;
        GUI.Label(r, text, style);
    }
}
