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
        if (!IsSpawned || !IsServer) return;
        if (cycle == null) cycle = GetComponent<DayNightCycle>();
        if (zone == null) zone = FindAnyObjectByType<ForestZone>();

        // the buff ends when a night ends: i.e. as soon as a new day begins
        if (cycle != null && cycle.IsReady && cycle.PhaseIndex != lastPhaseIndex)
        {
            if (lastPhaseIndex >= 0 && cycle.Phase == CyclePhase.Day) stacks.Value = 0;
            lastPhaseIndex = cycle.PhaseIndex;
        }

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
        if (squirrel != null && squirrel.IsSpawned) squirrel.NetworkObject.Despawn(true);
        stacks.Value = Mathf.Min(maxStacks, stacks.Value + 1);
    }

    private void OnGUI()
    {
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
