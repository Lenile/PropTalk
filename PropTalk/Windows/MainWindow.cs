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

    public MainWindow(Configuration config, PropManager manager, DialogueBubble bubble, IClientState clientState, IObjectTable objectTable)
        : base("PropTalk — objets interactifs###proptalk-main")
    {
        this.config = config;
        this.manager = manager;
        this.bubble = bubble;
        this.clientState = clientState;
        this.objectTable = objectTable;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(420, 300),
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

        var model = prop.ModelCharaId;
        if (ImGui.InputInt("Modèle (ModelChara id)", ref model)) { prop.ModelCharaId = Math.Max(0, model); dirty = true; }
        ImGui.TextDisabled("Id du modèle à afficher (plume, lettre, objet...). 0 = invisible.");

        var scale = prop.Scale;
        if (ImGui.SliderFloat("Échelle", ref scale, 0.1f, 5f)) { prop.Scale = scale; dirty = true; }

        var rot = prop.Rotation;
        if (ImGui.SliderAngle("Rotation", ref rot)) { prop.Rotation = rot; dirty = true; }

        ImGui.Text($"Position : {prop.PosX:0.0}, {prop.PosY:0.0}, {prop.PosZ:0.0}  (zone {prop.Territory})");
        if (ImGui.Button("Replacer ici"))
        {
            var p = objectTable.LocalPlayer;
            if (p != null)
            {
                prop.Position = p.Position;
                prop.Rotation = p.Rotation;
                prop.Territory = clientState.TerritoryType;
                dirty = true;
            }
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
