using System;
using System.Numerics;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using PropTalk.Core;

namespace PropTalk.Windows;

/// <summary>
/// Dessine le nom au-dessus de chaque objet posé, en permanence (le nameplate natif
/// des EventNpc est piloté par les fiches du jeu et n'accepte pas notre texte libre,
/// donc on le recrée nous-mêmes via projection monde -> écran).
/// </summary>
public class NamePlateOverlay
{
    private readonly PropSpawner spawner;
    private readonly Func<Guid, PlacedProp?> resolve;
    private readonly IGameGui gameGui;

    // Vert "PNJ". Format ImGui = 0xAABBGGRR.
    private const uint NameColor = 0xFF66DD66;
    private const uint Outline = 0xE0000000;

    public NamePlateOverlay(PropSpawner spawner, Func<Guid, PlacedProp?> resolve, IGameGui gameGui)
    {
        this.spawner = spawner;
        this.resolve = resolve;
        this.gameGui = gameGui;
    }

    public void Draw()
    {
        if (gameGui.GameUiHidden) return;

        var dl = ImGui.GetForegroundDrawList();

        foreach (var id in new System.Collections.Generic.List<Guid>(spawner.Spawned.Keys))
        {
            var prop = resolve(id);
            if (prop is null || string.IsNullOrWhiteSpace(prop.Name)) continue;

            // Un peu au-dessus de l'objet.
            var world = prop.Position with { Y = prop.Position.Y + 2.2f };
            if (!gameGui.WorldToScreen(world, out var screen)) continue;

            var size = ImGui.CalcTextSize(prop.Name);
            var pos = new Vector2(screen.X - size.X / 2f, screen.Y - size.Y);

            // Contour pour la lisibilité.
            dl.AddText(pos + new Vector2(1, 1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(-1, 1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(1, -1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(-1, -1), Outline, prop.Name);
            dl.AddText(pos, NameColor, prop.Name);
        }
    }
}
