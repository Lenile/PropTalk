using System;
using System.Collections.Generic;
using System.Linq;
using Dalamud.Plugin.Services;

namespace PropTalk.Core;

/// <summary>
/// Gère le cycle de vie des objets (locaux ET distants), en routant vers le bon moteur
/// selon le type : créature (BattleChara/ModelChara) ou objet de décor (BgObject/.mdl).
/// </summary>
public class PropManager : IDisposable
{
    private readonly Configuration config;
    private readonly PropSpawner creatures;
    private readonly BgPropSpawner bgObjects;
    private readonly IClientState clientState;
    private readonly IPluginLog log;

    private readonly Dictionary<string, List<PlacedProp>> remoteByOwner = new();

    public PropSpawner Creatures => creatures;
    public IEnumerable<PlacedProp> LocalProps => config.Props;

    /// <summary>Tous les ids d'objets actuellement spawnés (créatures + décor).</summary>
    public IEnumerable<Guid> AllSpawnedIds => creatures.Spawned.Keys.Concat(bgObjects.Spawned.Keys);

    public event Action? LocalPropsChanged;

    public PropManager(Configuration config, PropSpawner creatures, BgPropSpawner bgObjects, IClientState clientState, IPluginLog log)
    {
        this.config = config;
        this.creatures = creatures;
        this.bgObjects = bgObjects;
        this.clientState = clientState;
        this.log = log;

        clientState.TerritoryChanged += OnTerritoryChanged;
        clientState.Login += RespawnForCurrentZone;

        if (clientState.IsLoggedIn)
            RespawnForCurrentZone();
    }

    public void NotifyLocalChanged() => LocalPropsChanged?.Invoke();

    private void SpawnProp(PlacedProp prop)
    {
        if (prop.Kind == PropKind.BgObject) bgObjects.Spawn(prop);
        else creatures.Spawn(prop);
    }

    private void DespawnProp(Guid id)
    {
        // On ne sait pas forcément de quel type il était (le type a pu changer) : on tente les deux.
        creatures.Despawn(id);
        bgObjects.Despawn(id);
    }

    private void DespawnAll()
    {
        creatures.DespawnAll();
        bgObjects.DespawnAll();
    }

    private void OnTerritoryChanged(uint territory)
    {
        DespawnAll();
        RespawnForCurrentZone();
    }

    public void RespawnForCurrentZone()
    {
        var terr = clientState.TerritoryType;
        DespawnAll();

        foreach (var prop in config.Props.Where(p => p.Territory == 0 || p.Territory == terr))
            SpawnProp(prop);

        foreach (var list in remoteByOwner.Values)
            foreach (var prop in list.Where(p => p.Territory == 0 || p.Territory == terr))
                SpawnProp(prop);
    }

    /// <summary>Applique la position/rotation/échelle à l'objet vivant, sans respawn (édition live).</summary>
    public void UpdateTransform(PlacedProp prop)
    {
        // On tente les deux moteurs : chacun ignore l'objet s'il ne le gère pas.
        creatures.UpdateTransform(prop);
        bgObjects.UpdateTransform(prop);
    }

    public void Refresh(PlacedProp prop)
    {
        DespawnProp(prop.Id);
        var terr = clientState.TerritoryType;
        if (prop.Territory == 0 || prop.Territory == terr)
            SpawnProp(prop);
        NotifyLocalChanged();
    }

    public void Remove(PlacedProp prop)
    {
        DespawnProp(prop.Id);
        config.Props.Remove(prop);
        config.Save();
        NotifyLocalChanged();
    }

    // ---- Objets distants (IPC) ----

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

    public void SetRemoteProps(string ownerId, List<PlacedProp> props)
    {
        if (remoteByOwner.TryGetValue(ownerId, out var old))
            foreach (var p in old) DespawnProp(p.Id);

        remoteByOwner[ownerId] = props;

        var terr = clientState.TerritoryType;
        foreach (var p in props.Where(p => p.Territory == 0 || p.Territory == terr))
            SpawnProp(p);

        log.Info($"[PropTalk] {props.Count} objet(s) distant(s) reçu(s) de '{ownerId}'.");
    }

    public void ClearRemoteProps(string ownerId)
    {
        if (remoteByOwner.TryGetValue(ownerId, out var old))
            foreach (var p in old) DespawnProp(p.Id);
        remoteByOwner.Remove(ownerId);
    }

    public void ClearAllRemoteProps()
    {
        foreach (var list in remoteByOwner.Values)
            foreach (var p in list) DespawnProp(p.Id);
        remoteByOwner.Clear();
    }

    public void Dispose()
    {
        clientState.TerritoryChanged -= OnTerritoryChanged;
        clientState.Login -= RespawnForCurrentZone;
        DespawnAll();
    }
}
