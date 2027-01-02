using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Death screen and revive. "Dead" is simply "health is 0": health is server-written and replicated, so the
/// server decides when a player dies and every copy of the player knows it.
///
/// While dead the movement controllers, gathering and building all refuse to act (they check Health.IsAlive,
/// on the server too where it matters). Only the dead player's own client shows the screen.
///
/// REVIVE (a temporary testing feature) is a complete fresh start, decided by the server: full health, empty
/// inventory, back to the player's designated spawn point, no invulnerability. DISCONNECT reuses the existing
/// NetworkMenu.Disconnect(); there is no second implementation.
/// </summary>
public class DeathSystem : NetworkBehaviour
{
    [SerializeField] private string deathMessage = "The wolf ate you!";
    [Tooltip("Shown instead when the player starved (Pig or Wolf).")]
    [SerializeField] private string hungerDeathMessage = "You died of hunger!";
    [Tooltip("The server ignores a second revive request arriving within this many seconds.")]
    [SerializeField] private float reviveCooldown = 1f;

    private Health health;
    private PlayerCharacter character;
    private Inventory inventory;
    private FirstPersonController movement;
    private NetworkMenu menu;
    private float lastReviveTime = -999f;
    // ---- SPECTATOR: a dead Pig flies a free camera through walls and trees, but not out of the playable area
    [Header("Spectator")]
    [SerializeField] private float spectateSpeed = 9f;
    [SerializeField] private float spectateFastMultiplier = 2.5f;
    [Tooltip("The free camera may not go farther than the playable area plus this many metres.")]
    [SerializeField] private float spectateMargin = 2f;
    private bool spectating;
    private Camera spectateCamera; private Transform cameraParent; private Vector3 cameraLocalPos; private Quaternion cameraLocalRot;
    private float spectateYaw, spectatePitch;
    public bool IsSpectating => spectating;
    private GUIStyle titleStyle, buttonStyle;

    /// <summary>True when this player has a character and 0 HP. Same answer on every peer.</summary>
    public bool IsDead => IsSpawned && character != null && character.HasChosen && health != null && !health.IsAlive && !health.IsDown;   // (a Pig that is only down is not dead)

    private void Awake()
    {
        health = GetComponent<Health>();
        character = GetComponent<PlayerCharacter>();
        inventory = GetComponent<Inventory>();
        movement = GetComponent<FirstPersonController>();
    }

    public override void OnNetworkSpawn() => health.Changed += OnHealthChanged;
    public override void OnNetworkDespawn() => health.Changed -= OnHealthChanged;

    private void OnHealthChanged(int previous, int now)
    {
        if (!IsOwner) return;
        if (now > 0 && previous <= 0) { Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false; } // back to playing
        if (now > 0 && previous <= 0) StopSpectating();
    }

    private void Update()
    {
        if (IsOwner && spectating) { UpdateSpectator(); return; }
        // Keep the mouse free while the death screen is up (nothing else may re-lock it).
        if (IsOwner && IsDead && Cursor.lockState != CursorLockMode.None) { Cursor.lockState = CursorLockMode.None; Cursor.visible = true; }
    }

    private void StartSpectating()
    {
        if (spectating) return;
        spectateCamera = GetComponentInChildren<Camera>(true);
        if (spectateCamera == null) return;
        cameraParent = spectateCamera.transform.parent; cameraLocalPos = spectateCamera.transform.localPosition; cameraLocalRot = spectateCamera.transform.localRotation;
        spectateYaw = spectateCamera.transform.eulerAngles.y; spectatePitch = 15f;
        spectateCamera.transform.SetParent(null, true);   // the camera leaves the fallen body
        spectating = true;
        Cursor.lockState = CursorLockMode.Locked; Cursor.visible = false;
    }

    private void StopSpectating()
    {
        if (!spectating) return;
        spectating = false;
        if (spectateCamera != null) { spectateCamera.transform.SetParent(cameraParent, false); spectateCamera.transform.localPosition = cameraLocalPos; spectateCamera.transform.localRotation = cameraLocalRot; }
    }

    private void UpdateSpectator()
    {
        if (spectateCamera == null) { spectating = false; return; }
        var kb = UnityEngine.InputSystem.Keyboard.current; var mouse = UnityEngine.InputSystem.Mouse.current;
        if (kb != null && kb.escapeKey.wasPressedThisFrame)   // Esc: the pause menu (mouse free) and back
        {
            bool lockIt = Cursor.lockState != CursorLockMode.Locked;
            Cursor.lockState = lockIt ? CursorLockMode.Locked : CursorLockMode.None; Cursor.visible = !lockIt;
        }
        if (Cursor.lockState != CursorLockMode.Locked || kb == null) return;
        if (mouse != null) { var d = mouse.delta.ReadValue() * 0.1f; spectateYaw += d.x; spectatePitch = Mathf.Clamp(spectatePitch - d.y, -89f, 89f); }
        var t = spectateCamera.transform;
        t.rotation = Quaternion.Euler(spectatePitch, spectateYaw, 0f);
        Vector3 move = Vector3.zero;
        if (kb.wKey.isPressed) move += t.forward; if (kb.sKey.isPressed) move -= t.forward;
        if (kb.dKey.isPressed) move += t.right; if (kb.aKey.isPressed) move -= t.right;
        if (kb.spaceKey.isPressed) move += Vector3.up; if (kb.leftCtrlKey.isPressed || kb.cKey.isPressed) move -= Vector3.up;
        float speed = spectateSpeed * (kb.leftShiftKey.isPressed ? spectateFastMultiplier : 1f);
        var p = t.position + move.normalized * speed * Time.deltaTime;
        var forest = FindAnyObjectByType<ForestGenerator>();
        if (forest != null)   // never out of the playable area
        {
            float h = forest.HalfExtent + spectateMargin; var c = forest.CenterXZ;
            p.x = Mathf.Clamp(p.x, c.x - h, c.x + h); p.z = Mathf.Clamp(p.z, c.y - h, c.y + h); p.y = Mathf.Clamp(p.y, 0.3f, 60f);
        }
        t.position = p;
    }

    // ------------------------------------------------------------------ server

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void ReviveRpc()
    {
        // Only a dead player can be revived, and not twice in a row: a revive on a living player is ignored.
        if (health.IsAlive || health.IsDown) return;
        if (Time.time - lastReviveTime < reviveCooldown) return;
        lastReviveTime = Time.time;

        health.ServerRevive();                 // HP back to 100 (no invulnerability)
        if (inventory != null) inventory.ServerResetAll();   // Wood, Stone and Hay back to 0
        if (TryGetComponent(out Hunger hunger)) hunger.ServerResetFull();   // a full stomach again
        if (TryGetComponent(out FirstPersonController body)) body.ServerSetBodyHeat(1f);   // warm again
        if (TryGetComponent(out AppleBuff buff)) buff.ServerClear();         // fresh start: no leftover buff
        RespawnRpc();                          // the owner moves their own player (movement is owner-driven)
    }

    [Rpc(SendTo.Owner)]
    private void RespawnRpc()
    {
        if (movement != null) movement.RespawnAtSpawnPoint();
    }

    // ------------------------------------------------------------------ UI (dead player only)

    private MatchState match;

    private void OnGUI()
    {
        GUI.depth = -100;
        if (!IsOwner || !IsDead) return;
        if (match == null) match = FindAnyObjectByType<MatchState>();
        if (match != null && match.IsOver) return;
        if (spectating)
        {
            var hint = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = Mathf.RoundToInt(18f * UiScale.Value) };
            hint.normal.textColor = new Color(1f, 0.85f, 0.6f); hint.hover.textColor = hint.normal.textColor;
            GUI.Label(new Rect(0, Screen.height - 130f * UiScale.Value, Screen.width, 30f * UiScale.Value), "SPECTATING   -   WASD fly, Space / Ctrl up / down, Shift faster, Esc menu", hint);
            return;
        }    // the result screen takes over (and nobody can revive after the end)

        float scale = UiScale.Value;

        var prev = GUI.color;
        GUI.color = new Color(0.25f, 0f, 0f, 0.82f);
        GUI.DrawTexture(new Rect(0, 0, Screen.width, Screen.height), Texture2D.whiteTexture);
        GUI.color = prev;

        if (titleStyle == null) titleStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold };
        titleStyle.fontSize = Mathf.RoundToInt(54f * scale);
        titleStyle.normal.textColor = new Color(0f, 0f, 0f, 0.9f); titleStyle.hover.textColor = titleStyle.normal.textColor;
        var title = new Rect(0, Screen.height * 0.28f, Screen.width, 90f * scale);
        string message = health.Cause == DeathCause.Hunger ? hungerDeathMessage : health.Cause == DeathCause.Trap ? "You died in a trap!" : health.Cause == DeathCause.Stones ? "You were stoned to death!" : health.Cause == DeathCause.Cold ? "You froze to death!" : health.Cause == DeathCause.Bled ? "Nobody came to help you!" : deathMessage;   // the cause is synced with the death
        GUI.Label(new Rect(title.x + 3f, title.y + 3f, title.width, title.height), message, titleStyle);
        titleStyle.normal.textColor = new Color(1f, 0.25f, 0.2f); titleStyle.hover.textColor = titleStyle.normal.textColor;
        GUI.Label(title, message, titleStyle);

        if (buttonStyle == null) buttonStyle = new GUIStyle(GUI.skin.button) { fontStyle = FontStyle.Bold };
        buttonStyle.fontSize = Mathf.RoundToInt(24f * scale);
        float w = 300f * scale, h = 64f * scale, x = (Screen.width - w) * 0.5f, y = Screen.height * 0.45f;
        if (GUI.Button(new Rect(x, y - h - 16f * scale, w, h), "SPECTATE", buttonStyle)) StartSpectating();
        if (GUI.Button(new Rect(x, y, w, h), "REVIVE", buttonStyle)) ReviveRpc();
        if (GUI.Button(new Rect(x, y + h + 16f * scale, w, h), "DISCONNECT", buttonStyle))
        {
            if (menu == null) menu = FindAnyObjectByType<NetworkMenu>();
            if (menu != null) menu.Disconnect();   // the existing disconnect: host shuts the session down, a client leaves alone
        }
    }
}
