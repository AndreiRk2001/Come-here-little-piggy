using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// The Pigs' augments, given by golden apples: after a Pig eats one, three random cards it does not have yet appear (after a short delay, like the
/// Wolf's squirrel cards), with a GIVE UP button that closes the window without choosing. The Pig is still while it chooses. The chosen augments
/// are permanent and stored on the Pig itself (FirstPersonController.HasPerk). Lives on the DayNightCycle scene object.
/// </summary>
public class PigPerks : NetworkBehaviour
{
    public static string[] Names => new[] { "BIGGER ROCK", "SMALLER", "FASTER GATHERING", "SLOW HUNGER", "QUICK REPAIR", "LIGHT FEET" };
    public static string[] Texts => new[]
    {
        "Your stone is bigger and easier to hit with, and it stuns 2 s longer.",   // the cooldown is NOT doubled (decided)
        "You are 25% smaller: your body and your hitbox.",
        "You gather everything 10% faster. It stacks with the pickaxe and the apple.",
        "Your hunger drains 15% slower.",
        "You can repair again after 3 s instead of 5 s.",
        "You walk 6% faster.",
    };
    /// <summary>True while a card window is open on this screen (the Pig stands still).</summary>
    public static bool OfferOpen => Shader.GetGlobalFloat("_PigOfferOpen") > 0.5f || SkillTreeUI.IsOpen;   // the skill tree freezes the Pig the same way

    [Tooltip("The cards appear this long after the apple is eaten.")]
    [SerializeField] private float offerDelaySeconds = 0.5f;
    [Tooltip("A click in the first moments after the cards appear is ignored.")]
    [SerializeField] private float clickGuardSeconds = 0.12f;

    private class Offer { public int a = -1, b = -1, c = -1; public bool open; public float notBefore; public int pending; }
    private readonly Dictionary<ulong, Offer> offers = new Dictionary<ulong, Offer>();   // server
    private readonly int[] shown = { -1, -1, -1 }; private bool localOpen; private float shownAt; private bool cursorFreed;   // this screen

    private DayNightCycle cycle;
    private void OnDisable() { Shader.SetGlobalFloat("_PigOfferOpen", 0f); }

    // ------------------------------------------------------------------ server

    /// <summary>Server only: this Pig ate a golden apple.</summary>
    public void ServerOffer(ulong clientId)
    {
        if (!IsServer) return;
        if (!offers.TryGetValue(clientId, out var o)) offers[clientId] = o = new Offer();
        o.pending++; if (!o.open) o.notBefore = Time.time + offerDelaySeconds;
    }

    private FirstPersonController PigOf(ulong clientId)
    {
        if (NetworkManager == null || !NetworkManager.ConnectedClients.TryGetValue(clientId, out var client) || client.PlayerObject == null) return null;
        return client.PlayerObject.TryGetComponent(out FirstPersonController pig) ? pig : null;
    }

    private void Update()
    {
        if (localOpen && !cursorFreed && Time.time - shownAt >= clickGuardSeconds) { cursorFreed = true; Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
        if (!IsServer || !IsSpawned) return;
        if (cycle == null) cycle = GetComponent<DayNightCycle>();
        if (cycle != null && cycle.IsReady)   // the skill tree: points and slow healing
            foreach (var client in NetworkManager.ConnectedClientsList)
                if (client.PlayerObject != null && client.PlayerObject.TryGetComponent(out FirstPersonController skilled)) skilled.ServerSkillTick(cycle.PhaseIndex);
        foreach (var kv in offers)
        {
            var o = kv.Value; if (o.open || o.pending <= 0 || Time.time < o.notBefore) continue;
            var pig = PigOf(kv.Key); if (pig == null) { o.pending = 0; continue; }
            var pool = new List<int>(); for (int i = 0; i < Names.Length; i++) if (!pig.HasPerk(i)) pool.Add(i);
            if (pool.Count == 0) { o.pending = 0; continue; }   // it has them all
            int Take() { if (pool.Count == 0) return -1; int k = Random.Range(0, pool.Count); int v = pool[k]; pool.RemoveAt(k); return v; }
            o.a = Take(); o.b = Take(); o.c = Take(); o.open = true;
            OfferRpc(o.a, o.b, o.c, RpcTarget.Single(kv.Key, RpcTargetUse.Temp));
        }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Everyone)]
    private void ChooseRpc(int slot, RpcParams rpcParams = default)
    {
        ulong sender = rpcParams.Receive.SenderClientId;
        if (!offers.TryGetValue(sender, out var o) || !o.open || slot < -1 || slot > 2) return;
        int id = slot == 0 ? o.a : slot == 1 ? o.b : slot == 2 ? o.c : -1;   // -1: given up
        var pig = PigOf(sender); if (pig != null && id >= 0) pig.ServerAddPerk(id);
        o.open = false; o.pending = Mathf.Max(0, o.pending - 1); o.notBefore = Time.time + offerDelaySeconds;
        CloseRpc(RpcTarget.Single(sender, RpcTargetUse.Temp));
    }

    // ------------------------------------------------------------------ this screen

    [Rpc(SendTo.SpecifiedInParams)]
    private void OfferRpc(int a, int b, int c, RpcParams rpcParams)
    {
        shown[0] = a; shown[1] = b; shown[2] = c; localOpen = true; shownAt = Time.time; cursorFreed = false;
        Shader.SetGlobalFloat("_PigOfferOpen", 1f);
    }

    [Rpc(SendTo.SpecifiedInParams)]
    private void CloseRpc(RpcParams rpcParams) { CloseLocal(); }

    private void CloseLocal()
    {
        if (!localOpen) return;
        localOpen = false; cursorFreed = false; Shader.SetGlobalFloat("_PigOfferOpen", 0f);
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
    }

    private void OnGUI()
    {
        if (!localOpen) return;
        float scale = UiScale.Value;
        GUI.depth = -100;
        GUI.color = new Color(0f, 0f, 0f, 0.72f); GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
        var title = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(34f * scale), alignment = TextAnchor.MiddleCenter };
        title.normal.textColor = new Color(1f, 0.85f, 0.3f); title.hover.textColor = title.normal.textColor;
        bool ready = Time.time - shownAt >= clickGuardSeconds;
        GUI.Label(new Rect(0, Screen.height * 0.14f, Screen.width, 50f * scale), ready ? "THE GOLDEN APPLE GIVES YOU A GIFT" : "...", title);
        float w = 300f * scale, h = 380f * scale, gap = 40f * scale;
        float x0 = (Screen.width - (3 * w + 2 * gap)) * 0.5f, y0 = (Screen.height - h) * 0.5f + 10f * scale;
        var nameStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(26f * scale), alignment = TextAnchor.MiddleCenter, wordWrap = true };
        var textStyle = new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(20f * scale), alignment = TextAnchor.UpperCenter, wordWrap = true };
        var tagStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(16f * scale), alignment = TextAnchor.MiddleCenter };
        foreach (var st in new[] { nameStyle, textStyle, tagStyle }) st.hover.textColor = st.normal.textColor;
        var keyboard = UnityEngine.InputSystem.Keyboard.current; var names = Names; var texts = Texts;
        for (int i = 0; i < 3; i++)
        {
            if (shown[i] < 0) continue;   // fewer than three left to give
            var rect = new Rect(x0 + i * (w + gap), y0, w, h);
            bool hover = ready && rect.Contains(Event.current.mousePosition);
            GUI.color = hover ? new Color(0.38f, 0.32f, 0.12f, 0.97f) : new Color(0.14f, 0.14f, 0.17f, 0.97f); GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.82f, 0.2f); GUI.DrawTexture(new Rect(rect.x, rect.y, rect.width, 6f * scale), Texture2D.whiteTexture); GUI.color = Color.white;
            nameStyle.normal.textColor = Color.white; nameStyle.hover.textColor = nameStyle.active.textColor = nameStyle.normal.textColor; textStyle.normal.textColor = new Color(0.88f, 0.88f, 0.9f); textStyle.hover.textColor = textStyle.active.textColor = textStyle.normal.textColor; tagStyle.normal.textColor = new Color(1f, 0.88f, 0.3f); tagStyle.hover.textColor = tagStyle.active.textColor = tagStyle.normal.textColor;
            nameStyle.hover.textColor = nameStyle.normal.textColor; textStyle.hover.textColor = textStyle.normal.textColor; tagStyle.hover.textColor = tagStyle.normal.textColor;
            GUI.Label(new Rect(rect.x + 12f, rect.y + 40f * scale, rect.width - 24f, 90f * scale), names[shown[i]], nameStyle);
            GUI.Label(new Rect(rect.x + 20f, rect.y + 150f * scale, rect.width - 40f, 170f * scale), texts[shown[i]], textStyle);
            GUI.Label(new Rect(rect.x, rect.y + h - 50f * scale, rect.width, 30f * scale), "PERMANENT", tagStyle);
            GUI.Label(new Rect(rect.x + 10f, rect.y + 8f * scale, 40f * scale, 30f * scale), (i + 1).ToString(), tagStyle);
            bool pressed = ready && keyboard != null && (i == 0 ? keyboard.digit1Key : i == 1 ? keyboard.digit2Key : keyboard.digit3Key).wasPressedThisFrame;
            if ((hover && Event.current.type == EventType.MouseDown && Event.current.button == 0) || pressed) { CloseLocal(); ChooseRpc(i); Event.current.Use(); return; }
        }
        var giveUp = new Rect((Screen.width - 240f * scale) * 0.5f, y0 + h + 26f * scale, 240f * scale, 50f * scale);
        bool overGiveUp = ready && giveUp.Contains(Event.current.mousePosition);
        GUI.color = overGiveUp ? new Color(0.45f, 0.2f, 0.2f, 0.97f) : new Color(0.25f, 0.14f, 0.14f, 0.97f); GUI.DrawTexture(giveUp, Texture2D.whiteTexture); GUI.color = Color.white;
        var giveStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(22f * scale), alignment = TextAnchor.MiddleCenter };
        giveStyle.normal.textColor = giveStyle.hover.textColor = Color.white;
        GUI.Label(giveUp, "GIVE UP", giveStyle);
        if (overGiveUp && Event.current.type == EventType.MouseDown && Event.current.button == 0) { CloseLocal(); ChooseRpc(-1); Event.current.Use(); }
    }
}
