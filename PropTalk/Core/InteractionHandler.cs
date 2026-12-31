using System;
using Dalamud.Game.Gui.ContextMenu;
using Dalamud.Plugin.Services;

namespace PropTalk.Core;

/// <summary>
/// Ajoute l'entrée "Lire la note" au menu clic droit quand on vise un de nos objets
/// (local OU distant) et ouvre la bulle de dialogue.
/// </summary>
public class InteractionHandler : IDisposable
{
    private readonly PropSpawner spawner;
    private readonly IContextMenu contextMenu;
    private readonly Func<Guid, PlacedProp?> resolveProp;
    private readonly Action<PlacedProp> openDialogue;

    public InteractionHandler(PropSpawner spawner, IContextMenu contextMenu,
                              Func<Guid, PlacedProp?> resolveProp, Action<PlacedProp> openDialogue)
    {
        this.spawner = spawner;
        this.contextMenu = contextMenu;
        this.resolveProp = resolveProp;
        this.openDialogue = openDialogue;

        contextMenu.OnMenuOpened += OnMenuOpened;
    }

    private void OnMenuOpened(IMenuOpenedArgs args)
    {
        if (args.Target is not MenuTargetDefault target) return;
        if (target.TargetObject is null) return;

        // ObjectIndex = index de la table d'objets (mémorisé à part par le spawner).
        var objIndex = target.TargetObject.ObjectIndex;
        if (!spawner.TryGetPropId(objIndex, out var id)) return;

        var prop = resolveProp(id);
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
