using System;
using System.Linq;
using Dalamud.Plugin.Services;

namespace PropTalk.Core;

/// <summary>
/// Gère le cycle de vie des objets : (re)spawn quand on arrive dans une zone,
/// despawn quand on la quitte, et respawn quand l'utilisateur modifie un objet.
/// </summary>
public class PropManager : IDisposable
{
    private readonly Configuration config;
    private readonly PropSpawner spawner;
    private readonly IClientState clientState;
    private readonly IPluginLog log;

    public PropSpawner Spawner => spawner;

    public PropManager(Configuration config, PropSpawner spawner, IClientState clientState, IPluginLog log)
    {
        this.config = config;
        this.spawner = spawner;
        this.clientState = clientState;
        this.log = log;

        clientState.TerritoryChanged += OnTerritoryChanged;
        clientState.Login += RespawnForCurrentZone;

        if (clientState.IsLoggedIn)
            RespawnForCurrentZone();
    }

    private void OnTerritoryChanged(ushort territory)
    {
        spawner.DespawnAll();
        RespawnForCurrentZone();
    }

    /// <summary>Despawn tout puis respawn les objets de la zone courante.</summary>
    public void RespawnForCurrentZone()
    {
        var terr = clientState.TerritoryType;
        spawner.DespawnAll();
        foreach (var prop in config.Props.Where(p => p.Territory == 0 || p.Territory == terr))
            spawner.Spawn(prop);
    }

    /// <summary>Après édition d'un objet : on le recrée pour refléter les changements.</summary>
    public void Refresh(PlacedProp prop)
    {
        spawner.Despawn(prop.Id);
        var terr = clientState.TerritoryType;
        if (prop.Territory == 0 || prop.Territory == terr)
            spawner.Spawn(prop);
    }

    public void Remove(PlacedProp prop)
    {
        spawner.Despawn(prop.Id);
        config.Props.Remove(prop);
        config.Save();
    }

    public void Dispose()
    {
        clientState.TerritoryChanged -= OnTerritoryChanged;
        clientState.Login -= RespawnForCurrentZone;
        spawner.DespawnAll();
    }
}
