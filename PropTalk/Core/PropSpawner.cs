using System;
using System.Collections.Generic;
using Dalamud.Plugin.Services;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
using FFXIVClientStructs.FFXIV.Client.Game.Object;

namespace PropTalk.Core;

/// <summary>
/// Fait apparaître un objet ciblable en jeu (pas du décor) : un acteur de type
/// EventNpc avec un modèle choisi, un nom, et le flag "ciblable". Le rendu est
/// activé seulement quand l'acteur est prêt à dessiner (sinon rien n'apparaît).
/// L'interaction (parler) est ensuite gérée par PropTalk, pas par le serveur.
/// </summary>
public unsafe class PropSpawner : IDisposable
{
    private readonly IPluginLog log;
    private readonly IFramework framework;
    private readonly Dictionary<Guid, uint> spawned = new();
    private readonly List<KeyValuePair<Guid, uint>> pendingDraw = new();

    public PropSpawner(IPluginLog log, IFramework framework)
    {
        this.log = log;
        this.framework = framework;
        framework.Update += OnUpdate;
    }

    public IReadOnlyDictionary<Guid, uint> Spawned => spawned;

    public bool TryGetPropId(uint objectIndex, out Guid id)
    {
        foreach (var kv in spawned)
            if (kv.Value == objectIndex) { id = kv.Key; return true; }
        id = Guid.Empty;
        return false;
    }

    private void OnUpdate(IFramework _)
    {
        if (pendingDraw.Count == 0) return;
        var com = ClientObjectManager.Instance();
        if (com == null) return;
        for (var i = pendingDraw.Count - 1; i >= 0; i--)
        {
            var index = pendingDraw[i].Value;
            var obj = com->GetObjectByIndex((ushort)index);
            if (obj == null) { pendingDraw.RemoveAt(i); continue; }
            if (obj->IsReadyToDraw())
            {
                obj->EnableDraw();
                log.Info($"[PropTalk] rendu activé (index {index}).");
                pendingDraw.RemoveAt(i);
            }
        }
    }

    public void Spawn(PlacedProp prop)
    {
        if (spawned.ContainsKey(prop.Id)) return;
        if (prop.ModelCharaId <= 0) return;

        try
        {
            var com = ClientObjectManager.Instance();
            if (com == null) { log.Warning("[PropTalk] ClientObjectManager indisponible."); return; }

            var index = com->CreateBattleCharacter(0);
            if (index == 0xFFFFFFFF) { log.Warning("[PropTalk] CreateBattleCharacter a échoué."); return; }

            var obj = com->GetObjectByIndex((ushort)index);
            if (obj == null) { log.Warning($"[PropTalk] Objet {index} introuvable."); return; }

            obj->SetPosition(prop.PosX, prop.PosY, prop.PosZ);
            obj->SetRotation(prop.Rotation);
            obj->Scale = prop.Scale;

            // Type "PNJ à qui on parle" + nom (pour que le curseur puisse le cibler).
            obj->ObjectKind = ObjectKind.EventNpc;
            obj->TargetableStatus = (ObjectTargetableFlags)1;
            ((GameObject*)obj)->CalculateAndSetName((ushort)index);

            // Modèle choisi.
            var chara = (Character*)obj;
            chara->ModelContainer.ModelCharaId = prop.ModelCharaId;

            spawned[prop.Id] = index;
            pendingDraw.Add(new KeyValuePair<Guid, uint>(prop.Id, index));
            log.Info($"[PropTalk] Objet '{prop.Name}' créé (index {index}, modèle {prop.ModelCharaId}), en attente de rendu.");
        }
        catch (Exception ex)
        {
            log.Error(ex, "[PropTalk] Échec du spawn.");
        }
    }

    public void Despawn(Guid id)
    {
        if (!spawned.TryGetValue(id, out var index)) return;
        try
        {
            var com = ClientObjectManager.Instance();
            if (com != null) com->DeleteObjectByIndex((ushort)index, 0);
        }
        catch (Exception ex) { log.Error(ex, "[PropTalk] Échec du despawn."); }
        spawned.Remove(id);
        pendingDraw.RemoveAll(kv => kv.Key == id);
    }

    public void DespawnAll()
    {
        foreach (var id in new List<Guid>(spawned.Keys)) Despawn(id);
    }

    public void Dispose()
    {
        framework.Update -= OnUpdate;
        DespawnAll();
    }
}
