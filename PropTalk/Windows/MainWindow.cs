using System;
using System.Numerics;
using Dalamud.Interface;
using Dalamud.Interface.Components;
using Dalamud.Interface.Utility.Raii;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using PropTalk.Core;

namespace PropTalk.Windows;

public class MainWindow : Window, IDisposable
{
    private static readonly Vector4 Accent = new(0.47f, 0.78f, 1f, 1f);
    private static readonly Vector4 Muted = new(0.62f, 0.62f, 0.66f, 1f);
    private static readonly Vector4 Danger = new(0.92f, 0.38f, 0.38f, 1f);
    private static readonly Vector4 Good = new(0.46f, 0.82f, 0.46f, 1f);

    private readonly Configuration config;
    private readonly PropManager manager;
    private readonly DialogueBubble bubble;
    private readonly IClientState clientState;
    private readonly IObjectTable objectTable;
    private readonly Action<PlacedProp> openLibrary;
    private readonly Action<PlacedProp> startPick;
    private readonly Action<PlacedProp> toggleGizmo;
    private readonly Func<Guid, bool> gizmoActive;

    public MainWindow(Configuration config, PropManager manager, DialogueBubble bubble, IClientState clientState, IObjectTable objectTable, Action<PlacedProp> openLibrary, Action<PlacedProp> startPick, Action<PlacedProp> toggleGizmo, Func<Guid, bool> gizmoActive)
        : base("PropTalk###proptalk-main")
    {
        this.config = config;
        this.manager = manager;
        this.bubble = bubble;
        this.clientState = clientState;
        this.objectTable = objectTable;
        this.openLibrary = openLibrary;
        this.startPick = startPick;
        this.toggleGizmo = toggleGizmo;
        this.gizmoActive = gizmoActive;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(430, 340),
            MaximumSize = new Vector2(900, 1400),
        };
    }

    // ---------- petits helpers d'UI ----------

    private static void Icon(FontAwesomeIcon icon, Vector4? color = null)
    {
        using var _ = ImRaii.PushColor(ImGuiCol.Text, color ?? Accent, color.HasValue);
        using var f = ImRaii.PushFont(Plugin.PluginInterface.UiBuilder.IconFont);
        ImGui.TextUnformatted(icon.ToIconString());
    }

    private static void SectionHeader(FontAwesomeIcon icon, string title)
    {
        ImGui.Spacing();
        Icon(icon, Accent);
        ImGui.SameLine(0, 6);
        using (ImRaii.PushColor(ImGuiCol.Text, Accent))
            ImGui.TextUnformatted(title);
        ImGui.Separator();
    }

    private static bool IconButton(FontAwesomeIcon icon, string tooltip)
    {
        var clicked = ImGuiComponents.IconButton(icon);
        if (ImGui.IsItemHovered()) ImGui.SetTooltip(tooltip);
        return clicked;
    }

    // ---------- fenêtre ----------

    public override void Draw()
    {
        // En-tête.
        Icon(FontAwesomeIcon.Comments, Accent);
        ImGui.SameLine(0, 6);
        ImGui.TextUnformatted("PropTalk");
        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Text, Muted))
        {
            var count = $"{config.Props.Count} objet{(config.Props.Count > 1 ? "s" : "")}";
            ImGui.SetCursorPosX(ImGui.GetContentRegionMax().X - ImGui.CalcTextSize(count).X);
            ImGui.TextUnformatted(count);
        }

        ImGui.Spacing();
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, "Poser un objet ici"))
            PlaceAtPlayer();
        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Text, Muted))
            ImGui.TextUnformatted("à ta position actuelle");

        ImGui.Separator();

        if (config.Props.Count == 0)
        {
            ImGui.Spacing();
            using (ImRaii.PushColor(ImGuiCol.Text, Muted))
            {
                Icon(FontAwesomeIcon.InfoCircle, Muted);
                ImGui.SameLine(0, 6);
                ImGui.TextWrapped("Aucun objet. Place-toi où tu veux et clique « Poser un objet ici ».");
            }
            return;
        }

        using var scroll = ImRaii.Child("##proplist", new Vector2(0, 0), false);
        for (var i = 0; i < config.Props.Count; i++)
        {
            var prop = config.Props[i];
            using var id = ImRaii.PushId(prop.Id.ToString());

            var typeIcon = prop.Kind == PropKind.Creature ? FontAwesomeIcon.User : FontAwesomeIcon.Cube;
            var header = ImGui.CollapsingHeader($"     {prop.Name}###hdr");

            // Icône de type dessinée par-dessus le début du header.
            var min = ImGui.GetItemRectMin();
            var dl = ImGui.GetWindowDrawList();
            using (ImRaii.PushFont(Plugin.PluginInterface.UiBuilder.IconFont))
                dl.AddText(new Vector2(min.X + ImGui.GetFrameHeight() + 2, min.Y + ImGui.GetStyle().FramePadding.Y),
                    ImGui.GetColorU32(Accent), typeIcon.ToIconString());

            if (header)
            {
                using var indent = ImRaii.PushIndent(6f);
                DrawPropEditor(prop);
                ImGui.Spacing();
            }
        }
    }

    private void DrawPropEditor(PlacedProp prop)
    {
        var dirty = false;
        var live = false;

        var full = ImGui.GetContentRegionAvail().X;

        // ----- Identité / modèle -----
        SectionHeader(FontAwesomeIcon.Cube, "Modèle");

        var name = prop.Name;
        ImGui.SetNextItemWidth(full);
        if (ImGui.InputTextWithHint("##name", "Nom de l'objet", ref name, 64)) { prop.Name = name; dirty = true; }

        var kind = (int)prop.Kind;
        ImGui.SetNextItemWidth(full);
        if (ImGui.Combo("##type", ref kind, "Créature (ModelChara)\0Objet de décor (.mdl)\0"))
        {
            prop.Kind = (PropKind)kind; dirty = true;
        }

        if (prop.Kind == PropKind.Creature)
        {
            var model = prop.ModelCharaId;
            ImGui.SetNextItemWidth(full);
            if (ImGui.InputInt("##modelchara", ref model)) { prop.ModelCharaId = Math.Max(0, model); dirty = true; }
            using (ImRaii.PushColor(ImGuiCol.Text, Muted))
                ImGui.TextUnformatted("Id ModelChara (via Brio). 0 = invisible.");
        }
        else
        {
            var path = prop.ModelPath;
            ImGui.SetNextItemWidth(full - (ImGui.GetFrameHeight() + ImGui.GetStyle().ItemSpacing.X) * 2);
            if (ImGui.InputTextWithHint("##path", "chemin .mdl du jeu", ref path, 260)) { prop.ModelPath = path; dirty = true; }
            ImGui.SameLine();
            if (IconButton(FontAwesomeIcon.BookOpen, "Bibliothèque d'objets")) openLibrary(prop);
            ImGui.SameLine();
            if (IconButton(FontAwesomeIcon.EyeDropper, "Pipette : viser un décor dans le monde")) startPick(prop);
        }

        // ----- Transform -----
        SectionHeader(FontAwesomeIcon.ArrowsAlt, "Position & orientation");

        var gizmoOn = gizmoActive(prop.Id);
        using (ImRaii.PushColor(ImGuiCol.Button, Accent, gizmoOn))
        using (ImRaii.PushColor(ImGuiCol.Text, new Vector4(0.08f, 0.1f, 0.12f, 1f), gizmoOn))
        {
            if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.VectorSquare, gizmoOn ? "Gizmo actif — fermer" : "Gizmo dans le monde"))
                toggleGizmo(prop);
        }
        ImGui.SameLine();
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Crosshairs, "Replacer ici"))
        {
            var p = objectTable.LocalPlayer;
            if (p != null)
            {
                prop.Position = p.Position;
                prop.Rotation = p.Rotation;
                prop.Territory = clientState.TerritoryType;
                live = true; dirty = true;
            }
        }

        var pos = new Vector3(prop.PosX, prop.PosY, prop.PosZ);
        ImGui.SetNextItemWidth(full);
        if (ImGui.DragFloat3("##xyz", ref pos, 0.02f, 0, 0, "%.2f"))
        {
            prop.PosX = pos.X; prop.PosY = pos.Y; prop.PosZ = pos.Z; live = true;
        }

        var dx = AxisNudge("X"); if (dx != 0) { prop.PosX += dx; live = true; }
        ImGui.SameLine(); var dy = AxisNudge("Y"); if (dy != 0) { prop.PosY += dy; live = true; }
        ImGui.SameLine(); var dz = AxisNudge("Z"); if (dz != 0) { prop.PosZ += dz; live = true; }
        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Text, Muted))
            ImGui.TextUnformatted("nudge ±0,1");

        var rot = prop.Rotation;
        ImGui.SetNextItemWidth(full);
        if (ImGui.SliderAngle("##rot", ref rot)) { prop.Rotation = rot; live = true; }
        using (ImRaii.PushColor(ImGuiCol.Text, Muted)) ImGui.TextUnformatted("Rotation");

        var scale = prop.Scale;
        ImGui.SetNextItemWidth(full);
        if (ImGui.SliderFloat("##scale", ref scale, 0.1f, 5f, "×%.2f")) { prop.Scale = scale; live = true; }
        using (ImRaii.PushColor(ImGuiCol.Text, Muted)) ImGui.TextUnformatted("Échelle");

        // ----- Dialogue -----
        SectionHeader(FontAwesomeIcon.Comment, "Dialogue");

        for (var j = 0; j < prop.Pages.Count; j++)
        {
            using var pid = ImRaii.PushId(j);
            using (ImRaii.PushColor(ImGuiCol.Text, Muted))
                ImGui.TextUnformatted($"Page {j + 1}");
            ImGui.SameLine();
            if (IconButton(FontAwesomeIcon.Trash, "Supprimer cette page"))
            {
                prop.Pages.RemoveAt(j); dirty = true; break;
            }

            var txt = prop.Pages[j];
            if (ImGui.InputTextMultiline("##page", ref txt, 1000, new Vector2(full, 56)))
            {
                prop.Pages[j] = txt; dirty = true;
            }
        }
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Plus, "Ajouter une page")) { prop.Pages.Add(""); dirty = true; }

        // ----- Actions -----
        ImGui.Spacing();
        ImGui.Separator();
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Play, "Tester la bulle")) bubble.Open(prop);
        ImGui.SameLine();
        if (ImGuiComponents.IconButtonWithText(FontAwesomeIcon.Sync, "Appliquer / respawn")) manager.Refresh(prop);
        ImGui.SameLine();
        using (ImRaii.PushColor(ImGuiCol.Text, Danger))
        {
            if (IconButton(FontAwesomeIcon.Trash, "Supprimer l'objet"))
            {
                manager.Remove(prop);
                return;
            }
        }

        if (live)
        {
            manager.UpdateTransform(prop);
            config.Save();
        }
        if (dirty)
        {
            config.Save();
            manager.NotifyLocalChanged();
        }
    }

    private static float AxisNudge(string label, float step = 0.1f)
    {
        float d = 0;
        if (ImGui.SmallButton($"{label}-")) d = -step;
        ImGui.SameLine(0, 2);
        if (ImGui.SmallButton($"{label}+")) d = step;
        return d;
    }

    private void PlaceAtPlayer()
    {
        var p = objectTable.LocalPlayer;
        if (p == null) return;

        var prop = new PlacedProp
        {
            Name = "Nouvel objet",
            Position = p.Position,
            Rotation = p.Rotation,
            Territory = clientState.TerritoryType,
        };
        prop.Pages.Add("Sur cet objet est inscrit...");
        config.Props.Add(prop);
        config.Save();
        manager.Refresh(prop);
    }

    public void Dispose() { }
}
