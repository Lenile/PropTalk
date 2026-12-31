using System;
using System.Collections.Generic;
using System.Numerics;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using PropTalk.Core;

namespace PropTalk.Windows;

/// <summary>
/// Dessine le nom au-dessus de chaque objet posé (créature ou décor), en permanence, et
/// le rend CLIQUABLE : un clic gauche sur le nom ouvre le dialogue. C'est l'interaction des
/// objets de décor (BgObject), qui ne sont pas ciblables nativement ; pour les créatures,
/// le clic sur le nom marche aussi en plus de l'interaction native.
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
        var io = ImGui.GetIO();
        var mouse = io.MousePos;
        var clickable = !io.WantCaptureMouse; // ne pas voler les clics d'une fenêtre ImGui
        PlacedProp? toOpen = null;

        foreach (var id in new List<Guid>(allIds()))
        {
            var prop = resolve(id);
            if (prop is null || string.IsNullOrWhiteSpace(prop.Name)) continue;

            var world = prop.Position with { Y = prop.Position.Y + 2.2f };
            if (!gameGui.WorldToScreen(world, out var screen)) continue;

            var size = ImGui.CalcTextSize(prop.Name);
            var pos = new Vector2(screen.X - size.X / 2f, screen.Y - size.Y);

            var hovered = clickable
                && mouse.X >= pos.X && mouse.X <= pos.X + size.X
                && mouse.Y >= pos.Y && mouse.Y <= pos.Y + size.Y;

            dl.AddText(pos + new Vector2(1, 1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(-1, 1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(1, -1), Outline, prop.Name);
            dl.AddText(pos + new Vector2(-1, -1), Outline, prop.Name);
            dl.AddText(pos, hovered ? HoverColor : NameColor, prop.Name);

            if (hovered && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
                toOpen = prop;
        }

        if (toOpen != null)
            onClick(toOpen);
    }
}
