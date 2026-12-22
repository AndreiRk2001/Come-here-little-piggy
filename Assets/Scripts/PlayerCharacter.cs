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
        [Tooltip("True: this character is driven by WolfController instead of FirstPersonController.")]
        public bool usesWolfController;
    }

    [SerializeField] private Option[] options = new Option[4];
    [SerializeField] private Renderer bodyRenderer;

    // -1 = nothing chosen yet. Only the server writes it.
    private readonly NetworkVariable<int> selected = new NetworkVariable<int>(-1);
    // "Start the match now" vote (only meaningful while the lobby waits for more players). Only the server writes it.
    private readonly NetworkVariable<bool> startVote = new NetworkVariable<bool>(false);
    public bool VotedStart => startVote.Value;
    public bool ChoseWolf => HasChosen && selected.Value < options.Length && options[selected.Value].usesWolfController;

    /// <summary>Server only: nobody picked the Wolf, so this player becomes it.</summary>
    public void ServerMakeWolf()
    {
        if (!IsServer) return;
        for (int i = 0; i < options.Length; i++)
            if (options[i].usesWolfController && !IsTaken(i)) { selected.Value = i; return; }
    }

    public void SetStartVote(bool vote) { if (IsSpawned && IsOwner && HasChosen) StartVoteRpc(vote); }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void StartVoteRpc(bool vote) { if (HasChosen) startVote.Value = vote; }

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

        // The visible body: a two-legged Pig or Wolf built from simple shapes (CharacterModel) replaces the capsule.
        bool modelWolf = chosen && options[selected.Value].usesWolfController;
        var model = GetComponent<CharacterModel>();
        if (model == null) model = gameObject.AddComponent<CharacterModel>();
        var mat = chosen ? options[selected.Value].material : null;
        model.Show(bodyRenderer.transform, chosen, modelWolf, mat, mat != null ? mat.color : Color.white, IsOwner);
        if (model.Active) bodyRenderer.enabled = false;

        // the slot bar (1-4 / mouse wheel): only the owner has one, and it follows the chosen character
        if (IsOwner)
        {
            var bar = GetComponent<Hotbar>();
            if (chosen) { if (bar == null) bar = gameObject.AddComponent<Hotbar>(); bar.Configure(modelWolf); }
        }

        // Exactly one controller runs per player. This happens on every copy (owner and remote), so remote
        // players are sized/crouched by the same controller as on their own screen.
        bool wolf = chosen && options[selected.Value].usesWolfController;
        if (TryGetComponent(out FirstPersonController pig)) pig.enabled = !wolf;
        if (TryGetComponent(out WolfController wolfController)) wolfController.enabled = wolf;
    }

    [Rpc(SendTo.Server, InvokePermission = RpcInvokePermission.Owner)]
    private void SelectCharacterRpc(int index)
    {
        if (index < 0 || index >= options.Length) return;
        if (HasChosen) return;
        if (IsTaken(index)) return;

        selected.Value = index;
    }

    /// <summary>
    /// True if another currently spawned player already holds this character.
    /// Reads the network's live list of spawned objects (no static state), so it is always
    /// current, also on the first frame of a new Play session when domain reload is disabled.
    /// A disconnected player's object is despawned, which frees their character automatically.
    /// </summary>
    private bool IsTaken(int index)
    {
        var manager = NetworkManager;
        if (manager == null || manager.SpawnManager == null) return false;

        foreach (var networkObject in manager.SpawnManager.SpawnedObjectsList)
        {
            if (networkObject == null || !networkObject.IsSpawned) continue;
            if (networkObject.TryGetComponent(out PlayerCharacter other) && other != this && other.Selected == index)
                return true;
        }
        return false;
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

            string label = options[i].displayName + (taken ? "\nTaken" : "");
            GUI.Label(new Rect(rect.x - gap * 0.5f, rect.yMax + 10f, rect.width + gap, 60f), label, nameStyle);

            if (!taken && GUI.Button(rect, GUIContent.none, GUIStyle.none))
                SelectCharacterRpc(i);
        }
    }
}
