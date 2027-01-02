using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Lets each player pick a unique character (the Wolf or one of the three Pigs, who are all the same) when the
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

    private void OnSelectedChanged(int previous, int current)
    {
        ApplyLook();
        if (IsServer && HasChosen && selected.Value < options.Length && TryGetComponent(out Health health)) health.ServerSetRole(options[selected.Value].usesWolfController);
    }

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
            if (chosen && !modelWolf && GetComponent<SkillTreeUI>() == null) gameObject.AddComponent<SkillTreeUI>();   // Y opens the Pig skill tree
            if (chosen && GetComponent<HitScreenFlash>() == null) gameObject.AddComponent<HitScreenFlash>();   // red screen edges and a shake when you are hit
            if (chosen && !modelWolf && GetComponent<Thermometer>() == null) gameObject.AddComponent<Thermometer>();   // body temperature on a freezing night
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

    private readonly MenuSheet sheet = new MenuSheet();
    private Texture2D book;
    private readonly BookOpening opening = new BookOpening();
    [Tooltip("Choose-your-character screen: how long the cover of the story book takes to turn once it is clicked (seconds).")]
    [SerializeField] private float bookOpenSeconds = 1.2f;
    // the pictures in the book (Resources/MenuChoose, 1600 x 904): the Wolf on the left page, the Pigs on the right one. The Pigs are all the same in the game, so they have no names here.
    private static readonly Vector2 BookSize = new Vector2(1600f, 904f);
    private static readonly Rect WolfPicture = new Rect(232f, 322f, 466f, 336f), FirstPig = new Rect(827f, 322f, 196f, 336f);
    private const float PigStep = 210f;

    private void OnGUI()
    {
        if (!IsSpawned || !IsOwner || HasChosen) return;
        DrawChoice();
    }

    public override void OnDestroy() { sheet.Release(); base.OnDestroy(); }

    /// <summary>"Choose your character": an open story book, every picture is a button. A picture that somebody else has is dark and says TAKEN.</summary>
    private void DrawChoice()
    {
        if (book == null) book = Resources.Load<Texture2D>("MenuChoose");
        sheet.Fit();
        GUI.color = new Color(0f, 0f, 0f, 0.65f); GUI.DrawTexture(new Rect(0f, 0f, Screen.width, Screen.height), Texture2D.whiteTexture); GUI.color = Color.white;
        if (!opening.Draw(sheet, book, FirstPig, bookOpenSeconds, IntroPopup.IsOpen)) return;   // the closed book first
        sheet.Layer(book);
        int pig = 0, wanted = -1, under = -1;
        for (int i = 0; i < options.Length; i++)
        {
            var from = PictureOf(i, ref pig); var middle = from.center;
            if (IsTaken(i))
            {
                GUI.color = new Color(0.08f, 0.04f, 0.03f, 0.72f); GUI.DrawTexture(sheet.Area(middle.x, middle.y, from.width, from.height), Texture2D.whiteTexture); GUI.color = Color.white;
                GUI.Label(sheet.Area(middle.x, middle.y, from.width, 60f), "TAKEN", sheet.Style(34f, new Color(1f, 0.7f, 0.78f)));
            }
            else if (!IntroPopup.IsOpen && sheet.Area(middle.x, middle.y, from.width, from.height).Contains(Event.current.mousePosition)) under = i;
        }
        if (under < 0) return;
        pig = 0;   // the one under the mouse is drawn last, so that it rises over its neighbours
        for (int i = 0; i <= under; i++) { var from = PictureOf(i, ref pig); if (i == under && sheet.Note(book, BookSize, from, from.center.x, from.center.y, from.width, from.height)) wanted = i; }
        if (wanted >= 0) SelectCharacterRpc(wanted);
    }

    private Rect PictureOf(int option, ref int pig)
    {
        if (options[option].usesWolfController) return WolfPicture;
        var r = FirstPig; r.x += PigStep * pig++; return r;
    }
}
