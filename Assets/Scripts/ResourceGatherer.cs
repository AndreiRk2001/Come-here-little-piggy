using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>
/// Player side of resource gathering: aiming (centre-screen raycast), hold-E, crosshair and prompt UI, and the
/// server-side bookkeeping that lets the server check a collection request.
///
/// Owner (client): finds the target, tracks progress, asks the server to begin / complete / cancel. The progress
/// ring is only a display.
/// Server: remembers which node this player started and when; on "complete" it re-validates everything through
/// ResourceField.ServerTryCollect (player type, alive, range, charges) and checks enough time has passed.
/// Any health loss (Wolf attack) cancels gathering on both sides.
/// </summary>
public class ResourceGatherer : NetworkBehaviour
{
    private PlayerCharacter character;
    private WolfController wolf;
    private Health health;
    private Camera playerCamera;
    private ResourceField field;

    // owner state
    private int targetId = -1;
    private int gatheringId = -1;
    private float gatherStart;
    private bool needRelease;
    private bool wasHeld;

    // server state
    private int serverNode = -1;
    private float serverStart;

    private GUIStyle promptStyle;
    private const string PromptText = "HOLD E TO GATHER";

    /// <summary>Only Pigs may gather: not the Wolf, not a dead player, not someone still choosing a character.</summary>
    public bool CanGatherNow =>
        character != null && character.HasChosen && (wolf == null || !wolf.enabled) && (health == null || health.IsAlive) && !IsHiding;
    private bool IsHiding => TryGetComponent(out FirstPersonController pig) && (pig.IsHiding || pig.CarriesBucket);   // a hiding Pig gathers nothing, and a bucket takes both hands

    public int TargetId => targetId;
    public int GatheringId => gatheringId;
    public int ServerNode => serverNode;
    public float Progress => gatheringId >= 0 && gatherDuration > 0f ? Mathf.Clamp01((Time.time - gatherStart) / gatherDuration) : 0f;

    // The duration is fixed when gathering BEGINS (base value, or the buffed one if the Apple buff is running), so a
    // buff that runs out half way through does not make the bar jump backwards.
    private float gatherDuration;
    private float serverDuration;

    private void Awake()
    {
        character = GetComponent<PlayerCharacter>();
        wolf = GetComponent<WolfController>();
        health = GetComponent<Health>();
    }

    public override void OnNetworkSpawn()
    {
        if (health != null) health.Changed += OnHealthChanged;
        playerCamera = GetComponentInChildren<Camera>(true);
    }

    public override void OnNetworkDespawn()
    {
        if (health != null) health.Changed -= OnHealthChanged;
        targetId = gatheringId = serverNode = -1;
    }

    private void OnHealthChanged(int previous, int now)
    {
        if (now >= previous) return;   // only damage interrupts
        serverNode = -1;                // server copy
        if (IsOwner) { CancelLocal(false); needRelease = true; } // owner copy (server already knows)
    }

    private ResourceField Field()
    {
        if (field == null) field = FindAnyObjectByType<ResourceField>();
        return field;
    }

    // ------------------------------------------------------------------ owner: aim + hold E

    private void Update()
    {
        if (!IsSpawned || !IsOwner) return;

        var f = Field();
        if (f == null || !f.Ready) { targetId = -1; return; }

        bool canAct = CanGatherNow && Cursor.lockState == CursorLockMode.Locked; // not paused, not in the picker
        targetId = canAct ? FindTarget(f) : -1;

        var keyboard = Keyboard.current;
        bool held = keyboard != null && keyboard.eKey.isPressed;
        bool pressed = held && !wasHeld;   // own edge detection: a fresh press, never an E that was already down
        wasHeld = held;
        if (!held) needRelease = false;

        if (gatheringId >= 0)
        {
            // Cancel: released E, looked away / switched target, moved out of range, depleted by someone else, wolf, dead...
            if (!held || targetId != gatheringId) { CancelLocal(true); needRelease = held; return; }

            if (Progress >= 1f)
            {
                int id = gatheringId;
                gatheringId = -1;
                needRelease = true;     // one collection per press; hold again for the next one
                CompleteGatherRpc(id);
            }
        }
        else if (targetId >= 0 && pressed && !needRelease)
        {
            gatheringId = targetId;
            gatherStart = Time.time;
            gatherDuration = f.GatherSecondsFor(gatheringId, this);
            BeginGatherRpc(gatheringId);
        }
    }

    private int FindTarget(ResourceField f)
    {
        if (playerCamera == null) return -1;
        var ray = playerCamera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
        // The nearest thing under the crosshair decides: a tree or player in front of a resource blocks it.
        if (!Physics.Raycast(ray, out var hit, f.InteractDistance, ~0, QueryTriggerInteraction.Collide)) return -1;
        // a bush is not a collider: if it is nearer than what the ray hit, the resource behind it is not offered
        var bushField = FindAnyObjectByType<BushField>();
        if (bushField != null && bushField.TryLook(ray, f.InteractDistance, out _, out float bushDistance) && bushDistance < hit.distance) return -1;
        if (!f.TryGetNode(hit.collider, out int id)) return -1;
        return f.Charges(id) > 0 ? id : -1;
    }

    private void CancelLocal(bool tellServer)
    {
        if (gatheringId < 0) return;
        gatheringId = -1;
        if (tellServer) CancelGatherRpc();
    }

    // ------------------------------------------------------------------ server

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void BeginGatherRpc(int id)
    {
        var f = Field();
        if (f != null && f.ServerValidate(this, id, out _)) { serverNode = id; serverStart = Time.time; serverDuration = f.GatherSecondsFor(id, this); }
        else serverNode = -1;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void CompleteGatherRpc(int id)
    {
        var f = Field();
        if (f == null || serverNode != id) return;       // never began (or was cancelled by damage)
        serverNode = -1;
        // The client claims it held E long enough; the server checks (a little slack for latency/frame timing).
        if (Time.time - serverStart < serverDuration * 0.85f) return;
        f.ServerTryCollect(this, id, out _);
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void CancelGatherRpc() => serverNode = -1;

    // ------------------------------------------------------------------ UI (crosshair, ring, prompt)

    private void OnGUI()
    {
        if (LobbyHud.Waiting) return;
        if (!IsSpawned || !IsOwner) return;
        if (character != null && !character.HasChosen) return;
        if (Cursor.lockState != CursorLockMode.Locked) return;   // hidden while paused

        float cx = Screen.width * 0.5f, cy = Screen.height * 0.5f;

        if (gatheringId >= 0) DrawRing(cx, cy, Progress);   // only once E is held and gathering has started

        // Tiny white 4 x 4 pixel dot, always visible during normal play. When the Wolf lands a hit it swells (4 -> 7 px)
        // and turns blood red, then settles back.
        float pulse = TryGetComponent(out WolfAttack wolfAttack) ? wolfAttack.HitPulse : 0f;
        float dot = Mathf.Lerp(4f, 10f, pulse);   // the normal crosshair is the original 4 px dot; a hit swells it up to 10 px
        GUI.color = Color.Lerp(Color.white, new Color(0.75f, 0.03f, 0.03f), pulse);
        GUI.DrawTexture(new Rect(cx - dot * 0.5f, cy - dot * 0.5f, dot, dot), Texture2D.whiteTexture);

        // the Wolf's slash cooldown: a thin bar under the crosshair that empties as the next slash becomes possible
        float cooldownLeft = wolfAttack != null ? wolfAttack.SlashCooldown01 : 0f;
        if (cooldownLeft > 0.01f)
        {
            float s2 = UiScale.Value, bw = 46f * s2, bh = 4f * s2;
            var bar = new Rect(cx - bw * 0.5f, cy + 16f * s2, bw, bh);
            GUI.color = new Color(0f, 0f, 0f, 0.5f); GUI.DrawTexture(new Rect(bar.x - 1f, bar.y - 1f, bar.width + 2f, bar.height + 2f), Texture2D.whiteTexture);
            GUI.color = new Color(1f, 0.85f, 0.4f, 0.95f); GUI.DrawTexture(new Rect(bar.x, bar.y, bar.width * cooldownLeft, bar.height), Texture2D.whiteTexture);
            GUI.color = Color.white;
        }

        if (targetId >= 0)
        {
            if (promptStyle == null) promptStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.UpperCenter, fontStyle = FontStyle.Bold };
            float scale = UiScale.Value;
            promptStyle.fontSize = Mathf.RoundToInt(20f * scale);
            var r = new Rect(cx - 200f, cy + 34f * scale, 400f, 30f * scale);
            promptStyle.normal.textColor = new Color(0f, 0f, 0f, 0.8f); promptStyle.hover.textColor = promptStyle.active.textColor = promptStyle.normal.textColor;
            GUI.Label(new Rect(r.x + 1.5f, r.y + 1.5f, r.width, r.height), PromptText, promptStyle);
            promptStyle.normal.textColor = Color.white; promptStyle.hover.textColor = promptStyle.active.textColor = promptStyle.normal.textColor;
            GUI.Label(r, PromptText, promptStyle);
        }
    }

    /// <summary>A white circle around the crosshair: faint when idle, filling clockwise from the top as you gather.</summary>
    private static void DrawRing(float cx, float cy, float progress)
    {
        const int segments = 96;
        float scale = UiScale.Value;
        float radius = 24f * scale, len = 7f * scale, thick = 3f * scale;
        int filled = Mathf.RoundToInt(segments * progress);
        var matrix = GUI.matrix;
        for (int i = 0; i < segments; i++)
        {
            GUI.matrix = matrix;
            GUIUtility.RotateAroundPivot(i * 360f / segments, new Vector2(cx, cy));
            GUI.color = i < filled ? Color.white : new Color(1f, 1f, 1f, 0.28f);
            GUI.DrawTexture(new Rect(cx - thick * 0.5f, cy - radius - len * 0.5f, thick, len), Texture2D.whiteTexture);
        }
        GUI.matrix = matrix;
        GUI.color = Color.white;
    }
}
