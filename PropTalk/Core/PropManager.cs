using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;

namespace PropTalk.Core;

/// <summary>
/// Gère le cycle de vie des objets : (re)spawn par zone, despawn en quittant,
/// respawn après édition. Gère aussi les objets DISTANTS reçus via l'IPC
/// (p.ex. d'UmbraSync pour la persistance partagée) : ceux-là ne sont jamais
/// sauvegardés dans la config locale.
/// </summary>
public class PropManager : IDisposable
{
    private readonly Configuration config;
    private readonly PropSpawner spawner;
    private readonly IClientState clientState;
    private readonly IPluginLog log;

    // Objets distants par propriétaire (UID côté sync). Transitoires, non persistés.
    private readonly Dictionary<string, List<PlacedProp>> remoteByOwner = new();

    public PropSpawner Spawner => spawner;
    public IEnumerable<PlacedProp> LocalProps => config.Props;

    /// <summary>Déclenché quand les objets LOCAUX changent (ajout/édition/suppression).</summary>
    public event Action? LocalPropsChanged;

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

    public void NotifyLocalChanged() => LocalPropsChanged?.Invoke();

    private void OnTerritoryChanged(uint territory)
    {
        spawner.DespawnAll();
        RespawnForCurrentZone();
    }

    /// <summary>Despawn tout puis respawn les objets (locaux ET distants) de la zone courante.</summary>
    public void RespawnForCurrentZone()
    {
        var terr = clientState.TerritoryType;
        spawner.DespawnAll();

        foreach (var prop in config.Props.Where(p => p.Territory == 0 || p.Territory == terr))
            spawner.Spawn(prop);

        foreach (var list in remoteByOwner.Values)
            foreach (var prop in list.Where(p => p.Territory == 0 || p.Territory == terr))
                spawner.Spawn(prop);
    }

    /// <summary>Après édition d'un objet local : on le recrée pour refléter les changements.</summary>
    public void Refresh(PlacedProp prop)
    {
        spawner.Despawn(prop.Id);
        var terr = clientState.TerritoryType;
        if (prop.Territory == 0 || prop.Territory == terr)
            spawner.Spawn(prop);
        NotifyLocalChanged();
    }

    public void Remove(PlacedProp prop)
    {
        spawner.Despawn(prop.Id);
        config.Props.Remove(prop);
        config.Save();
        NotifyLocalChanged();
    }

    // ---- Objets distants (IPC) ----

    /// <summary>Cherche un objet par son Id, local ou distant (pour l'interaction).</summary>
    public PlacedProp? FindProp(Guid id)
    {
        var local = config.Props.FirstOrDefault(p => p.Id == id);
        if (local != null) return local;
        foreach (var list in remoteByOwner.Values)
        {
            var r = list.FirstOrDefault(p => p.Id == id);
            if (r != null) return r;
        }
        return null;
    }

    /// <summary>Remplace le jeu d'objets distants d'un propriétaire et les (re)pose.</summary>
    public void SetRemoteProps(string ownerId, List<PlacedProp> props)
    {
        if (remoteByOwner.TryGetValue(ownerId, out var old))
            foreach (var p in old) spawner.Despawn(p.Id);

        remoteByOwner[ownerId] = props;

        var terr = clientState.TerritoryType;
        foreach (var p in props.Where(p => p.Territory == 0 || p.Territory == terr))
            spawner.Spawn(p);

        log.Info($"[PropTalk] {props.Count} objet(s) distant(s) reçu(s) de '{ownerId}'.");
    }

    public void ClearRemoteProps(string ownerId)
    {
        if (remoteByOwner.TryGetValue(ownerId, out var old))
            foreach (var p in old) spawner.Despawn(p.Id);
        remoteByOwner.Remove(ownerId);
    }

    public void ClearAllRemoteProps()
    {
        foreach (var list in remoteByOwner.Values)
            foreach (var p in list) spawner.Despawn(p.Id);
        remoteByOwner.Clear();
    }

    public void Dispose()
    {
        clientState.TerritoryChanged -= OnTerritoryChanged;
        clientState.Login -= RespawnForCurrentZone;
        spawner.DespawnAll();
    }
}
