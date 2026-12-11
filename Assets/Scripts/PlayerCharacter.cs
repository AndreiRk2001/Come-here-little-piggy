using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Lets each player pick a unique character (Wolf, Nif-Nif, Nuf-Nuf, Naf-Naf) when the
/// game starts, and tints the player body with that character's material.
/// The server validates the choice so two players can never end up with the same one.
/// Until a character is chosen the body is hidden and FirstPersonController keeps the player still.
/// </summary>
public class PlayerCharacter : NetworkBehaviour
{
    [System.Serializable]
    public struct Option
    {
        public string displayName;
        public Material material;
    }

    [SerializeField] private Option[] options = new Option[4];
    [SerializeField] private Renderer bodyRenderer;

    // -1 = nothing chosen yet. Only the server writes it.
    private readonly NetworkVariable<int> selected = new NetworkVariable<int>(-1);

    private static PlayerCharacter[] cache = new PlayerCharacter[0];
    private static float cacheTime = -1f;

    public bool HasChosen => selected.Value >= 0;
    public int Selected => selected.Value;

    public override void OnNetworkSpawn()
    {
        selected.OnValueChanged += OnSelectedChanged;
        ApplyLook();
    }

    public override void OnNetworkDespawn()
    {
        selected.OnValueChanged -= OnSelectedChanged;
    }

    private void OnSelectedChanged(int previous, int current) => ApplyLook();

    private void ApplyLook()
    {
        if (bodyRenderer == null) return;

        bool chosen = HasChosen && selected.Value < options.Length;
        bodyRenderer.enabled = chosen;
        if (chosen && options[selected.Value].material != null)
            bodyRenderer.sharedMaterial = options[selected.Value].material;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SelectCharacterRpc(int index)
    {
        if (index < 0 || index >= options.Length) return;
        if (HasChosen) return;
        if (IsTaken(index)) return;

        selected.Value = index;
    }

    private bool IsTaken(int index)
    {
        foreach (var other in AllPlayers())
            if (other != this && other.IsSpawned && other.Selected == index)
                return true;
        return false;
    }

    private static PlayerCharacter[] AllPlayers()
    {
        // Cheap cache so OnGUI (called several times per frame) doesn't search every call.
        if (Time.unscaledTime - cacheTime > 0.2f)
        {
            cache = FindObjectsByType<PlayerCharacter>(FindObjectsSortMode.None);
            cacheTime = Time.unscaledTime;
        }
        return cache;
    }

    // ---------------------------------------------------------------- UI

    private void OnGUI()
    {
        if (!IsSpawned || !IsOwner || HasChosen) return;

        float sw = Screen.width, sh = Screen.height;

        // Dim background
        GUI.color = new Color(0f, 0f, 0f, 0.65f);
        GUI.DrawTexture(new Rect(0, 0, sw, sh), Texture2D.whiteTexture);
        GUI.color = Color.white;

        var title = new GUIStyle(GUI.skin.label)
        {
            fontSize = 34,
            fontStyle = FontStyle.Bold,
            alignment = TextAnchor.MiddleCenter
        };
        title.normal.textColor = Color.white;

        var nameStyle = new GUIStyle(GUI.skin.label)
        {
            fontSize = 22,
            alignment = TextAnchor.UpperCenter
        };
        nameStyle.normal.textColor = Color.white;

        const float cube = 130f, gap = 40f;
        float total = options.Length * cube + (options.Length - 1) * gap;
        float startX = (sw - total) * 0.5f;
        float cubeY = sh * 0.5f - cube * 0.5f;

        GUI.Label(new Rect(0, cubeY - 110f, sw, 50f), "Choose your character", title);

        for (int i = 0; i < options.Length; i++)
        {
            var rect = new Rect(startX + i * (cube + gap), cubeY, cube, cube);
            bool taken = IsTaken(i);
            bool hover = !taken && rect.Contains(Event.current.mousePosition);

            Color tint = options[i].material != null ? options[i].material.color : Color.white;
            if (taken) tint *= 0.3f;

            // Hover outline
            if (hover)
            {
                GUI.color = Color.white;
                GUI.DrawTexture(new Rect(rect.x - 5f, rect.y - 5f, rect.width + 10f, rect.height + 10f), Texture2D.whiteTexture);
            }

            // The "cube"
            GUI.color = new Color(tint.r, tint.g, tint.b, 1f);
            GUI.DrawTexture(rect, Texture2D.whiteTexture);
            GUI.color = Color.white;

            string label = options[i].displayName + (taken ? "\n(taken)" : "");
            GUI.Label(new Rect(rect.x - gap * 0.5f, rect.yMax + 10f, rect.width + gap, 60f), label, nameStyle);

            if (!taken && GUI.Button(rect, GUIContent.none, GUIStyle.none))
                SelectCharacterRpc(i);
        }
    }
}
