using System.Numerics;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using PropTalk.Core;

namespace PropTalk.Windows;

/// <summary>
/// La bulle de dialogue type PNJ. Elle s'ancre au-dessus de l'objet (projection
/// monde -> écran) et avance page par page au clic, comme un dialogue de PNJ.
/// </summary>
public class DialogueBubble
{
    private readonly IGameGui gameGui;

    private PlacedProp? active;
    private int page;

    public DialogueBubble(IGameGui gameGui) => this.gameGui = gameGui;

    public void Open(PlacedProp prop)
    {
        active = prop;
        page = 0;
    }

    public void Close() => active = null;

    public void Draw()
    {
        if (active is null || active.Pages.Count == 0) return;

        // Projette la position de l'objet (un peu au-dessus) vers l'écran.
        var worldPos = active.Position with { Y = active.Position.Y + 1.2f };
        if (!gameGui.WorldToScreen(worldPos, out var screen))
            return; // objet hors écran -> on n'affiche pas la bulle

        ImGui.SetNextWindowPos(new Vector2(screen.X, screen.Y), ImGuiCond.Always, new Vector2(0.5f, 1f));
        ImGui.SetNextWindowBgAlpha(0.92f);
        ImGui.SetNextWindowSizeConstraints(new Vector2(260, 0), new Vector2(460, 400));

        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoResize | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.AlwaysAutoResize;

        if (ImGui.Begin($"{active.Name}##proptalk-bubble", flags))
        {
            ImGui.TextWrapped(active.Pages[page]);
            ImGui.Spacing();
            ImGui.Separator();

            var last = page >= active.Pages.Count - 1;
            if (ImGui.Button(last ? "Fermer" : "Suite...", new Vector2(-1, 0)))
            {
                if (last) Close();
                else page++;
            }

            if (active is not null && active.Pages.Count > 1)
                ImGui.TextDisabled($"{page + 1} / {active.Pages.Count}");
        }
        ImGui.End();
    }
}
