using System;
using System.Linq;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Plugin.Services;

namespace PropTalk.Core;

/// <summary>
/// Ajoute l'entrée "Lire la note" au menu clic droit quand on vise un de nos objets,
/// et déclenche l'ouverture de la bulle de dialogue.
/// </summary>
public class InteractionHandler : IDisposable
{
    private readonly Configuration config;
    private readonly PropSpawner spawner;
    private readonly IContextMenu contextMenu;
    private readonly Action<PlacedProp> openDialogue;

    public InteractionHandler(Configuration config, PropSpawner spawner, IContextMenu contextMenu,
                              Action<PlacedProp> openDialogue)
    {
        this.config = config;
        this.spawner = spawner;
        this.contextMenu = contextMenu;
        this.openDialogue = openDialogue;

        contextMenu.OnMenuOpened += OnMenuOpened;
    }

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        // On ne s'intéresse qu'aux menus sur une cible du monde.
        if (args.Target is not MenuTargetDefault target) return;
        if (target.TargetObject is null) return;

        // ObjectIndex ici = index de la table d'objets (celui que le spawner mémorise à part).
        var objIndex = target.TargetObject.ObjectIndex;
        if (!spawner.TryGetPropId(objIndex, out var id)) return;

        var prop = config.Props.FirstOrDefault(p => p.Id == id);
        if (prop is null) return;

        args.AddMenuItem(new MenuItem
        {
            Name = "Lire la note",
            PrefixChar = 'P',
            OnClicked = _ => openDialogue(prop),
        });
    }

    public void Dispose() => contextMenu.OnMenuOpened -= OnMenuOpened;
}
