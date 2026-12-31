using System;
using System.Numerics;
using Dalamud.Plugin.Services;
using Dalamud.Bindings.ImGui;
using PropTalk.Core;

namespace PropTalk.Windows;

/// <summary>
/// Recréation fidèle de la boîte de dialogue PNJ du jeu (AddonTalk) : ancrée en bas
/// au centre, fond parchemin, nom en en-tête, texte page par page, clic pour avancer.
/// Le vrai AddonTalk n'existe que pendant un événement serveur et n'accepte pas de
/// texte libre, donc on le reconstruit dans notre overlay — visuellement identique,
/// mais sous notre contrôle (pas de conflit avec un vrai dialogue).
/// </summary>
public class DialogueBubble
{
    // gameGui conservé pour compat (plus utilisé : la boîte est ancrée à l'écran, pas au monde).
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

        var vp = ImGui.GetMainViewport();
        var width = Math.Clamp(vp.WorkSize.X * 0.46f, 480f, 760f);

        // Centré horizontalement, posé vers le bas (au-dessus des barres d'action).
        var posX = vp.WorkPos.X + vp.WorkSize.X * 0.5f;
        var posY = vp.WorkPos.Y + vp.WorkSize.Y - vp.WorkSize.Y * 0.14f;
        ImGui.SetNextWindowPos(new Vector2(posX, posY), ImGuiCond.Always, new Vector2(0.5f, 1f));
        ImGui.SetNextWindowSize(new Vector2(width, 0f), ImGuiCond.Always); // largeur fixe, hauteur auto

        // Palette "parchemin".
        var parchment = new Vector4(0.95f, 0.92f, 0.82f, 0.97f);
        var border = new Vector4(0.42f, 0.34f, 0.22f, 1f);
        var ink = new Vector4(0.12f, 0.10f, 0.08f, 1f);
        var nameColor = new Vector4(0.30f, 0.22f, 0.12f, 1f);
        var hintColor = new Vector4(0.35f, 0.29f, 0.20f, 0.75f);

        ImGui.PushStyleColor(ImGuiCol.WindowBg, parchment);
        ImGui.PushStyleColor(ImGuiCol.Border, border);
        ImGui.PushStyleColor(ImGuiCol.Text, ink);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowRounding, 10f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowBorderSize, 2f);
        ImGui.PushStyleVar(ImGuiStyleVar.WindowPadding, new Vector2(20f, 14f));

        const ImGuiWindowFlags flags = ImGuiWindowFlags.NoTitleBar | ImGuiWindowFlags.NoResize
            | ImGuiWindowFlags.NoMove | ImGuiWindowFlags.NoScrollbar | ImGuiWindowFlags.NoCollapse
            | ImGuiWindowFlags.NoSavedSettings | ImGuiWindowFlags.NoFocusOnAppearing;

        if (ImGui.Begin("##proptalk-talk", flags))
        {
            // En-tête : nom du "PNJ", un peu plus grand.
            ImGui.SetWindowFontScale(1.15f);
            ImGui.PushStyleColor(ImGuiCol.Text, nameColor);
            ImGui.TextUnformatted(string.IsNullOrWhiteSpace(active.Name) ? "???" : active.Name);
            ImGui.PopStyleColor();
            ImGui.SetWindowFontScale(1.0f);

            ImGui.Separator();
            ImGui.Spacing();

            // Corps : page courante.
            ImGui.PushTextWrapPos(0f); // wrap à la bordure droite de la fenêtre
            ImGui.TextUnformatted(active.Pages[page]);
            ImGui.PopTextWrapPos();

            ImGui.Spacing();
            ImGui.Spacing();

            // Indicateur "continuer" en bas à droite (comme la flèche du jeu).
            var last = page >= active.Pages.Count - 1;
            var hint = active.Pages.Count > 1
                ? $"{page + 1}/{active.Pages.Count}   {(last ? "\u25BC fermer" : "\u25BC suite")}"
                : "\u25BC fermer";
            var hintSize = ImGui.CalcTextSize(hint);
            ImGui.SetCursorPosX(ImGui.GetWindowContentRegionMax().X - hintSize.X);
            ImGui.PushStyleColor(ImGuiCol.Text, hintColor);
            ImGui.TextUnformatted(hint);
            ImGui.PopStyleColor();

            // Clic gauche n'importe où sur la boîte -> page suivante (ou fermeture).
            if (ImGui.IsWindowHovered() && ImGui.IsMouseClicked(ImGuiMouseButton.Left))
            {
                if (last) Close();
                else page++;
            }
        }
        ImGui.End();

        ImGui.PopStyleVar(3);
        ImGui.PopStyleColor(3);
    }
}
