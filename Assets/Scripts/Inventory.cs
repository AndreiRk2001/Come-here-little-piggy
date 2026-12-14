using System;
using Unity.Netcode;
using UnityEngine;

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

    public int Wood => wood.Value;
    public int Stone => stone.Value;
    public int Hay => hay.Value;
    public event Action Changed;

    private PlayerCharacter character;
    private GUIStyle style;
    private string woodText = "Wood: 0", stoneText = "Stone: 0", hayText = "Hay: 0"; // rebuilt only when a value changes (no per-frame garbage)

    private void Awake() => character = GetComponent<PlayerCharacter>();

    public override void OnNetworkSpawn()
    {
        wood.OnValueChanged += OnValueChanged;
        stone.OnValueChanged += OnValueChanged;
        hay.OnValueChanged += OnValueChanged;
        Refresh();
    }

    public override void OnNetworkDespawn()
    {
        wood.OnValueChanged -= OnValueChanged;
        stone.OnValueChanged -= OnValueChanged;
        hay.OnValueChanged -= OnValueChanged;
    }

    private void OnValueChanged(int previous, int now) => Refresh();

    private void Refresh()
    {
        woodText = "Wood: " + wood.Value;
        stoneText = "Stone: " + stone.Value;
        hayText = "Hay: " + hay.Value;
        Changed?.Invoke();
    }

    /// <summary>Server only.</summary>
    public void ServerAdd(int woodAmount, int stoneAmount, int hayAmount = 0)
    {
        if (!IsServer) return;
        if (woodAmount > 0) wood.Value += woodAmount;
        if (stoneAmount > 0) stone.Value += stoneAmount;
        if (hayAmount > 0) hay.Value += hayAmount;
    }

    private void OnGUI()
    {
        if (!IsSpawned || !IsOwner) return;
        if (character != null && !character.HasChosen) return;

        float scale = Mathf.Clamp(Screen.height / 1080f, 0.6f, 2f);
        if (style == null) style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperRight, fontStyle = FontStyle.Bold };
        style.fontSize = Mathf.RoundToInt(22f * scale);

        float w = 260f * scale, h = 30f * scale, m = 20f * scale;
        var r = new Rect(Screen.width - w - m, m, w, h);
        DrawShadowed(r, woodText);
        r.y += h;
        DrawShadowed(r, stoneText);
        r.y += h;
        DrawShadowed(r, hayText);
    }

    private void DrawShadowed(Rect r, string text)
    {
        style.normal.textColor = new Color(0f, 0f, 0f, 0.8f);
        GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, style);
        style.normal.textColor = Color.white;
        GUI.Label(r, text, style);
    }
}
