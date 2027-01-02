using Unity.Netcode;
using UnityEngine;

/// <summary>
/// A Pig that the Wolf brings to 0 HP is not dead: it lies on the ground (Health.IsDown). A friend lifts it (PlayerInteractor, hold E); the first time in a day + night it also gets up by
/// itself after a while, the second time it dies if nobody comes (and the Wolf gets no food). The Wolf can carry it to its den and eat it there (WolfCarry): only that is the real death.
/// A hard stone or boiling water on the Wolf frees a carried Pig, and so does the morning. Only the Wolf knocks a Pig down: hunger, cold and the rest kill as before.
/// The server decides everything; the Pig moves its own body (like all players), and every screen draws a carried Pig on the Wolf's back.
/// </summary>
public partial class FirstPersonController
{
    [Header("Knocked down (all numbers PROVISIONAL)")]
    [Tooltip("How long a friend holds E to lift a Pig, and the health it gets up with.")]
    [SerializeField] private float liftSeconds = 5f;
    [SerializeField] private int liftedHp = 30;
    [Tooltip("After this long on the ground it gets up by itself (the first time in a day + night) or dies (after that).")]
    [SerializeField] private float downSeconds = 60f;
    [Tooltip("Put down by the Wolf, it stays down at least this long.")]
    [SerializeField] private float downAgainSeconds = 15f;

    private readonly NetworkVariable<ulong> carrier = new NetworkVariable<ulong>(0UL);          // the Wolf that carries it, 0 = nobody
    private readonly NetworkVariable<double> downUntil = new NetworkVariable<double>(0d);
    private readonly NetworkVariable<bool> risesAlone = new NetworkVariable<bool>(true);
    private readonly NetworkVariable<bool> beingEaten = new NetworkVariable<bool>(false);

    public bool IsDown => IsSpawned && enabled && health != null && health.IsDown;
    public bool IsCarried => IsDown && carrier.Value != 0UL;
    public float LiftSeconds => liftSeconds;
    public float DownLeft => IsDown ? Mathf.Max(0f, (float)(downUntil.Value - NetworkManager.ServerTime.Time)) : 0f;
    private WolfController Carrier => carrier.Value != 0UL && NetworkManager != null && NetworkManager.SpawnManager.SpawnedObjects.TryGetValue(carrier.Value, out var o) && o.TryGetComponent(out WolfController w) ? w : null;
    private CaveSystem den; private CaveSystem Den { get { if (den == null) den = FindAnyObjectByType<CaveSystem>(); return den; } }
    public bool InDen => Den != null && Den.Cave != null && Den.Cave.Contains(transform.position);

    // ------------------------------------------------------------------ server

    private bool downKnown; private int downDay = -1, downCount, downPhase; private float heldStill; private double leftWhenTaken; private DayNightCycle downCycle;

    private void ServerDownTick()
    {
        if (!health.IsDown) { if (downKnown) { downKnown = false; if (carrier.Value != 0UL) ServerRelease(); } return; }
        if (downCycle == null) downCycle = FindAnyObjectByType<DayNightCycle>();
        double now = NetworkManager.ServerTime.Time; int phase = downCycle != null ? downCycle.PhaseIndex : 0;
        if (!downKnown)
        {
            downKnown = true; downCount = phase / 2 == downDay ? downCount + 1 : 1; downDay = phase / 2; downPhase = phase;   // the morning starts the count again
            risesAlone.Value = downCount <= 1; downUntil.Value = now + downSeconds; beingEaten.Value = false; heldStill = 0f;
        }
        if (phase != downPhase)
        {
            downPhase = phase;
            if (phase % 2 == 0 && (carrier.Value != 0UL || InDen)) { ServerStandUp(); return; }   // the morning: the Wolf has to let go of its prey
        }
        if (carrier.Value != 0UL)
        {
            var wolf = Carrier; if (wolf == null || !wolf.IsActiveWolf || !wolf.TryGetComponent(out Health life) || !life.IsAlive) ServerStandUp();
            return;
        }
        if (now < downUntil.Value || Time.time < heldStill) return;   // (somebody is lifting or eating it right now: that is decided first)
        if (risesAlone.Value) ServerStandUp(); else health.ServerDieDown(DeathCause.Bled);
    }

    /// <summary>Server only: somebody started to lift or to eat it, so the time on the ground does not run out in the middle of that.</summary>
    public void ServerHoldStill(float seconds) { if (IsServer) heldStill = Time.time + seconds; }
    public void ServerSetEaten(bool on) { if (IsServer && beingEaten.Value != on) beingEaten.Value = on; }

    /// <summary>Server only: on its feet again with a little health (a friend, the time, the morning, or the Wolf was hit while carrying it).</summary>
    public void ServerStandUp()
    {
        if (!IsServer || !health.IsDown) return;
        ServerRelease(); beingEaten.Value = false; health.ServerRise(liftedHp);
    }

    /// <summary>Server only: the Wolf takes it on its back.</summary>
    public void ServerTaken(WolfController wolf) { if (!IsServer || !health.IsDown || IsCarried) return; leftWhenTaken = downUntil.Value - NetworkManager.ServerTime.Time; carrier.Value = wolf.NetworkObjectId; }

    /// <summary>Server only: the Wolf put it down again; it is still down.</summary>
    public void ServerPutDown() { if (!IsServer || !IsCarried) return; ServerRelease(); downUntil.Value = NetworkManager.ServerTime.Time + System.Math.Max(leftWhenTaken, downAgainSeconds); }

    private void ServerRelease() { var wolf = Carrier; carrier.Value = 0UL; if (wolf != null) wolf.ServerCarries(0UL); }

    /// <summary>Server only: eaten in the den, the real death.</summary>
    public void ServerEaten() { if (!IsServer || !health.IsDown) return; ServerRelease(); beingEaten.Value = false; health.ServerDieDown(DeathCause.Wolf); }

    // ------------------------------------------------------------------ the body

    private ulong carriedOn; private WolfController lastCarrier; private float downFall, downYaw; private bool downView;

    /// <summary>After everybody has moved: a carried Pig lies across the shoulders of the Wolf, on every screen; a Pig on the ground falls until it lies on something.</summary>
    private void LateUpdate()
    {
        if (!IsSpawned || !enabled) return;
        if (carriedOn != carrier.Value)
        {
            if (carrier.Value == 0UL && IsOwner && lastCarrier != null) LandBeside(lastCarrier);
            carriedOn = carrier.Value; lastCarrier = Carrier;
        }
        bool down = IsDown; if (down && IsCarried && lastCarrier == null) lastCarrier = Carrier;
        if (down && IsCarried && lastCarrier != null)
        {
            var w = lastCarrier.transform; float half = controller.height * 0.5f;
            // the fallen body lies to the back, left or right of the root (Health.FallStyle): turned so that it always lies across, its middle behind the Wolf's neck
            float turn = health.FallStyle == 1 ? 0f : health.FallStyle == 2 ? 180f : 90f;
            var feet = new Vector3(w.position.x, lastCarrier.EyePosition.y - 0.62f, w.position.z) - w.forward * 0.3f + w.right * half;
            transform.SetPositionAndRotation(feet + Vector3.up * (half - controller.center.y), Quaternion.Euler(0f, w.eulerAngles.y + turn, 0f)); downFall = 0f;
        }
        else if (down && IsOwner)
        {
            float gap = 50f; foreach (var h in Physics.RaycastAll(transform.position, Vector3.down, 50f, ~0, QueryTriggerInteraction.Ignore)) if (h.collider.GetComponentInParent<PlayerCharacter>() == null) gap = Mathf.Min(gap, h.distance);
            gap -= transform.position.y - FeetY + 0.03f;
            if (gap > 0.02f && gap < 48f) { downFall += 18f * Time.deltaTime; transform.position += Vector3.down * Mathf.Min(gap, downFall * Time.deltaTime); } else downFall = 0f;
        }
        if (!IsOwner || cameraRoot == null) return;
        if (!down) { if (downView) { downView = false; cameraRoot.localPosition = new Vector3(0f, cameraRoot.localPosition.y, 0f); transform.rotation = Quaternion.Euler(0f, downYaw, 0f); cameraRoot.localRotation = Quaternion.Euler(pitch, 0f, 0f); } return; }
        if (!downView) { downView = true; downYaw = transform.eulerAngles.y; }
        cameraRoot.position = IsCarried && lastCarrier != null ? lastCarrier.EyePosition + Vector3.up * 0.45f - lastCarrier.transform.forward * 0.9f : new Vector3(transform.position.x, FeetY + 0.55f, transform.position.z);
        cameraRoot.rotation = Quaternion.Euler(pitch, downYaw, 0f);
    }

    /// <summary>Owner: lying down it can only look around.</summary>
    private void UpdateDownLook()
    {
        var mouse = UnityEngine.InputSystem.Mouse.current; if (mouse == null || Cursor.lockState != CursorLockMode.Locked) return;
        var d = mouse.delta.ReadValue() * mouseSensitivity * GameSettings.MouseSensitivity; downYaw += d.x; pitch = Mathf.Clamp(pitch - d.y, -maxLookAngle, maxLookAngle);
    }

    /// <summary>Owner: off the Wolf's back, on free ground next to it (never inside a wall or a tree).</summary>
    private void LandBeside(WolfController wolf)
    {
        Physics.SyncTransforms(); var body = wolf.GetComponent<CharacterController>(); float ground = wolf.transform.position.y + body.center.y - body.height * 0.5f, up = transform.position.y - FeetY, radius = controller.radius;
        var spot = new Vector3(wolf.transform.position.x, ground, wolf.transform.position.z);
        for (int i = 0; i < 24; i++)
        {
            float a = wolf.transform.eulerAngles.y + 180f + (i % 12 + 1) / 2 * 30f * (i % 2 == 0 ? 1f : -1f);
            var at = spot + Quaternion.Euler(0f, a, 0f) * Vector3.forward * (i < 12 ? 1.5f : 2.2f); var from = spot + Vector3.up; bool wall = false;
            foreach (var h in Physics.RaycastAll(from, (at - spot).normalized, (at - spot).magnitude + radius, ~0, QueryTriggerInteraction.Ignore)) if (h.collider.GetComponentInParent<PlayerCharacter>() == null) wall = true;
            if (!wall && Free(at + Vector3.up * (radius + 0.08f), at + Vector3.up * (standHeight - radius), radius)) { spot = at; break; }
        }
        CaveRoot.Teleport(gameObject, spot + Vector3.up * (up + 0.05f), downYaw); controller.enabled = health.IsAlive;
        verticalVelocity = 0f; knockLeft = Vector3.zero; pushVelocity = Vector3.zero; downFall = 0f;
    }

    // ------------------------------------------------------------------ on the screen

    private GUIStyle downStyle;

    private void DownText(Rect r, string text, float size, Color c)
    {
        if (downStyle == null) downStyle = new GUIStyle(GUI.skin.label) { fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        downStyle.fontSize = Mathf.RoundToInt(size * UiScale.Value);
        downStyle.normal.textColor = downStyle.hover.textColor = downStyle.active.textColor = new Color(0f, 0f, 0f, 0.85f * c.a); GUI.Label(new Rect(r.x + 2f, r.y + 2f, r.width, r.height), text, downStyle);
        downStyle.normal.textColor = downStyle.hover.textColor = downStyle.active.textColor = c; GUI.Label(r, text, downStyle);
    }

    /// <summary>For the Pig on the ground: what is going on. For its friends: where it is.</summary>
    private void DrawDown()
    {
        if (Event.current.type != EventType.Repaint || LobbyHud.Waiting || MatchOver || (character != null && !character.HasChosen)) return;
        float s = UiScale.Value;
        if (IsDown)
        {
            GUI.color = new Color(0.35f, 0f, 0f, 0.3f); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
            int left = Mathf.CeilToInt(DownLeft); bool carried = IsCarried;
            string title = beingEaten.Value ? "THE WOLF IS EATING YOU" : carried ? "THE WOLF CARRIES YOU TO ITS DEN" : "YOU ARE DOWN";
            string line = beingEaten.Value ? "only a hard stone or boiling water on the Wolf can stop it" : carried ? "a hard stone or boiling water on the Wolf sets you free, and so does the morning"
                : risesAlone.Value ? "you get up by yourself in " + left + " s, a friend is faster" : "you were down before tonight: without a friend you die in " + left + " s";
            DownText(new Rect(0f, Screen.height * 0.27f, Screen.width, 60f * s), title, 44f, new Color(1f, 0.4f, 0.35f));
            DownText(new Rect(0f, Screen.height * 0.27f + 60f * s, Screen.width, 34f * s), line, 21f, Color.white);
            return;
        }
        if (!CanControl || playerCamera == null) return;
        if (Time.time >= nextDownScan) { nextDownScan = Time.time + 0.5f; downFriends.Clear(); foreach (var p in FindObjectsByType<FirstPersonController>()) if (p != this && p.IsDown) downFriends.Add(p); }
        foreach (var friend in downFriends)
        {
            if (friend == null || !friend.IsDown) continue;
            bool away = friend.InDen && !InDen; var at = away ? friend.Den.Cave.outsideSpawn.position : friend.transform.position; var sp = playerCamera.WorldToScreenPoint(at + Vector3.up * (friend.IsCarried && !away ? 1.2f : 0.9f));
            if (sp.z < 0f) { sp.x = Screen.width - sp.x; sp.y = 0f; }   // behind you: at the lower edge
            float x = Mathf.Clamp(sp.x, 110f * s, Screen.width - 110f * s), y = Mathf.Clamp(Screen.height - sp.y, 110f * s, Screen.height - 190f * s);
            string what = friend.beingEaten.Value ? "THE WOLF IS EATING A PIG!" : away ? "A PIG IS IN THE DEN" : friend.IsCarried ? "THE WOLF CARRIES A PIG" : "A PIG IS DOWN  " + Mathf.CeilToInt(friend.DownLeft) + " s";
            DownText(new Rect(x - 200f * s, y - 30f * s, 400f * s, 26f * s), what, 18f, new Color(1f, 0.55f, 0.45f));
            DownText(new Rect(x - 200f * s, y - 6f * s, 400f * s, 24f * s), Mathf.RoundToInt(Vector3.Distance(transform.position, at)) + " m", 16f, Color.white);
        }
    }

    private float nextDownScan; private readonly System.Collections.Generic.List<FirstPersonController> downFriends = new System.Collections.Generic.List<FirstPersonController>();
}
