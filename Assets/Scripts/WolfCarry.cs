using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// The Wolf and a Pig that lies on the ground (PigDown): hold E to take it on the back, E to put it down, and in the den hold E to eat it. That is the only way the Wolf feeds.
/// While it carries a Pig it is slower, does not sprint, and can neither slash nor blow. A hard stone or boiling water makes it let go (ServerHitHard). The server checks every step.
/// </summary>
public partial class WolfController
{
    [Header("Carrying a Pig (all numbers PROVISIONAL)")]
    [SerializeField] private float takeSeconds = 1.5f;
    [SerializeField] private float eatSeconds = 5f;
    [SerializeField] private float carryReach = 2.6f;
    [Tooltip("Walking speed with a Pig on the back, as a share of the normal one (and no sprint).")]
    [SerializeField] private float carrySpeedFactor = 0.8f;

    private readonly NetworkVariable<ulong> carrying = new NetworkVariable<ulong>(0UL);
    public bool IsCarrying => IsSpawned && carrying.Value != 0UL;

    private static FirstPersonController PigOf(NetworkManager nm, ulong id) => id != 0UL && nm != null && nm.SpawnManager.SpawnedObjects.TryGetValue(id, out var o) && o.TryGetComponent(out FirstPersonController p) ? p : null;

    // ------------------------------------------------------------------ owner

    private FirstPersonController lookDown; private ulong holdPig; private float holdStart, nextPreyScan; private bool holdEat, holdRelease, wasHoldE;
    private FirstPersonController[] prey = new FirstPersonController[0];

    private void UpdateCarry()
    {
        var kb = Keyboard.current; bool e = kb != null && kb.eKey.isPressed && Cursor.lockState == CursorLockMode.Locked, pressed = e && !wasHoldE; wasHoldE = e; if (!e) holdRelease = false;
        lookDown = null;
        bool free = !IsStunned && !IsSuper && !(Squirrels != null && Squirrels.LocalOfferOpen) && !(attack != null && (attack.IsBlowing || attack.IsChargingBlow));
        if (IsCarrying) { holdPig = 0UL; if (pressed && free && !holdRelease) { holdRelease = true; PutDownRpc(); } return; }
        if (free)
        {
            if (Time.time >= nextPreyScan) { nextPreyScan = Time.time + 0.3f; prey = FindObjectsByType<FirstPersonController>(); }
            float best = carryReach;
            foreach (var p in prey)
            {
                if (p == null || !p.IsDown || p.IsCarried) continue;
                var to = p.transform.position - transform.position; if (Mathf.Abs(to.y) > 2.5f) continue; to.y = 0f; float d = to.magnitude;
                if (d < best && (d < 1.2f || Vector3.Angle(transform.forward, to) < 70f)) { best = d; lookDown = p; }
            }
        }
        if (holdPig != 0UL)
        {
            if (!e || lookDown == null || lookDown.NetworkObjectId != holdPig || lookDown.InDen != holdEat) { holdPig = 0UL; holdRelease = e; HoldRpc(0UL, false); return; }
            if (Time.time - holdStart >= (holdEat ? eatSeconds : takeSeconds)) { HoldDoneRpc(holdPig); holdPig = 0UL; holdRelease = true; }
            return;
        }
        if (pressed && !holdRelease && lookDown != null) { holdPig = lookDown.NetworkObjectId; holdEat = lookDown.InDen; holdStart = Time.time; HoldRpc(holdPig, holdEat); }
    }

    // ------------------------------------------------------------------ server

    private ulong serverPig; private bool serverEat; private float serverHoldStart;

    private bool MayHold(FirstPersonController pig) => pig != null && pig.IsDown && !pig.IsCarried && !IsCarrying && IsActiveWolf && health != null && health.IsAlive && Vector3.Distance(pig.transform.position, transform.position) <= carryReach + 2f;

    private void ServerStopHold() { var pig = PigOf(NetworkManager, serverPig); if (pig != null) pig.ServerSetEaten(false); serverPig = 0UL; }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void HoldRpc(ulong id, bool eat)
    {
        ServerStopHold(); var pig = PigOf(NetworkManager, id);
        if (!MayHold(pig) || eat != pig.InDen) return;
        serverPig = id; serverEat = eat; serverHoldStart = Time.time; pig.ServerHoldStill((eat ? eatSeconds : takeSeconds) + 0.6f); pig.ServerSetEaten(eat);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void HoldDoneRpc(ulong id)
    {
        if (serverPig == 0UL || serverPig != id) return;   // never began, or a hit stopped it
        var pig = PigOf(NetworkManager, id); bool eat = serverEat, longEnough = Time.time - serverHoldStart >= (eat ? eatSeconds : takeSeconds) * 0.85f; ServerStopHold();
        if (!longEnough || !MayHold(pig) || eat != pig.InDen) return;
        if (eat) { pig.ServerEaten(); if (TryGetComponent(out Hunger hunger)) hunger.ServerFeedWolf(); }
        else { pig.ServerTaken(this); carrying.Value = id; if (attack != null) attack.ServerCancelBlow(); }
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void PutDownRpc() { var pig = PigOf(NetworkManager, carrying.Value); if (pig != null && pig.IsCarried) pig.ServerPutDown(); else carrying.Value = 0UL; }

    /// <summary>Server only: the Pig says who carries it now (0 = it is off the back).</summary>
    public void ServerCarries(ulong id) { if (IsServer && carrying.Value != id) carrying.Value = id; }

    /// <summary>Server only: a hard stone or boiling water hit the Wolf: it stops eating, and a Pig on its back is free and on its feet.</summary>
    public void ServerHitHard()
    {
        if (!IsServer) return;
        ServerStopHold(); var pig = PigOf(NetworkManager, carrying.Value); if (pig != null) pig.ServerStandUp(); carrying.Value = 0UL;
    }

    // ------------------------------------------------------------------ on the screen

    private GUIStyle carryStyle;

    private void DrawCarry()
    {
        if (!IsSpawned || !IsOwner || !CanControl || LobbyHud.Waiting || Event.current.type != EventType.Repaint) return;
        string text = IsCarrying ? "TAKE IT TO YOUR DEN TO EAT IT   (E puts it down)" : lookDown == null ? null : lookDown.InDen ? "HOLD E TO EAT THE PIG" : "HOLD E TO TAKE THE PIG ON YOUR BACK"; if (text == null) return;
        float s = UiScale.Value, cx = Screen.width * 0.5f, y = IsCarrying ? Screen.height - 128f * s : Screen.height * 0.5f + 34f * s;
        if (carryStyle == null) carryStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        carryStyle.fontSize = Mathf.RoundToInt(20f * s); var r = new Rect(cx - 450f * s, y, 900f * s, 30f * s);
        carryStyle.normal.textColor = carryStyle.hover.textColor = carryStyle.active.textColor = new Color(0f, 0f, 0f, 0.8f); GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), text, carryStyle);
        carryStyle.normal.textColor = carryStyle.hover.textColor = carryStyle.active.textColor = Color.white; GUI.Label(r, text, carryStyle);
        if (holdPig == 0UL) return;
        float k = Mathf.Clamp01((Time.time - holdStart) / (holdEat ? eatSeconds : takeSeconds)), w = 220f * s, h = 10f * s; var bar = new Rect(cx - w * 0.5f, y + 36f * s, w, h);
        GUI.color = new Color(0f, 0f, 0f, 0.6f); GUI.DrawTexture(new Rect(bar.x - 2f, bar.y - 2f, w + 4f, h + 4f), Texture2D.whiteTexture);
        GUI.color = new Color(1f, 0.55f, 0.2f); GUI.DrawTexture(new Rect(bar.x, bar.y, w * k, h), Texture2D.whiteTexture); GUI.color = Color.white;
    }
}
