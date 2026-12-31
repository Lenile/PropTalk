using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using PropTalk.Core;

namespace PropTalk.Windows;

/// <summary>
/// Dessine le nom au-dessus de chaque objet posé (créature ou décor), en permanence, et
/// le rend CLIQUABLE. Le texte seul (foreground draw list) ne capte pas les clics faits
/// dans le monde, donc on superpose une petite fenêtre ImGui invisible avec un bouton
/// invisible pile sur le nom : c'est elle qui reçoit le clic et ouvre le dialogue.
/// </summary>
public class NamePlateOverlay
{
    private readonly Func<IEnumerable<Guid>> allIds;
    private readonly Func<Guid, PlacedProp?> resolve;
    private readonly IGameGui gameGui;
    private readonly Action<PlacedProp> onClick;

    private const uint NameColor = 0xFF66DD66;   // vert "PNJ" (0xAABBGGRR)
    private const uint HoverColor = 0xFFB0FFB0;   // vert clair au survol
    private const uint Outline = 0xE0000000;

    public NamePlateOverlay(Func<IEnumerable<Guid>> allIds, Func<Guid, PlacedProp?> resolve,
                            IGameGui gameGui, Action<PlacedProp> onClick)
    {
        this.allIds = allIds;
        this.resolve = resolve;
        this.gameGui = gameGui;
        this.onClick = onClick;
    }

    public void Draw()
    {
        if (gameGui.GameUiHidden) return;

        var dl = ImGui.GetForegroundDrawList();
        var mouse = ImGui.GetIO().MousePos;
        PlacedProp? toOpen = null;

        foreach (var id in new List<Guid>(allIds()))
        {
            var prop = resolve(id);
            if (prop is null || string.IsNullOrWhiteSpace(prop.Name)) continue;

            var world = prop.Position with { Y = prop.Position.Y + 2.2f };
            if (!gameGui.WorldToScreen(world, out var screen)) continue;

            var size = ImGui.CalcTextSize(prop.Name);
            if (size.X < 1 || size.Y < 1) continue;
            var pos = new Vector2(screen.X - size.X / 2f, screen.Y - size.Y);

            var hovered = mouse.X >= pos.X && mouse.X <= pos.X + size.X
                       && mouse.Y >= pos.Y && mouse.Y <= pos.Y + size.Y;

            // Visuel (contour + nom).
            dl.AddText(pos + new Vector2(1, 1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(-1, 1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(1, -1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(-1, -1), Outline, prop.Name);
            dl.AddText(pos, hovered ? HoverColor : NameColor, prop.Name);

            // Zone cliquable superposée (indispensable : le foreground draw list ne capte pas les clics).
            ImGui.SetNextWindowPos(pos, ImGuiCond.Always);
            ImGui.SetNextWindowSize(size, ImGuiCond.Always);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, Vector2.Zero);
            ImGui.PushStyleVar(ImGuiStyleVar.WindowMinSize, new Vector2(1, 1));

            const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize
                | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoCollapse
                | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing
                | ImGuiWindowFlags.NoBackground | ImGuiWindowFlags.NoNav;

            if (ImGui.Begin($"##ptname{id}", flags))
            {
                if (ImGui.InvisibleButton("hit", size))
                    toOpen = prop;
            }
            ImGui.End();

            ImGui.PopStyleVar(2);
        }

        if (toOpen != null)
            onClick(toOpen);
    }
}
