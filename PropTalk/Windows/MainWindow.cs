using System;
using System.Numerics;
using Dalamud.Interface.Windowing;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using PropTalk.Core;

namespace PropTalk.Windows;

public class MainWindow : Window, IDisposable
{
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
        : base("PropTalk — objets interactifs###proptalk-main")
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
            MinimumSize = new Vector2(440, 320),
            MaximumSize = new Vector2(900, 1200),
        };
    }

    public override void Draw()
    {
        if (ImGui.Button("Poser un objet ici"))
            PlaceAtPlayer();
        ImGui.SameLine();
        ImGui.TextDisabled("(crée un objet à ta position actuelle)");

        ImGui.Separator();

        if (config.Props.Count == 0)
        {
            ImGui.TextWrapped("Aucun objet pour l'instant. Place-toi où tu veux et clique \"Poser un objet ici\".");
            return;
        }

        for (var i = 0; i < config.Props.Count; i++)
        {
            var prop = config.Props[i];
            ImGui.PushID(prop.Id.ToString());

            if (ImGui.CollapsingHeader($"{prop.Name}###hdr"))
            {
                DrawPropEditor(prop);
            }

            ImGui.PopID();
        }
    }

    private void DrawPropEditor(PlacedProp prop)
    {
        var dirty = false;

        var name = prop.Name;
        if (ImGui.InputText("Nom", ref name, 64)) { prop.Name = name; dirty = true; }

        // Type d'objet.
        var kind = (int)prop.Kind;
        if (ImGui.Combo("Type", ref kind, "Créature (ModelChara)\0Objet de décor (.mdl)\0"))
        {
            prop.Kind = (PropKind)kind; dirty = true;
        }

        if (prop.Kind == PropKind.Creature)
        {
            var model = prop.ModelCharaId;
            if (ImGui.InputInt("Modèle (ModelChara id)", ref model)) { prop.ModelCharaId = Math.Max(0, model); dirty = true; }
            ImGui.TextDisabled("Id d'un modèle de créature/PNJ. Trouve-le via Brio. 0 = invisible.");
        }
        else
        {
            var path = prop.ModelPath;
            if (ImGui.InputText("Chemin .mdl", ref path, 260)) { prop.ModelPath = path; dirty = true; }
            if (ImGui.Button("Bibliothèque")) openLibrary(prop);
            ImGui.SameLine();
            if (ImGui.Button("Pipette")) startPick(prop);
            ImGui.SameLine();
            ImGui.TextDisabled("ou colle un chemin .mdl");
        }

        // ---- Outil de positionnement live (s'applique en direct dans le monde) ----
        var live = false;

        ImGui.Separator();
        var gizmoOn = gizmoActive(prop.Id);
        if (gizmoOn)
        {
            if (ImGui.Button("Gizmo 3D : actif — cliquer pour fermer")) toggleGizmo(prop);
            ImGui.TextDisabled("Attrape une flèche (X/Y/Z) dans le monde. Clic droit/Échap pour fermer.");
        }
        else
        {
            if (ImGui.Button("Gizmo 3D (poignées dans le monde)")) toggleGizmo(prop);
        }

        ImGui.Text("Position (live)");

        // X / Y / Z en glisser-déposer. Y = hauteur.
        var pos = new Vector3(prop.PosX, prop.PosY, prop.PosZ);
        if (ImGui.DragFloat3("X / Y / Z", ref pos, 0.02f))
        {
            prop.PosX = pos.X; prop.PosY = pos.Y; prop.PosZ = pos.Z; live = true;
        }

        // Flèches de nudge par axe (pas de 0.1).
        var dx = AxisNudge("X"); if (dx != 0) { prop.PosX += dx; live = true; }
        ImGui.SameLine(); var dy = AxisNudge("Y"); if (dy != 0) { prop.PosY += dy; live = true; }
        ImGui.SameLine(); var dz = AxisNudge("Z"); if (dz != 0) { prop.PosZ += dz; live = true; }

        var rot = prop.Rotation;
        if (ImGui.SliderAngle("Rotation", ref rot)) { prop.Rotation = rot; live = true; }

        var scale = prop.Scale;
        if (ImGui.SliderFloat("Échelle", ref scale, 0.1f, 5f)) { prop.Scale = scale; live = true; }

        if (ImGui.Button("Replacer ici"))
        {
            var p = objectTable.LocalPlayer;
            if (p != null)
            {
                prop.Position = p.Position;
                prop.Rotation = p.Rotation;
                prop.Territory = clientState.TerritoryType;
                live = true;
                dirty = true; // la zone a pu changer -> respawn géré par le bouton Appliquer
            }
        }
        ImGui.SameLine();
        ImGui.TextDisabled($"zone {prop.Territory}");

        if (live)
        {
            manager.UpdateTransform(prop);
            config.Save();
        }

        ImGui.Spacing();
        ImGui.Text("Pages de dialogue :");
        for (var j = 0; j < prop.Pages.Count; j++)
        {
            ImGui.PushID(j);
            var txt = prop.Pages[j];
            if (ImGui.InputTextMultiline($"##page{j}", ref txt, 1000, new Vector2(-60, 60)))
            {
                prop.Pages[j] = txt; dirty = true;
            }
            ImGui.SameLine();
            if (ImGui.Button("X")) { prop.Pages.RemoveAt(j); dirty = true; ImGui.PopID(); break; }
            ImGui.PopID();
        }
        if (ImGui.Button("+ Ajouter une page")) { prop.Pages.Add(""); dirty = true; }

        ImGui.Spacing();
        ImGui.Separator();
        if (ImGui.Button("Tester la bulle")) bubble.Open(prop);
        ImGui.SameLine();
        if (ImGui.Button("Appliquer / respawn")) manager.Refresh(prop);
        ImGui.SameLine();
        if (ImGui.Button("Supprimer")) { manager.Remove(prop); return; }

        if (dirty)
        {
            config.Save();
            manager.NotifyLocalChanged();
        }
    }

    // Deux petits boutons -/+ pour pousser un axe d'un pas fixe. Renvoie le delta (0 si rien).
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
