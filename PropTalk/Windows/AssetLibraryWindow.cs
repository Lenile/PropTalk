using System;
using System.Numerics;
using Dalamud.Interface.Windowing;
using Dalamud.Bindings.ImGui;
using PropTalk.Core;

namespace PropTalk.Windows;

/// <summary>
/// Bibliothèque d'objets de PropTalk (indépendante). Télécharge la liste des modèles du jeu,
/// l'affiche en arbre navigable (façon Stagehand) avec une recherche, et au clic sur un .mdl
/// renvoie son chemin à l'objet ciblé.
/// </summary>
public class AssetLibraryWindow : Window
{
    private readonly AssetListService assets;
    private readonly Action<PlacedProp, string> onPick;

    private PlacedProp? target;
    private string filter = "";

    public AssetLibraryWindow(AssetListService assets, Action<PlacedProp, string> onPick)
        : base("PropTalk — Bibliothèque d'objets###proptalk-assets")
    {
        this.assets = assets;
        this.onPick = onPick;
        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new Vector2(480, 420),
            MaximumSize = new Vector2(1100, 1400),
        };
    }

    public void OpenFor(PlacedProp prop)
    {
        target = prop;
        assets.EnsureLoaded();
        IsOpen = true;
    }

    public override void Draw()
    {
        switch (assets.Status)
        {
            case AssetListService.State.Idle:
                ImGui.TextWrapped("Charge la liste des modèles du jeu (téléchargée une fois, puis mise en cache).");
                if (ImGui.Button("Charger la liste")) assets.EnsureLoaded();
                return;
            case AssetListService.State.Loading:
                ImGui.TextUnformatted("Téléchargement de la liste des modèles…");
                ImGui.TextDisabled("(~8 Mo, une seule fois ; ensuite c'est instantané depuis le cache)");
                return;
            case AssetListService.State.Error:
                ImGui.TextColored(new Vector4(1f, 0.4f, 0.4f, 1f), "Échec du téléchargement.");
                ImGui.TextWrapped(assets.Error ?? "");
                if (ImGui.Button("Réessayer")) assets.ForceRefresh();
                return;
        }

        if (target == null)
        {
            ImGui.TextWrapped("Ouvre la bibliothèque depuis un objet (bouton « Bibliothèque »).");
            return;
        }

        ImGui.TextDisabled($"Cible : {target.Name}   ·   {assets.Count} modèles");
        ImGui.SetNextItemWidth(-90);
        ImGui.InputTextWithHint("##filter", "Rechercher (ex: picnic, bench, book, chair)...", ref filter, 128);
        ImGui.SameLine();
        if (ImGui.SmallButton("Rafraîchir")) assets.ForceRefresh();
        ImGui.Separator();

        if (ImGui.BeginChild("list", new Vector2(0, 0), true))
        {
            if (string.IsNullOrWhiteSpace(filter))
                DrawFolder(assets.Root, "");
            else
                DrawSearch();
        }
        ImGui.EndChild();
    }

    private void DrawSearch()
    {
        var shown = 0;
        foreach (var path in assets.Search(filter, 500))
        {
            shown++;
            if (ImGui.Selectable(path)) Pick(path);
        }
        if (shown == 0) ImGui.TextDisabled("Aucun résultat.");
        else if (shown >= 500) ImGui.TextDisabled("… affine ta recherche (500 résultats max affichés).");
    }

    private void DrawFolder(AssetListService.Folder folder, string path)
    {
        foreach (var kv in folder.Subs)
        {
            if (ImGui.TreeNodeEx(kv.Key, ImGuiTreeNodeFlags.SpanAvailWidth))
            {
                DrawFolder(kv.Value, path + kv.Key + "/");
                ImGui.TreePop();
            }
        }

        foreach (var file in folder.Files)
        {
            var label = System.IO.Path.GetFileNameWithoutExtension(file);
            if (ImGui.Selectable($"{label}##{file}")) Pick(file);
        }
    }

    private void Pick(string path)
    {
        if (target != null) onPick(target, path);
    }
}
